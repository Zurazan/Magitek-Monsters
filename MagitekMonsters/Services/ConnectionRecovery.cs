using System;
using System.Linq;
using System.Net.Http;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using MagitekMonsters.Models;

namespace MagitekMonsters.Services;

public interface IConnectionRecoveryApi
{
    Task<TrainerSnapshotDto> GetMe(CancellationToken cancellationToken);
    Task<BattleSnapshotDto> GetBattle(string id, CancellationToken cancellationToken);
    Task<RaidRoomDto> GetRaid(string id, CancellationToken cancellationToken);
}

public sealed record ConnectionRecovery(TrainerSnapshotDto Trainer, BattleSnapshotDto? Battle, RaidRoomDto? Raid,
    bool BattleChecked, bool RaidMissing, bool RefreshPokedex, string? PendingBattleId = null,
    Exception? BattleFailure = null, Exception? RaidFailure = null, bool RaidDeferred = false)
{
    internal static bool IsMissingBattle(ApiException exception) =>
        exception is { StatusCode: 404, Code: "battle_not_found" };

    internal static bool IsMissingRaid(ApiException exception) => exception is { StatusCode: 404, Code: "raid_not_found" }
        || exception.Code is "raid_not_member" or "raid_membership_ended";

    internal static bool PokedexGuideChanged(PokedexDto? previous, PokedexDto next) =>
        previous is null || previous.Caught != next.Caught || !previous.CaughtSpecies.SequenceEqual(next.CaughtSpecies);

    internal static void ClearMissingBattle(TrainerSnapshotDto? trainer, string id)
    {
        if (trainer?.ActiveTrainerBattle?.Id == id) trainer.ActiveTrainerBattle = null;
        if (trainer?.ActiveEncounter?.Id == id) trainer.ActiveEncounter = null;
    }

    public static async Task<ConnectionRecovery> Fetch(IConnectionRecoveryApi api, TrainerSnapshotDto previous,
        string? activeBattleId, bool needsPokedex, CancellationToken cancellationToken, bool readBattle = true, bool readRaid = true)
    {
        var account = previous.User.Id;
        var next = await api.GetMe(cancellationToken).ConfigureAwait(false);
        if (next.User.Id != account) throw new InvalidOperationException("The trainer changed during connection recovery.");
        var battleId = next.ActiveTrainerBattle?.Id ?? activeBattleId;
        var battle = Read(readBattle ? battleId : null, api.GetBattle, IsMissingBattle);
        var raid = Read(readRaid ? next.ActiveRaidId : null, api.GetRaid, IsMissingRaid);
        var dexChanged = needsPokedex || PokedexGuideChanged(previous.Pokedex, next.Pokedex);
        await Task.WhenAll(battle, raid).ConfigureAwait(false);
        cancellationToken.ThrowIfCancellationRequested();
        var (battleSnapshot, battleFailure) = battle.Result;
        var (raidRoom, raidFailure) = raid.Result;
        var battleChecked = readBattle && battleId is not null && battleFailure is null;
        if (battleId is not null && battleChecked && battleSnapshot is null) ClearMissingBattle(next, battleId);
        var raidDeferred = !readRaid && next.ActiveRaidId is not null;
        var raidMissing = readRaid && next.ActiveRaidId is not null && raidRoom is null && raidFailure is null;
        if (raidMissing) { next.ActiveRaidId = null; next.RaidLocked = false; }
        return new(next, battleSnapshot, raidRoom, battleChecked, raidMissing, dexChanged,
            battleChecked ? null : battleId, battleFailure, raidFailure, raidDeferred);

        async Task<(T? Value, Exception? Failure)> Read<T>(string? id, Func<string, CancellationToken, Task<T>> fetch,
            Func<ApiException, bool> isMissing) where T : class
        {
            if (id is null) return (null, null);
            try { return (await fetch(id, cancellationToken).ConfigureAwait(false), null); }
            catch (ApiException exception) when (isMissing(exception)) { return (null, null); }
            catch (Exception exception) when (!cancellationToken.IsCancellationRequested && exception is
                HttpRequestException or OperationCanceledException or JsonException or ApiException { StatusCode: 404 or 408 or 429 or >= 500 })
            { return (null, exception); }
        }
    }
}
