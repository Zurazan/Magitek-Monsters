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
    private enum PokemonTrainingTool { BottleCap, Evs, RareCandy, Nature, Ability, Tera, Gigantamax, GoldBottleCap }
    private static readonly string[] PokemonTrainingTools = ["IVs", "EVs", "Level", "Nature", "Ability", "Tera type", "G-Max"];
    private static readonly string[] IvTargets = ["Min (0)", "Max (31)"];
    private PokemonTrainingTool pokemonTrainingTool;
    private int summaryStat, summaryIvTarget;
    private bool summaryGold;
    private string? summaryMint, summaryAbilityItem, summaryTera;

    private void ResetSummaryEditors()
    {
        summaryHeldItem = summaryMint = summaryAbilityItem = summaryTera = null;
        heldSource = null;
        filteredHeld = [];
        heldSearch = "";
        heldFilter = heldPage = evStatIndex = 0;
        mintSource = null;
        mintInventory = null;
        ownedMints = [];
        evTrainingQuantity = 1;
        manualEvItem = null;
        summaryStat = -1;
        summaryIvTarget = 31;
        summaryGold = false;
        pokemonTrainingTool = PokemonTrainingTool.BottleCap;
        ResetSummaryMoves();
        ResetEvTrainingPlanner();
    }

    private void SelectTrainingTool(PokemonTrainingTool tool, string? itemId = null)
    {
        ShowSummaryPanel(PokemonSummaryPanel.Training);
        summaryGold = tool == PokemonTrainingTool.GoldBottleCap;
        pokemonTrainingTool = summaryGold ? PokemonTrainingTool.BottleCap : tool;
        summaryIvTarget = 31;
        if (tool == PokemonTrainingTool.Evs) manualEvTraining = itemId != null;
        if (itemId is null) return;
        if (tool == PokemonTrainingTool.Nature) summaryMint = itemId;
        if (tool == PokemonTrainingTool.Ability) summaryAbilityItem = itemId;
        if (tool == PokemonTrainingTool.Evs)
        {
            manualEvItem = itemId;
            var stat = CatalogItem(itemId)?.TrainingEffect?.Stat;
            evStatIndex = Math.Max(0, Array.FindIndex(BuildStats, x => x.Id == stat));
        }
    }

    private void DrawPokemonSummaryTraining(PokemonDto pokemon, bool locked)
    {
        var build = GetPokemonBuild(pokemon);
        var showMax = build?.CanGigantamax == true || pokemonTrainingTool == PokemonTrainingTool.Gigantamax;
        var index = SummarySegments("TrainingTool", PokemonTrainingTools, (int)pokemonTrainingTool, showMax ? 7 : 6);
        if (index >= 0) SelectTrainingTool((PokemonTrainingTool)index);
        ImGui.BeginDisabled(locked || busy);
        switch (pokemonTrainingTool)
        {
            case PokemonTrainingTool.BottleCap: DrawIvTraining(pokemon, build); break;
            case PokemonTrainingTool.Evs: DrawEvTraining(pokemon); break;
            case PokemonTrainingTool.RareCandy: DrawRareCandyTraining(pokemon); break;
            case PokemonTrainingTool.Nature: DrawMintTraining(pokemon); break;
            case PokemonTrainingTool.Ability: DrawAbilityTraining(pokemon, build); break;
            case PokemonTrainingTool.Tera: DrawTeraTraining(pokemon, build); break;
            case PokemonTrainingTool.Gigantamax: DrawGigantamaxTraining(pokemon, build); break;
        }
        ImGui.EndDisabled();
    }

    private void DrawSummaryStats(PokemonDto pokemon, PokemonBuildDto? build, bool selectable)
    {
        if (!ImGui.BeginTable("SummaryStats", 4, ImGuiTableFlags.RowBg | ImGuiTableFlags.SizingStretchProp)) return;
        ImGui.TableSetupColumn("Stat", ImGuiTableColumnFlags.WidthStretch, 1.4f);
        ImGui.TableSetupColumn("Value", ImGuiTableColumnFlags.WidthStretch, 1);
        ImGui.TableSetupColumn("IV / 31", ImGuiTableColumnFlags.WidthStretch, 1);
        ImGui.TableSetupColumn("EV", ImGuiTableColumnFlags.WidthStretch, .7f);
        ImGui.TableHeadersRow();
        for (var i = 0; i < BuildStats.Length; i++)
        {
            var stat = BuildStats[i];
            var iv = pokemon.Ivs.GetValueOrDefault(stat.Id);
            var row = (selectable ? 43 : 32) * CompanionScale;
            ImGui.TableNextRow(ImGuiTableRowFlags.None, row);
            ImGui.TableNextColumn();
            var y = ImGui.GetCursorPosY() + Math.Max(0, (row - ImGui.GetTextLineHeight()) / 2 - ImGui.GetStyle().CellPadding.Y);
            if (selectable && !summaryGold)
            {
                var selected = summaryStat == i;
                var height = row - 2 * ImGui.GetStyle().CellPadding.Y;
                var pos = ImGui.GetCursorScreenPos();
                ImGui.PushStyleColor(ImGuiCol.Header, new Vector4(.16f, .22f, .32f, 1));
                if (ImGui.Selectable($"##Iv{stat.Id}", selected, ImGuiSelectableFlags.SpanAllColumns, new Vector2(0, height)))
                {
                    if (summaryStat != i) summaryIvTarget = 31;
                    summaryStat = i;
                }
                ImGui.PopStyleColor();
                var draw = ImGui.GetWindowDrawList();
                if (selected) draw.AddRectFilled(pos, pos + new Vector2(3 * CompanionScale, height), ImGui.GetColorU32(CompanionAccent));
                draw.AddText(pos + new Vector2(9 * CompanionScale, (height - ImGui.GetTextLineHeight()) / 2),
                    selected ? ImGui.GetColorU32(CompanionAccent) : ImGui.GetColorU32(ImGuiCol.Text), stat.Label);
            }
            else { ImGui.SetCursorPosY(y); ImGui.TextUnformatted(stat.Label); }
            if (ImGui.IsItemHovered())
            {
                var lv50 = build?.Level50Stats.GetValueOrDefault(stat.Id) ?? TrainingPreview.Stat(pokemon, stat.Id, level: 50);
                ImGui.SetTooltip(stat.Description + (lv50 is null ? "" : $"\nLv. 50 / {lv50} before battle effects"));
            }
            ImGui.TableNextColumn(); ImGui.SetCursorPosY(y);
            var value = build?.Stats.GetValueOrDefault(stat.Id) ?? TrainingPreview.Stat(pokemon, stat.Id);
            ImGui.TextUnformatted(value?.ToString() ?? "?");
            ImGui.TableNextColumn(); ImGui.SetCursorPosY(y);
            if (selectable && summaryGold && iv != 31) ImGui.TextColored(PokemonGreen, $"{iv} {SummaryArrow} 31");
            else if (iv == 31) ImGui.TextColored(PokemonGreen, "31");
            else ImGui.TextUnformatted(iv.ToString());
            ImGui.TableNextColumn(); ImGui.SetCursorPosY(y);
            ImGui.TextUnformatted(pokemon.Evs.GetValueOrDefault(stat.Id).ToString());
        }
        ImGui.EndTable();
    }

    private static void DrawStatDelta(int? current, int? target)
    {
        if (current is null || target is null) ImGui.TextDisabled("?");
        else if (current == target) ImGui.TextUnformatted(current.ToString()!);
        else ImGui.TextColored(target > current ? PokemonGreen : PokemonOrange, $"{current} {SummaryArrow} {target}");
    }

    private void DrawIvTraining(PokemonDto pokemon, PokemonBuildDto? build)
    {
        if (summaryStat < 0) summaryStat = Math.Max(0, Array.FindIndex(BuildStats, s => pokemon.Ivs.GetValueOrDefault(s.Id) < 31));
        var regular = InventoryCount("bottlecap");
        var gold = InventoryCount("goldbottlecap");
        SummaryColumns("IvColumns", () =>
        {
            DrawSummaryStats(pokemon, build, true);
            var choice = SummarySegments("Cap", [$"Bottle Cap ×{regular}", $"Gold ×{gold}"], summaryGold ? 1 : 0);
            if (choice >= 0) { summaryGold = choice == 1; summaryIvTarget = 31; }
        }, bottom =>
        {
            if (summaryGold)
            {
                var count = BuildStats.Count(s => pokemon.Ivs.GetValueOrDefault(s.Id) < 31);
                SummaryItemHeading("goldbottlecap", "Gold Bottle Cap", $"{gold} in Bag");
                ImGui.Separator();
                ImGui.TextWrapped(count == 0 ? "All six IVs are already perfect." : $"Raises {count} IVs to 31, including any set to 0.");
                if (SummaryApply("Use 1 Gold Bottle Cap", gold > 0 && count > 0, pokemon.Ivs.ContainsValue(0), bottom))
                    Run(() => UseTrainingItem(pokemon.Id, "goldbottlecap", null), "Using Gold Bottle Cap...");
                return;
            }

            var stat = BuildStats[summaryStat];
            var current = pokemon.Ivs.GetValueOrDefault(stat.Id);
            SummaryItemHeading("bottlecap", stat.Label, "Bottle Cap");
            var choice = SummarySegments("IvTarget", IvTargets, summaryIvTarget == 0 ? 0 : 1);
            if (choice >= 0) summaryIvTarget = choice == 0 ? 0 : 31;
            var target = summaryIvTarget;
            ImGui.Separator();
            ImGui.TextColored(CompanionAccent, $"{stat.Label} IV");
            DrawStatDelta(current, target);
            ImGui.TextColored(CompanionAccent, $"Stat at Lv. {pokemon.Level}");
            DrawStatDelta(build?.Stats.GetValueOrDefault(stat.Id) ?? TrainingPreview.Stat(pokemon, stat.Id),
                TrainingPreview.Stat(pokemon, stat.Id, iv: target));
            ImGui.Separator();
            ImGui.TextWrapped(current == target ? $"Already at {target}. Choose a different stat or target."
                : regular == 0 ? "You need a Bottle Cap from the Battle Frontier." : "Uses 1 Bottle Cap. Only this IV changes.");
            if (SummaryApply($"Set {stat.Label} IV to {target}", regular > 0 && current != target, target == 0, bottom))
                Run(() => UseTrainingItem(pokemon.Id, "bottlecap", stat.Id, targetIv: target == 0 ? 0 : null), "Using Bottle Cap...");
        });
    }
}
