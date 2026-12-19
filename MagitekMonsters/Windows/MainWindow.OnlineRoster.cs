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
    private bool requestOnlineRosterPicker;
    private bool onlineRosterFriendly;
    private PvpFormatDto? onlineRosterFormat;
    private int onlineRosterSource;
    private int onlineRosterBox;
    private int onlineRosterPage;
    private string onlineRosterSearch = string.Empty;
    private string? onlineReplacementId;

    private void OpenOnlineRosterPicker(PvpFormatDto format, string? replacement = null)
    {
        onlineReplacementId = replacement;
        onlineSavedTeams = false;
        onlineRosterFriendly = onlineView == 2;
        onlineRosterFormat = format;
        onlineRosterSource = 0; onlineRosterBox = 0; onlineRosterPage = 0; onlineRosterSearch = string.Empty;
        requestOnlineRosterPicker = true;
    }

    private bool ReplaceOnlineMember(HashSet<string> ids, PokemonDto pokemon)
    {
        if (CollectionLocked || onlineReplacementId is null || ids.Contains(pokemon.Id) || !ids.Contains(onlineReplacementId)) return false;
        var order = SelectedOnlinePokemon(ids).Select(entry => entry.Id == onlineReplacementId ? pokemon.Id : entry.Id).ToArray();
        SetOnlineLineup(ids, order);
        onlineReplacementId = null;
        return true;
    }

    private void DrawOnlineRosterPicker()
    {
        if (requestOnlineRosterPicker) { ImGui.OpenPopup("Choose battle Pokémon"); requestOnlineRosterPicker = false; }
        if (!ImGui.IsPopupOpen("Choose battle Pokémon") || onlineRosterFormat is not { } format || trainer is null) return;
        var scale = CompanionScale; var work = ImGui.GetMainViewport().WorkSize;
        ImGui.SetNextWindowSize(new Vector2(Math.Min(780 * scale, work.X * 0.9f), Math.Min(640 * scale, work.Y * 0.9f)), ImGuiCond.Appearing);
        var open = true;
        if (!BeginCenteredModal("Choose battle Pokémon", ref open, ImGuiWindowFlags.None)) return;
        var owned = OnlineOwnedPokemon(); var ids = onlineRosterFriendly ? friendlyTeamIds : pvpTeamIds;
        SynchronizeOnlineRoster(ids, owned, format.MaxTeamSize);
        var target = onlineReplacementId is null ? null : SelectedOnlinePokemon(ids).FirstOrDefault(p => p.Id == onlineReplacementId);
        if (target is null) onlineReplacementId = null;
        var replacing = target is not null;
        ImGui.TextColored(CompanionAccent, $"REGISTERED TEAM / {ids.Count} of {format.MaxTeamSize}");
        ImGui.BeginDisabled(CollectionLocked);
        if (target is not null)
        {
            var name = target.Nickname.Length > 0 ? target.Nickname : target.DisplaySpecies;
            ImGui.TextWrapped($"Choose a replacement for {name}. Your party and PC stay unchanged.");
            if (DrawAccentButton("Remove from lineup", Vector2.Zero, PokemonOrange))
            {
                ids.Remove(target.Id);
                pvpTeamError = "";
                onlineReplacementId = null;
                ImGui.CloseCurrentPopup();
            }
        }
        else
        {
            ImGui.TextWrapped("Choose Pokémon from your party or PC. This only changes your online lineup.");
            if (DrawAccentButton("Use party", Vector2.Zero, CompanionAccent))
            {
                ClearOnlineRoster(ids);
                AddOnlineParty(owned, ids, format.MaxTeamSize);
            }
            ImGui.SameLine();
            if (DrawAccentButton("Clear team", Vector2.Zero, PokemonOrange)) ClearOnlineRoster(ids);
        }
        if (!replacing && ids.Count > 0 && ImGui.BeginTable("OnlineRegisteredNames", ImGui.GetContentRegionAvail().X >= 540 * scale ? 3 : 2, ImGuiTableFlags.SizingStretchSame))
        {
            foreach (var pokemon in SelectedOnlinePokemon(ids))
            {
                ImGui.TableNextColumn();
                var name = pokemon.Nickname.Length > 0 ? pokemon.Nickname : pokemon.DisplaySpecies;
                if (DrawAccentButton($"Remove {name}##RemoveRoster{pokemon.Id}", new Vector2(-1, 26 * scale), PokemonOrange)) { ids.Remove(pokemon.Id); pvpTeamError = string.Empty; }
                if (ImGui.IsItemHovered()) ImGui.SetTooltip($"{pokemon.DisplaySpecies} / {PvpRoster.Location(pokemon)}");
            }
            ImGui.EndTable();
        }
        ImGui.EndDisabled();
        ImGui.Spacing();
        ImGui.SetNextItemWidth(Math.Min(240 * scale, Math.Max(1, ImGui.GetContentRegionAvail().X * 0.5f)));
        string[] sources = ["Party + PC Storage", "Party only", "PC Storage only"];
        onlineRosterSource = Math.Clamp(onlineRosterSource, 0, sources.Length - 1);
        if (ImGui.BeginCombo("Source", sources[onlineRosterSource]))
        {
            for (var index = 0; index < sources.Length; index++)
                if (ImGui.Selectable(sources[index], onlineRosterSource == index)) { onlineRosterSource = index; onlineRosterBox = 0; onlineRosterPage = 0; }
            ImGui.EndCombo();
        }
        if (onlineRosterSource != 1)
        {
            ImGui.SetNextItemWidth(Math.Min(240 * scale, Math.Max(1, ImGui.GetContentRegionAvail().X * 0.5f)));
            if (ImGui.BeginCombo("Box", onlineRosterBox == 0 ? "All boxes" : BoxLabel(onlineRosterBox)))
            {
                if (ImGui.Selectable("All boxes", onlineRosterBox == 0)) { onlineRosterBox = 0; onlineRosterPage = 0; }
                onlineRosterBoxes ??= owned.Where(pokemon => pokemon.PartySlot is null).Select(pokemon => pokemon.BoxNumber).Distinct().Order().ToArray();
                foreach (var box in onlineRosterBoxes)
                    if (ImGui.Selectable(BoxLabel(box), onlineRosterBox == box)) { onlineRosterBox = box; onlineRosterPage = 0; }
                ImGui.EndCombo();
            }
        }
        ImGui.SetNextItemWidth(-1);
        if (ImGui.InputTextWithHint("##OnlineRosterSearch", "Species, nickname, type, move, ability or held item...", ref onlineRosterSearch, 100)) onlineRosterPage = 0;
        var candidates = GetOnlineCandidates(owned);
        var summary = $"{candidates.Count:N0} available / {ids.Count}/{format.MaxTeamSize} registered / Battle Lv. {PvpPresentation.BattleLevel(format)}";
        var footer = Math.Max(30 * scale, ImGui.GetFrameHeight()) + ImGui.CalcTextSize(summary, false, Math.Max(1, ImGui.GetContentRegionAvail().X)).Y + ImGui.GetStyle().ItemSpacing.Y * 2 + 12 * scale;
        ImGui.BeginChild("OnlineRosterCandidates", new Vector2(0, Math.Max(1, ImGui.GetContentRegionAvail().Y - footer)), false);
        DrawPager("OnlineRoster", ref onlineRosterPage, candidates.Count, 6);
        ImGui.BeginDisabled(CollectionLocked);
        var columns = ImGui.GetContentRegionAvail().X >= 660 * scale ? 3 : ImGui.GetContentRegionAvail().X >= 300 * scale ? 2 : 1;
        if (ImGui.BeginTable("OnlineRosterGrid", columns, ImGuiTableFlags.SizingStretchSame))
        {
            foreach (var pokemon in candidates.Skip(onlineRosterPage * 6).Take(6))
            {
                ImGui.TableNextColumn();
                var selected = ids.Contains(pokemon.Id);
                if (!DrawOnlineCard(pokemon, format, selected, replacing ? !selected : selected || ids.Count < format.MaxTeamSize, 0)) continue;
                if (replacing)
                {
                    if (ReplaceOnlineMember(ids, pokemon)) ImGui.CloseCurrentPopup();
                }
                else
                {
                    if (selected) ids.Remove(pokemon.Id); else ids.Add(pokemon.Id);
                    pvpTeamError = string.Empty;
                }
            }
            ImGui.EndTable();
        }
        ImGui.EndDisabled();
        if (candidates.Count == 0) ImGui.TextWrapped("No available Pokémon match these filters. Fusion partners and Pokémon reserved for trades are unavailable.");
        ImGui.EndChild();
        OnlineText(summary, CompanionMuted);
        if (DrawAccentButton(replacing ? "Cancel" : "Done", new Vector2(-1, 30 * scale), CompanionAccent)) ImGui.CloseCurrentPopup();
        ImGui.EndPopup();
    }
}
