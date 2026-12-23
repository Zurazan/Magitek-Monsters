using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Threading.Tasks;
using Dalamud.Bindings.ImGui;
using MagitekMonsters.Models;
using MagitekMonsters.Services;

namespace MagitekMonsters.Windows;

public sealed partial class MainWindow
{
    private bool LeagueBusy => trainer?.LeagueRun?.Status is "active" or "between";
    private bool leagueRematch;

    private void RestoreTrainerBattle()
    {
        var saved = trainer?.ActiveTrainerBattle;
        if (saved?.Status != "active") return;
        if (battle is null || battle.Id != saved.Id || saved.Revision > battle.Revision) battle = saved;
    }

    private string? selectedLeagueOpponent;
    private string? checkpointId;
    private int checkpointStage;
    private int checkpointPreview;
    private List<OpponentDto>? checkpointOpponents;
    private List<string>? checkpointLineupIds;
    private OpponentDto?[] checkpointLineup = [];

    private void DrawLeagueEntry(LeagueBoard board)
    {
        if (trainer is null) return;
        var (region, circuit, rematch, _, _, clears) = board.Source;
        var stages = board.Stages;
        if (stages.Length == 0) { ImGui.TextWrapped("The League lineup is loading."); return; }
        var scale = CompanionScale;
        var selected = Array.FindIndex(stages, stage => stage.Id == selectedLeagueOpponent);
        if (selected < 0) selected = 0;
        var eligible = board.RunLock is null;
        var disabled = busy || !eligible || CollectionLocked || trainer.Party.Count == 0;
        var prepare = false;
        var note = stages.Length == 1 ? "One battle with your chosen team." : $"{stages.Length} fights · HP, PP and status carry over.";
        var title = region.Id == "community" ? circuit.Name : $"{region.Name} League";
        var preview = DrawLeagueLineup(stages, selected, title, index =>
        {
            prepare = PveAction(note, "Prepare League run", disabled, compact: true);
            if (index != stages.Length - 1 || !clears.Contains(circuit.OpponentIds[^1])) return;
            ImGui.BeginDisabled(disabled);
            if (DrawAccentButton($"Rematch {stages[index].Name} separately", new(-1, 30 * scale), CompanionMuted))
                OpenPveChallenge(stages[index].Id, circuit.Id);
            ImGui.EndDisabled();
        });
        selectedLeagueOpponent = stages[preview].Id;
        if (prepare)
        {
            pveTeamIds.Clear();
            foreach (var pokemon in trainer.Party) pveTeamIds.Add(pokemon.Id);
            ImGui.OpenPopup("League preparation");
        }
        DrawPveParty(compact: true);
        if (trainer.LeagueRun is { } last && !LeagueBusy)
            ImGui.TextWrapped($"Last run · {last.RegionName ?? "Previous League"} / {last.Status} / {last.Stage} of {last.OpponentIds.Count} cleared");
        var work = ImGui.GetMainViewport().WorkSize;
        ImGui.SetNextWindowSize(new Vector2(Math.Min(720 * scale, work.X * 0.9f), Math.Min(650 * scale, work.Y * 0.85f)), ImGuiCond.Appearing);
        if (BeginCenteredModal("League preparation", ImGuiWindowFlags.None))
        {
            ImGui.TextColored(PokemonYellow, rematch ? "COMMIT YOUR TEAM / LEVEL-100 REMATCH" : "COMMIT YOUR TEAM");
            ImGui.BeginChild("LeaguePreparationBody", new Vector2(0, -58 * scale), false);
            ImGui.TextWrapped("Levels, moves, stats and held items are frozen for this run. Earned EXP still goes to your normal party, but does not refill HP/PP or change the run's builds. Buy supplies before entering.");
            ImGui.TextWrapped("Three medicine actions per fight and checkpoint combined. No free healing or refunds. Victory rewards are saved after every fight.");
            ImGui.Spacing();
            DrawPveTeamSelection("LeagueOwnedTeam");
            DrawPveDefeatNotice(trainer.Party.Where(pokemon => pveTeamIds.Contains(pokemon.Id)));
            var minimumTeam = stages.Any(stage => stage.GameType == "doubles") ? 2 : 1;
            if (minimumTeam == 2) ImGui.TextColored(CompanionAccent, "This lineup includes Double Battles. Bring at least two Pokémon.");
            ImGui.EndChild(); ImGui.Separator();
            ImGui.BeginDisabled(busy || !eligible || CollectionLocked || trainer.Party.Count(entry => pveTeamIds.Contains(entry.Id)) < minimumTeam);
            if (DrawAccentButton("Enter the League", new Vector2(190, 34) * scale, PokemonRed))
            {
                var ids = trainer.Party.OrderBy(entry => entry.PartySlot).Where(entry => pveTeamIds.Contains(entry.Id)).Select(entry => entry.Id).ToArray();
                ImGui.CloseCurrentPopup(); Run(() => StartLeague(ids, rematch, circuit.Id), "Entering the Pokémon League...");
            }
            ImGui.EndDisabled(); ImGui.SameLine();
            if (ImGui.Button("Cancel")) ImGui.CloseCurrentPopup();
            ImGui.EndPopup();
        }
    }

    private int DrawLeagueLineup(OpponentDto[] stages, int selected, string title, Action<int> drawAction)
    {
        DrawPveBoard(stages.Length, (index, height) =>
        {
            var opponent = stages[index];
            var label = opponent.RegionalRole == "champion" ? "Champion" : $"Fight {index + 1}";
            if (opponent.GameType == "doubles") label += " · Doubles";
            if (DrawPveListItem($"Stage{index}", opponent.Name, PvePartner(opponent), label, CompanionMuted, selected == index, height))
                selected = index;
        }, () =>
        {
            var opponent = stages[selected];
            var lineup = trainer?.PveProgress.CircuitLineups.GetValueOrDefault(opponent.Id);
            DrawPveMatchup(opponent, title, compact: true, lineup: lineup);
            drawAction(selected);
            DrawPveTactics(opponent, lineup);
        });
        return selected;
    }

    private bool DrawLeagueCheckpoint()
    {
        var run = trainer?.LeagueRun;
        if (run?.Status != "between" || battle?.Status == "active") return false;
        if (checkpointId != run.Id || checkpointStage != run.Stage)
        {
            checkpointId = run.Id;
            checkpointStage = checkpointPreview = run.Stage;
        }
        var scale = CompanionScale;
        if (checkpointOpponents != opponents || checkpointLineupIds != run.OpponentIds)
        {
            checkpointOpponents = opponents;
            checkpointLineupIds = run.OpponentIds;
            checkpointLineup = run.OpponentIds.Select(id => PvePresentation.Find(opponents, id)).ToArray();
        }
        var next = checkpointLineup.ElementAtOrDefault(run.Stage);
        var buttonHeight = Math.Max(34 * scale, ImGui.GetFrameHeight());
        var width = ImGui.GetContentRegionAvail().X;
        var action = next is null ? "Continue run" : $"Challenge {next.Name}";
        if (ImGui.CalcTextSize(action).X + 24 * scale > width) action = "Continue run";
        var actionWidth = Math.Max(200 * scale, ImGui.CalcTextSize(action).X + 24 * scale);
        var inline = width >= actionWidth + ImGui.CalcTextSize("Abandon run").X + 42 * scale;
        var footerHeight = buttonHeight * (inline ? 1 : 2) + ImGui.GetTextLineHeightWithSpacing() + 22 * scale;
        DrawLeagueProgress(run);
        DrawLeagueMedicineAllowance(run);
        if (ImGui.BeginChild("LeagueCheckpointBody", new Vector2(0, Math.Max(1, ImGui.GetContentRegionAvail().Y - footerHeight)), false))
            DrawLeagueCheckpointBag(run);
        ImGui.EndChild();
        ImGui.Separator();
        var living = run.Vitals.Count(entry => entry.Hp > 0);
        var doubles = run.DoublesEnabled && next?.GameType == "doubles";
        var needsRevive = living < (doubles ? 2 : 1);
        var hint = needsRevive ? doubles ? "Revive a second Pokémon for doubles." : "Revive a Pokémon to continue."
            : doubles ? "Double battle · First two healthy Pokémon lead." : "HP, status and PP carry over.";
        DrawClippedText(hint, width, needsRevive ? PokemonOrange : CompanionMuted);
        ImGui.BeginDisabled(busy);
        if (DrawAccentButton("Abandon run", new(inline ? 120 * scale : -1, buttonHeight), PokemonOrange))
            ImGui.OpenPopup("Abandon League run?");
        ImGui.EndDisabled();
        if (inline)
        {
            ImGui.SameLine();
            ImGui.SetCursorPosX(ImGui.GetCursorPosX() + ImGui.GetContentRegionAvail().X - actionWidth);
        }
        ImGui.BeginDisabled(busy || needsRevive);
        if (DrawAccentButton(action, new(inline ? actionWidth : -1, buttonHeight), CompanionAccent))
            Run(NextLeague, "Continuing the League run...");
        ImGui.EndDisabled();
        if (BeginConfirmationModal("Abandon League run?"))
        {
            ImGui.TextWrapped("End this run? Cleared-fight rewards stay saved. Used supplies are not refunded. Your next run starts from the first fight.");
            if (DrawConfirmationActions("Abandon", PokemonRed, busy, "Keep playing")) { ImGui.CloseCurrentPopup(); Run(AbandonLeague, "Abandoning the League run..."); }
            EndConfirmationModal();
        }
        return true;
    }

    private void DrawLeagueProgress(LeagueRunDto run)
    {
        var scale = CompanionScale;
        var width = ImGui.GetContentRegionAvail().X;
        var count = run.OpponentIds.Count;
        var progress = $"{run.Stage}/{count} cleared";
        var textWidth = ImGui.CalcTextSize(progress).X;
        var circuit = run.CircuitName ?? run.RegionName ?? "Pokémon League";
        DrawClippedText(run.Rematch ? $"{circuit} / Lv. 100" : circuit, width, CompanionAccent);
        var start = ImGui.GetCursorScreenPos();
        DrawClippedText("League checkpoint", width - textWidth - 8 * scale, Vector4.One);
        RaidText(new(start.X + width - textWidth, start.Y), textWidth, progress, CompanionMuted);
        var gap = ImGui.GetStyle().ItemSpacing.X;
        var columns = Math.Clamp((int)((width + gap) / (75 * scale + gap)), 1, Math.Max(1, count));
        var buttonWidth = MathF.Floor((width - gap * (columns - 1)) / columns);
        const string scoutPopup = "League opponent";
        const string elite = "Elite Four ", champion = "Champion ";
        for (var i = 0; i < count; i++)
        {
            if (i % columns != 0) ImGui.SameLine();
            var opponent = checkpointLineup[i];
            var fullName = opponent?.Name ?? $"Fight {i + 1}";
            var name = fullName.StartsWith(elite, StringComparison.Ordinal) ? fullName[elite.Length..]
                : fullName.StartsWith(champion, StringComparison.Ordinal) ? fullName[champion.Length..] : fullName;
            var color = i < run.Stage ? PokemonGreen : i == run.Stage ? CompanionAccent : CompanionMuted;
            ImGui.BeginDisabled(busy || opponent is null);
            if (DrawAccentButton($"{(i < run.Stage ? "✓ " : i == run.Stage ? "› " : "")}{name}##CheckpointOpponent{i}",
                new(buttonWidth, Math.Max(25 * scale, ImGui.GetFrameHeight())), color))
            {
                checkpointPreview = i;
                ImGui.OpenPopup(scoutPopup);
            }
            ImGui.EndDisabled();
            if (ImGui.IsItemHovered(ImGuiHoveredFlags.AllowWhenDisabled))
                ImGui.SetTooltip($"{fullName}\n{(i < run.Stage ? "Cleared" : i == run.Stage ? "Up next" : "Upcoming")}");
        }
        if (!ImGui.IsPopupOpen(scoutPopup)) return;
        var work = ImGui.GetMainViewport().WorkSize;
        ImGui.SetNextWindowSize(new(Math.Min(580 * scale, work.X * .9f), Math.Min(430 * scale, work.Y * .85f)), ImGuiCond.Appearing);
        if (!BeginCenteredModal(scoutPopup, ImGuiWindowFlags.None)) return;
        ImGui.BeginChild("LeagueOpponentDetails", new Vector2(0, -ImGui.GetFrameHeightWithSpacing()), false);
        if (checkpointLineup.ElementAtOrDefault(checkpointPreview) is { } preview)
            DrawPveMatchup(preview, circuit, run.DoublesEnabled, lineup: checkpointPreview >= run.Stage
                ? trainer?.PveProgress.CircuitLineups.GetValueOrDefault(preview.Id) : null);
        else ImGui.TextWrapped("Opponent details are unavailable.");
        ImGui.EndChild();
        if (ImGui.Button("Close")) ImGui.CloseCurrentPopup();
        ImGui.EndPopup();
    }

    private void DrawTrainerForfeit(bool open)
    {
        if (open) ImGui.OpenPopup("Forfeit trainer battle?");
        if (!BeginConfirmationModal("Forfeit trainer battle?")) return;
        ImGui.TextWrapped("This counts as a defeat. Used supplies are not refunded. League and Frontier forfeits end the entire run. Previously earned rewards and permanent unlocks stay saved.");
        if (battle is { DefeatPenaltyCap: > 0 }) DrawPveDefeatNotice(battle.DefeatPenaltyCap);
        var blocked = busy || (battle is { } current && BattleActionRetryNotice(current) is not null);
        if (DrawConfirmationActions("Forfeit", PokemonRed, blocked)) { ImGui.CloseCurrentPopup(); Run(() => ChooseBattle("forfeit"), "Forfeiting the battle..."); }
        EndConfirmationModal();
    }
    private async Task StartLeague(string[] ids, bool rematch, string circuitId)
    {
        ApplyCheckpointBattle(await InSession(plugin.Api.StartLeague(ids, rematch, circuitId: circuitId)));
        SetStatus("League run saved. Choose your action.");
    }
    private async Task NextLeague()
    {
        var run = trainer!.LeagueRun!;
        ApplyCheckpointBattle(await InSession(plugin.Api.NextLeague(run.Id, run.Revision)));
        SetStatus("Next League fight started.");
    }
    private async Task HealLeague(bool singleMove)
    {
        var run = trainer!.LeagueRun!;
        var item = leagueItemId;
        trainer!.LeagueRun = await InSession(plugin.Api.HealLeague(run.Id, run.Revision, item, leagueTargetId, singleMove ? leagueMoveId : null));
        ConsumeLocalItem(item);
        refreshState.Trainer();
        SetStatus("Medicine used. Checkpoint saved.");
    }
    private async Task AbandonLeague()
    {
        var run = trainer!.LeagueRun!;
        trainer!.LeagueRun = await InSession(plugin.Api.AbandonLeague(run.Id, run.Revision));
        trainer.ActiveTrainerBattle = battle = null;
        refreshState.Trainer();
        SetStatus("League run ended. Your team is unlocked.");
    }
}
