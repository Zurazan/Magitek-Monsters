using System;
using System.Collections.Concurrent;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using MagitekMonsters.Contracts;
using MagitekMonsters.Models;
using MagitekMonsters.Services;

namespace MagitekMonsters.Windows;

public sealed partial class MainWindow
{
    private const int IdlePvpFallbackPollSeconds = 15;
    private readonly RefreshState refreshState = new();
    private readonly ConcurrentQueue<Action> backgroundResults = new();
    private CancellationTokenSource? backgroundCancellation;
    private bool backgroundRefreshing;
    private bool backgroundDefersLiveUpdates;
    private DateTimeOffset backgroundRetryAfter = DateTimeOffset.MinValue;
    private DateTimeOffset battleRetryAfter, raidRetryAfter, pvpRetryAfter, trainerRetryAfter, friendsRetryAfter, friendInboxRetryAfter;
    private void ResetRefreshDelays() =>
        backgroundRetryAfter = battleRetryAfter = raidRetryAfter = pvpRetryAfter = trainerRetryAfter = friendsRetryAfter = friendInboxRetryAfter = default;
    private long connectionSyncGeneration;
    private string? battleRecoveryId;
    private bool pvpRecoveryPending;
    private DateTimeOffset nextPvpAccountPollAt;

    private void QueueConnectionSync()
    {
        var generation = plugin.Connection.Generation;
        backgroundResults.Enqueue(() =>
        {
            if (plugin.Connection.Generation != generation || plugin.Connection.State != ServerConnectionState.Syncing) return;
            connectionSyncGeneration = generation;
            pvpRecoveryPending = true;
            if (plugin.Api.Catalogs.Revision is null) catalogRefreshRequested = true;
            CancelBackgroundRefresh();
        });
    }

    private bool CanReadConnectionSync(DateTimeOffset now) => now >= backgroundRetryAfter && now >= trainerRetryAfter;

    private void CompleteInitialSync(long generation, TrainerSnapshotDto snapshot)
    {
        var hasRaid = snapshot.ActiveRaidId is not null;
        var recovered = new ConnectionRecovery(snapshot, null, null, false, false, false,
            PendingBattleId: snapshot.ActiveTrainerBattle?.Id, RaidDeferred: hasRaid);
        if (!ApplyConnectionSync(generation, recovered, null)) return;
        pvpRecoveryPending = true;
        if (plugin.Api.Catalogs.Revision is null) catalogRefreshRequested = true;
        if (hasRaid) raidRefreshRequested = true;
    }

    private void BackgroundConnectionSync()
    {
        var now = DateTimeOffset.UtcNow;
        if (!CanReadConnectionSync(now)) return;
        var generation = connectionSyncGeneration;
        var previous = trainer!;
        var coveredBattle = battle;
        var activeBattleId = battleRecoveryId ?? (battle?.Status == "active" ? battle.Id : null);
        var needsPokedex = pokedexCatalog.Count == 0;
        var pendingTrainer = refreshState.TakeTrainer();
        void Retry() { if (pendingTrainer) refreshState.Trainer(); }
        RunBackground(async token =>
        {
            var recovered = await ConnectionRecovery.Fetch(plugin.Api, previous, activeBattleId, needsPokedex, token,
                readBattle: now >= battleRetryAfter, readRaid: now >= raidRetryAfter);
            return () => { if (!ApplyConnectionSync(generation, recovered, coveredBattle)) Retry(); };
        }, Retry, until => backgroundRetryAfter = until);
    }

    private bool ApplyConnectionSync(long generation, ConnectionRecovery recovered, BattleSnapshotDto? coveredBattle)
    {
        if (trainer?.User.Id != recovered.Trainer.User.Id || plugin.Connection.Generation != generation
            || plugin.Connection.State != ServerConnectionState.Syncing) return false;
        trainer = recovered.Trainer;
        var now = DateTimeOffset.UtcNow;
        battleRecoveryId = recovered.PendingBattleId;
        if (recovered.Battle is { } current) ApplyBattleResponse(current);
        else if (recovered.BattleChecked || battleRecoveryId is not null && battle?.Id != battleRecoveryId) battle = null;
        if (recovered.BattleFailure is { } battleFailure)
        {
            Plugin.Log.Warning(battleFailure, "Magitek Monsters battle recovery will retry");
            battleRetryAfter = ApiRetry.BackgroundRetryAt(now, battleFailure);
        }
        raidBoard = null;
        if (recovered.Raid is { } room) ApplyRaid(room);
        else if ((recovered.RaidFailure is null && !recovered.RaidDeferred) || raidRoom?.Id != trainer.ActiveRaidId) ClearRaidView();
        if (recovered.RaidFailure is { } raidFailure)
        {
            Plugin.Log.Warning(raidFailure, "Magitek Monsters den recovery will retry");
            raidRetryAfter = ApiRetry.BackgroundRetryAt(now, raidFailure);
            raidRefreshRequested = true;
        }
        if (recovered.RaidMissing) refreshState.Trainer();
        if (recovered.RefreshPokedex)
        {
            pokedexRefreshRequested = true;
            nextPokedexRefreshAt = pokedexRetryAfter;
        }
        AcknowledgeBattleResultTrainer(coveredBattle);
        nextRaidPollAt = now.AddSeconds(2);
        nextPvpPollAt = DateTimeOffset.MinValue;
        if (!plugin.Connection.CompleteSync(generation)) return false;
        connectionSyncGeneration = 0;
        shopRefreshRequested = true;
        return true;
    }

    private void CancelBackgroundRefresh()
    {
        refreshState.Invalidate();
        try { backgroundCancellation?.Cancel(); } catch (ObjectDisposedException) { }
    }

    private void PrioritizeBattleUpdates()
    {
        if (!backgroundRefreshing || backgroundDefersLiveUpdates || trainer is null
            || backgroundCancellation is not { IsCancellationRequested: false }) return;
        var now = DateTimeOffset.UtcNow;
        if (ShouldRefreshBattle(now)
            || (pvpStatus?.Battle?.Status == "active" || pvpStatus?.State == "queued") && ShouldRefreshPvp(now)
            || now >= raidRetryAfter && raidRoom?.Status == "active" && (raidRefreshRequested || now >= nextRaidPollAt))
            CancelBackgroundRefresh();
    }

    private static void ExtendRetry(ref DateTimeOffset deadline, DateTimeOffset until)
    {
        if (deadline < until) deadline = until;
    }

    private void RunBackground(Func<CancellationToken, Task<Action>> fetch, Action retry, Action<DateTimeOffset>? backoff = null, bool deferLiveUpdates = true)
    {
        if (busy || backgroundRefreshing || trainer is null) return;
        backgroundRefreshing = true;
        backgroundDefersLiveUpdates = deferLiveUpdates;
        var generation = refreshState.Generation;
        var session = sessionResponses.Generation;
        var account = trainer.User.Id;
        var owner = CancellationTokenSource.CreateLinkedTokenSource(disposeCancellation.Token);
        backgroundCancellation = owner;
        _ = Fetch();
        async Task Fetch()
        {
            Action? apply = null;
            Exception? failure = null;
            try { apply = await fetch(owner.Token); }
            catch (OperationCanceledException) when (owner.IsCancellationRequested) { }
            catch (Exception exception) { failure = exception; }
            var cancelled = owner.IsCancellationRequested;
            owner.Dispose();
            backgroundResults.Enqueue(() =>
            {
                if (ReferenceEquals(backgroundCancellation, owner))
                { backgroundCancellation = null; backgroundRefreshing = false; backgroundDefersLiveUpdates = false; }
                if (!disposeCancellation.IsCancellationRequested && sessionResponses.IsCurrent(session) && trainer?.User.Id == account)
                {
                    if (failure is ApiException { StatusCode: 426 } update)
                        plugin.Api.Update.Require(update.Message);
                    else if (failure is ApiException { StatusCode: 401 })
                        Disconnect(false);
                    else if (!refreshState.IsCurrent(generation) || cancelled)
                    {
                        retry();
                        if (failure is ApiException { RetryAfterSeconds: not null })
                            backoff?.Invoke(ApiRetry.BackgroundRetryAt(DateTimeOffset.UtcNow, failure));
                    }
                    else if (failure is not null)
                    {
                        Plugin.Log.Warning(failure, "Magitek Monsters background refresh failed");
                        retry();
                        backoff?.Invoke(ApiRetry.BackgroundRetryAt(DateTimeOffset.UtcNow, failure));
                    }
                    else apply?.Invoke();
                }
            });
        }
    }

    private void BackgroundTrainer()
    {
        var coveredBattle = battle;
        RunBackground(async token =>
        {
            var next = await plugin.Api.GetMe(token);
            return () =>
            {
                trainer = next;
                AcknowledgeBattleResultTrainer(coveredBattle);
                if (coveredBattle is not null) refreshState.Acknowledge(coveredBattle.Id, coveredBattle.Revision, true);
            };
        }, () => refreshState.Trainer(), until => trainerRetryAfter = until);
    }

    private int BattlePollSeconds(BattleSnapshotDto current) =>
        plugin.Connection.CanInvoke ? 10 : current.Request is { Wait: not true } ? 8 : 1;

    private bool ShouldRefreshBattle(DateTimeOffset now) => now >= battleRetryAfter
        && (battleRecoveryId is not null || battle is { Status: "active" } current
            && (now >= nextBattlePollAt || refreshState.HasBattle(current.Id)));

    private void BackgroundBattle()
    {
        var id = battleRecoveryId ?? battle?.Id;
        if (id is null) return;
        var previous = battleRecoveryId is null ? battle : null;
        var revision = battle?.Revision;
        refreshState.TakeBattle(id);
        RunBackground(async token =>
        {
            BattleSnapshotDto next;
            try { next = await plugin.Api.PollBattle(id, previous, pvp: false, token); }
            catch (ApiException error) when (ConnectionRecovery.IsMissingBattle(error))
            {
                return () =>
                {
                    if ((battleRecoveryId ?? battle?.Id) != id || battle?.Revision != revision) return;
                    battleRecoveryId = null;
                    if (battle?.Id == id) battle = null;
                    ConnectionRecovery.ClearMissingBattle(trainer, id);
                    refreshState.Trainer();
                };
            }
            return () =>
            {
                if ((battleRecoveryId ?? battle?.Id) != id) return;
                battleRecoveryId = null;
                if (!ReferenceEquals(next, previous)) ApplyBattleResponse(next);
                nextBattlePollAt = DateTimeOffset.UtcNow.AddSeconds(BattlePollSeconds(battle ?? next));
            };
        }, () => { if (battle?.Id == id && battle.Revision == revision) refreshState.Battle(id, null); }, until => battleRetryAfter = until);
    }

    private bool ShouldRefreshPvp(DateTimeOffset now)
    {
        if (now < pvpRetryAfter) return false;
        var lobbyVisible = IsOpen && mainSection == 4;
        if (pvpRecoveryPending) return now >= nextPvpPollAt;
        if (pvpStatus is not { } status)
            return now >= nextPvpPollAt && (lobbyVisible || serverPvpRefreshRequested);
        return serverPvpRefreshRequested || now >= nextPvpPollAt
            && (status.State == "queued" || status.Challenges.Count > 0
                || status.State == "idle" && lobbyVisible
                || status.Battle?.Status == "active");
    }

    private void BackgroundPvp()
    {
        var recovering = pvpRecoveryPending;
        var loading = pvpStatus is null && !recovering;
        var requested = serverPvpRefreshRequested;
        var previous = !recovering && !requested && DateTimeOffset.UtcNow < nextPvpAccountPollAt
            && pvpStatus?.Battle is { Status: "active" } active ? active : null;
        serverPvpRefreshRequested = false;
        RunBackground(async token =>
        {
            if (previous is not null)
            {
                var battleId = previous.Id;
                BattleSnapshotDto? snapshot;
                try { snapshot = await plugin.Api.PollBattle(battleId, previous, pvp: true, token); }
                catch (ApiException error) when (error.StatusCode == 404) { snapshot = null; }
                if (snapshot?.Id == battleId)
                    return () =>
                    {
                        if (pvpStatus?.Battle is not { Status: "active" } current || current.Id != battleId) return;
                        if (!ReferenceEquals(snapshot, previous)) ApplyPvpBattleUpdate(snapshot);
                        nextPvpPollAt = DateTimeOffset.UtcNow.AddSeconds(BattlePollSeconds(pvpStatus.Battle));
                    };
            }
            var next = await plugin.Api.GetPvpStatus(token);
            return () =>
            {
                if (next.Battle is { } match && LiveStateOrder.IsOlder(match, pvpStatus?.Battle)) next.Battle = pvpStatus!.Battle;
                ApplyPvpStatus(next);
                nextPvpAccountPollAt = DateTimeOffset.UtcNow.AddMinutes(1);
                pvpRecoveryPending = false;
                nextPvpPollAt = DateTimeOffset.UtcNow.AddSeconds(next.Battle is { Status: "active" } activeBattle ? BattlePollSeconds(activeBattle)
                    : next.State == "idle" && next.Challenges.Count == 0 ? (plugin.Connection.CanInvoke ? 60 : IdlePvpFallbackPollSeconds)
                    : plugin.Connection.CanInvoke ? 10 : next.State == "queued" ? 2 : IdlePvpFallbackPollSeconds);
            };
        }, () =>
        {
            if (loading && pvpStatus is not null) return;
            if (!recovering && (!loading || requested)) serverPvpRefreshRequested = true;
        }, until =>
        {
            pvpRetryAfter = until;
            if (recovering || loading) nextPvpPollAt = until;
        }, deferLiveUpdates: !loading);
    }

    private bool ApplyPvpBattleUpdate(BattleSnapshotDto next)
    {
        if (pvpStatus?.Battle is not { } current || current.Id != next.Id || LiveStateOrder.IsOlder(next, current)) return false;
        pvpStatus.Battle = next;
        if (next.Status != "active")
        {
            serverPvpRefreshRequested = true;
            refreshState.Trainer();
        }
        if (next.Status == "error" && !string.IsNullOrWhiteSpace(next.Error)) SetStatus(next.Error, isError: true);
        return true;
    }

    private void ApplyBattleResponse(BattleSnapshotDto next, string? choice = null)
    {
        if (LiveStateOrder.IsOlder(next, battle)) return;
        if (next.CaptureBallId is null && next.CaptureShakes is not null && choice?.StartsWith("ball ", StringComparison.Ordinal) == true)
            next.CaptureBallId = BattleChoiceRequest.InventoryItem(choice);
        if (next.Id != battle?.Id) eventBattleId = sanctuaryCaptureBattleId = string.Empty;
        if (next.Kind == "wild" && trainer?.ActiveEncounter is { } encounter && encounter.Id == next.Id)
        {
            if (IsEventEncounter(encounter)) eventBattleId = next.Id;
            else if (encounter.HabitatId.StartsWith("legendary-", StringComparison.Ordinal)) sanctuaryCaptureBattleId = next.Id;
        }
        battle = next;
        battleRecoveryId = null;
        refreshState.Acknowledge(next.Id, next.Revision, choice is not null);
        if (trainer is null) return;
        if (next.Kind == "trainer") trainer.ActiveTrainerBattle = next.Status == "active" ? next : null;
        if (next.FrontierId is null && next.LeagueId is null)
            foreach (var vital in next.PartyVitals)
                if (trainer.Party.FirstOrDefault(pokemon => pokemon.Id == vital.PokemonId) is { } pokemon) pokemon.Vitals = vital;
        if (BattleChoiceRequest.InventoryItem(choice) is { } item) ConsumeLocalItem(item);
        if (next.Status != "active") refreshState.Trainer();
        if (next is { Kind: "wild", Status: "fled" }) ReturnFromEscape(next);
    }

    private void ConsumeLocalItem(string itemId)
    {
        if (trainer is not { } current) return;
        var index = current.Inventory.FindIndex(item => item.ItemId == itemId);
        if (index < 0) return;
        var item = current.Inventory[index];
        current.Inventory = [.. current.Inventory];
        current.Inventory[index] = new() { ItemId = item.ItemId, Quantity = Math.Max(0, item.Quantity - 1) };
    }
}
