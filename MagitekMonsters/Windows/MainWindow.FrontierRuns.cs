using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using MagitekMonsters.Models;

namespace MagitekMonsters.Windows;

public sealed partial class MainWindow
{
    private bool frontierFactory;
    private int frontierBracket;
    private int frontierMode;
    private bool frontierTeamModeChosen;
    private int frontierRentalIndex;
    private readonly HashSet<string> frontierTeamIds = [];
    private readonly List<string> frontierTeamOrder = [];
    private List<PokemonDto>? frontierPartySource;
    private FrontierMemberDto[] frontierParty = [];
    private PokemonDto? frontierOwnedLead;
    private List<FrontierMemberDto>? frontierSavedTeamSource;
    private PokemonDto[] frontierSavedTeam = [];

    private static string FrontierFacilityLabel(bool factory) => factory ? "Battle Factory" : "Battle Tower";
    private static string FrontierBracketLabel(bool standard) => standard ? "Standard" : "Accessible";

    private void DrawFrontierRuns(TrainerSnapshotDto current, FrontierRunDto? saved)
    {
        ImGui.PushStyleVar(ImGuiStyleVar.ItemSpacing, new Vector2(8, 7) * CompanionScale);
        if (saved is not null)
        {
            var drafting = saved.Facility == "factory" && saved.Phase == "draft" && saved.Status != "active";
            DrawFrontierCheckpoint(saved, drafting);
            if (saved.Facility == "factory" && saved.Status != "active") DrawFactory(saved, drafting);
            else
            {
                if (frontierSavedTeamSource != saved.Team)
                {
                    frontierSavedTeamSource = saved.Team;
                    frontierSavedTeam = saved.Team.Select(entry => entry.Pokemon).ToArray();
                }
                DrawFrontierTeam(frontierSavedTeam);
                var active = saved.Status == "active";
                if (FrontierRunActions(active ? "Resume fight" : "Continue Tower run"))
                {
                    if (active) Run(async () => battle = await InSession(plugin.Api.GetBattle(saved.BattleId)), "Restoring the Frontier fight...");
                    else Run(ContinueFrontier, "Starting the next Tower fight...");
                }
            }
            DrawFrontierAbandonPopup();
        }
        else
        {
            DrawFrontierFacilities();
            DrawFrontierSetup(current);
            if (current.FrontierRun is { } last)
                DrawGoalText($"Last run · {FrontierFacilityLabel(last.Facility == "factory")} · {last.Streak:N0} wins · {(last.Status == "abandoned" ? "Ended" : "Lost streak")}", CompanionMuted);
        }
        ImGui.PopStyleVar();
    }

    private void DrawFrontierSetup(TrainerSnapshotDto current)
    {
        var progress = current.Frontier;
        if (!progress.StandardUnlocked) frontierBracket = 0;
        if (!frontierTeamModeChosen) frontierMode = !progress.RentalUnlocked && progress.OwnedUnlocked ? 1 : 0;
        var right = ImGui.GetCursorScreenPos().X + ImGui.GetContentRegionAvail().X;
        ImGui.AlignTextToFramePadding();
        ImGui.TextUnformatted("Difficulty");
        if (PveSegment("Accessible", frontierBracket == 0, right)) frontierBracket = 0;
        ImGui.BeginDisabled(!progress.StandardUnlocked);
        if (PveSegment("Standard", frontierBracket == 1, right)) frontierBracket = 1;
        ImGui.EndDisabled();
        if (!frontierFactory)
        {
            var borrow = ImGui.CalcTextSize("Borrow a team").X + 20 * CompanionScale;
            var party = ImGui.CalcTextSize("Use my party").X + 20 * CompanionScale;
            var width = borrow + party + ImGui.GetStyle().ItemSpacing.X;
            if (right - ImGui.GetItemRectMax().X > width + ImGui.GetStyle().ItemSpacing.X)
                ImGui.SameLine(0, right - width - ImGui.GetItemRectMax().X);
            var paired = ImGui.GetContentRegionAvail().X + 1 >= width;
            if (DrawCompanionSegment("Borrow a team", frontierMode == 0, borrow)) SelectFrontierMode(0);
            if (paired) ImGui.SameLine();
            if (DrawCompanionSegment("Use my party", frontierMode == 1, party)) SelectFrontierMode(1);
        }
        if (!progress.StandardUnlocked) DrawGoalText("Defeat a Champion to unlock Standard.", PokemonYellow);
        ImGui.Separator();

        string? rentalId = null;
        string note;
        var ready = false;
        if ((frontierFactory || frontierMode == 0) && !progress.RentalUnlocked)
            note = "Defeat all five Rookie trainers to unlock rentals.";
        else if (frontierFactory)
        {
            DrawCompanionPanel("FactoryIntro", new Vector2(12) * CompanionScale, () =>
            {
                DrawGoalText("RENTAL DRAFT", CompanionAccent);
                ImGui.TextWrapped("Choose three of six rentals. Your first pick leads.");
                ImGui.TextWrapped("After each win, keep your team or trade one member for a rental from the team you beat.");
            });
            note = "Starting a draft saves your six offers.";
            ready = true;
        }
        else if (frontierMode == 0)
        {
            if (frontierRentals.Count == 0) note = "Loading rental teams...";
            else
            {
                var rental = DrawFrontierRentals();
                var team = FrontierRentalTeam(rental);
                ready = team.Count == 3;
                if (ready) rentalId = rental.Id;
                note = ready ? $"Ready · {team[0].DisplaySpecies} leads" : "This team is unavailable.";
            }
        }
        else if (!progress.OwnedUnlocked)
            note = "Train three party Pokémon to level 50 to use your own team.";
        else
        {
            DrawFrontierPicker(PrepareFrontierParty(current.Party), false);
            ready = frontierTeamOrder.Count == 3;
            note = ready ? $"Ready · {frontierOwnedLead!.DisplaySpecies} leads" : $"Choose {3 - frontierTeamOrder.Count} more Pokémon at Lv. 50 or higher.";
        }

        var bracket = frontierBracket == 0 ? "accessible" : "standard";
        DrawFrontierRules(progress, bracket);
        ImGui.Separator();
        if (CollectionEditRestriction is not null)
            DrawGoalText("Finish your current activity or leave matchmaking before starting a run.", PokemonOrange);
        if (!PveAction(note, frontierFactory ? "Begin rental draft" : "Start Tower run", busy || !ready || CollectionLocked)) return;
        if (frontierFactory) Run(() => BeginFactoryDraft(bracket), "Preparing your six Factory rentals...");
        else
        {
            var mode = frontierMode == 0 ? "rental" : "owned";
            var ownedIds = frontierMode == 1 ? frontierTeamOrder.ToArray() : [];
            Run(() => EnterFrontier(bracket, mode, rentalId ?? string.Empty, ownedIds), "Entering the Battle Tower...");
        }
    }

    private FrontierMemberDto[] PrepareFrontierParty(List<PokemonDto> party)
    {
        if (ReferenceEquals(frontierPartySource, party)) return frontierParty;
        frontierPartySource = party;
        frontierParty = party.OrderBy(p => p.PartySlot).Select(p => new FrontierMemberDto { Id = p.Id, Pokemon = p }).ToArray();
        frontierTeamIds.RemoveWhere(id => !frontierParty.Any(entry => entry.Id == id && entry.Pokemon.Level >= 50));
        RefreshFrontierTeamOrder();
        return frontierParty;
    }

    private void RefreshFrontierTeamOrder()
    {
        frontierTeamOrder.Clear();
        frontierOwnedLead = null;
        foreach (var entry in frontierParty)
        {
            if (!frontierTeamIds.Contains(entry.Id)) continue;
            frontierTeamOrder.Add(entry.Id);
            frontierOwnedLead ??= entry.Pokemon;
        }
    }

    private void SelectFrontierMode(int mode)
    {
        frontierMode = mode;
        frontierTeamModeChosen = true;
        frontierFocus = 0;
    }

    private void DrawFrontierRules(FrontierProgressDto progress, string bracket)
    {
        var standard = bracket == "standard";
        var payout = frontierPayouts.GetValueOrDefault(bracket);
        var difficulty = standard ? "Expert opponents" : "Forgiving opponents";
        var best = standard ? progress.BestStandard : progress.BestAccessible;
        var bp = payout is null ? "" : $" · {payout.Minimum}-{payout.Maximum} BP per win";
        DrawCompanionPanel("FrontierRules", new Vector2(10, 7) * CompanionScale, () =>
        {
            FrontierLine($"{difficulty}{bp}", $"Best {FrontierBracketLabel(standard)} streak · {best:N0}");
            var extra = payout is null ? "" : $" (+{payout.CaptainBonus} BP)";
            var summary = $"Full heal after each win · Boss every 7 fights{extra}";
            var right = ImGui.GetCursorScreenPos().X + ImGui.GetContentRegionAvail().X;
            var toggle = ImGui.CalcTextSize("Run rules").X + ImGui.GetTreeNodeToLabelSpacing();
            DrawGoalText(summary, CompanionMuted);
            if (ImGui.GetItemRectMax().X + toggle + 12 * CompanionScale < right)
                ImGui.SameLine(0, right - toggle - ImGui.GetItemRectMax().X);
            if (!ImGui.TreeNode("Run rules")) return;
            ImGui.TextWrapped("Level 50 singles. Bring three different species with no repeated held items. Restricted Legendaries and Mythicals are excluded.");
            ImGui.TextWrapped("Held items and Mega Evolution work. Bag items are disabled. A loss or draw ends your streak.");
            ImGui.TextWrapped("Rentals stay out of your party, PC and Pokédex.");
            ImGui.TreePop();
        });
    }

    private static void FrontierLine(string label, string detail)
    {
        var pos = ImGui.GetCursorScreenPos();
        var width = ImGui.GetContentRegionAvail().X;
        DrawGoalText(label, CompanionAccent);
        if (ImGui.CalcTextSize(label + detail).X + 12 * CompanionScale <= width)
            DrawGoalRightText(pos + new Vector2(width, 0), detail, CompanionMuted);
        else DrawGoalText(detail, CompanionMuted);
    }

    private bool FrontierRunActions(string action, bool disabled = false)
    {
        ImGui.Separator();
        var scale = CompanionScale;
        var right = ImGui.GetCursorScreenPos().X + ImGui.GetContentRegionAvail().X;
        ImGui.BeginDisabled(busy);
        if (DrawAccentButton("End run", new Vector2(0, 34 * scale), PokemonOrange)) ImGui.OpenPopup("End Frontier run?");
        var width = Math.Max(190 * scale, ImGui.CalcTextSize(action).X + 24 * scale);
        var inline = right - ImGui.GetItemRectMax().X >= width + ImGui.GetStyle().ItemSpacing.X;
        if (inline) ImGui.SameLine(0, right - width - ImGui.GetItemRectMax().X);
        ImGui.BeginDisabled(disabled);
        var clicked = DrawAccentButton(action, new Vector2(inline ? width : -1, 34 * scale), CompanionAccent);
        ImGui.EndDisabled();
        ImGui.EndDisabled();
        return clicked;
    }
}
