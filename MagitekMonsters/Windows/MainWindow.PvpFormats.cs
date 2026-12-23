using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using MagitekMonsters.Models;
using MagitekMonsters.Services;

namespace MagitekMonsters.Windows;

public sealed partial class MainWindow
{
    private string selectedPvpFormat = string.Empty;
    private string previewBattleId = string.Empty;
    private readonly List<int> previewOrder = [];
    private List<BattleSidePokemonDto> previewRoster = [];
    private int previewChosenCount;
    private (string Id, int Turn, string? Active) modifierRequest;
    private string battleModifier = string.Empty;
    private string pvpTeamError = string.Empty;

    private PvpFormatDto? DrawPvpFormats(PvpSeasonDto season)
    {
        var selected = DrawFormatChoices(season.Formats, ref selectedPvpFormat);
        if (!season.FormatsAvailable) OnlineText("The server couldn't load this season's rules. Matchmaking is unavailable.", PokemonRed);
        return selected;
    }

    private void DrawOnlinePreview(BattleSnapshotDto current)
    {
        var scale = CompanionScale;
        ImGui.PushStyleVar(ImGuiStyleVar.WindowPadding, new Vector2(8, 7) * scale);
        ImGui.PushStyleVar(ImGuiStyleVar.ItemSpacing, new Vector2(6, 4) * scale);
        ImGui.BeginChild("OnlinePreviewHeader", new Vector2(0, 48 * scale), false, FixedBattlePanel);
        DrawBattleConsoleHeader(current, true, teamPreview: true); DrawBattleConsolePopups(current);
        ImGui.EndChild();
        if (previewBattleId != current.Id) { previewRoster = []; previewChosenCount = 0; }
        if (current.Request?.Side?.Pokemon is { } requestedRoster)
        { previewRoster = requestedRoster; previewChosenCount = current.Request.MaxChosenTeamSize ?? requestedRoster.Count; }
        var roster = previewRoster;
        var count = Math.Clamp(previewChosenCount, 0, roster.Count);
        var waiting = current.Request is null || current.Request.Wait == true;
        var retry = BattleActionRetryNotice(current);
        var blocked = busy || retry is not null;
        PvpPresentation.PrepareOrder(previewOrder, roster.Count, count, previewBattleId != current.Id);
        previewBattleId = current.Id;
        ImGui.TextWrapped(retry ?? (waiting ? "Team submitted. Waiting for your opponent to confirm." : count == roster.Count ? "Choose your lead and battle order. All registered Pokémon will battle."
            : $"Choose {count} from your registered roster. {(current.GameType == "doubles" ? "The first two lead together." : "Your first pick leads.")}"));
        var layout = PvpPresentation.Lobby(ImGui.GetContentRegionAvail().X, Math.Max(1, ImGui.GetContentRegionAvail().Y - 72 * scale), scale);
        ImGui.BeginChild("OnlinePreviewOpponent", new Vector2(layout.SetupWidth, layout.SetupHeight), true);
        var stadium = !layout.SideBySide && layout.SetupWidth >= 620 * scale;
        DrawOnlineOpponentRoster(current, stadium);
        ImGui.EndChild();
        if (layout.SideBySide) ImGui.SameLine(0, layout.Gap); else ImGui.Spacing();
        ImGui.BeginChild("OnlinePreviewOrder", new Vector2(layout.TeamWidth, layout.TeamHeight), true);
        ImGui.BeginDisabled(busy || waiting);
        DrawPvpPreview(current, stadium);
        ImGui.EndDisabled(); ImGui.EndChild();
        var lead = previewOrder.Count > 0 ? CleanIdent(roster[previewOrder[0] - 1].Ident) : "Choose a lead";
        DrawClippedText(count == 0 && waiting ? "Team order submitted" : $"{previewOrder.Count}/{count} ready / Lead: {lead}", ImGui.GetContentRegionAvail().X, PokemonYellow);
        var button = Math.Max(1, ImGui.GetContentRegionAvail().X - 130 * scale);
        var edit = waiting && CanEditPvpChoice(current);
        ImGui.BeginDisabled(blocked || (!edit && (waiting || previewOrder.Count != count || count == 0)));
        if (DrawAccentButton(edit ? "Change team order" : "Confirm team and order", new Vector2(button, 34 * scale), edit ? CompanionAccent : PokemonGreen))
        {
            var choice = edit ? "undo" : "team " + string.Concat(previewOrder);
            Run(() => ChoosePvpBattle(choice), edit ? "Reopening team selection..." : "Confirming battle team...");
        }
        ImGui.EndDisabled(); ImGui.SameLine();
        ImGui.BeginDisabled(blocked);
        if (DrawAccentButton("Forfeit", new Vector2(-1, 34 * scale), PokemonRed)) ImGui.OpenPopup("Confirm online forfeit");
        ImGui.EndDisabled();
        if (BeginConfirmationModal("Confirm online forfeit"))
        {
            ImGui.TextWrapped("Forfeit this match?");
            DrawOnlineForfeitNotice();
            if (DrawConfirmationActions("Confirm forfeit", PokemonRed, blocked)) { ImGui.CloseCurrentPopup(); Run(() => ChoosePvpBattle("forfeit"), "Forfeiting match..."); }
            EndConfirmationModal();
        }
        ImGui.PopStyleVar(2);
    }

    private bool CanEditPvpChoice(BattleSnapshotDto current) =>
        current is { Status: "active", CanUndoChoice: true, Request: null, Revision: > 0 }
        && DateTimeOffset.TryParse(current.ChoiceDeadline, out var deadline) && deadline > ServerNow;

    private sealed record PreviewMember(string Name, bool Shiny, string Gender, string Details);
    private (string Id, List<string> Log, int Count, int? Revision) opponentPreviewSource;
    private PreviewMember[] opponentPreview = [];

    private PreviewMember[] OpponentPreview(BattleSnapshotDto current)
    {
        var source = (current.Id, current.Log, current.Log.Count, current.Revision);
        if (source == opponentPreviewSource) return opponentPreview;
        const string prefix = "|poke|p2|";
        var team = new List<PreviewMember>(6);
        foreach (var line in current.Log)
        {
            if (!line.StartsWith(prefix, StringComparison.Ordinal)) continue;
            var end = line.IndexOf('|', prefix.Length);
            var details = line[prefix.Length..(end < 0 ? line.Length : end)];
            var comma = details.IndexOf(',');
            var name = comma < 0 ? details : details[..comma];
            if (name.Length > 0) team.Add(new(name, details.Contains(", shiny", StringComparison.Ordinal), GenderFromDetails(details), details));
        }
        opponentPreviewSource = source;
        return opponentPreview = team.ToArray();
    }

    private void DrawOnlineOpponentRoster(BattleSnapshotDto current, bool stadium)
    {
        var roster = OpponentPreview(current);
        if (stadium && roster.Length > 0)
        {
            DrawOpponentStage(roster);
            return;
        }
        ImGui.TextColored(PokemonOrange, "OPPONENT'S TEAM");
        if (roster.Length == 0) { ImGui.TextWrapped("Waiting for opponent preview..."); return; }
        var scale = CompanionScale;
        var columns = ImGui.GetContentRegionAvail().X >= 210 * scale ? 2 : 1;
        if (!ImGui.BeginTable("OnlineOpponentRoster", columns, ImGuiTableFlags.SizingStretchSame)) return;
        foreach (var details in roster)
        {
            ImGui.TableNextColumn();
            var name = details.Name;
            var width = ImGui.GetContentRegionAvail().X;
            var size = Math.Min(58 * scale, width);
            ImGui.SetCursorPosX(ImGui.GetCursorPosX() + Math.Max(0, (width - size) / 2));
            DrawPokemonIcon(name, details.Shiny, new Vector2(size), details.Gender);
            DrawClippedText(name, width, CompanionMuted);
            var types = SpeciesDisplayCatalog.Get(name)?.Types ?? [];
            DrawTypeBadges(types, width);
            ImGui.Spacing();
        }
        ImGui.EndTable();
    }

    private void DrawOpponentStage(PreviewMember[] roster)
    {
        var min = ImGui.GetCursorScreenPos();
        var size = ImGui.GetContentRegionAvail();
        var max = min + size;
        var line = ImGui.GetTextLineHeight();
        var scale = CompanionScale;
        var draw = ImGui.GetWindowDrawList();
        ImGui.Dummy(size);
        draw.PushClipRect(min, max, true);
        DrawStadiumImage(min, max, .18f, .85f);
        var shade = ImGui.GetColorU32(new Vector4(.045f, .066f, .13f, .9f));
        draw.AddRectFilledMultiColor(min, new(max.X, min.Y + size.Y * .4f), shade, shade, 0, 0);
        var nameY = max.Y - line - 28 * scale;
        draw.AddRectFilledMultiColor(new(min.X, nameY - 16 * scale), new(max.X, nameY), 0, 0, shade, shade);
        draw.AddRectFilled(new(min.X, nameY), max, shade);
        LobbyLabel(min + new Vector2(12, 8) * scale, size.X - 24 * scale, $"Opponent's team    /    {roster.Length} Pokémon", Vector4.One);
        var width = Math.Min(160 * scale, size.X / roster.Length);
        var start = min.X + (size.X - width * roster.Length) / 2;
        for (var index = 0; index < roster.Length; index++)
        {
            var details = roster[index];
            var species = details.Name;
            var x = start + width * (index + .5f);
            var side = Math.Min(width * .86f, nameY - min.Y - line - 32 * scale);
            DrawStadiumFighter(species, new(x, nameY - 12 * scale), side, details.Shiny, details.Gender);
            var textWidth = Math.Min(width - 6 * scale, ImGui.CalcTextSize(species).X);
            LobbyLabel(new(x - textWidth / 2, nameY + 2 * scale), textWidth, species, Vector4.One);
            var types = SpeciesDisplayCatalog.Get(species)?.Types ?? [];
            for (var i = 0; i < types.Length; i++)
                DrawInlineType(types[i], new(x + (i - types.Length / 2f) * 36 * scale + 2 * scale, nameY + line + 6 * scale), 32 * scale, Vector4.One);
            if (ImGui.IsMouseHoveringRect(new(x - width / 2, min.Y), new(x + width / 2, max.Y)))
                ImGui.SetTooltip(details.Details);
        }
        draw.PopClipRect();
    }

    private void DrawPvpPreview(BattleSnapshotDto current, bool stadium)
    {
        var roster = previewRoster;
        var count = Math.Clamp(previewChosenCount, 0, roster.Count);
        var all = count == roster.Count;
        if (stadium)
        {
            ImGui.AlignTextToFramePadding();
            ImGui.TextColored(CompanionAccent, all ? "Choose your lead" : $"Choose {count} in battle order");
            ImGui.SameLine();
        }
        else
        {
            ImGui.TextColored(CompanionAccent, $"YOUR TEAM / {previewOrder.Count} of {count} ready");
            ImGui.TextWrapped(all ? "Make lead puts that Pokémon first. Earlier/Later sets the rest." : "Pick in battle order. Remove a pick to choose a different Pokémon.");
        }
        if (DrawAccentSmallButton(all ? "Reset order" : "Clear picks", CompanionMuted))
        { previewOrder.Clear(); if (all) previewOrder.AddRange(Enumerable.Range(1, roster.Count)); }
        var orderedSlots = previewOrder.Concat(Enumerable.Range(1, roster.Count).Where(slot => !previewOrder.Contains(slot))).ToArray();
        var scale = CompanionScale;
        var width = ImGui.GetContentRegionAvail().X;
        var columns = width >= 420 * scale ? 3 : width >= 280 * scale ? 2 : 1;
        var cardHeight = Math.Clamp(ImGui.GetContentRegionAvail().Y / 2 - 35 * scale, 68 * scale, 116 * scale);
        if (!ImGui.BeginTable("ConsoleTeamOrder", columns, ImGuiTableFlags.SizingStretchSame)) return;
        foreach (var slot in orderedSlots)
        {
            ImGui.TableNextColumn(); ImGui.PushID(slot);
            var pokemon = roster[slot - 1]; var order = previewOrder.IndexOf(slot); var selected = order >= 0;
            var role = !selected ? "NOT PICKED" : order < (current.GameType == "doubles" ? 2 : 1) ? $"{order + 1}. LEAD" : $"{order + 1}. RESERVE";
            if (stadium)
            {
                var leading = selected && order < (current.GameType == "doubles" ? 2 : 1);
                var species = pokemon.Details.Split(',')[0];
                var canPick = selected || previewOrder.Count < count;
                var clicked = DrawPveCardSurface("TeamOrder", cardHeight, all ? leading : selected, out var min, out var max, out var after, canPick);
                var size = Math.Min((max.X - min.X) * .32f, cardHeight - 10 * scale);
                DrawPokemonImageAt(species, pokemon.Details.Contains(", shiny", StringComparison.Ordinal), min + new Vector2(6 * scale, (cardHeight - size) / 2), new(size), GenderFromDetails(pokemon.Details));
                var text = min + new Vector2(size + 14 * scale, (cardHeight - 3 * ImGui.GetTextLineHeight() - 7 * scale) / 2);
                var space = max.X - text.X - 6 * scale;
                var name = CleanIdent(pokemon.Ident);
                LobbyLabel(text, space, role, leading ? CommandGold : CompanionMuted);
                text.Y += ImGui.GetTextLineHeight() + 3 * scale;
                LobbyLabel(text, space, name, Vector4.One);
                if (ImGui.IsItemHovered()) ImGui.SetTooltip($"{name} / {species}\n{(pokemon.Item.Length == 0 ? "No held item" : pokemon.Item)}");
                text.Y += ImGui.GetTextLineHeight() + 4 * scale;
                ImGui.SetCursorScreenPos(text);
                var used = DrawTypeBadges(SpeciesDisplayCatalog.Get(species)?.Types ?? [], space);
                if (pokemon.Item.Length > 0 && space - used >= 22 * scale)
                    EmeraldUi.Draw("item/" + pokemon.Item, new(max.X - 25 * scale, text.Y), new(18 * scale));
                ImGui.SetCursorScreenPos(after);
                if (clicked) PvpPresentation.Pick(previewOrder, slot, roster.Count, count);
            }
            else
            {
                ImGui.PushStyleColor(ImGuiCol.ChildBg, selected ? new Vector4(0.13f, 0.18f, 0.25f, 1) : CompanionSurface);
                ImGui.BeginChild("TeamOrderCard", new Vector2(0, Math.Max(132 * scale, 5 * ImGui.GetTextLineHeight() + 44 * scale)), true, FixedBattlePanel);
                DrawClippedText(role, ImGui.GetContentRegionAvail().X, selected ? PokemonYellow : CompanionMuted);
                DrawPokemonIcon(pokemon.Details.Split(',')[0], pokemon.Details.Contains(", shiny", StringComparison.Ordinal), new Vector2(34 * scale), GenderFromDetails(pokemon.Details));
                DrawHeldMark(pokemon.Item, ImGui.GetItemRectMin(), new(34 * scale));
                ImGui.SameLine(); ImGui.BeginGroup();
                DrawClippedText(CleanIdent(pokemon.Ident), Math.Max(1, ImGui.GetContentRegionAvail().X), CompanionAccent);
                var types = SpeciesDisplayCatalog.Get(pokemon.Details.Split(',')[0])?.Types ?? [];
                DrawTypeBadges(types);
                ImGui.EndGroup();
                ImGui.BeginDisabled(!selected && previewOrder.Count >= count);
                if (DrawAccentButton(all ? order == 0 ? "Leading" : "Make lead" : selected ? "Remove pick" : $"Pick #{previewOrder.Count + 1}", new Vector2(-1, 24 * scale), selected ? CompanionAccent : CompanionMuted))
                    PvpPresentation.Pick(previewOrder, slot, roster.Count, count);
                ImGui.EndDisabled();
            }
            var button = Math.Max(1, (ImGui.GetContentRegionAvail().X - 4 * scale) / 2);
            ImGui.BeginDisabled(order <= 0);
            if (DrawAccentButton("Earlier", new Vector2(button, 22 * scale), CompanionAccent)) PvpPresentation.Move(previewOrder, order, -1);
            ImGui.EndDisabled(); ImGui.SameLine(0, 4 * scale);
            ImGui.BeginDisabled(order < 0 || order >= previewOrder.Count - 1);
            if (DrawAccentButton("Later", new Vector2(button, 22 * scale), CompanionMuted)) PvpPresentation.Move(previewOrder, order, 1);
            ImGui.EndDisabled();
            if (!stadium) { ImGui.EndChild(); ImGui.PopStyleColor(); }
            ImGui.PopID();
        }
        ImGui.EndTable();
    }

    private void DrawBattleModifier(BattleSnapshotDto current, BattleActiveDto? active, bool pvp)
    {
        var stamp = (current.Id, current.Turn, current.PlayerActive?.Ident);
        if (modifierRequest != stamp) { modifierRequest = stamp; battleModifier = string.Empty; }
        var width = ImGui.GetContentRegionAvail().X;
        if (!pvp && active is { MaxMoves: not null, CanDynamax: false })
        {
            battleModifier = "dynamax";
            DrawClippedText("Dynamaxed", width, PokemonYellow);
            return;
        }
        battleModifier = DrawModifierButtons(BattleModifiers(active, !pvp), battleModifier, width, "Choose a move");
    }

    private string BattleModifierSuffix(BattleActiveDto? active, int move)
    {
        if (battleModifier == "zmove" && (active?.CanZMove is not { } zMoves || move >= zMoves.Count || zMoves[move] is null)) return string.Empty;
        return battleModifier.Length == 0 ? string.Empty : " " + battleModifier;
    }
}
