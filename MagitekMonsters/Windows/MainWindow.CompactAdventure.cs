using System;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Windowing;
using MagitekMonsters.Models;
using MagitekMonsters.Services;

namespace MagitekMonsters.Windows;

public sealed partial class MainWindow
{
    private readonly CompactAdventureWindow compactAdventureWindow;
    private bool resumeCompactAdventure;
    private bool CompactAdventureOpen => compactAdventureWindow?.IsOpen == true;
    private bool CompanionOpen => IsOpen || CompactAdventureOpen;
    private bool AdventureOpen => mainSection == 0 && CompanionOpen;

    internal Window CompactAdventure => compactAdventureWindow;

    internal void ToggleCompanion()
    {
        resumeCompactAdventure = false;
        if (CompactAdventureOpen) compactAdventureWindow.IsOpen = false;
        else Toggle();
    }

    private void OpenCompactAdventure()
    {
        if (compactAdventureWindow is null) return;
        resumeCompactAdventure = false;
        IsOpen = false;
        compactAdventureWindow.IsOpen = true;
        compactAdventureWindow.BringToFront();
    }

    private void OpenFullAdventure(int section = 0)
    {
        compactAdventureWindow.IsOpen = false;
        resumeCompactAdventure = false;
        showHabitatJournal = false;
        mainSection = section;
        IsOpen = true;
        BringToFront();
    }

    private void ObserveCompactAdventure()
    {
        if (resumeCompactAdventure && (!IsOpen || mainSection != 0)) resumeCompactAdventure = false;
        if (!CompactAdventureOpen) return;
        if (IsOpen) { compactAdventureWindow.IsOpen = false; return; }
        if (plugin.Api.Update.Required || trainer is not { StarterChosen: true }) { OpenFullAdventure(); return; }
        if (battle is { Kind: "wild" } current ? !CanUseCompactBattle(current)
            : trainer.ActiveEncounter is { Status: "active" } encounter && !CanResumeCompactEncounter(encounter))
        {
            OpenFullAdventure();
            resumeCompactAdventure = true;
        }
    }

    private static bool CanResumeCompactEncounter(EncounterDto encounter) =>
        encounter.TerritoryId > 0 && !IsEventEncounter(encounter)
        && !encounter.HabitatId.StartsWith("legendary-", StringComparison.Ordinal);

    private bool CanUseCompactBattle(BattleSnapshotDto current) =>
        current is { Kind: "wild", GameType: not "doubles" } && BattleResultDestination(current).Section is null;

    private void ExpandCompactAdventure()
    {
        var returnToCompact = battle is { } current && CanUseCompactBattle(current)
            || trainer?.ActiveEncounter is { Status: "active" } encounter && CanResumeCompactEncounter(encounter);
        OpenFullAdventure();
        resumeCompactAdventure = returnToCompact;
    }

    private void ResumeCompactAdventure()
    {
        if (!resumeCompactAdventure) return;
        resumeCompactAdventure = false;
        if (!IsOpen || mainSection != 0 || trainer is not { ActiveEncounter: null }) return;
        OpenCompactAdventure();
    }

    private void DrawCompactAdventure()
    {
        if (trainer is null) return;
        var scale = CompanionScale;
        var territory = adventureTerritory;
        var current = loadedTerritory == territory && territory != 0 ? habitat : null;
        var gap = ImGui.GetStyle().ItemSpacing.X;
        var fullWidth = PartyButtonWidth("Full view") + 6 * scale;
        var compactBattle = battle is { } active && CanUseCompactBattle(active) ? active : null;
        var title = compactBattle is null ? current?.Name ?? (territory == 0 ? "Adventure" : CurrentTerritoryContext(territory).LocalizedName)
            : compactBattle.Status == "active" ? $"Wild encounter · Turn {compactBattle.Turn}" : "Battle results";
        DrawClippedText(title,
            ImGui.GetContentRegionAvail().X - fullWidth - gap, CompanionAccent);
        ImGui.SameLine();
        if (DrawAccentButton("Full view", new Vector2(fullWidth, 25 * scale), CompanionMuted)) { ExpandCompactAdventure(); return; }

        if (statusIsError)
        {
            ImGui.PushStyleColor(ImGuiCol.Text, PokemonRed);
            ImGui.TextWrapped(status);
            ImGui.PopStyleColor();
        }
        if (compactBattle is not null) { DrawCompactBattle(compactBattle); return; }
        if (trainer.ActiveEncounter is { Status: "active" } encounter && CanResumeCompactEncounter(encounter))
        {
            DrawEncounter(encounter);
            return;
        }
        if (adventureOffer is null && DrawCompactFieldReports(territory)) return;
        var action = new Vector2(-1, 31 * scale);
        if (territory == 0) { ImGui.TextDisabled("Enter an area to search for Pokémon."); return; }
        if (!PartyReady)
        {
            var empty = trainer.Party.Count == 0;
            ImGui.TextColored(CenterAccent, empty ? "Your party is empty." : "Your party has fainted.");
            if (DrawAccentButton(empty ? "Open PC Storage" : "Pokémon Center", action, CenterAccent)) OpenFullAdventure(empty ? 2 : 1);
            return;
        }
        var context = CurrentTerritoryContext(territory);
        if (current is null)
        {
            ImGui.BeginDisabled(busy || evolutionHabitatBusy);
            if (DrawAccentButton(evolutionHabitatBusy ? "Surveying..." : "Survey current area", action, CompanionAccent))
                Run(() => LoadHabitat(territory, context), $"Surveying {context.LocalizedName}...");
            ImGui.EndDisabled();
            return;
        }

        UpdateAdventureConditions(current, territory);
        if (adventureOffer is { } offer) { DrawCompactEncounter(offer, current); return; }

        var target = AdventureTarget;
        if (ManualSearch)
        {
            if (busy) DrawClippedText(status, ImGui.GetContentRegionAvail().X, CompanionMuted);
            DrawManualAdventureSearch(territory, context, target, action);
        }
        else
        {
            var walking = CanWalk(territory);
            var walkingStatus = DateTimeOffset.UtcNow < walkSearchRetryAt ? "Waiting for the server"
                : busy ? status : walking ? "Walking active" : "Walking paused";
            DrawClippedText(walkingStatus, ImGui.GetContentRegionAvail().X, walking ? PokemonGreen : CompanionMuted);
        }
        if (target is not null) DrawClippedText($"Tracking {SpeciesDisplayCatalog.Name(target)}", ImGui.GetContentRegionAvail().X, CompanionMuted);
        else if (tracking) ImGui.TextDisabled("Choose a target in full view.");
        else if (current.Species.Count == 0) ImGui.TextDisabled("No wild Pokémon in this area.");
        if (!ManualSearch) CheckWalking(territory, context);
    }

    private bool DrawCompactFieldReports(uint territory)
    {
        if (fieldReports is null) return false;
        var now = FieldNow;
        var size = new Vector2(-1, 27 * CompanionScale);
        var textWidth = ImGui.GetContentRegionAvail().X - ImGui.GetStyle().FramePadding.X * 2 - 1;
        foreach (var report in fieldReports.Reports)
        {
            if (report.EndsAt <= now) continue;
            var title = ReportTitle(report.Rare);
            var here = report.TerritoryId == territory;
            var location = here ? "Here" : report.TerritoryName;
            var time = ReportTime(report, now) + " left";
            var label = $"{title} · {location} · {time}";
            if (!here && ImGui.CalcTextSize(label).X > textWidth) label = $"{title} · {location}";
            if (ImGui.CalcTextSize(label).X > textWidth) label = $"{title} · {time}";
            if (ImGui.CalcTextSize(label).X > textWidth) label = title;
            if (DrawAccentButton(label + "###" + title, size, ReportAccent(report.Rare)))
            {
                OpenFullAdventure();
                return true;
            }
            if (ImGui.IsItemHovered())
                ImGui.SetTooltip($"{ReportName(report)} · {report.TerritoryName} · {time}\nOpen the Adventure board.");
        }
        return false;
    }

    private void DrawCompactEncounter(EncounterDto offer, HabitatDto current)
    {
        var scale = CompanionScale;
        var pokemon = offer.Pokemon;
        ImGui.Separator();
        DrawPokemonImage(pokemon.Appearance, false, new Vector2(48 * scale), pokemon.Gender);
        ImGui.SameLine();
        ImGui.BeginGroup();
        DrawClippedText($"Wild {SpeciesDisplayCatalog.Name(pokemon.DisplaySpecies)}", ImGui.GetContentRegionAvail().X, CompanionAccent);
        ImGui.TextUnformatted($"Lv. {pokemon.Level}");
        var types = (SpeciesDisplayCatalog.Get(pokemon.DisplaySpecies) ?? SpeciesDisplayCatalog.Get(pokemon.Species))?.Types ?? [];
        if (types.Length > 0)
        {
            ImGui.SameLine();
            DrawTypeBadges(types, Math.Max(1, ImGui.GetContentRegionAvail().X - 20 * scale));
        }
        ImGui.SameLine();
        var (caught, newForm) = WildRegistration(pokemon.DisplaySpecies, current);
        DrawAdventureBall(ImGui.GetCursorScreenPos(), caught, newForm ? $"{pokemon.Species} is registered. This form is new." : null);
        ImGui.Dummy(new Vector2(16 * scale));
        ImGui.EndGroup();
        var width = ImGui.GetContentRegionAvail().X - ImGui.GetStyle().ItemSpacing.X;
        ImGui.BeginDisabled(CollectionLocked);
        if (DrawAccentButton("Battle", new Vector2(width * .65f, 33 * scale), CompanionAccent))
            Run(() => RespondToOffer(offer, false), "Starting wild battle...");
        ImGui.EndDisabled();
        ImGui.SameLine();
        ImGui.BeginDisabled(busy);
        if (DrawAccentButton("Ignore", new Vector2(-1, 33 * scale), CompanionMuted))
            Run(() => RespondToOffer(offer, true), "Continuing exploration...");
        ImGui.EndDisabled();
        if (!ManualSearch) ImGui.TextDisabled("Keep moving to pass by.");
    }

    private sealed class CompactAdventureWindow : Window
    {
        private readonly MainWindow owner;

        public CompactAdventureWindow(MainWindow owner)
            : base("Magitek Monsters · Adventure###MagitekMonstersCompactWalking", ImGuiWindowFlags.AlwaysAutoResize | ImGuiWindowFlags.NoCollapse)
        {
            this.owner = owner;
            SizeConstraints = new WindowSizeConstraints { MinimumSize = new Vector2(350, 0), MaximumSize = new Vector2(350, float.MaxValue) };
        }

        public override void PreDraw() => PushPokemonTheme();
        public override void Draw() => owner.DrawCompactAdventure();
        public override void PostDraw() => PopPokemonTheme();
    }
}
