using System;
using System.Globalization;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using MagitekMonsters.Contracts;
using MagitekMonsters.Models;

namespace MagitekMonsters.Services;

public enum ServerConnectionState
{
    Disconnected,
    Connecting,
    Connected,
    Reconnecting,
    Syncing,
    Unauthorized,
    Incompatible
}

public sealed partial class ServerConnection : IDisposable
{
    private readonly Func<string?> readToken;
    private readonly ClientUpdateState update;
    private readonly Uri eventsUri;
    private readonly HttpClient http;
    private readonly TimeProvider time;
    private readonly Action<Exception>? interrupted;
    private readonly object sync = new();
    private CancellationTokenSource? cancellation;
    private TaskCompletionSource<long?>? syncReady;
    private volatile ServerConnectionState state = ServerConnectionState.Disconnected;
    private long generation;
    private long serverOffsetTicks;

    public TimeSpan ServerOffset => TimeSpan.FromTicks(Interlocked.Read(ref serverOffsetTicks));
    internal void ObserveServerTime(DateTimeOffset serverTime, bool precise = true)
    {
        if (serverTime == default) return;
        var offset = serverTime - time.GetUtcNow();
        // HTTP dates only have second precision. Keep the more accurate live sample.
        if (precise || (offset - ServerOffset).Duration() > TimeSpan.FromSeconds(2))
            Interlocked.Exchange(ref serverOffsetTicks, offset.Ticks);
    }
    private bool disposed;

    public ServerConnection(Func<string?> readToken, ClientUpdateState update, Uri eventsUri, Action<Exception>? interrupted = null)
        : this(readToken, update, eventsUri, new HttpClient { Timeout = Timeout.InfiniteTimeSpan }, TimeProvider.System, interrupted) { liveEnabled = true; }

    internal ServerConnection(Func<string?> readToken, ClientUpdateState update, Uri eventsUri, HttpClient http, TimeProvider time,
        Action<Exception>? interrupted = null)
    {
        this.readToken = readToken;
        this.update = update;
        this.eventsUri = eventsUri;
        this.http = http;
        this.time = time;
        this.interrupted = interrupted;
    }

    public ServerConnectionState State => state;
    public long Generation { get { lock (sync) return generation; } }
    public event Action<string, string>? EventReceived;

    public void Start()
    {
        lock (sync)
        {
            ObjectDisposedException.ThrowIf(disposed, this);
            if (cancellation is not null) return;
            generation++;
            cancellation = new CancellationTokenSource();
            _ = Run(cancellation);
        }
    }

    public void Stop()
    {
        lock (sync)
        {
            var current = cancellation;
            cancellation = null;
            generation++;
            state = ServerConnectionState.Disconnected;
            SignalSyncReady(null);
            current?.Cancel();
        }
    }

    public bool CompleteSync(long expected)
    {
        lock (sync)
        {
            if (generation != expected || state != ServerConnectionState.Syncing) return false;
            state = ServerConnectionState.Connected;
            return true;
        }
    }

    internal async Task<long?> WaitForSync(TimeSpan maxDelay, CancellationToken token)
    {
        Task<long?> pending;
        lock (sync)
        {
            if (state == ServerConnectionState.Syncing) return generation;
            if (cancellation is null) return null;
            pending = (syncReady ??= new(TaskCreationOptions.RunContinuationsAsynchronously)).Task;
        }
        try { return await pending.WaitAsync(maxDelay, time, token).ConfigureAwait(false); }
        catch (TimeoutException) { return null; }
    }

    private void BeginSync()
    {
        generation++;
        state = ServerConnectionState.Syncing;
        SignalSyncReady(generation);
    }

    private void SignalSyncReady(long? readyGeneration)
    {
        syncReady?.TrySetResult(readyGeneration);
        syncReady = null;
    }

    public void Dispose()
    {
        lock (sync)
        {
            if (disposed) return;
            disposed = true;
            Stop();
            http.Dispose();
        }
    }

    private bool SetState(CancellationTokenSource owner, ServerConnectionState next)
    {
        lock (sync)
        {
            if (!ReferenceEquals(cancellation, owner) || owner.IsCancellationRequested) return false;
            state = next;
            return true;
        }
    }

    private async Task Run(CancellationTokenSource owner)
    {
        var failures = 0;
        var liveFailures = 0;
        var useLive = liveEnabled;
        var retryLiveIfStreamFails = false;
        try
        {
            while (!owner.IsCancellationRequested)
            {
                var transportFailed = false;
                var serverDelay = TimeSpan.Zero;
                try
                {
                    if (!SetState(owner, failures == 0 ? ServerConnectionState.Connecting : ServerConnectionState.Reconnecting)) break;
                    var stable = false;
                    void Healthy()
                    {
                        stable = true;
                        failures = liveFailures = 0;
                    }
                    var keepRunning = useLive
                        ? await ConnectLive(owner, Healthy).ConfigureAwait(false)
                        : await ConnectEvents(owner, Healthy).ConfigureAwait(false);
                    if (!keepRunning) break;
                    transportFailed = !stable;
                }
                catch (OperationCanceledException) when (owner.IsCancellationRequested) { break; }
                catch (HttpRequestException exception) when (useLive && exception.StatusCode == HttpStatusCode.NotFound)
                {
                    useLive = false;
                }
                catch (Exception exception)
                {
                    if (owner.IsCancellationRequested) break;
                    interrupted?.Invoke(exception);
                    if (exception is ApiException { RetryAfterSeconds: { } seconds })
                        serverDelay = TimeSpan.FromSeconds(seconds);
                    transportFailed = exception is not ApiException { StatusCode: 429 }
                        && (!useLive || IsLiveTransportFailure(exception));
                }
                if (transportFailed)
                {
                    if (useLive && ++liveFailures >= 2)
                    {
                        useLive = false;
                        retryLiveIfStreamFails = true;
                    }
                    else if (!useLive && retryLiveIfStreamFails)
                    {
                        useLive = true;
                        retryLiveIfStreamFails = false;
                        liveFailures = 1;
                    }
                }
                if (!SetState(owner, ServerConnectionState.Reconnecting)) break;
                failures = Math.Min(failures + 1, 5);
                var delay = RetryDelay(failures, Random.Shared.NextDouble());
                await Task.Delay(serverDelay > delay ? serverDelay : delay, time, owner.Token).ConfigureAwait(false);
            }
        }
        catch (OperationCanceledException) when (owner.IsCancellationRequested) { }
        finally
        {
            lock (sync)
            {
                if (ReferenceEquals(cancellation, owner))
                {
                    cancellation = null;
                    SignalSyncReady(null);
                    if (state is not (ServerConnectionState.Unauthorized or ServerConnectionState.Incompatible)) state = ServerConnectionState.Disconnected;
                }
                owner.Dispose();
            }
        }
    }

    internal static TimeSpan RetryDelay(int failures, double jitter) =>
        TimeSpan.FromSeconds(Math.Min(15, (1 << Math.Clamp(failures - 1, 0, 4)) * (0.8 + 0.4 * jitter)));

    private static bool IsLiveTransportFailure(Exception exception) => exception is IOException or OperationCanceledException
        or System.Net.WebSockets.WebSocketException or InvalidOperationException or NotSupportedException or AggregateException
        or HttpRequestException { StatusCode: null or HttpStatusCode.BadRequest or HttpStatusCode.MethodNotAllowed or >= HttpStatusCode.InternalServerError };

    private async Task<bool> ConnectEvents(CancellationTokenSource owner, Action healthy)
    {
        if (update.Required) { SetState(owner, ServerConnectionState.Incompatible); return false; }
        var token = readToken();
        if (string.IsNullOrWhiteSpace(token)) { SetState(owner, ServerConnectionState.Unauthorized); return false; }

        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(10), time);
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(owner.Token, deadline.Token);
        var cancellationToken = linked.Token;
        using var request = new HttpRequestMessage(HttpMethod.Get, eventsUri);
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("text/event-stream"));
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        request.Headers.TryAddWithoutValidation(ProtocolInfo.ProtocolHeader, ProtocolInfo.Version);
        request.Headers.TryAddWithoutValidation(ProtocolInfo.ClientHeader, ClientBuildVersion.Current);

        using var response = await http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken).ConfigureAwait(false);
        if (response.StatusCode == HttpStatusCode.Unauthorized) { SetState(owner, ServerConnectionState.Unauthorized); return false; }
        if (await update.Observe(response, cancellationToken).ConfigureAwait(false)) { SetState(owner, ServerConnectionState.Incompatible); return false; }
        if (!response.IsSuccessStatusCode && ApiRetry.RetryDelay(null, response.Headers.RetryAfter, response.Headers.Date ?? time.GetUtcNow()) is { } retry)
            throw new ApiException((int)response.StatusCode, "The event stream is unavailable.", retryAfterSeconds: retry);
        response.EnsureSuccessStatusCode();
        if (!string.Equals(response.Content.Headers.ContentType?.MediaType, "text/event-stream", StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("The server did not return an event stream.");

        await using var stream = await response.Content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false);
        using var abort = cancellationToken.Register(() => stream.Dispose());
        using var reader = new StreamReader(stream);
        string? eventName = null;
        var data = new StringBuilder();
        var welcomed = false;
        var stable = false;
        var started = time.GetTimestamp();
        while (!cancellationToken.IsCancellationRequested)
        {
            var line = await reader.ReadLineAsync(cancellationToken).ConfigureAwait(false);
            if (line is null) return true;
            if (welcomed)
            {
                deadline.CancelAfter(TimeSpan.FromSeconds(60));
                if (!stable && time.GetElapsedTime(started) >= TimeSpan.FromSeconds(20)) { stable = true; healthy(); }
                if (line.StartsWith(": heartbeat ", StringComparison.Ordinal)
                    && long.TryParse(line.AsSpan(12), NumberStyles.None, CultureInfo.InvariantCulture, out var stamp)
                    && stamp >= 0 && stamp <= DateTimeOffset.MaxValue.ToUnixTimeMilliseconds())
                    ObserveServerTime(DateTimeOffset.FromUnixTimeMilliseconds(stamp));
            }
            if (line.StartsWith("event:", StringComparison.Ordinal)) eventName = line[6..].Trim();
            else if (line.StartsWith("data:", StringComparison.Ordinal)) data.Append(line[5..].TrimStart()).Append('\n');
            else if (line.Length == 0)
            {
                if (!string.IsNullOrWhiteSpace(eventName))
                {
                    var payload = data.ToString().TrimEnd('\n');
                    if (!welcomed)
                    {
                        if (eventName != "hello") throw new InvalidDataException("The event stream did not send a greeting.");
                        using var hello = JsonDocument.Parse(payload);
                        if (!hello.RootElement.TryGetProperty("protocolVersion", out var version) || version.ToString() != ProtocolInfo.Version)
                        {
                            update.Require();
                            SetState(owner, ServerConnectionState.Incompatible);
                            return false;
                        }
                        welcomed = true;
                        started = time.GetTimestamp();
                        deadline.CancelAfter(TimeSpan.FromSeconds(60));
                        if (hello.RootElement.TryGetProperty("serverTime", out var clock)
                            && clock.ValueKind == JsonValueKind.String && clock.TryGetDateTimeOffset(out var serverTime))
                            ObserveServerTime(serverTime);
                    }
                    var stateUpdate = ReadEventState(eventName, payload);
                    lock (sync)
                    {
                        if (!ReferenceEquals(cancellation, owner) || cancellationToken.IsCancellationRequested) return false;
                        if (eventName == "hello") BeginSync();
                        if (stateUpdate is not null) StateReceived?.Invoke(generation, stateUpdate);
                        else EventReceived?.Invoke(eventName, payload);
                    }
                }
                eventName = null;
                data.Clear();
            }
        }
        cancellationToken.ThrowIfCancellationRequested();
        return false;
    }

    private static LiveEvent? ReadEventState(string name, string payload)
    {
        if (name is not ("battle.updated" or "pvp.battle.updated" or "raid.updated")) return null;
        try
        {
            using var json = JsonDocument.Parse(payload);
            var data = json.RootElement;
            if (data.ValueKind != JsonValueKind.Object) return null;
            if (name == "raid.updated" && data.TryGetProperty("raid", out var raid)
                && raid.Deserialize<RaidRoomDto>(LiveJson) is { Id.Length: > 0 } room)
                return new(name, default, Raid: room);
            if (name != "raid.updated" && data.TryGetProperty("battle", out var battle)
                && battle.Deserialize<BattleSnapshotDto>(LiveJson) is { Id.Length: > 0 } snapshot)
                return new(name, default, Battle: snapshot);
        }
        catch (JsonException) { }
        return null;
    }
}
