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
    private IReadOnlyList<PokemonDto> FrontierRentalTeam(FrontierRentalDto rental) =>
        frontierBracket == 0 ? rental.Team : rental.StandardTeam;

    private FrontierRentalDto DrawFrontierRentals()
    {
        var scale = CompanionScale;
        var width = ImGui.GetContentRegionAvail().X;
        var split = width >= 552 * scale;
        frontierRentalIndex = Math.Clamp(frontierRentalIndex, 0, frontierRentals.Count - 1);
        ImGui.PushStyleVar(ImGuiStyleVar.CellPadding, new Vector2(5, 2) * scale);
        if (ImGui.BeginTable("FrontierRentals", split ? 2 : 1, ImGuiTableFlags.NoPadOuterX))
        {
            if (split)
            {
                ImGui.TableSetupColumn("Teams", ImGuiTableColumnFlags.WidthFixed, Math.Clamp(.29f * width, 164 * scale, 248 * scale));
                ImGui.TableSetupColumn("Preview", ImGuiTableColumnFlags.WidthStretch);
            }
            ImGui.TableNextColumn();
            DrawGoalText("RENTAL TEAMS", CompanionAccent);
            var columns = split ? 1 : Math.Clamp((int)(width / (142 * scale)), 1, 3);
            ImGui.PushStyleVar(ImGuiStyleVar.CellPadding, new Vector2(3, 2) * scale);
            if (ImGui.BeginTable("FrontierPresets", columns, ImGuiTableFlags.NoPadOuterX | ImGuiTableFlags.SizingStretchSame))
            {
                for (var i = 0; i < frontierRentals.Count; i++)
                {
                    ImGui.TableNextColumn();
                    var rental = frontierRentals[i];
                    if (DrawPveCardSurface(rental.Id, 47 * scale, i == frontierRentalIndex, out var min, out var max, out _))
                    {
                        frontierRentalIndex = i;
                        frontierFocus = 0;
                    }
                    if (!ImGui.IsItemVisible()) continue;
                    RaidText(min + new Vector2(10, 3) * scale, max.X - min.X - 14 * scale, rental.Name, frontierRentalIndex == i ? CompanionAccent : Vector4.One);
                    var team = FrontierRentalTeam(rental);
                    for (var j = 0; j < team.Count; j++)
                        DrawPokemonIconAt(team[j].Appearance, team[j].Shiny, min + new Vector2(10 + 31 * j, 20) * scale, new(25 * scale), team[j].Gender);
                    if (ImGui.IsItemHovered()) ImGui.SetTooltip(rental.Description);
                }
                ImGui.EndTable();
            }
            ImGui.PopStyleVar();
            ImGui.TableNextColumn();
            var selected = frontierRentals[frontierRentalIndex];
            DrawFrontierTeam(FrontierRentalTeam(selected));
            DrawGoalText(selected.Description, CompanionMuted);
            ImGui.EndTable();
        }
        ImGui.PopStyleVar();
        return frontierRentals[frontierRentalIndex];
    }

    private void DrawFrontierTeam(IReadOnlyList<PokemonDto> team)
    {
        if (team.Count == 0) return;
        frontierFocus = Math.Clamp(frontierFocus, 0, team.Count - 1);
        FrontierLine("YOUR TEAM · LV. 50", "Select a Pokémon for moves");
        if (ImGui.BeginTable("FrontierTeam", Math.Min(team.Count, FactoryPresentation.Columns(ImGui.GetContentRegionAvail().X, CompanionScale)),
            ImGuiTableFlags.SizingStretchSame | ImGuiTableFlags.NoPadOuterX))
        {
            for (var i = 0; i < team.Count; i++)
            {
                ImGui.TableNextColumn();
                ImGui.PushID(i);
                if (DrawFrontierMember(team[i], i == 0 ? "LEAD" : "", frontierFocus == i, false)) frontierFocus = i;
                ImGui.PopID();
            }
            ImGui.EndTable();
        }
        DrawFrontierDetails(team[frontierFocus], false);
    }

    private void DrawFrontierPicker(IReadOnlyList<FrontierMemberDto> entries, bool draft)
    {
        if (entries.Count == 0)
        {
            DrawGoalText(draft ? "No rentals are available." : "Your party is empty.", PokemonYellow);
            return;
        }
        var scale = CompanionScale;
        var width = ImGui.GetContentRegionAvail().X;
        var split = width >= 626 * scale;
        var picks = draft ? factoryPicks : frontierTeamOrder;
        FrontierLine($"{(draft ? "RENTAL DRAFT" : "YOUR PARTY")} · {picks.Count}/3",
            draft ? "First pick leads. Swap one rental after each win." : "Party order sets your lead. Minimum Lv. 50.");
        frontierFocus = Math.Clamp(frontierFocus, 0, entries.Count - 1);
        ImGui.PushStyleVar(ImGuiStyleVar.CellPadding, new Vector2(4, 3) * scale);
        if (ImGui.BeginTable("FrontierPicker", split ? 2 : 1, ImGuiTableFlags.NoPadOuterX))
        {
            if (split)
            {
                ImGui.TableSetupColumn("Pool", ImGuiTableColumnFlags.WidthStretch, .61f);
                ImGui.TableSetupColumn("Build", ImGuiTableColumnFlags.WidthStretch, .39f);
            }
            ImGui.TableNextColumn();
            var columns = FactoryPresentation.Columns(ImGui.GetContentRegionAvail().X, scale);
            if (ImGui.BeginTable("FrontierOptions", columns, ImGuiTableFlags.SizingStretchSame | ImGuiTableFlags.NoPadOuterX))
            {
                for (var i = 0; i < entries.Count; i++)
                {
                    ImGui.TableNextColumn();
                    var entry = entries[i];
                    var order = picks.IndexOf(entry.Id);
                    var label = order == 0 ? "LEAD" : order > 0 ? $"#{order + 1}" : draft ? "" : $"Lv. {entry.Pokemon.Level}";
                    ImGui.PushID(entry.Id);
                    if (DrawFrontierMember(entry.Pokemon, label, i == frontierFocus, false, order >= 0)) frontierFocus = i;
                    ImGui.PopID();
                }
                ImGui.EndTable();
            }
            ImGui.TableNextColumn();
            DrawFrontierDetails(entries[frontierFocus].Pokemon, split, () =>
            {
                var selected = entries[frontierFocus];
                var chosen = picks.Contains(selected.Id);
                var eligible = draft || selected.Pokemon.Level >= 50;
                var full = !chosen && picks.Count >= 3;
                for (var i = 0; i < 3; i++)
                {
                    if (i > 0) ImGui.SameLine();
                    var min = ImGui.GetCursorScreenPos();
                    var size = new Vector2(42, 37) * scale;
                    ImGui.Dummy(size);
                    ImGui.GetWindowDrawList().AddRect(min, min + size, ImGui.GetColorU32(i == 0 ? PokemonYellow : CompanionPanelBorder), 3 * scale);
                    var member = i < picks.Count ? entries.FirstOrDefault(e => e.Id == picks[i])?.Pokemon : null;
                    if (member is null) RaidText(min + new Vector2(17, 10) * scale, size.X / 2, $"{i + 1}", CompanionMuted);
                    else DrawPokemonIconAt(member.Appearance, member.Shiny, min + new Vector2(4, 2) * scale, new(33 * scale), member.Gender);
                }
                var action = chosen ? "Remove" : "Add";
                var label = !eligible ? "Requires Lv. 50" : full ? "Team full" : $"{action} {selected.Pokemon.DisplaySpecies}";
                ImGui.BeginDisabled(!eligible || full || busy);
                if (DrawAccentButton(label, new(-1, 32 * scale), chosen ? PokemonOrange : CompanionAccent))
                {
                    if (draft)
                    {
                        if (chosen) factoryPicks.Remove(selected.Id);
                        else factoryPicks.Add(selected.Id);
                    }
                    else
                    {
                        if (chosen) frontierTeamIds.Remove(selected.Id);
                        else frontierTeamIds.Add(selected.Id);
                        RefreshFrontierTeamOrder();
                    }
                }
                ImGui.EndDisabled();
            });
            ImGui.EndTable();
        }
        ImGui.PopStyleVar();
    }

    private void DrawFrontierDetails(PokemonDto pokemon, bool stacked, Action? extra = null)
    {
        var scale = CompanionScale;
        DrawCompanionPanel("FrontierDetails", new Vector2(10, 8) * scale, () =>
        {
            FrontierLine($"{pokemon.DisplaySpecies}  Lv. 50", $"{pokemon.Ability} · {FrontierHeldItem(pokemon)}");
            DrawMoveTiles(pokemon.Moves, stacked);
            extra?.Invoke();
        });
    }

    private string FrontierHeldItem(PokemonDto pokemon) => pokemon.HeldItem switch
    {
        "magnet" => "Magnet",
        "softsand" => "Soft Sand",
        "nevermeltice" => "Never-Melt Ice",
        _ => TradingItemName(pokemon.HeldItem),
    };

    private bool DrawFrontierMember(PokemonDto pokemon, string caption, bool focused, bool horizontal, bool chosen = false)
    {
        var scale = CompanionScale;
        var height = (horizontal ? 82 : 134) * scale;
        var clicked = DrawPveCardSurface("Member", height, focused || chosen, out var min, out var max, out var after);
        if (!ImGui.IsItemVisible()) return clicked;
        var item = FrontierHeldItem(pokemon);
        if (ImGui.IsItemHovered())
        {
            static string Stats(Dictionary<string, int> values) => string.Join("/", new[] { "hp", "atk", "def", "spa", "spd", "spe" }.Select(key => values.GetValueOrDefault(key)));
            var nature = string.IsNullOrEmpty(pokemon.MintNature) ? pokemon.Nature : pokemon.MintNature;
            ImGui.SetTooltip($"{pokemon.DisplaySpecies}\n{nature} / {pokemon.Ability}\nHeld item: {item}\n{string.Join(" / ", pokemon.Moves)}\nIVs (HP/Atk/Def/SpA/SpD/Spe): {Stats(pokemon.Ivs)}\nEVs: {Stats(pokemon.Evs)}");
        }
        if (focused && !horizontal)
            ImGui.GetWindowDrawList().AddRect(min, max, ImGui.GetColorU32(CompanionAccent), 4 * scale);
        var center = (min.X + max.X) / 2;
        var inset = !horizontal && caption.Length > 0 && max.X - min.X < 166 * scale;
        var side = (inset ? 51 : 60) * scale;
        var icon = horizontal ? min + new Vector2(7, 11) * scale : new Vector2(center - side / 2, min.Y + 70 * scale - side);
        DrawPokemonIconAt(pokemon.Appearance, pokemon.Shiny, icon, new(side), pokemon.Gender);
        if (caption.Length > 0)
        {
            var color = caption.StartsWith("Lv.", StringComparison.Ordinal) ? pokemon.Level < 50 ? PokemonOrange : CompanionMuted : PokemonYellow;
            if (horizontal) DrawGoalRightText(new(max.X - 8 * scale, min.Y + 8 * scale), caption, color);
            else RaidText(min + new Vector2(8, 5) * scale, max.X - min.X - 10 * scale, caption, color);
        }
        var pos = horizontal ? min + new Vector2(73, 9) * scale : min + new Vector2(6, 72) * scale;
        var available = max.X - pos.X - 6 * scale;
        void Line(string text, float offset, Vector4 color)
        {
            var left = horizontal ? pos.X : Math.Max(pos.X, center - ImGui.CalcTextSize(text).X / 2);
            var width = horizontal && offset == 0 && caption.Length > 0 ? available - ImGui.CalcTextSize(caption).X - 6 * scale : available;
            RaidText(new(left, pos.Y + offset * scale), width, text, color);
        }
        Line(pokemon.DisplaySpecies, 0, focused ? CompanionAccent : Vector4.One);
        Line(item, 40, CompanionMuted);
        var types = SpeciesDisplayCatalog.Get(pokemon.Appearance)?.Types ?? [];
        if (types.Length == 0) return clicked;
        var left = horizontal ? pos.X : center - BattleLayout.Types(available, scale, types.Length).Width / 2;
        ImGui.SetCursorScreenPos(new(left, pos.Y + 21 * scale));
        DrawTypeBadges(types, available);
        ImGui.SetCursorScreenPos(after);
        return clicked;
    }
}
