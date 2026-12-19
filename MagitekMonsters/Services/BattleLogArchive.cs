using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace MagitekMonsters.Services;

public sealed class BattleLogArchive
{
    public const int DefaultRetentionDays = 7;
    private const int CopyLineLimit = 20_000;
    private const string DateFormat = "yyyy-MM-dd";
    private const string Gap = "[Some battle events were skipped between updates.]";
    private static readonly HashSet<string> OmittedEvents = new(StringComparer.Ordinal)
    {
        "", "request", "split", "player", "showteam", "t:", "debug", "upkeep", "pp_update", "uhtml", "uhtmlchange"
    };

    private readonly Dictionary<string, Transcript> transcripts = new(StringComparer.Ordinal);
    private readonly Action<Exception> reportError;
    private readonly TimeProvider clock;
    private DateOnly rotationDay;
    private volatile string? lastLogPath;
    private readonly Dictionary<string, (string Source, string Id, DateTimeOffset ObservedAt)> lastWrittenBattles = new();
    private sealed record AppendBatch(string Path, string Header,
        (string Source, string Id, DateTimeOffset ObservedAt) Key, StringBuilder Text);
    private const int PendingCharacterLimit = 4 * 1024 * 1024;
    private const int PendingBatchLimit = 256;
    private readonly LinkedList<AppendBatch> pendingWrites = new();
    private readonly Dictionary<string, long> retryByPath = new();
    private int pendingCharacters;
    private volatile bool writeBlocked;
    private volatile bool writeLost;
    private long retryAt;
    private long retentionRetryAt;
    private readonly object appendGate = new();
    private AppendBatch? tail;

    public BattleLogArchive(string directory, Action<Exception> reportError, TimeProvider? clock = null, int retentionDays = DefaultRetentionDays)
    {
        this.reportError = reportError;
        this.clock = clock ?? TimeProvider.System;
        RetentionDays = retentionDays > 0 ? retentionDays : DefaultRetentionDays;
        LogDirectory = Path.Combine(directory, "BattleLogs");
        rotationDay = Today;
        var cutoff = OldestDay(rotationDay);
        PendingSave = Task.Run(() =>
        {
            ImportLegacyLogs(directory, cutoff);
            CleanRetention(cutoff);
        });
    }

    public string LogDirectory { get; }
    public string? LastLogPath => lastLogPath;
    public Task PendingSave { get; private set; }
    public int RetentionDays { get; private set; }
    public string? WriteStatus => writeLost ? "Some battle log lines could not be saved."
        : writeBlocked ? "Could not write battle logs. Retrying..." : null;
    private DateOnly Today => DateOnly.FromDateTime(clock.GetLocalNow().DateTime);

    public bool Flush(TimeSpan timeout)
    {
        Task pending;
        lock (appendGate)
        {
            if (timeout != TimeSpan.Zero && (!PendingSave.IsCompleted || writeBlocked))
                PendingSave = PendingSave.ContinueWith(_ => DrainWrites(ignoreBackoff: true), TaskScheduler.Default);
            pending = PendingSave;
        }
        try { return pending.Wait(timeout) && !writeBlocked; }
        catch (AggregateException exception) { reportError(exception.GetBaseException()); return false; }
    }

    public void Reset() => transcripts.Clear();

    public void Maintain()
    {
        Maintain(Today);
        var now = clock.GetUtcNow().UtcTicks;
        var cleanupDue = System.Threading.Interlocked.Read(ref retentionRetryAt);
        var writeDue = writeBlocked && now >= System.Threading.Interlocked.Read(ref retryAt);
        if (!writeDue && (cleanupDue == 0 || now < cleanupDue)) return;
        lock (appendGate)
        {
            if (!PendingSave.IsCompleted) return;
            if (writeDue) PendingSave = PendingSave.ContinueWith(_ => DrainWrites(), TaskScheduler.Default);
            if (cleanupDue != 0 && now >= cleanupDue) QueueCleanup(rotationDay);
        }
    }

    private void Maintain(DateOnly today)
    {
        if (today == rotationDay) return;
        rotationDay = today;
        QueueCleanup(today);
    }

    public void SetRetentionDays(int days)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(days, 1);
        if (RetentionDays == days) return;
        RetentionDays = days;
        rotationDay = Today;
        QueueCleanup(rotationDay);
    }

    public void Observe(string source, string id, string title, string status, int turn, int? revision,
        IReadOnlyList<string> lines, string participants)
    {
        if (!transcripts.TryGetValue(source, out var transcript) || transcript.Id != id)
        {
            transcript = new(id, clock.GetUtcNow());
            transcripts[source] = transcript;
        }
        if (transcript.Finished || revision < transcript.Revision || turn < transcript.Turn) return;

        var added = transcript.Merge(lines, turn);
        transcript.Title = title;
        transcript.Status = status;
        transcript.Turn = turn;
        transcript.Revision = revision ?? transcript.Revision;
        transcript.Participants = participants;
        if (transcript.Lines.Count == 0) return;

        transcript.Finished = status != "active";
        var append = transcript.FormatAppend(added);
        if (append.Length == 0) return;

        var today = Today;
        Maintain(today);
        transcript.DaysWritten.Add(today);
        var path = DailyLogPath(today);
        var battleKey = (source, id, transcript.ObservedAt);
        lock (appendGate)
        {
            if (tail is { } queued && queued.Key == battleKey && queued.Path == path && queued.Text.Length < 512 * 1024)
            {
                queued.Text.Append(append);
                return;
            }
            var batch = tail = new AppendBatch(path, transcript.FormatHeader(), battleKey, new StringBuilder(append));
            PendingSave = PendingSave.ContinueWith(_ => QueueWrite(batch), TaskScheduler.Default);
        }
    }

    private void QueueWrite(AppendBatch batch)
    {
        if (!retryByPath.ContainsKey(batch.Path) && AppendLog(batch)) return;
        Seal(batch);
        pendingWrites.AddLast(batch);
        pendingCharacters += batch.Text.Length;
        while (pendingWrites.Count > PendingBatchLimit || pendingCharacters > PendingCharacterLimit)
        {
            RemovePending(pendingWrites.First!);
            writeLost = true;
        }
        DrainWrites();
    }

    private void DrainWrites(bool ignoreBackoff = false)
    {
        if (ignoreBackoff)
            foreach (var path in retryByPath.Keys.ToArray()) retryByPath[path] = 0;
        var now = clock.GetUtcNow().UtcTicks;
        for (var node = pendingWrites.First; node is not null;)
        {
            var next = node.Next;
            var path = node.Value.Path;
            if ((!retryByPath.TryGetValue(path, out var due) || now >= due) && AppendLog(node.Value))
            {
                RemovePending(node);
                retryByPath.Remove(path);
            }
            node = next;
        }
        UpdateWriteStatus();
    }

    private void RemovePending(LinkedListNode<AppendBatch> node)
    {
        pendingCharacters -= node.Value.Text.Length;
        pendingWrites.Remove(node);
    }

    private void UpdateWriteStatus()
    {
        foreach (var path in retryByPath.Keys.ToArray())
            if (!pendingWrites.Any(batch => batch.Path == path)) retryByPath.Remove(path);
        System.Threading.Interlocked.Exchange(ref retryAt, retryByPath.Count == 0 ? 0 : retryByPath.Values.Min());
        writeBlocked = pendingWrites.Count > 0;
    }

    private void Seal(AppendBatch batch)
    {
        lock (appendGate)
            if (ReferenceEquals(tail, batch)) tail = null;
    }

    private bool AppendLog(AppendBatch batch)
    {
        try
        {
            Directory.CreateDirectory(LogDirectory);
            using var file = new FileStream(batch.Path, FileMode.OpenOrCreate, FileAccess.Write, FileShare.Read, bufferSize: 1);
            Seal(batch);
            var length = file.Length;
            var header = lastWrittenBattles.GetValueOrDefault(batch.Path) != batch.Key || length == 0
                ? (length == 0 ? "" : Environment.NewLine) + batch.Header : "";
            var bytes = Encoding.UTF8.GetBytes(header + batch.Text);
            try
            {
                file.Position = length;
                file.Write(bytes);
                file.Flush();
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                try { file.SetLength(length); }
                catch (Exception rollback) when (rollback is IOException or UnauthorizedAccessException)
                {
                    writeLost = true;
                    reportError(rollback);
                    return true;
                }
                throw;
            }
            if (string.CompareOrdinal(batch.Path, lastLogPath) >= 0) lastLogPath = batch.Path;
            lastWrittenBattles[batch.Path] = batch.Key;
            return true;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            Seal(batch);
            if (!retryByPath.ContainsKey(batch.Path)) reportError(exception);
            retryByPath[batch.Path] = clock.GetUtcNow().AddSeconds(2).UtcTicks;
            return false;
        }
    }

    public string? GetText(string id) => transcripts.Values.FirstOrDefault(log => log.Id == id && log.Lines.Count > 0)?.Format();

    public Task<int?> ClearSavedLogs()
    {
        var active = transcripts.Values.Where(log => !log.Finished).SelectMany(log => log.DaysWritten).ToHashSet();
        return QueueCleanup(Today, active);
    }

    private Task<int?> QueueCleanup(DateOnly today, HashSet<DateOnly>? preserve = null)
    {
        var cutoff = OldestDay(today);
        lock (appendGate)
        {
            tail = null;
            var cleanup = PendingSave.ContinueWith(_ =>
            {
                bool Remove(string path) => TryGetLogDay(Path.GetFileName(path), out var day)
                    && (preserve is not null ? !preserve.Contains(day) : day < cutoff);
                for (var node = pendingWrites.First; node is not null;)
                {
                    var next = node.Next;
                    if (Remove(node.Value.Path)) RemovePending(node);
                    node = next;
                }
                foreach (var path in lastWrittenBattles.Keys.Where(Remove).ToArray())
                    lastWrittenBattles.Remove(path);
                UpdateWriteStatus();
                return preserve is null ? CleanRetention(cutoff) : CleanSavedLogs(cutoff, preserve);
            }, TaskScheduler.Default);
            PendingSave = cleanup;
            return cleanup;
        }
    }

    private int? CleanRetention(DateOnly cutoff)
    {
        var removed = CleanSavedLogs(cutoff);
        System.Threading.Interlocked.Exchange(ref retentionRetryAt,
            removed is null ? clock.GetUtcNow().AddMinutes(1).UtcTicks : 0);
        return removed;
    }

    private int? CleanSavedLogs(DateOnly cutoff, HashSet<DateOnly>? preserve = null)
    {
        var removed = 0;
        var failed = false;
        string? newestPath = null;
        var newestDay = DateOnly.MinValue;
        if (!TryFileOperation(() =>
        {
            Directory.CreateDirectory(LogDirectory);
            foreach (var file in new DirectoryInfo(LogDirectory).EnumerateFiles("battle-*.txt"))
            {
                if (!TryGetLogDay(file.Name, out var day)) continue;
                if (day < cutoff || preserve is not null && !preserve.Contains(day))
                {
                    if (TryFileOperation(file.Delete)) { removed++; continue; }
                    failed = true;
                }
                if (newestPath is not null && day <= newestDay) continue;
                newestPath = file.FullName;
                newestDay = day;
            }
        })) return null;
        lastLogPath = newestPath;
        return failed ? null : removed;
    }

    private void ImportLegacyLogs(string directory, DateOnly cutoff)
    {
        TryFileOperation(() =>
        {
            Directory.CreateDirectory(LogDirectory);
            var previous = new FileInfo(Path.Combine(directory, "last-battle.txt"));
            var files = new DirectoryInfo(LogDirectory).EnumerateFiles("battle-*.txt").Where(file => IsLegacyLog(file.Name));
            if (previous.Exists) files = files.Append(previous);
            foreach (var group in files.OrderBy(file => file.LastWriteTimeUtc)
                         .GroupBy(file => DateOnly.FromDateTime(TimeZoneInfo.ConvertTimeFromUtc(file.LastWriteTimeUtc, clock.LocalTimeZone))))
                TryFileOperation(() => ImportLegacyDay(group, cutoff));
        });
    }

    private void ImportLegacyDay(IGrouping<DateOnly, FileInfo> files, DateOnly cutoff)
    {
        if (files.Key < cutoff)
        {
            foreach (var file in files) TryFileOperation(file.Delete);
            return;
        }
        var destination = DailyLogPath(files.Key);
        var temporary = destination + ".import";
        var exists = File.Exists(destination);
        var markers = exists
            ? File.ReadLines(destination).Where(line => line.StartsWith("[Imported ", StringComparison.Ordinal)).ToHashSet(StringComparer.Ordinal)
            : null;
        var pending = new List<FileInfo>();
        foreach (var file in files)
        {
            if (markers?.Contains($"[Imported {file.Name}]") == true) TryFileOperation(file.Delete);
            else pending.Add(file);
        }
        if (pending.Count == 0) return;
        var imported = new List<FileInfo>();
        try
        {
            if (exists) File.Copy(destination, temporary, overwrite: true);
            using (var writer = new StreamWriter(temporary, append: exists))
            {
                foreach (var file in pending)
                {
                    string text = "";
                    if (!TryFileOperation(() => text = File.ReadAllText(file.FullName))) continue;
                    if (exists || imported.Count > 0) writer.WriteLine();
                    writer.WriteLine($"[Imported {file.Name}]");
                    writer.Write(text);
                    imported.Add(file);
                }
            }
            if (imported.Count == 0) return;
            File.Move(temporary, destination, overwrite: true);
        }
        finally { File.Delete(temporary); }
        foreach (var file in imported) TryFileOperation(file.Delete);
    }

    private DateOnly OldestDay(DateOnly today) => DateOnly.FromDayNumber(Math.Max(0, today.DayNumber - (RetentionDays - 1)));

    private string DailyLogPath(DateOnly day) => Path.Combine(LogDirectory,
        "battle-" + day.ToString(DateFormat, CultureInfo.InvariantCulture) + ".txt");

    private static bool TryGetLogDay(string name, out DateOnly day)
    {
        day = default;
        return name.Length == 21 && name.StartsWith("battle-", StringComparison.Ordinal) && name.EndsWith(".txt", StringComparison.Ordinal)
            && DateOnly.TryParseExact(name.AsSpan(7, 10), DateFormat, CultureInfo.InvariantCulture, DateTimeStyles.None, out day);
    }

    private static bool IsLegacyLog(string name) => name.Length == 62 && name.StartsWith("battle-", StringComparison.Ordinal)
        && name[25] == '-' && name.EndsWith(".txt", StringComparison.Ordinal)
        && DateTime.TryParseExact(name.AsSpan(7, 18), "yyyyMMdd-HHmmssfff", CultureInfo.InvariantCulture, DateTimeStyles.None, out _)
        && Guid.TryParseExact(name.AsSpan(26, 32), "N", out _);

    private bool TryFileOperation(Action action)
    {
        try
        {
            action();
            return true;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            reportError(exception);
            return false;
        }
    }

    private static bool Include(string line)
    {
        if (string.IsNullOrWhiteSpace(line)) return false;
        if (line[0] != '|') return true;
        var end = line.IndexOf('|', 1);
        return !OmittedEvents.Contains(end == -1 ? line[1..] : line[1..end]);
    }

    private sealed class Transcript(string id, DateTimeOffset observedAt)
    {
        public string Id { get; } = id;
        public DateTimeOffset ObservedAt { get; } = observedAt;
        public HashSet<DateOnly> DaysWritten { get; } = [];
        public string Title { get; set; } = "";
        public string Status { get; set; } = "active";
        public string Participants { get; set; } = "";
        public int Turn { get; set; }
        public int? Revision { get; set; }
        public bool Finished { get; set; }
        public List<string> Lines { get; } = [];
        private bool truncated;

        public string[] Merge(IReadOnlyList<string> lines, int turn)
        {
            var incoming = lines.Where(Include).ToArray();
            if (incoming.Length == 0) return [];

            var overlap = Math.Min(Lines.Count, incoming.Length);
            while (overlap > 0)
            {
                var index = 0;
                while (index < overlap && Lines[Lines.Count - overlap + index] == incoming[index]) index++;
                if (index == overlap) break;
                overlap--;
            }
            var added = overlap == 0 && (Lines.Count > 0 || turn > 1 && !incoming.Contains("|turn|1") && !incoming.Contains("|start"))
                ? [Gap, .. incoming] : incoming[overlap..];
            Lines.AddRange(added);
            if (Lines.Count > CopyLineLimit)
            {
                Lines.RemoveRange(0, Lines.Count - CopyLineLimit);
                truncated = true;
            }
            return added;
        }

        public string FormatHeader() => $"Magitek Monsters / {Title}{Environment.NewLine}"
            + $"Battle ID {Id}{Environment.NewLine}First seen {ObservedAt:yyyy-MM-dd HH:mm:ss} UTC{Environment.NewLine}{Environment.NewLine}";

        public string FormatAppend(IReadOnlyList<string> added)
        {
            var text = new StringBuilder();
            foreach (var line in added)
            {
                var visible = BattleResultPresentation.LogLine(line, Status);
                if (visible.Length == 0) continue;
                text.AppendLine(visible);
            }
            if (Finished) AppendSummary(text.AppendLine());
            return text.ToString();
        }

        public string Format()
        {
            var text = new StringBuilder(FormatHeader());
            if (truncated) text.AppendLine("[Earlier events exceeded the clipboard limit.]");
            foreach (var line in Lines)
            {
                var visible = BattleResultPresentation.LogLine(line, Status);
                if (visible.Length > 0) text.AppendLine(visible);
            }
            AppendSummary(text.AppendLine());
            return text.ToString();
        }

        private void AppendSummary(StringBuilder text)
        {
            text.AppendLine($"Turn {Turn} / {(Finished ? BattleResultPresentation.Outcome(Status) : "In progress")}");
            if (Participants.Length > 0) text.AppendLine(Participants);
        }
    }
}
