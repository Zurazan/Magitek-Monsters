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
    private string? selectedPveOpponent;

    private static readonly (string Label, int View)[] PveSections =
        [("Trainer Battles", 0), ("Regional Leagues", 1), ("Community League", 3), ("Special Trials", 2)];

    private void DrawPveDirectoryHeader()
    {
        var scale = CompanionScale;
        ImGui.TextColored(CompanionAccent, "PvE League");
        var width = ImGui.GetContentRegionAvail().X;
        var spacing = ImGui.GetStyle().ItemSpacing.X;
        var minimum = PveSections.Max(section => ImGui.CalcTextSize(section.Label).X) + 16 * scale;
        var columns = width >= minimum * 4 + 3 * spacing ? 4 : width >= minimum * 2 + spacing ? 2 : 1;
        var tabWidth = MathF.Max(1f, MathF.Floor((width - (columns - 1) * spacing) / columns));
        for (var index = 0; index < PveSections.Length; index++)
        {
            if (index % columns != 0) ImGui.SameLine();
            var (label, view) = PveSections[index];
            if (DrawCompanionSegment(label, pveView == view, tabWidth)) pveView = view;
        }
        ImGui.Separator();
    }

    private static bool PveSegment(string text, bool selected, float right, bool first = false)
    {
        var width = ImGui.CalcTextSize(text, true).X + 20 * CompanionScale;
        if (!first && ImGui.GetItemRectMax().X + ImGui.GetStyle().ItemSpacing.X + width <= right) ImGui.SameLine();
        width = Math.Max(1, Math.Min(width, ImGui.GetContentRegionAvail().X));
        return DrawCompanionSegment(text, selected, width);
    }

    private void DrawPveTrainerBoard()
    {
        if (trainer is null) return;
        var circuits = PvePresentation.Circuits;
        pveTierIndex = Math.Clamp(pveTierIndex, 0, circuits.Length - 1);
        var right = ImGui.GetCursorScreenPos().X + ImGui.GetContentRegionAvail().X;
        DrawPveChoiceLabel("Circuit");
        for (var i = 0; i < circuits.Length; i++)
        {
            if (!PveSegment(circuits[i].Label, pveTierIndex == i, right)) continue;
            pveTierIndex = i;
            pveOpponentPage = 0;
        }

        const int pageSize = 7;
        var visible = GetCircuitOpponents();
        if (visible.Length == 0) { ImGui.TextDisabled("No trainers in this circuit."); return; }
        var defeated = GetDefeatedOpponents();
        var progress = $"{visible.Count(entry => defeated.Contains(entry.Id))}/{visible.Length} cleared";
        ImGui.TextColored(CompanionMuted, progress);
        if (visible.Length > pageSize)
        {
            if (ImGui.GetItemRectMax().X + 150 * CompanionScale < right) ImGui.SameLine();
            DrawBattleTrayPager(visible.Length, pageSize, ref pveOpponentPage);
        }
        else pveOpponentPage = 0;
        var start = pveOpponentPage * pageSize;
        var count = Math.Min(visible.Length - start, pageSize);
        var index = Array.FindIndex(visible, start, count, entry => entry.Id == selectedPveOpponent);
        var opponent = visible[index >= 0 ? index : start];
        selectedPveOpponent = opponent.Id;
        string? selectedLock = null;
        DrawPveBoard(count, (i, height) =>
        {
            var entry = visible[start + i];
            var reason = PvePresentation.LockReason(entry, defeated, opponents);
            if (selectedPveOpponent == entry.Id) selectedLock = reason;
            if (!DrawPveRow(entry, selectedPveOpponent == entry.Id, defeated.Contains(entry.Id), reason, height)) return;
            opponent = entry;
            selectedPveOpponent = entry.Id;
            selectedLock = reason;
        }, () =>
        {
            var lineup = trainer.PveProgress.CircuitLineups.GetValueOrDefault(opponent.Id);
            DrawPveMatchup(opponent, $"Difficulty {opponent.Difficulty}/5", compact: true, lineup: lineup);
            DrawPvePrepare(opponent, selectedLock);
            DrawPveTactics(opponent, lineup);
        });
        DrawPveParty(compact: true);
    }

    private static void DrawPveChoiceLabel(string label)
    {
        ImGui.AlignTextToFramePadding();
        ImGui.TextColored(CompanionMuted, label);
    }

    private List<PveMedalDto>? pveMedalCountSource;
    private readonly Dictionary<string, int> pveMedalCounts = new(StringComparer.Ordinal);

    private int PveMedalCount(List<PveMedalDto> medals, string opponentId)
    {
        if (pveMedalCountSource != medals)
        {
            pveMedalCountSource = medals;
            pveMedalCounts.Clear();
            foreach (var medal in medals)
                pveMedalCounts[medal.OpponentId] = pveMedalCounts.GetValueOrDefault(medal.OpponentId) + 1;
        }
        return pveMedalCounts.GetValueOrDefault(opponentId);
    }

    private void DrawPvePrepare(OpponentDto opponent, string? reason, string? circuitId = null)
    {
        var progress = trainer!.PveProgress;
        var cleared = GetLeagueClears().Contains(opponent.Id);
        var note = cleared ? $"{PveMedalCount(progress.Medals, opponent.Id)}/21 medals" : "Win once to unlock medal challenges.";
        var action = cleared ? "Prepare rematch" : "Prepare battle";
        if (reason is not null) PveWarning(reason);
        if (PveAction(note, action, busy || CollectionLocked || reason is not null || trainer.Party.Count == 0, compact: true))
            OpenPveChallenge(opponent.Id, circuitId);
    }

    private static bool DrawPveCardSurface(string id, float height, bool selected, out Vector2 min, out Vector2 max, out Vector2 after, bool interactive = true)
    {
        var scale = CompanionScale;
        var size = new Vector2(Math.Max(1, ImGui.GetContentRegionAvail().X), height);
        var clicked = false;
        if (interactive) clicked = ImGui.InvisibleButton(id, size); else ImGui.Dummy(size);
        var hovered = interactive && ImGui.IsItemHovered();
        if (hovered) ImGui.SetMouseCursor(ImGuiMouseCursor.Hand);
        min = ImGui.GetItemRectMin(); max = ImGui.GetItemRectMax(); after = ImGui.GetCursorScreenPos();
        var draw = ImGui.GetWindowDrawList();
        draw.AddRectFilled(min, max, ImGui.GetColorU32(selected ? new Vector4(0.16f, 0.20f, 0.27f, 1)
            : hovered ? new Vector4(0.15f, 0.17f, 0.21f, 1) : CompanionSurface), 4 * scale);
        if (hovered) draw.AddRect(min, max, ImGui.GetColorU32(CompanionAccent with { W = 0.14f }), 4 * scale, ImDrawFlags.None, 4 * scale);
        draw.AddRect(min, max, ImGui.GetColorU32(selected || hovered ? CompanionAccent with { W = 0.75f }
            : new Vector4(0.23f, 0.24f, 0.28f, 1)), 4 * scale);
        draw.AddRectFilled(min + new Vector2(0, 4 * scale), new Vector2(min.X + 3 * scale, max.Y - 4 * scale),
            ImGui.GetColorU32(selected ? CompanionAccent : new Vector4(0.28f, 0.30f, 0.35f, 1)), scale);
        return clicked;
    }

    private void DrawPveTypedTeam(string id, IReadOnlyList<string> species, string ace = "", bool compact = false)
    {
        var scale = CompanionScale;
        var columns = PvePresentation.TeamColumns(ImGui.GetContentRegionAvail().X, scale, species.Count);
        ImGui.PushStyleVar(ImGuiStyleVar.CellPadding, new Vector2(3, 2.5f) * scale);
        if (ImGui.BeginTable(id, columns, ImGuiTableFlags.SizingStretchSame | ImGuiTableFlags.NoPadOuterX))
        {
            foreach (var member in species)
            {
                ImGui.TableNextColumn();
                var signature = member == ace;
                if (compact)
                {
                    DrawCompactPveMember(member, signature);
                    continue;
                }
                var line = ImGui.GetTextLineHeight();
                var size = new Vector2(ImGui.GetContentRegionAvail().X, 70 * scale + 2 * line);
                var min = PveTile(size, signature);
                if (!ImGui.IsItemVisible()) continue;
                var center = min.X + size.X * .5f;
                DrawPokemonIconAt(member, false, new(center - 28 * scale, min.Y + 4 * scale), new(56 * scale));
                if (signature)
                    RaidText(new(min.X + size.X - 34 * scale, min.Y + 5 * scale), 31 * scale, "ACE", CompanionAccent);
                var name = SpeciesDisplayCatalog.Name(member);
                var left = Math.Max(min.X + 4 * scale, center - ImGui.CalcTextSize(name).X / 2);
                RaidText(new(left, min.Y + 61 * scale), 2 * (center - left), name, Vector4.One);
                if (ImGui.IsItemHovered()) ImGui.SetTooltip(name);
                var types = SpeciesDisplayCatalog.Get(member)?.Types ?? [];
                if (types.Length == 0) continue;
                var width = BattleLayout.Types(size.X - 8 * scale, scale, types.Length).Width;
                var after = ImGui.GetCursorScreenPos();
                ImGui.SetCursorScreenPos(new(center - width / 2, min.Y + 64 * scale + line));
                DrawTypeBadges(types, width);
                ImGui.SetCursorScreenPos(after);
            }
            ImGui.EndTable();
        }
        ImGui.PopStyleVar();
    }

    private void DrawCompactPveMember(string species, bool signature)
    {
        var scale = CompanionScale;
        var line = ImGui.GetTextLineHeight();
        var size = new Vector2(ImGui.GetContentRegionAvail().X, Math.Max(48 * scale, 2 * line + 12 * scale));
        var min = PveTile(size, signature);
        if (!ImGui.IsItemVisible()) return;
        var name = SpeciesDisplayCatalog.Name(species);
        if (ImGui.IsItemHovered()) ImGui.SetTooltip(signature ? $"{name} · Ace" : name);
        var icon = 32 * scale;
        DrawPokemonIconAt(species, false, min + new Vector2(5 * scale, (size.Y - icon) / 2), new(icon));
        var text = min + new Vector2(42 * scale, 5 * scale);
        var width = size.X - 48 * scale;
        if (signature)
        {
            var markWidth = ImGui.CalcTextSize("ACE").X;
            RaidText(new(text.X + width - markWidth, text.Y), markWidth, "ACE", CompanionAccent);
            width -= markWidth + 4 * scale;
        }
        RaidText(text, width, name, Vector4.One);
        if (SpeciesDisplayCatalog.Get(species)?.Types is not { Length: > 0 } types) return;
        var after = ImGui.GetCursorScreenPos();
        ImGui.SetCursorScreenPos(text + new Vector2(0, line + 3 * scale));
        DrawTypeBadges(types, Math.Max(1, size.X - 48 * scale));
        ImGui.SetCursorScreenPos(after);
    }

    private void DrawPveTeamSelection(string id)
    {
        if (trainer is null) return;
        var scale = CompanionScale;
        var columns = ImGui.GetContentRegionAvail().X >= 500 * scale ? 2 : 1;
        ImGui.PushStyleVar(ImGuiStyleVar.CellPadding, new Vector2(4, 4) * scale);
        if (ImGui.BeginTable(id, columns, ImGuiTableFlags.SizingStretchSame))
        {
            foreach (var pokemon in GetOrderedParty())
            {
                ImGui.TableNextColumn();
                var selected = pveTeamIds.Contains(pokemon.Id);
                if (DrawPveCardSurface($"{id}##{pokemon.Id}", 82 * scale + 3 * ImGui.GetTextLineHeight(), selected, out var min, out var max, out var after))
                { if (selected) pveTeamIds.Remove(pokemon.Id); else pveTeamIds.Add(pokemon.Id); }
                ImGui.SetCursorScreenPos(min + new Vector2(10, 10) * scale);
                DrawPokemonIcon(pokemon.Appearance, pokemon.Shiny, new Vector2(42 * scale), pokemon.Gender, CompanionVital(pokemon)?.Hp == 0);
                var width = Math.Max(1, max.X - min.X - 72 * scale);
                ImGui.SetCursorScreenPos(min + new Vector2(62, 10) * scale);
                ImGui.BeginGroup();
                DrawClippedText($"{pokemon.Nickname} / Lv. {pokemon.Level}", width, ImGui.GetStyle().Colors[(int)ImGuiCol.Text]);
                DrawClippedText($"{(pveTeamIds.Contains(pokemon.Id) ? "IN TEAM" : "NOT SELECTED")} / Slot {pokemon.PartySlot}", width, CompanionMuted);
                ImGui.EndGroup();
                var fullWidth = Math.Max(1, max.X - min.X - 20 * scale);
                ImGui.SetCursorScreenPos(min + new Vector2(10 * scale, 18 * scale + 2 * ImGui.GetTextLineHeight()));
                DrawClippedText($"Held item: {CatalogItem(pokemon.HeldItem)?.Name ?? (pokemon.HeldItem.Length == 0 ? "None" : pokemon.HeldItem)}", fullWidth, CompanionMuted);
                ImGui.SetCursorScreenPos(new Vector2(min.X + 10 * scale, max.Y - 55 * scale));
                DrawTypeBadges(pokemon.Types, fullWidth);
                var vital = CompanionVital(pokemon);
                ImGui.SetCursorScreenPos(new Vector2(min.X + 10 * scale, max.Y - 34 * scale));
                DrawClippedText(vital is null ? "HP unavailable" : $"HP {vital.Hp}/{vital.MaxHp}{HealthStatus(vital)}", fullWidth, vital?.Hp == 0 ? PokemonOrange : CompanionMuted);
                ImGui.SetCursorScreenPos(new Vector2(min.X + 10 * scale, max.Y - 11 * scale));
                DrawProgressBar(vital is null ? 0 : vital.Hp / (float)Math.Max(1, vital.MaxHp), new Vector2(fullWidth, 5 * scale), "", HpBarRed);
                ImGui.SetCursorScreenPos(after);
            }
            ImGui.EndTable();
        }
        ImGui.PopStyleVar();
    }
}
