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
    private static readonly string[] HeldFilters = ["All", "Offense", "Defense", "Utility"];
    private static readonly HashSet<string> MegaStoneIds = SpeciesDisplayCatalog.MegaEvolutions.Select(route => route.ItemId).ToHashSet();
    private string? summaryHeldItem;
    private string heldSearch = "";
    private int heldFilter, heldPage;
    private List<ShopItemDto>? heldSource;
    private ShopItemDto[] filteredHeld = [];

    private ShopItemDto? EquippedItem(PokemonDto pokemon) => CatalogItem(pokemon.HeldItem);

    private static (int Filter, string Hint) HeldEffect(ShopItemDto item) => item.Id switch
    {
        "choicespecs" => (1, "Sp. Atk ×1.5"),
        "choiceband" => (1, "Attack ×1.5"),
        "choicescarf" => (1, "Speed ×1.5"),
        "lifeorb" => (1, "Damage ×1.3"),
        "expertbelt" => (1, "Super effective"),
        "loadeddice" => (1, "Multi-hit moves"),
        "weaknesspolicy" or "throatspray" or "liechiberry" or "petayaberry" or "salacberry" or "boosterenergy" => (1, "Stat boost"),
        "powerherb" => (1, "Skip charging"),
        "leftovers" or "blacksludge" => (2, "Passive healing"),
        "focussash" => (2, "Survive a hit"),
        "assaultvest" => (2, "Sp. Def ×1.5"),
        "eviolite" => (2, "Boost defenses"),
        "rockyhelmet" => (2, "Contact damage"),
        "heavydutyboots" => (2, "Ignore hazards"),
        "airballoon" => (2, "Ground immunity"),
        "sitrusberry" => (2, "Restore HP"),
        "lumberry" or "chestoberry" => (2, "Status recovery"),
        "covertcloak" or "safetygoggles" or "mentalherb" or "whiteherb" => (2, "Protection"),
        "soothebell" => (3, "Friendship"),
        "everstone" => (3, "Block evolution"),
        "amuletcoin" => (3, "Prize money"),
        "lightclay" => (3, "Longer screens"),
        "damprock" or "heatrock" or "smoothrock" or "icyrock" => (3, "Longer weather"),
        "terrainextender" => (3, "Longer terrain"),
        "flameorb" => (3, "Burns holder"),
        "toxicorb" => (3, "Poisons holder"),
        "adamantcrystal" or "lustrousglobe" or "griseouscore" or "rustedsword" or "rustedshield" or "redorb" or "blueorb" => (3, "Form change"),
        _ when item.Category == "evolution" => (3, "Evolution"),
        _ when item.Id.EndsWith("drive", StringComparison.Ordinal) => (3, "Techno Blast"),
        _ when item.Id.EndsWith("berry", StringComparison.Ordinal) => (2, "Type resistance"),
        _ when item.Id.EndsWith("iumz", StringComparison.Ordinal) => (1, "Z-Move"),
        _ when item.Id.EndsWith("plate", StringComparison.Ordinal) => (1, "Type boost"),
        _ when item.Id.EndsWith("memory", StringComparison.Ordinal) || item.Id.EndsWith("mask", StringComparison.Ordinal) => (3, "Form change"),
        _ when MegaStoneIds.Contains(item.Id) => (3, "Mega Evolution"),
        _ => (3, item.Description)
    };

    private ShopItemDto[] HeldChoices()
    {
        var owned = GetHeldItems();
        if (ReferenceEquals(heldSource, owned)) return filteredHeld;
        heldSource = owned;
        var query = heldSearch.Trim();
        return filteredHeld = owned.Where(item =>
        {
            var (group, hint) = HeldEffect(item);
            return (heldFilter == 0 || heldFilter == group) &&
                (query.Length == 0 || item.Name.Contains(query, StringComparison.OrdinalIgnoreCase)
                || item.Description.Contains(query, StringComparison.OrdinalIgnoreCase)
                || hint.Contains(query, StringComparison.OrdinalIgnoreCase));
        }).OrderBy(item => item.Name, StringComparer.OrdinalIgnoreCase).ToArray();
    }

    private void DrawHeldItemManagement(PokemonDto pokemon, bool locked)
    {
        ShopItemDto? selected = null;
        SummaryColumns("HeldCatalog", () =>
        {
            ImGui.SetNextItemWidth(-1);
            var changed = ImGui.InputTextWithHint("##HeldSearch", "Search items or effects...", ref heldSearch, 100);
            var filter = SummarySegments("HeldFilter", HeldFilters, heldFilter);
            if (filter >= 0) heldFilter = filter;
            if (changed || filter >= 0) { heldPage = 0; heldSource = null; summaryHeldItem = null; }
            var choices = HeldChoices();
            var columns = ImGui.GetContentRegionAvail().X >= 352 * CompanionScale ? 2 : 1;
            var size = columns * 4;
            if (choices.Length == 0)
            {
                ImGui.TextWrapped(GetHeldItems().Count == 0 ? "No held items in your Bag." : "No items match this search or filter.");
                return;
            }
            var index = Array.FindIndex(choices, entry => entry.Id == summaryHeldItem);
            if (index >= 0) heldPage = index / size;
            heldPage = Math.Clamp(heldPage, 0, (choices.Length - 1) / size);
            var start = heldPage * size;
            var end = Math.Min(choices.Length, start + size);
            if (index < 0) index = start;
            if (ImGui.BeginTable("HeldItems", columns, ImGuiTableFlags.SizingStretchSame))
            {
                for (var i = start; i < end; i++)
                {
                    ImGui.TableNextColumn();
                    var item = choices[i];
                    ImGui.PushID(item.Id);
                    if (SummaryTile(item.Name, HeldEffect(item).Hint, item.Id, trailing: $"×{InventoryCount(item.Id)}",
                            selected: i == index, tooltip: item.Description, height: 59)) index = i;
                    ImGui.PopID();
                }
                ImGui.EndTable();
            }
            var previous = heldPage;
            heldPage = SummaryPager(heldPage, choices.Length, size);
            selected = choices[heldPage == previous ? index : heldPage * size];
            summaryHeldItem = selected.Id;
        }, bottom =>
        {
            var current = EquippedItem(pokemon);
            ImGui.TextColored(CompanionAccent, "EQUIPPED");
            if (pokemon.HeldItem.Length > 0)
            {
                ImGui.SameLine();
                ImGui.BeginDisabled(locked);
                if (DrawAccentSmallButton("Remove", CompanionMuted))
                    Run(() => SetHeldItem(pokemon.Id, null), "Returning held item to your Bag...");
                ImGui.EndDisabled();
                SummaryItemHeading(pokemon.HeldItem, current?.Name ?? pokemon.HeldItem);
                if (current is not null) ImGui.TextWrapped(current.Description);
            }
            else ImGui.TextDisabled("No item equipped.");
            if (selected is not { } target) return;
            ImGui.Separator();
            ImGui.TextColored(CompanionAccent, "SELECTED");
            SummaryItemHeading(target.Id, target.Name);
            ImGui.TextWrapped(target.Description);
            var same = target.Id == pokemon.HeldItem;
            if (!same && pokemon.HeldItem.Length != 0)
                ImGui.TextWrapped($"{current?.Name ?? pokemon.HeldItem} returns to your Bag.");
            if (SummaryApply(same ? "Already equipped" : $"Equip {target.Name}", !locked && !same && InventoryCount(target.Id) > 0, bottom: bottom))
                Run(() => SetHeldItem(pokemon.Id, target.Id), $"Equipping {target.Name}...");
        });
    }
}
