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
    private string[]? pvpPresetOrder;
    private string[]? friendlyPresetOrder;

    private string[]? OnlinePresetOrder(HashSet<string> ids) => ReferenceEquals(ids, friendlyTeamIds) ? friendlyPresetOrder : pvpPresetOrder;

    private void ClearOnlineRoster(HashSet<string> ids)
    {
        ids.Clear();
        if (ReferenceEquals(ids, friendlyTeamIds)) friendlyPresetOrder = null;
        else pvpPresetOrder = null;
        if (ReferenceEquals(synchronizedIds, ids)) synchronizedIds = null;
        if (ReferenceEquals(selectedRosterIds, ids)) selectedRosterIds = null;
        pvpTeamError = string.Empty;
    }

    private int onlineTeamPage;

    private string OnlineTeamLabel(List<PokemonDto> lineup)
    {
        if (lineup.Count == 0) return "Your team";
        if (trainer!.Party.Count == lineup.Count && lineup.All(pokemon => pokemon.PartySlot is not null)
            && lineup.Select(pokemon => pokemon.Id).SequenceEqual(trainer.Party.Select(pokemon => pokemon.Id))) return "Current party";
        foreach (var team in GetSavedTeams())
            if (MatchesOnlineTeam(lineup, team)) return team.Preset.Name;
        return "Custom lineup";
    }

    private static bool MatchesOnlineTeam(List<PokemonDto> lineup, SavedTeamView team)
    {
        if (lineup.Count != team.Preset.PokemonIds.Count) return false;
        for (var i = 0; i < lineup.Count; i++)
            if (lineup[i].Id != team.Preset.PokemonIds[i]) return false;
        return true;
    }

    private void DrawOnlineSavedTeams(PvpFormatDto format, HashSet<string> ids, float available)
    {
        var scale = CompanionScale;
        var teams = GetSavedTeams();
        const int pageSize = 4;
        var total = teams.Count + 1;
        var spacing = ImGui.GetStyle().ItemSpacing.Y;
        var top = ImGui.GetCursorScreenPos().Y;
        if (total > pageSize) DrawPager("RegisteredTeams", ref onlineTeamPage, total, pageSize);
        else onlineTeamPage = 0;
        var rowHeight = Math.Max(55 * scale, (available - (ImGui.GetCursorScreenPos().Y - top) - 3 * spacing) / pageSize);
        var lineup = SelectedOnlinePokemon(ids);
        var party = trainer!.Party;
        for (var i = onlineTeamPage * pageSize; i < Math.Min(total, (onlineTeamPage + 1) * pageSize); i++)
        {
            var team = i == 0 ? null : teams[i - 1];
            var count = team?.Preset.PokemonIds.Count ?? Math.Min(party.Count, format.MaxTeamSize);
            var active = team is null ? lineup.Count == count && lineup.SequenceEqual(party.Take(count)) : MatchesOnlineTeam(lineup, team);
            var problem = team is null ? count == 0 ? "Your party is empty." : null : OnlineSavedTeamProblem(team, format);
            var name = team?.Preset.Name ?? "Current party";
            var note = problem ?? (count < format.MinTeamSize ? $"Add {format.MinTeamSize - count} more to enter." : "");
            var width = ImGui.GetContentRegionAvail().X;
            var line = ImGui.GetTextLineHeight();
            var size = Math.Min(39 * scale, width * .09f);
            var space = width - 32 * scale - (size + 2 * scale) * count;
            var noteHeight = note.Length > 0 ? ImGui.CalcTextSize(note, false, width - 24 * scale).Y + 5 * scale : 0;
            var height = Math.Max(rowHeight, 14 * scale + size + noteHeight);
            var clicked = DrawPveCardSurface("OnlinePreset##" + i, height, active, out var min, out var max, out var after, problem is null);
            if (ImGui.IsItemHovered(ImGuiHoveredFlags.AllowWhenDisabled))
                ImGui.SetTooltip(problem is null ? name : name + "\n" + problem);
            var y = min.Y + (height - noteHeight) / 2;
            LobbyLabel(new(min.X + 12 * scale, y - line / 2), space, name, problem is not null ? CompanionMuted : active ? CompanionAccent : Vector4.One);
            for (var slot = 0; slot < count; slot++)
            {
                var pokemon = team is null ? party[slot] : team.Members[slot].Pokemon;
                var pos = new Vector2(max.X - 10 * scale - (size + 2 * scale) * (count - slot), y - size / 2);
                if (pokemon is null) LobbyLabel(pos, size, "?", PokemonOrange);
                else DrawPokemonIconAt(pokemon.Appearance, pokemon.Shiny, pos, new(size), pokemon.Gender);
            }
            if (note.Length > 0)
            {
                ImGui.SetCursorScreenPos(new(min.X + 12 * scale, max.Y - noteHeight - 3 * scale));
                ImGui.PushTextWrapPos(ImGui.GetCursorPosX() + width - 24 * scale);
                OnlineText(note, problem is null ? CompanionMuted : PokemonOrange);
                ImGui.PopTextWrapPos();
                ImGui.SetCursorScreenPos(after);
            }
            if (!clicked || CollectionLocked) continue;
            if (team is null)
            {
                ClearOnlineRoster(ids);
                AddOnlineParty(OnlineOwnedPokemon(), ids, format.MaxTeamSize);
                onlineSavedTeams = false;
            }
            else if (LoadOnlineSavedTeam(team, format, ids)) onlineSavedTeams = false;
        }
        if (teams.Count == 0) OnlineText("Save teams under Party to use them here.", CompanionMuted);
    }

    private bool LoadOnlineSavedTeam(SavedTeamView team, PvpFormatDto format, HashSet<string> ids)
    {
        if (CollectionLocked || OnlineSavedTeamProblem(team, format) is not null) return false;
        SetOnlineLineup(ids, team.Preset.PokemonIds.ToArray());
        return true;
    }

    private void SetOnlineLineup(HashSet<string> ids, string[] order)
    {
        ClearOnlineRoster(ids);
        ids.UnionWith(order);
        if (ReferenceEquals(ids, friendlyTeamIds))
        {
            friendlyPresetOrder = order;
            friendlyTeamInitialized = true;
        }
        else
        {
            pvpPresetOrder = order;
            onlineTeamInitialized = true;
        }
    }

    private static string? OnlineSavedTeamProblem(SavedTeamView team, PvpFormatDto format)
    {
        if (!team.Complete) return team.Problem ?? "This saved team is incomplete.";
        if (team.Preset.PokemonIds.Count > format.MaxTeamSize) return $"This format allows up to {format.MaxTeamSize} Pokémon.";
        return null;
    }
}
