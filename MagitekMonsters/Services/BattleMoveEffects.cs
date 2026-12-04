using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using MagitekMonsters.Models;

namespace MagitekMonsters.Services;

internal sealed class MoveEffectCatalog
{
    internal static readonly Lazy<MoveEffectCatalog> Data = new(Load);

    public Dictionary<string, int> Moves { get; init; } = new(StringComparer.Ordinal);
    public MoveEffectTrack[][] Clips { get; init; } = [];
    public Dictionary<string, MoveEffectImage> Effects { get; init; } = new(StringComparer.Ordinal);

    internal MoveEffectTrack[] Find(string move) => Moves.TryGetValue(move, out var index) ? Clips[index] : [];

    private static MoveEffectCatalog Load()
    {
        using var stream = typeof(MoveEffectCatalog).Assembly.GetManifestResourceStream("MagitekMonsters.MoveEffects.json");
        if (stream is null) return new();
        try { return JsonSerializer.Deserialize<MoveEffectCatalog>(stream, JsonSerializerOptions.Web) ?? new(); }
        catch (Exception error) when (error is IOException or JsonException)
        {
            Plugin.Log?.Warning(error, "Could not load battle move effects.");
            return new();
        }
    }
}

internal sealed record MoveEffectTrack(string Name, float[] From, float[] To, string Ease);
internal sealed record MoveEffectImage(string? File, float W, float H);
internal readonly record struct BattleMoveCue(int Source, int[] Targets, string Move, bool Blocked, string SourceName, string MoveName);
internal readonly record struct BattleStatCaption(int Slot, string Actor, string Text, int Direction);
internal readonly record struct BattleBallCue(int Slot, string BallId, string? RecallBallId = null, int? CaptureShakes = null, string? EffectId = null)
{
    internal const float RecallTime = .16f;
    internal const float ReleaseTime = .20f;
    internal const float CaptureThrowTime = .27f;
    internal const float ShakeTime = .14f;
    internal int Shakes => Math.Min(3, CaptureShakes ?? 0);
    internal bool Caught => CaptureShakes == 4;
    internal float OutcomeTime => CaptureThrowTime + .07f + Shakes * ShakeTime;
    internal float SendOutStart => RecallBallId is null ? 0 : RecallTime;
    internal float Duration => CaptureShakes is not null ? OutcomeTime + .25f : SendOutStart + .34f;
    internal static string Ball(string? id) => string.IsNullOrEmpty(id) ? "pokeball" : id;
}
internal readonly record struct BattleBallPlayback(bool Wild, bool Opening, BattleBallCue? Capture, string? PlayerEffect = null, string? OpponentEffect = null)
{
    internal string? Effect(int slot) => slot < 4 ? PlayerEffect : OpponentEffect;
}
internal readonly record struct BattleMoveFrame(BattleMoveCue? Cue, MoveEffectTrack[] Tracks, float Milliseconds, float Progress, BattleCombatantDto?[]? Actors,
    BattleStatCaption[][]? Captions, int CaptionOffset, BattleBallCue[]? Balls);

internal sealed class BattleMoveEffects
{
    private const double SettleTime = .08;
    private const double CaptionTime = .9;
    internal const int CaptionsPerCard = 2;
    private const int MaxPendingSteps = 16;
    private sealed record Step(BattleMoveCue? Cue, BattleCombatantDto?[]? Before, BattleCombatantDto?[]? After,
        List<BattleStatCaption>? Stats = null, BattleBallCue[]? Balls = null);
    private readonly record struct Playback(Step Step, MoveEffectTrack[] Tracks, float Length, double Start, double Duration, BattleStatCaption[][]? Captions)
    {
        internal double End => Start + Duration + SettleTime;
    }

    private string battle = string.Empty;
    private IReadOnlyList<string>? seen;
    private BattleCombatantDto?[]? latestActors;
    private readonly Queue<Playback> playing = new();
    private int revision;

    internal void Skip() => playing.Clear();

    internal void Reset()
    {
        battle = string.Empty;
        seen = null;
        latestActors = null;
        Skip();
        revision = 0;
    }

    internal void Observe(string id, int nextRevision, IReadOnlyList<string> log, double now, Func<BattleCombatantDto?[]>? readActors, bool animateMoves = true,
        bool showOpeningStats = false, BattleBallPlayback? balls = null)
    {
        if (battle != id || seen is null)
        {
            battle = id;
            seen = log;
            latestActors = readActors?.Invoke();
            Skip();
            revision = nextRevision;
            if (showOpeningStats && (nextRevision == 1 || balls is { Opening: true }) && IsOpening(log))
                Enqueue(Opening(log, latestActors, balls), now);
            return;
        }
        if (nextRevision < revision || ReferenceEquals(seen, log)) return;
        var previous = seen;
        var before = latestActors;
        var capture = nextRevision > revision ? balls?.Capture : null;
        latestActors = readActors?.Invoke();
        seen = log;
        revision = nextRevision;
        if (log.Count == 0) return;
        if ((previous.Count == 0 && nextRevision == 1 || balls is { Opening: true } && before?.All(actor => actor is null) == true) && IsOpening(log))
        {
            Enqueue(Opening(log, latestActors, balls), now);
            return;
        }

        var start = Math.Min(previous.Count, log.Count);
        while (start > 0)
        {
            var i = 0;
            while (i < start && previous[previous.Count - start + i] == log[i]) i++;
            if (i == start) break;
            start--;
        }
        if (start == 0 || start == log.Count)
        {
            if (capture is { } ball) Enqueue([new(null, null, before ?? latestActors, Balls: [ball])], now);
            return;
        }
        Enqueue(ReadSteps(log, start, before, animateMoves, latestActors, balls, capture), now);
    }

    private static bool IsOpening(IReadOnlyList<string> log) => log.Contains("|turn|1") &&
        !log.Any(line => line.StartsWith("|move|", StringComparison.Ordinal));

    private static List<Step> Opening(IReadOnlyList<string> log, BattleCombatantDto?[]? actors, BattleBallPlayback? playback)
    {
        var steps = ReadSteps(log, 0, actors, animateMoves: false);
        if (playback is not { Opening: true } intro || actors is null) return steps;
        var opening = new List<BattleBallCue>();
        foreach (var line in log)
        {
            if (line == "|turn|1") break;
            if (!TrySwitch(line, out var slot) || intro.Wild && slot >= 4 || opening.Any(ball => ball.Slot == slot)) continue;
            if (actors[slot] is { Fainted: false } actor)
                opening.Add(new(slot, BattleBallCue.Ball(actor.Pokeball), EffectId: playback?.Effect(slot)));
        }
        if (opening.Count > 0) steps.Insert(0, new(null, null, actors, Balls: opening.ToArray()));
        return steps;
    }

    private void Enqueue(List<Step> steps, double now)
    {
        Advance(now);
        var nextStart = playing.Count == 0 ? now : playing.Last().End;
        foreach (var step in steps.TakeLast(MaxPendingSteps))
        {
            if (playing.Count >= MaxPendingSteps) break;
            var tracks = step.Cue is { Blocked: false } cue ? MoveEffectCatalog.Data.Value.Find(cue.Move) : [];
            var length = tracks.Length == 0 ? 220 : Math.Max(1, tracks.Max(track => track.To[0]));
            var duration = Math.Clamp(length * .00085, .30, 3);
            if (step.Balls is { Length: > 0 } balls) duration = balls.Max(ball => ball.Duration);
            BattleStatCaption[][]? captions = null;
            if (step.Stats is { Count: > 0 } stats)
            {
                captions = new BattleStatCaption[8][];
                foreach (var group in stats.GroupBy(stat => stat.Slot)) captions[group.Key] = group.ToArray();
                duration = Math.Ceiling(captions.Max(card => card?.Length ?? 0) / (double)CaptionsPerCard) * CaptionTime;
            }
            var clip = new Playback(step, tracks, length, nextStart, duration, captions);
            playing.Enqueue(clip);
            nextStart = clip.End;
        }
    }

    private void Advance(double now)
    {
        while (playing.TryPeek(out var clip) && now >= clip.End) playing.Dequeue();
    }

    internal BattleMoveFrame? Frame(double now)
    {
        Advance(now);
        if (!playing.TryPeek(out var clip) || now < clip.Start) return null;
        var progress = (float)Math.Min(1, (now - clip.Start) / clip.Duration);
        var milliseconds = clip.Length * progress;
        var impact = clip.Tracks.FirstOrDefault(track => track.Name == "@target")?.From[0] ?? clip.Length * .63f;
        var actors = clip.Step.Cue is not null && milliseconds < Math.Clamp(impact, clip.Length * .25f, clip.Length * .85f) ? clip.Step.Before : clip.Step.After;
        if (clip.Step.Balls is [{ RecallBallId: not null }] && progress * clip.Duration < BattleBallCue.RecallTime) actors = clip.Step.Before;
        var offset = (int)Math.Floor(Math.Min(now - clip.Start, clip.Duration - .001) / CaptionTime) * CaptionsPerCard;
        return new(clip.Step.Cue, clip.Tracks, milliseconds, progress, actors, clip.Captions, offset, clip.Step.Balls);
    }

    private static List<Step> ReadSteps(IReadOnlyList<string> log, int start, BattleCombatantDto?[]? before, bool animateMoves,
        BattleCombatantDto?[]? latest = null, BattleBallPlayback? playback = null, BattleBallCue? capture = null)
    {
        var steps = new List<Step>();
        var actors = before is null ? null : (BattleCombatantDto?[])before.Clone();
        Step? active = null;
        List<BattleStatCaption>? captions = null;
        var activeIndex = -1;
        var captureIndex = start;
        if (capture is not null)
            for (var i = log.Count - 1; i >= start; i--)
                if (log[i].StartsWith("|message|Trainer threw a ", StringComparison.Ordinal)) { captureIndex = i; break; }
        for (var i = start; i < log.Count; i++)
        {
            var line = log[i];
            if (i == captureIndex && capture is { } thrown)
            {
                steps.Add(new(null, null, actors is null ? latest : (BattleCombatantDto?[])actors.Clone(), Balls: [thrown]));
                active = null; captions = null;
            }
            if (line.StartsWith("|move|", StringComparison.Ordinal))
            {
                active = null; captions = null;
                if (!animateMoves) continue;
                var parts = line.Split('|');
                if (parts.Length < 5 || Slot(parts[2]) is not int source) continue;
                var target = Slot(parts[4]) ?? source;
                var spread = parts.Skip(5).FirstOrDefault(part => part.StartsWith("[spread] ", StringComparison.Ordinal));
                var targets = spread is null ? [target] : spread[9..].Split(',').Select(value => Slot(value.Trim()))
                    .OfType<int>().Distinct().ToArray();
                var cue = new BattleMoveCue(source, targets.Length == 0 ? [target] : targets, SpriteNames.Normalize(parts[3]).ToLowerInvariant(), false, Name(parts[2]), parts[3]);
                active = new(cue, actors is null ? null : (BattleCombatantDto?[])actors.Clone(), actors is null ? null : (BattleCombatantDto?[])actors.Clone());
                activeIndex = steps.Count;
                steps.Add(active);
            }
            else if (active?.Cue is { } current && (line.StartsWith("|-miss|", StringComparison.Ordinal) || line.StartsWith("|-immune|", StringComparison.Ordinal)
                || line.StartsWith("|-fail|", StringComparison.Ordinal)
                || line.StartsWith("|-activate|", StringComparison.Ordinal) && line.Contains("|move: Protect", StringComparison.Ordinal)))
            {
                if (current.Targets.Length == 1) steps[activeIndex] = active = active with { Cue = current with { Blocked = true } };
            }
            else if (line.StartsWith("|-", StringComparison.Ordinal)
                && (line.Contains("boost|", StringComparison.Ordinal) || line == "|-clearallboost"))
            {
                var changes = captions ?? [];
                ReadStatCaptions(line, actors, changes);
                if (captions is null && changes.Count > 0)
                {
                    captions = changes;
                    var field = animateMoves ? active?.After ?? (actors is null ? null : (BattleCombatantDto?[])actors.Clone()) : null;
                    steps.Add(new(null, null, field, changes));
                }
            }
            else
            {
                if (actors is not null && playback is { } presentation && TrySwitch(line, out var slot) && (!presentation.Wild || slot < 4))
                {
                    var outgoing = actors[slot];
                    var prior = (BattleCombatantDto?[])actors.Clone();
                    ApplyFieldLine(line, actors, active?.After, latest);
                    if (actors[slot] is { Fainted: false } incoming && !ReferenceEquals(outgoing, incoming))
                    {
                        var recall = outgoing is { Fainted: false } ? BattleBallCue.Ball(outgoing.Pokeball) : null;
                        steps.Add(new(null, prior, (BattleCombatantDto?[])actors.Clone(),
                            Balls: [new(slot, BattleBallCue.Ball(incoming.Pokeball), recall, EffectId: playback?.Effect(slot))]));
                    }
                }
                else if (actors is not null) ApplyFieldLine(line, actors, active?.After, latest);
                if (line.StartsWith("|turn|", StringComparison.Ordinal) || line.StartsWith("|switch|", StringComparison.Ordinal)
                    || line.StartsWith("|drag|", StringComparison.Ordinal) || line.StartsWith("|swap|", StringComparison.Ordinal))
                { active = null; captions = null; }
            }
        }
        return steps;
    }

    private static void ReadStatCaptions(string line, BattleCombatantDto?[]? actors, List<BattleStatCaption> captions)
    {
        var parts = line.Split('|');
        if (parts[1] == "-clearallboost")
        {
            if (actors is not null)
                for (var slot = 0; slot < actors.Length; slot++)
                    if (actors[slot] is { Fainted: false } actor) captions.Add(new(slot, actor.Name, "Stats reset", 0));
            return;
        }
        if (parts.Length < 3 || Slot(parts[2]) is not int target) return;
        var name = Name(parts[2]);
        if (parts[1] is "-boost" or "-unboost" or "-setboost")
        {
            if (parts.Length < 5 || !int.TryParse(parts[4], out var stage) || stage is < -6 or > 6) return;
            var stat = parts[3] switch
            {
                "atk" => "Atk", "def" => "Def", "spa" => "Sp. Atk", "spd" => "Sp. Def",
                "spe" => "Speed", "accuracy" => "Accuracy", "evasion" => "Evasion", _ => null
            };
            if (stat is null || parts[1] != "-setboost" && stage <= 0) return;
            if (parts[1] == "-unboost") stage = -stage;
            var change = stage > 0 ? $"+{stage}" : stage.ToString(System.Globalization.CultureInfo.InvariantCulture);
            captions.Add(new(target, name, $"{stat}{(parts[1] == "-setboost" ? " =" : "")} {change}", Math.Sign(stage)));
            return;
        }
        var (label, direction) = parts[1] switch
        {
            "-clearboost" => ("Stats reset", 0),
            "-clearpositiveboost" => ("Boosts lost", -1),
            "-clearnegativeboost" => ("Drops cleared", 1),
            "-invertboost" => ("Stats inverted", 0),
            "-swapboost" => ("Stats swapped", 0),
            "-copyboost" => ("Stats copied", 0),
            _ => (null, 0)
        };
        if (label is null) return;
        captions.Add(new(target, name, label, direction));
        if (parts[1] == "-swapboost" && parts.Length > 3 && Slot(parts[3]) is int other)
            captions.Add(new(other, Name(parts[3]), label, direction));
    }

    private static string Name(string ident) => ident[(ident.IndexOf(':') + 1)..].Trim();

    private static bool TrySwitch(string line, out int slot)
    {
        slot = 0;
        if (!line.StartsWith("|switch|", StringComparison.Ordinal)) return false;
        var parts = line.Split('|');
        if (parts.Length < 5 || Slot(parts[2]) is not int actor || parts.Contains("[still]", StringComparer.Ordinal)) return false;
        slot = actor;
        return true;
    }

    private static void ApplyFieldLine(string line, BattleCombatantDto?[] actors, BattleCombatantDto?[]? impact, BattleCombatantDto?[]? latest = null)
    {
        if (!line.StartsWith('|')) return;
        var parts = line.Split('|');
        if (parts.Length < 3 || Slot(parts[2]) is not int slot) return;
        var name = Name(parts[2]);
        var value = parts.ElementAtOrDefault(3) ?? "";
        var actor = actors[slot];
        if (parts[1] == "swap" && int.TryParse(value, out var position) && position is >= 0 and < 4)
        {
            var other = slot / 4 * 4 + position;
            (actors[slot], actors[other]) = (actors[other], actors[slot]);
            return;
        }
        var reveal = parts[1] == "replace";
        if (reveal && parts.Length >= 4 || parts[1] is "switch" or "drag" && parts.Length >= 5)
        {
            var details = value.Split(',', StringSplitOptions.TrimEntries);
            var level = 100;
            foreach (var part in details)
                if (part.StartsWith('L') && int.TryParse(part.AsSpan(1), out var parsed)) { level = parsed; break; }
            var health = parts.ElementAtOrDefault(4);
            if (reveal && string.IsNullOrEmpty(health)) health = actor?.Condition;
            var fainted = health?.EndsWith(" fnt", StringComparison.Ordinal) == true;
            var incoming = new BattleCombatantDto
            {
                Ident = parts[2], Name = name, Species = details[0], Shiny = details.Contains("shiny"), Active = !fainted, Fainted = fainted,
                Level = level, Gender = VisibleGender(details), Condition = health ?? "", TeraType = reveal ? actor?.TeraType ?? "" : "",
                StatStages = reveal ? actor?.StatStages : null,
                Pokeball = latest?[slot] is { } final && final.Name == name && final.Species == details[0] ? final.Pokeball : null,
            };
            actors[slot] = incoming;
            if (reveal && actor is not null && impact?[slot]?.Ident == actor.Ident) impact[slot] = incoming;
            return;
        }
        // A disguise can give an active slot a different name in the log.
        if (actor is null || parts[2].IndexOf(':') != 3 && actor.Name != name) return;
        if (parts[1] is "detailschange" or "-formechange" or "-terastallize")
        {
            var tera = parts[1] == "-terastallize";
            var details = tera ? [] : value.Split(',', StringSplitOptions.TrimEntries);
            var changedForm = CopyActor(actor, actor.Condition, tera ? actor.Species : details[0], tera ? value : actor.TeraType);
            if (parts[1] == "detailschange") changedForm.Gender = VisibleGender(details);
            actors[slot] = changedForm;
            return;
        }
        var condition = parts[1] switch
        {
            "-damage" or "-heal" or "-sethp" when value.Length > 0 => value,
            "faint" => "0 fnt",
            "-status" when value.Length > 0 => actor.Condition.Split(' ')[0] + " " + value,
            "-curestatus" => actor.Condition.Split(' ')[0],
            _ => null,
        };
        if (condition is null) return;
        var changed = CopyActor(actor, condition, actor.Species, actor.TeraType);
        actors[slot] = changed;
        if (impact?[slot] is { } previous && previous.Ident == actor.Ident)
            impact[slot] = CopyActor(previous, condition, previous.Species, previous.TeraType);
        if (parts[1] == "-sethp" && parts.Length > 5 && Slot(parts[4]) is not null)
            ApplyFieldLine($"|-sethp|{parts[4]}|{parts[5]}", actors, impact);
    }

    private static BattleCombatantDto CopyActor(BattleCombatantDto actor, string condition, string species, string teraType) => new()
    {
        Ident = actor.Ident, Name = actor.Name, Species = species, Level = actor.Level, Gender = actor.Gender, Shiny = actor.Shiny, TeraType = teraType,
        Condition = condition, Fainted = condition.EndsWith(" fnt", StringComparison.Ordinal), Active = actor.Active, StatStages = actor.StatStages,
        Pokeball = actor.Pokeball,
    };

    private static string VisibleGender(string[] details) => Array.Find(details, part => part is "M" or "F") ?? "";

    private static int? Slot(string value)
    {
        if (value.Length < 2 || value[0] != 'p' || value[1] is not ('1' or '2') || value.Length > 2 && value[2] is not (>= 'a' and <= 'd' or ':')) return null;
        var slot = value.Length >= 3 && value[2] != ':' ? value[2] - 'a' : 0;
        return (value[1] - '1') * 4 + slot;
    }
}
