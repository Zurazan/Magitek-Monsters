using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using MagitekMonsters.Models;

namespace MagitekMonsters.Windows;

public sealed partial class MainWindow
{
    private List<SpecialTrialDto> specialTrials = [];
    private string? selectedTrialId;

    private void DrawSpecialTrials()
    {
        if (trainer is null) return;
        var scale = CompanionScale;
        ImGui.TextWrapped("Permanent trials · No RT fee or deadline. Both count towards unlocking Mew.");
        if (trainer.ActiveEncounter is { Status: "active", HabitatId: "trial-bloodmoon" } encounter)
        {
            ImGui.TextColored(PokemonGreen, "BLOODMOON CAPTURE OPPORTUNITY READY");
            ImGui.TextWrapped("Catch, flee, defeat or expiry consumes this opportunity. Another capture needs another raid victory.");
            ImGui.BeginDisabled(busy);
            if (DrawAccentButton("Open capture battle", new Vector2(Math.Min(220 * scale, ImGui.GetContentRegionAvail().X), 34 * scale), PokemonGreen))
                Run(async () => { await InSession(ResumeWildBattle(encounter.Id)); mainSection = 0; }, "Opening Bloodmoon capture...");
            ImGui.EndDisabled();
        }
        if (specialTrials.Count == 0) { ImGui.TextDisabled("Special trial catalog is unavailable."); return; }
        var trial = specialTrials.FirstOrDefault(entry => entry.Id == selectedTrialId) ?? specialTrials[0];
        var start = false;
        DrawPveBoard(specialTrials.Count, (index, height) =>
        {
            var entry = specialTrials[index];
            var cleared = trainer.SpecialTrials.DefeatedTrialIds.Contains(entry.Id);
            if (DrawPveListItem(entry.Id, entry.Name, entry.Species, cleared ? "Cleared" : $"Lv. {entry.RecommendedLevel}",
                cleared ? PokemonGreen : CompanionAccent, trial == entry, height))
            {
                selectedTrialId = entry.Id;
                trial = entry;
            }
        }, () =>
        {
            DrawPveOpponentHeader("Special trial", trial.Name, trial.Id == "trial-bloodmoon" ? "Raid" : "Single battle", trial.RecommendedLevel);
            DrawPveTypedTeam("SpecialTrialTeam", trial.TeamSpecies, trial.Species, compact: true);
            var missing = trial.RequiredForms.Where(name => !trainer.Pokedex.CaughtForms.Contains(name)).ToList();
            if (missing.Count > 0) PveWarning("Still needed: " + string.Join(", ", missing));
            else if (trial.RequiredForms.Count > 0) ImGui.TextWrapped("Bear family registered. Repeat hunts unlocked.");
            var leadReady = trial.LeadSpecies.Length == 0 || trainer.Party.OrderBy(p => p.PartySlot).FirstOrDefault()?.DisplaySpecies == trial.LeadSpecies;
            if (!leadReady) PveWarning($"Put regular {trial.LeadSpecies} first in your party to lead this trial.");
            if (trial.Id == "trial-battle-bond" && trainer.SpecialTrials.BattleBondUnlocked)
                ImGui.TextWrapped("Battle Bond unlocked. Open an owned Greninja's Forms menu.");
            var action = trial.Id == "trial-bloodmoon" ? "Challenge Bloodmoon raid" : "Challenge Bond Master";
            start = PveAction("Your current party enters this trial.", action,
                busy || CollectionLocked || missing.Count > 0 || !leadReady || trainer.Party.Count == 0, compact: true);
            DrawCompanionPanel("TrialDetails", new Vector2(11, 8) * scale, () =>
            {
                ImGui.TextWrapped(trial.Description);
                ImGui.TextWrapped(trial.TacticalHint);
                ImGui.TextWrapped($"{(trial.BagLimit is int limit ? $"{limit} medicine actions" : "Unlimited owned medicine")} / No ¥ or EXP reward");
            });
        });
        DrawPveParty(compact: true);
        DrawPveDefeatNotice(trainer.Party);
        if (start)
        {
            var ids = trainer.Party.OrderBy(pokemon => pokemon.PartySlot).Select(pokemon => pokemon.Id).ToArray();
            Run(async () =>
            {
                await InSession(StartBattle(trial.Id, "standard", null, ids));
                refreshState.Trainer();
            }, "Starting special trial...");
        }
    }
}
