using System;
using System.Collections.Concurrent;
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
    private List<LegendaryBossDto> legendaryBosses = [];
    private List<string> legendaryRequiredIds = [];
    private readonly SanctuaryCatalog sanctuaryCatalog = new();
    private string legendarySearch = "", selectedSanctuary = "";
    private int legendaryPage, legendaryAvailability, legendaryCategory;
    private int sanctuaryCaptureIndex;
    private bool sanctuaryPreparation;
    private LegendaryBossDto? pendingLegendaryPermit;
    private readonly ConcurrentDictionary<string, string> legendaryRequests = new();
    private static string SanctuarySpecies(string species) => SpeciesDisplayCatalog.Name(species);
    private static string SanctuaryPermitPrices(int price) => $"{price:N0} RT or {RogueEconomy.PermitPrice(price):N0} RP";

    private void ResetSanctuaries()
    {
        mewKey = default; mewProgress = null;
        sanctuaryCatalog.Clear(); legendarySearch = selectedSanctuary = "";
        legendaryPage = legendaryAvailability = legendaryCategory = sanctuaryCaptureIndex = 0; sanctuaryPreparation = false;
        pendingLegendaryPermit = null; legendaryRequests.Clear();
    }

    private void DrawLegendary()
    {
        if (trainer is null) return;
        if (battle?.Kind == "trainer" && battle.OpponentId.StartsWith("legendary-", StringComparison.Ordinal))
        { sanctuaryPreparation = false; DrawBattleConsole(battle); return; }

        var entries = sanctuaryCatalog.Read(trainer, legendaryBosses);
        if (TakePokedexSource("sanctuary") is { } source && entries.Any(entry => entry.Boss.Id == source.Id))
            FocusSanctuary(source.Id);
        DrawSanctuaryHeading(entries);
        DrawSanctuaryCapture();
        if (entries.Count == 0) { ImGui.TextDisabled("Sanctuary catalog is unavailable."); return; }

        if (sanctuaryPreparation && entries.FirstOrDefault(entry => entry.Boss.Id == selectedSanctuary) is { } selected)
            DrawSanctuaryPreparation(selected);
        else
        {
            sanctuaryPreparation = false;
            DrawSanctuaryBoard();
        }
        DrawLegendaryPermitPopup();
    }

    private void FocusSanctuary(string id)
    {
        legendarySearch = "";
        legendaryAvailability = legendaryCategory = 0;
        selectedSanctuary = id;
        sanctuaryPreparation = false;
    }

    private void DrawSanctuaryHeading(IReadOnlyList<SanctuaryEntry> entries)
    {
        var scale = CompanionScale;
        var width = ImGui.GetContentRegionAvail().X;
        var mew = entries.FirstOrDefault(entry => entry.Boss.Final);
        var title = sanctuaryPreparation ? "Prepare challenge" : "Sanctuaries";
        var permits = $"{entries.Count(entry => !entry.Boss.Final && entry.Owned)} permits";
        var cleared = $"{entries.Count(entry => entry.Cleared)} / {entries.Count} defeated";
        var balance = $"{trainer!.PvpProfile.RankTokens?.Balance ?? 0:N0} RT · {trainer.RoguePoints:N0} RP";
        var spacing = 15 * scale;
        var end = ImGui.GetCursorPosX() + width;
        var controls = ImGui.CalcTextSize(balance).X + ImGui.CalcTextSize(permits).X + ImGui.CalcTextSize(cleared).X
            + (mew is null ? 0 : 68 * scale + spacing) + 2 * spacing + 48 * scale;
        var titleWidth = ImGui.CalcTextSize(title).X * 1.18f;
        ImGui.GetWindowDrawList().AddText(ImGui.GetFont(), 1.18f * ImGui.GetFontSize(),
            ImGui.GetCursorScreenPos() + new Vector2(0, 5 * scale), ImGui.GetColorU32(Vector4.One), title);
        ImGui.Dummy(new Vector2(titleWidth, 30 * scale));
        if (width > controls + titleWidth + spacing)
        {
            ImGui.SameLine();
            ImGui.SetCursorPosX(end - controls);
        }
        Metric(permits, false);
        Metric(cleared, true);
        DrawGoalText(balance, PokemonYellow);
        if (mew is not null)
        {
            if (ImGui.GetItemRectMax().X + 68 * scale + spacing <= ImGui.GetWindowPos().X + end + 1)
            {
                ImGui.SameLine();
                ImGui.SetCursorPosX(end - 68 * scale);
            }
            if (DrawAccentButton("Mew##FinalSanctuary", new Vector2(68, 30) * scale, new Vector4(.82f, .70f, 1, 1)))
                FocusSanctuary(mew.Boss.Id);
            if (ImGui.IsItemHovered()) ImGui.SetTooltip("Final Sanctuary · View Mew's requirements");
        }

        void Metric(string label, bool defeated)
        {
            ImGui.AlignTextToFramePadding();
            var pos = ImGui.GetCursorScreenPos();
            var side = (defeated ? 16 : 24) * scale;
            DrawSanctuaryMark(pos + new Vector2(side / 2, 14 * scale), defeated);
            ImGui.SetCursorPosX(ImGui.GetCursorPosX() + side + 4 * scale);
            ImGui.TextColored(CompanionAccent, label);
            ImGui.SameLine(0, spacing);
        }
        ImGui.Separator();
        ImGui.Spacing();
    }

    private void DrawSanctuaryCapture()
    {
        if (trainer?.ActiveEncounter is not { Status: "active" } encounter || !encounter.HabitatId.StartsWith("legendary-", StringComparison.Ordinal)) return;
        var label = $"{SanctuarySpecies(encounter.Pokemon.Species)} Lv. {encounter.Pokemon.Level}";
        if (!InCaptureBattle(encounter) && DateTimeOffset.TryParse(encounter.ExpiresAt, out var end))
            label += $" · Expires {end.ToLocalTime():g}";
        DrawCompanionPanel("SanctuaryCapture", new Vector2(10, 7) * CompanionScale, () =>
        {
            var width = ImGui.GetContentRegionAvail().X;
            var button = Math.Min(165 * CompanionScale, width);
            var x = ImGui.GetCursorPosX() + width - button;
            ImGui.AlignTextToFramePadding();
            DrawGoalText(label, PokemonGreen);
            if (width > ImGui.CalcTextSize(label).X + button + ImGui.GetStyle().ItemSpacing.X)
            {
                ImGui.SameLine();
                ImGui.SetCursorPosX(x);
            }
            ImGui.BeginDisabled(busy);
            if (DrawAccentButton("Open capture battle", new Vector2(button, 30 * CompanionScale), PokemonGreen))
                OpenSanctuaryCapture(encounter.Id);
            ImGui.EndDisabled();
        });
        ImGui.Spacing();
    }

    private void OpenSanctuaryCapture(string id) => Run(async () =>
        { await InSession(ResumeWildBattle(id)); mainSection = 0; }, "Opening your earned capture encounter...");

    private (object Bosses, object Required, object Trials, object Missing, int Count, object Defeated, int Wins) mewKey;
    private sealed record MewProgress(bool Champion, int Bosses, int Remaining, string BossText, string? First, string TrialTitle, string TrialText, bool TrialsDone);
    private MewProgress? mewProgress;

    private MewProgress GetMewProgress(TrainerSnapshotDto player)
    {
        var ids = player.Legendary.MissingBossIds;
        var defeated = player.PveProgress.DefeatedOpponentIds;
        var key = (legendaryBosses, legendaryRequiredIds, specialTrials, ids, ids.Count, defeated, defeated.Count);
        if (mewProgress is not null && mewKey == key) return mewProgress;
        var missing = ids.ToHashSet(StringComparer.Ordinal);
        var requiredIds = legendaryRequiredIds.ToHashSet(StringComparer.Ordinal);
        var required = legendaryBosses.Where(boss => !boss.Final && requiredIds.Contains(boss.Id)).ToArray();
        var remaining = required.Where(boss => missing.Contains(boss.Id)).ToArray();
        var trials = legendaryRequiredIds.Where(id => id.StartsWith("trial-", StringComparison.Ordinal)).ToArray();
        var remainingTrials = trials.Where(missing.Contains).ToArray();
        var bossText = remaining.Length == 0 ? "Every required Sanctuary boss is defeated."
            : string.Join(", ", remaining.Take(3).Select(boss => SanctuarySpecies(boss.Species))) + (remaining.Length > 3 ? $" and {remaining.Length - 3} more." : ".");
        var trialText = remainingTrials.Length == 0 ? "All required trials are complete."
            : string.Join(", ", remainingTrials.Select(id => specialTrials.FirstOrDefault(trial => trial.Id == id)?.Name ?? id));
        mewKey = key;
        return mewProgress = new(RegionalLeagueProgress.HasChampion(defeated), required.Length, remaining.Length, bossText, remaining.FirstOrDefault()?.Id,
            $"Required Special Trials / {trials.Length - remainingTrials.Length}/{trials.Length}", trialText, remainingTrials.Length == 0);
    }

    private void DrawMewRequirements()
    {
        if (trainer is null) return;
        var progress = GetMewProgress(trainer);
        ImGui.Spacing();
        DrawMewRequirement("Any regional League", progress.Champion, "A Champion victory in one region is enough.");
        var cleared = progress.Bosses - progress.Remaining;
        ImGui.Separator(); DrawGoalText($"Required Sanctuary bosses / {cleared}/{progress.Bosses}", progress.Remaining == 0 ? PokemonGreen : PokemonYellow);
        ImGui.PushStyleColor(ImGuiCol.PlotHistogram, ExpBarBlue);
        ImGui.ProgressBar(progress.Bosses == 0 ? 0 : (float)cleared / progress.Bosses, new Vector2(-1, 4 * CompanionScale), "");
        ImGui.PopStyleColor();
        DrawGoalText(progress.BossText, CompanionMuted);
        if (progress.First is { } first && DrawAccentButton("Browse uncleared bosses", new Vector2(-1, 30 * CompanionScale), CompanionAccent))
        { legendarySearch = ""; legendaryAvailability = 3; legendaryCategory = legendaryPage = 0; selectedSanctuary = first; }
        ImGui.Separator();
        DrawMewRequirement(progress.TrialTitle, progress.TrialsDone, progress.TrialText);
        DrawGoalText("New required bosses can lock Mew's Sanctuary again. Your permits and caught Pokémon stay yours.", CompanionMuted);
    }

    private static void DrawMewRequirement(string label, bool complete, string description)
    { DrawGoalText(label + (complete ? " / Complete" : " / Incomplete"), complete ? PokemonGreen : PokemonYellow); DrawGoalText(description, CompanionMuted); }

    private string? SanctuaryChallengeRestriction(SanctuaryEntry entry)
    {
        if (!entry.Owned) return entry.Boss.Final ? "Complete Mew's current requirements first." : "Unlock this Sanctuary's permanent permit first.";
        if (trainer is null || !RegionalLeagueProgress.HasChampion(trainer.PveProgress.DefeatedOpponentIds)) return "Complete a regional League before challenging Sanctuaries.";
        if (trainer.ActiveEncounter is not null) return "Finish your current capture encounter first.";
        if (CollectionLocked) return "Finish your battle, run, raid or matchmaking first.";
        if (trainer.Party.Count == 0) return "Add Pokémon to your party first.";
        if (entry.Doubles && trainer.Party.Count(pokemon => pokemon.Vitals?.Hp != 0) < 2)
            return "Bring at least two Pokémon that haven't fainted.";
        return trainer.Party.All(pokemon => pokemon.Vitals?.Hp == 0) ? "Heal your party at the Pokémon Center first." : null;
    }

    private void DrawSanctuaryAction(SanctuaryEntry entry)
    {
        var scale = CompanionScale;
        var boss = entry.Boss;
        var locked = !entry.Owned && !boss.Final;
        var reason = locked ? null : SanctuaryChallengeRestriction(entry);
        var status = entry.Cleared ? entry.Caught ? "Defeated · Caught" : "Defeated · Not caught" : "Not yet defeated";
        var label = locked ? "Unlock permit" : "Prepare challenge  >";
        var width = ImGui.GetContentRegionAvail().X;
        var button = Math.Min(width, Math.Max(182 * scale, ImGui.CalcTextSize(label).X + 24 * scale));
        var x = ImGui.GetCursorPosX() + width - button;
        ImGui.Separator();
        var note = reason ?? (locked ? "Permanent permit" : status);
        ImGui.AlignTextToFramePadding();
        DrawGoalText(note, reason is null ? CompanionMuted : PokemonOrange);
        if (width > ImGui.CalcTextSize(note).X + button + ImGui.GetStyle().ItemSpacing.X)
        {
            ImGui.SameLine();
            ImGui.SetCursorPosX(x);
        }
        ImGui.BeginDisabled(busy || reason is not null);
        if (DrawAccentButton(label, new Vector2(button, 36 * scale), locked ? PokemonYellow : CompanionAccent))
        {
            if (locked) pendingLegendaryPermit = boss;
            else { sanctuaryCaptureIndex = 0; sanctuaryPreparation = true; }
        }
        ImGui.EndDisabled();
    }

    private void DrawLegendaryPermitPopup()
    {
        if (pendingLegendaryPermit is not null && !ImGui.IsPopupOpen("Buy permanent permit?")) ImGui.OpenPopup("Buy permanent permit?");
        if (!BeginConfirmationModal("Buy permanent permit?")) return;
        if (pendingLegendaryPermit is { } boss)
        {
            var balance = trainer?.PvpProfile.RankTokens?.Balance ?? 0;
            var owned = trainer?.Legendary.Permits.Contains(boss.Id) == true;
            var name = SanctuaryCatalog.Name(boss);
            ImGui.TextWrapped($"Unlock the Sanctuary for {name}. Each capture attempt requires a new victory.");
            var blocked = busy || owned || boss.Final || trainer is null;
            DrawPayment("Rank Tokens", "rt", balance, boss.Price, PokemonYellow);
            DrawPayment("Rogue Points", "rp", trainer?.RoguePoints ?? 0, RogueEconomy.PermitPrice(boss.Price),
                WalletAccent(WalletCurrency.RoguePoints));
            ImGui.Spacing();
            if (DrawAccentButton("Cancel", Vector2.Zero, CompanionMuted))
            {
                pendingLegendaryPermit = null;
                ImGui.CloseCurrentPopup();
            }

            void DrawPayment(string name, string currency, long available, int price, Vector4 accent)
            {
                var abbreviation = currency.ToUpperInvariant();
                DrawGoalText($"{name} · {available:N0} {abbreviation} available", accent);
                ImGui.BeginDisabled(blocked || available < price);
                if (DrawAccentButton($"Pay {price:N0} {abbreviation}", new Vector2(-1, 34 * CompanionScale), accent))
                    BuyPermit(currency);
                ImGui.EndDisabled();
            }

            void BuyPermit(string currency)
            {
                var key = boss.Id + "/" + currency;
                var request = legendaryRequests.GetOrAdd(key, _ => Guid.NewGuid().ToString());
                pendingLegendaryPermit = null;
                ImGui.CloseCurrentPopup();
                Run(async () =>
                {
                    trainer = await InSession(plugin.Api.BuyLegendaryPermit(request, boss.Id, currency == "rp" ? currency : null));
                    legendaryRequests.TryRemove(key, out _);
                    if (rogueState is not null) rogueState.Points = trainer.RoguePoints;
                    if (legendaryAvailability == 2 && selectedSanctuary == boss.Id) FocusSanctuary(boss.Id);
                    SetStatus("Permanent sanctuary permit unlocked.");
                }, "Purchasing the permanent permit...");
            }
        }
        EndConfirmationModal();
    }
}
