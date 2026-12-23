using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using MagitekMonsters.Contracts;
using MagitekMonsters.Models;
using MagitekMonsters.Services;

namespace MagitekMonsters.Windows;

public sealed partial class MainWindow
{
    private List<RegionalLeagueDto> regionalLeagues = [];
    private string regionalRegionId = "kanto";
    private string regionalCircuitId = "kanto-classic";
    private string regionalLeaderId = string.Empty;
    private int regionalStage;
    private bool openRegionalLeagueTab;

    private readonly record struct LeagueBoardSource(RegionalLeagueDto Region, RegionalCircuitDto Circuit, bool Rematch,
        List<RegionalLeagueDto> Regions, List<OpponentDto> Opponents, HashSet<string> Clears);
    private sealed record LeagueBoard(LeagueBoardSource Source, RegionalMilestoneDto[] Slots,
        OpponentDto?[] Leaders, string?[] LeaderLocks, OpponentDto[] Stages, string? RunLock);
    private LeagueBoard? leagueBoardCache;

    private LeagueBoard GetLeagueBoard(RegionalLeagueDto region, RegionalCircuitDto circuit, bool rematch)
    {
        var clears = GetLeagueClears();
        var source = new LeagueBoardSource(region, circuit, rematch, regionalLeagues, opponents, clears);
        if (leagueBoardCache is { } cached && cached.Source == source) return cached;

        var slots = RegionalLeaguePresentation.Milestones(region, circuit);
        var runLock = RegionalLeaguePresentation.LeagueLock(region, circuit, clears, rematch, regionalLeagues, opponents, compact: true);
        var stages = RegionalLeaguePresentation.Stages(opponents, circuit, rematch);
        var leaders = new OpponentDto?[circuit.PreferredLeaderIds.Count];
        var locks = new string?[leaders.Length];
        for (var index = 0; index < leaders.Length; index++)
        {
            var id = circuit.PreferredLeaderIds[index];
            var leader = PvePresentation.Find(opponents, rematch ? "rematch-" + id : id);
            leaders[index] = leader;
            if (leader is not null)
                locks[index] = RegionalLeaguePresentation.GymLock(region, circuit, leader, clears, rematch, regionalLeagues, opponents);
        }
        return leagueBoardCache = new(source, slots, leaders, locks, stages, runLock);
    }

    private void ResetRegionalLeagues()
    {
        regionalRegionId = "kanto"; regionalCircuitId = "kanto-classic"; regionalLeaderId = ""; regionalStage = 0;
        pveView = 0; openRegionalLeagueTab = false;
        selectedTrialId = selectedPveOpponent = null; pveOpponentPage = 0;
        selectedLeagueOpponent = null; checkpointId = null;
        checkpointOpponents = null; checkpointLineupIds = null; checkpointLineup = [];
        pveMedalCountSource = null;
        leagueRematch = false; pveSetupCircuitId = null; pveSetupOpponentId = null;
        communityCircuitId = communityTrainerId = ""; communityFinals = false;
    }

    private void OpenRegionalLineup(RegionalCircuitDto circuit)
    {
        regionalRegionId = circuit.RegionId;
        regionalCircuitId = circuit.Id;
        regionalLeaderId = string.Empty;
        regionalStage = 1;
        leagueRematch = false;
        openRegionalLeagueTab = true;
        mainSection = 3;
    }

    private RegionalLeagueDto? LeagueRegion(string? id) =>
        id == "community" ? communityLeague : regionalLeagues.FirstOrDefault(region => region.Id == id);

    private string? RegionalPreparationLock(OpponentDto opponent, string? circuitId)
    {
        var clears = GetLeagueClears();
        if (opponent.RegionId is null) return PvePresentation.LockReason(opponent, clears, opponents);
        var region = LeagueRegion(opponent.RegionId);
        var circuit = region?.Circuits.FirstOrDefault(circuit => circuit.Id == circuitId);
        if (circuit is null || region is null || circuit.RegionId != region.Id) return "Choose a valid regional League lineup.";
        if (opponent.RegionalRole == "gym")
            return RegionalLeaguePresentation.GymLock(region, circuit, opponent, clears, opponent.RematchOf is not null, regionalLeagues, opponents);
        if (!circuit.OpponentIds.Contains(opponent.RematchOf ?? opponent.Id)) return "Choose this trainer's League lineup.";
        return RegionalLeaguePresentation.CircuitLock(region, circuit, clears, regionalLeagues, opponents)
            ?? PvePresentation.LockReason(opponent, clears, opponents);
    }

    private void DrawRegionalLeagues()
    {
        if (trainer is null) return;
        if (regionalLeagues.Count == 0) { ImGui.TextWrapped("The regional League catalog is loading. It retries automatically."); return; }
        var right = ImGui.GetCursorScreenPos().X + ImGui.GetContentRegionAvail().X;
        var clears = GetLeagueClears();
        var region = regionalLeagues.FirstOrDefault(entry => entry.Id == regionalRegionId) ?? regionalLeagues[0];
        regionalRegionId = region.Id;
        DrawPveChoiceLabel("Region");
        foreach (var choice in regionalLeagues)
        {
            ImGui.PushID(choice.Id);
            var picked = PveSegment(choice.Name, choice == region, right);
            ImGui.PopID();
            if (!picked || choice == region) continue;
            region = choice;
            regionalRegionId = choice.Id;
            regionalCircuitId = "";
            regionalStage = 0;
            regionalLeaderId = "";
            leagueRematch = false;
        }
        var circuit = region.Circuits.FirstOrDefault(entry => entry.Id == regionalCircuitId) ?? region.Circuits.FirstOrDefault();
        if (circuit is null)
        {
            ImGui.TextWrapped("No League lineup is available for this region.");
            return;
        }
        if (region.Circuits.Count > 1)
        {
            DrawPveChoiceLabel("Lineup");
            foreach (var choice in region.Circuits)
            {
                ImGui.PushID(choice.Id);
                var picked = PveSegment(choice.Name, choice == circuit, right);
                ImGui.PopID();
                if (!picked || choice == circuit) continue;
                circuit = choice;
                regionalLeaderId = "";
                regionalStage = 0;
                leagueRematch = false;
            }
        }
        regionalCircuitId = circuit.Id;
        if (RegionalLeagueProgress.HasChampion(clears, region.Id))
        {
            if (PveSegment("Lv. 100 rematches", leagueRematch, right, first: true)) leagueRematch = !leagueRematch;
        }
        else leagueRematch = false;

        var board = GetLeagueBoard(region, circuit, leagueRematch);
        regionalStage = DrawLeagueBoardHeader(board, regionalStage == 1) ? 1 : 0;
        if (regionalStage == 0)
            regionalLeaderId = DrawLeagueTrainers(board, regionalLeaderId);
        else
            DrawLeagueEntry(board);
    }

    private bool DrawLeagueBoardHeader(LeagueBoard board, bool finals)
    {
        var (region, circuit, _, _, _, clears) = board.Source;
        var slots = board.Slots;
        var community = region.Id == "community";
        var runLabel = region.Format switch
        {
            "cup" => "Champion Cup",
            "academy" => "League run",
            _ => "Elite Four & Champion"
        };
        var trainerLabel = community ? "Trainers" : region.Format == "trials" ? "Trials" : "Gym Leaders";
        var title = community ? circuit.Name : region.Format == "academy" ? region.Name : $"{region.Name} League";
        var cleared = clears.Contains(circuit.OpponentIds.LastOrDefault() ?? "");
        finals |= slots.Length == 0;
        DrawCompanionPanel("LeagueProgress", new Vector2(9, 6) * CompanionScale, () =>
        {
            var right = ImGui.GetCursorScreenPos().X + ImGui.GetContentRegionAvail().X;
            ImGui.TextColored(CompanionAccent, title);
            if (slots.Length > 0)
            {
                var count = slots.Count(slot => RegionalLeaguePresentation.Earned(slot, clears));
                var unit = community ? "trainers cleared" : region.Format == "trials" ? "trials cleared" : "badges";
                var progress = $"{count}/{slots.Length} {unit}";
                SameLineIfFits(progress, right);
                ImGui.TextColored(CompanionMuted, progress);
                if (!community) DrawLeagueBadges(slots, clears, right);
            }
            if (board.RunLock is { } reason) PveWarning(reason);
            else ImGui.TextColored(PokemonGreen, cleared
                ? (community ? "League cleared · Trainer Card ribbon earned" : "League cleared")
                : $"{runLabel} unlocked");
            if (slots.Length == 0) return;
            if (PveSegment(trainerLabel, !finals, right, first: true)) finals = false;
            if (PveSegment(runLabel, finals, right)) finals = true;
        });
        return finals;
    }

    private void DrawLeagueBadges(RegionalMilestoneDto[] slots, HashSet<string> clears, float right)
    {
        var scale = CompanionScale;
        var space = right - ImGui.GetItemRectMax().X - ImGui.GetStyle().ItemSpacing.X;
        if (slots.Length == 0 || space < 16 * scale * slots.Length) return;
        var cell = Math.Min(24 * scale, space / slots.Length);
        ImGui.SameLine();
        var pos = new Vector2(right - cell * slots.Length, ImGui.GetCursorScreenPos().Y);
        ImGui.SetCursorScreenPos(pos);
        ImGui.Dummy(new(cell * slots.Length, 30 * scale));
        foreach (var slot in slots)
        {
            var earned = RegionalLeaguePresentation.Earned(slot, clears);
            DrawAchievementIconAt("league:" + slot.Id, pos + new Vector2(scale, (32 * scale - cell) / 2), new(cell - 2 * scale), earned);
            if (ImGui.IsItemHovered() && ImGui.IsMouseHoveringRect(pos, pos + new Vector2(cell, 30 * scale)))
                ImGui.SetTooltip($"{slot.Name} / {(earned ? "Earned" : "Not earned")}");
            pos.X += cell;
        }
    }

    private string DrawLeagueTrainers(LeagueBoard board, string leaderId)
    {
        var (region, circuit, rematch, _, _, clears) = board.Source;
        var slots = board.Slots;
        if (slots.Length == 0 || slots.Length != circuit.PreferredLeaderIds.Count || slots.Length != circuit.MilestoneIds.Count)
        {
            ImGui.TextWrapped("The League catalog is still synchronizing.");
            return "";
        }
        var community = region.Id == "community";
        var selected = circuit.PreferredLeaderIds.IndexOf(leaderId);
        if (selected < 0)
        {
            selected = Math.Max(0, Array.FindIndex(slots, slot => !RegionalLeaguePresentation.Earned(slot, clears)));
            leaderId = circuit.PreferredLeaderIds[selected];
        }
        DrawPveBoard(slots.Length, (index, height) =>
        {
            var id = circuit.PreferredLeaderIds[index];
            var slot = slots[index];
            var entry = board.Leaders[index];
            if (entry is null) { ImGui.TextDisabled("Loading..."); return; }
            var earned = rematch ? clears.Contains(entry.Id) : RegionalLeaguePresentation.Earned(slot, clears);
            if (!DrawPveRow(entry, selected == index, earned, board.LeaderLocks[index], height, community ? null : slot)) return;
            leaderId = id;
            selected = index;
        }, () =>
        {
            if (board.Leaders[selected] is not { } leader)
            {
                ImGui.TextWrapped("The trainer lineup is loading.");
                return;
            }
            var lineup = trainer!.PveProgress.CircuitLineups.GetValueOrDefault(leader.Id);
            DrawPveMatchup(leader, community ? leader.Description : slots[selected].Name, compact: true, lineup: lineup);
            if (trainer!.PveProgress.LegacyLeagueCredits.Contains(leaderId))
                ImGui.TextWrapped("Progress carried over from your previous Gym or League victories.");
            DrawPvePrepare(leader, board.LeaderLocks[selected], circuit.Id);
            DrawPveTactics(leader, lineup);
        });
        DrawPveParty(compact: true);
        return leaderId;
    }
}
