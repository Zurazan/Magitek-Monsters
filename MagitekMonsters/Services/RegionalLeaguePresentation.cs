using System;
using System.Collections.Generic;
using System.Linq;
using MagitekMonsters.Contracts;
using MagitekMonsters.Models;

namespace MagitekMonsters.Services;

public static class RegionalLeaguePresentation
{
    public static bool ResultReady(BattleSnapshotDto battle, LeagueRunDto? run)
    {
        if (battle.LeagueId is null) return true;
        if (run is null || run.Id != battle.LeagueId || run.BattleId != battle.Id) return false;
        var index = run.OpponentIds.IndexOf(battle.OpponentId);
        if (index < 0 || run.Stage != index + (battle.Status == "won" ? 1 : 0)) return false;
        if (battle.Status == "won" && run.Status is not ("between" or "completed" or "abandoned")) return false;
        if (battle.Status is "lost" or "draw" && run.Status != "failed") return false;
        return battle.Status != "active" && (run.Status != "between"
            || run.CheckpointActions >= battle.BagActionsUsed && run.CheckpointActions <= 3);
    }

    public static HashSet<string> Clears(TrainerSnapshotDto trainer) =>
        trainer.PveProgress.DefeatedOpponentIds.Concat(trainer.PveProgress.LegacyLeagueCredits).ToHashSet(StringComparer.Ordinal);

    public static RegionalMilestoneDto[] Milestones(RegionalLeagueDto region, RegionalCircuitDto circuit) =>
        circuit.MilestoneIds.Select(id => region.Milestones.FirstOrDefault(slot => slot.Id == id)).OfType<RegionalMilestoneDto>().ToArray();

    public static bool Earned(RegionalMilestoneDto slot, ISet<string> clears)
    {
        foreach (var leader in slot.LeaderIds)
            if (clears.Contains(leader)) return true;
        return false;
    }

    public static string? CircuitLock(RegionalLeagueDto region, RegionalCircuitDto circuit, ISet<string> clears,
        IReadOnlyList<RegionalLeagueDto> regions, IReadOnlyList<OpponentDto> opponents)
    {
        var missing = region.RequiredOpponentIds.Where(id => !clears.Contains(id)).ToArray();
        if (missing.Length > 0) return "Defeat " + string.Join(", ", missing.Select(id => PvePresentation.Find(opponents, id)?.Name ?? id)) + " first.";
        if (circuit.RequiredCircuitId is { Length: > 0 } requiredCircuitId)
        {
            var requiredCircuit = regions.SelectMany(region => region.Circuits).FirstOrDefault(required => required.Id == requiredCircuitId);
            if (requiredCircuit is null) return "The regional catalog is still synchronizing.";
            if (!clears.Contains(requiredCircuit.OpponentIds.LastOrDefault() ?? "")) return "Complete " + requiredCircuit.Name + " first.";
        }
        if (circuit.RequiredChampionRegionId is { Length: > 0 } required && !RegionalLeagueProgress.HasChampion(clears, required))
            return "Complete the " + (regions.FirstOrDefault(region => region.Id == required)?.Name ?? required) + " League first.";
        return null;
    }

    public static string? GymLock(RegionalLeagueDto region, RegionalCircuitDto circuit, OpponentDto opponent,
        ISet<string> clears, bool rematch, IReadOnlyList<RegionalLeagueDto> regions, IReadOnlyList<OpponentDto> opponents)
    {
        var circuitLock = CircuitLock(region, circuit, clears, regions, opponents);
        if (circuitLock is not null) return circuitLock;
        var original = opponent.RematchOf ?? opponent.Id;
        if (rematch && (!clears.Contains(original) || !RegionalLeagueProgress.HasChampion(clears, region.Id)))
            return "Defeat this trainer and become this region's Champion before rematching.";
        var slots = Milestones(region, circuit);
        var index = Array.FindIndex(slots, slot => slot.Id == opponent.MilestoneId);
        if (index < 0) return "Choose a lineup containing this Gym or trial.";
        if (!circuit.PreferredLeaderIds.Contains(original)) return "Choose this trainer's League lineup.";
        if (region.Id == "community") return null;
        var missing = slots.Take(index).Where(slot => !Earned(slot, clears)).ToArray();
        return missing.Length == 0 ? null : "Earn " + string.Join(", ", missing.Select(slot => slot.Name)) + " first.";
    }

    public static string? LeagueLock(RegionalLeagueDto region, RegionalCircuitDto circuit, ISet<string> clears, bool rematch,
        IReadOnlyList<RegionalLeagueDto> regions, IReadOnlyList<OpponentDto> opponents, bool compact = false)
    {
        var circuitLock = CircuitLock(region, circuit, clears, regions, opponents);
        if (circuitLock is not null) return circuitLock;
        var slots = Milestones(region, circuit);
        if (slots.Length != circuit.MilestoneIds.Count) return "The regional catalog is still synchronizing.";
        var missing = slots.Where(slot => !Earned(slot, clears)).ToArray();
        if (compact && region.Id == "community" && missing.Length > 0)
            return "Defeat all eight Community Trainers in any order to unlock the Elite Four.";
        if (region.Id == "community" && missing.Length > 0)
            return $"Defeat all eight Community Trainers first ({slots.Length - missing.Length}/{slots.Length}).";
        if (compact && missing.Length > 0)
            return region.Format == "trials"
                ? $"Complete {missing.Length} more {(missing.Length == 1 ? "trial" : "trials")} to enter the League."
                : $"Earn {missing.Length} more {(missing.Length == 1 ? "badge" : "badges")} to enter the League.";
        if (missing.Length > 0) return "Earn " + string.Join(", ", missing.Select(slot => slot.Name)) + " before entering this League.";
        if (rematch && !clears.Contains(circuit.OpponentIds.LastOrDefault() ?? ""))
            return "Complete this League lineup before starting its level-100 rematch.";
        return null;
    }

    public static OpponentDto[] Stages(IReadOnlyList<OpponentDto> opponents, RegionalCircuitDto circuit, bool rematch)
    {
        var stages = circuit.OpponentIds.Select(id => PvePresentation.Find(opponents, rematch ? "rematch-" + id : id)).ToArray();
        return stages.Any(stage => stage is null) ? [] : stages.OfType<OpponentDto>().ToArray();
    }
}
