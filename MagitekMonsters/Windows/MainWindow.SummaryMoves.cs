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
    private static readonly string[] SummaryMoveTabs = ["Known moves", "Relearn", "TMs & Tutor"];
    private string? summaryKnownMove, summaryMoveItem, summaryRelearn, summaryForget;
    private string summaryMoveSearch = "";
    private List<string>? relearnSource;
    private string[] relearnMatches = [];

    private void ResetSummaryMoves()
    {
        summaryKnownMove = summaryMoveItem = summaryRelearn = summaryForget = null;
        summaryMoveSearch = "";
        relearnSource = null;
    }

    private MoveDetailsDto? SummaryMoveInfo(string name, PokemonBuildDto? build) =>
        build?.Moves.FirstOrDefault(x => x.Name.Equals(name, StringComparison.OrdinalIgnoreCase))
        ?? battleMoveHelp.GetValueOrDefault(name);

    private bool SummaryMoveTile(string name, MoveDetailsDto? move, bool selected, string? suffix)
    {
        var detail = move?.Category ?? "Move details unavailable";
        if (move?.Power > 0) detail += $" / {move.Power} power";
        return SummaryTile(name, detail, type: move?.Type, trailing: suffix, selected: selected, tooltip: move?.Description, category: move?.Category);
    }

    private void DrawSummaryMoveSlots(PokemonDto pokemon, PokemonBuildDto? build)
    {
        var vital = CompanionVital(pokemon);
        foreach (var name in pokemon.Moves)
        {
            var move = SummaryMoveInfo(name, build);
            var id = SpriteNames.Normalize(name);
            var pp = vital?.Moves.FirstOrDefault(x => x.Id.Equals(id, StringComparison.OrdinalIgnoreCase) || x.Name == name);
            var suffix = pp is null ? move is null ? null : $"{move.Pp} PP" : $"{pp.Pp}/{pp.MaxPp} PP";
            if (!SummaryMoveTile(name, move, pokemonSummaryPanel == PokemonSummaryPanel.Moves && name == summaryKnownMove, suffix)) continue;
            summaryKnownMove = name;
            ShowSummaryPanel(PokemonSummaryPanel.Moves);
        }
    }

    private void DrawSummaryMoveEditor(PokemonDto pokemon, bool locked)
    {
        var build = GetPokemonBuild(pokemon);
        DrawSummaryBack("Moves");
        if (pokemonSummaryPanel == PokemonSummaryPanel.None) return;
        var active = pokemonSummaryPanel switch { PokemonSummaryPanel.Moves => 0, PokemonSummaryPanel.Relearn => 1, _ => 2 };
        var tab = SummarySegments("MoveTabs", SummaryMoveTabs, active);
        if (tab >= 0 && tab != active)
        {
            ShowSummaryPanel(tab switch { 0 => PokemonSummaryPanel.Moves, 1 => PokemonSummaryPanel.Relearn, _ => PokemonSummaryPanel.Tutor });
            active = tab;
        }
        var tutor = active == 2;
        string? selected = null;
        ShopItemDto? license = null;
        SummaryColumns("MoveEditor", () =>
        {
            if (active == 0)
            {
                if (summaryKnownMove is null || !pokemon.Moves.Contains(summaryKnownMove)) summaryKnownMove = pokemon.Moves.FirstOrDefault();
                DrawSummaryMoveSlots(pokemon, build);
                DrawSummaryMoveReviewButton(pokemon);
                selected = summaryKnownMove;
                return;
            }
            if (tutor && build is null) { ImGui.TextWrapped("Waiting for compatible moves."); return; }
            ImGui.SetNextItemWidth(-1);
            if (ImGui.InputTextWithHint("##MoveSearch", "Search moves...", ref summaryMoveSearch, 80))
            {
                summaryRelearn = summaryMoveItem = summaryForget = null;
                relearnSource = null;
            }
            var licenses = tutor ? GetTeachingItems(build!, summaryMoveSearch) : null;
            if (!tutor && !ReferenceEquals(relearnSource, pokemon.RelearnableMoves))
            {
                relearnSource = pokemon.RelearnableMoves;
                relearnMatches = relearnSource.Where(x => x.Contains(summaryMoveSearch, StringComparison.OrdinalIgnoreCase)).ToArray();
            }
            var count = licenses?.Count ?? relearnMatches.Length;
            if (count == 0)
            {
                ImGui.TextWrapped(summaryMoveSearch.Length > 0 ? "No matching moves." :
                    tutor ? "No compatible unlearned moves." : "No earlier level-up moves to relearn.");
                return;
            }
            const int size = 5;
            var index = licenses?.FindIndex(x => x.Id == summaryMoveItem) ?? Array.IndexOf(relearnMatches, summaryRelearn);
            if (index < 0)
            {
                summaryForget = null;
                if (tutor && summaryMoveItem != null)
                {
                    ImGui.TextWrapped("This license is unavailable for this Pokémon or the move is already known.");
                    if (DrawAccentButton("Browse compatible moves", new Vector2(-1, 0), CompanionAccent)) summaryMoveItem = null;
                    return;
                }
                index = 0;
            }
            var page = index / size;
            for (var i = page * size; i < Math.Min(count, (page + 1) * size); i++)
            {
                var item = licenses?[i];
                var name = item == null ? relearnMatches[i] : item.Move ?? item.Name;
                var suffix = item == null ? null : InventoryCount(item.Id) > 0 ? "Owned" : item.BpOnly ? $"{item.BpPrice:N0} BP" : $"¥ {item.Price:N0}";
                ImGui.PushID(i);
                if (SummaryMoveTile(name, SummaryMoveInfo(name, build), index == i, suffix)) { index = i; summaryForget = null; }
                ImGui.PopID();
            }
            var next = SummaryPager(page, count, size);
            if (next != page) { index = next * size; summaryForget = null; }
            if (licenses is null) selected = summaryRelearn = relearnMatches[index];
            else
            {
                license = licenses[index];
                summaryMoveItem = license.Id;
                selected = license.Move ?? license.Name;
            }
        }, bottom =>
        {
            if (selected is not { } name) return;
            ImGui.TextColored(CompanionAccent, name);
            if (SummaryMoveInfo(name, build) is { } move) DrawMoveDetails(move);
            else ImGui.TextWrapped(license?.Description ?? "Move details unavailable.");
            if (active == 0) return;
            ImGui.Separator();
            if (license is { } item && InventoryCount(item.Id) <= 0)
            {
                ImGui.TextWrapped("Buy once to teach this move to any compatible Pokémon.");
                if (item.AcquisitionNote.Length > 0) ImGui.TextWrapped(item.AcquisitionNote);
                ImGui.BeginDisabled(locked || busy);
                DrawLicensePurchase(item);
                ImGui.EndDisabled();
                return;
            }
            var full = pokemon.Moves.Count >= 4;
            if (full)
            {
                ImGui.TextColored(CompanionAccent, "REPLACE");
                foreach (var known in pokemon.Moves)
                {
                    if (DrawCompanionSegment(known, summaryForget == known, -1)) summaryForget = known;
                    DrawBattleMoveTooltip(known);
                }
            }
            var forget = full && summaryForget != null && pokemon.Moves.Contains(summaryForget) ? summaryForget : null;
            if (!SummaryApply($"Learn {name}", !locked && !busy && (!full || forget is not null), bottom: bottom)) return;
            summaryForget = summaryMoveItem = summaryRelearn = null;
            if (license is { } owned) Run(() => TeachMove(pokemon.Id, owned.Id, forget), $"Teaching {name}...");
            else Run(() => RelearnMove(pokemon.Id, name, forget), $"Relearning {name}...");
        }, 1.15f);
    }

    private void DrawLicensePurchase(ShopItemDto item)
    {
        if (!item.BpOnly && SummaryApply($"Buy for ¥ {item.Price:N0}", trainer != null && trainer.Currency >= item.Price))
            Run(() => BuyItem(item.Id), "Buying move license...");
        if (item.BpPrice is { } price && SummaryApply($"Buy for {price:N0} BP", trainer != null && trainer.Frontier.Balance >= price))
            Run(() => BuyFrontierReward($"item-{item.Id}"), "Buying move license with BP...");
    }
}
