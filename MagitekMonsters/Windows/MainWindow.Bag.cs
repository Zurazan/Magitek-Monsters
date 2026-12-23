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
    private string bagSearch = string.Empty;
    private int bagPocket;
    private int bagPage;
    private string? selectedBagItem;
    private string? bagPokemonId;
    private string? requestedShopTab;
    private List<InventoryEntryDto>? bagInventorySource;
    private List<ShopItemDto>? bagCatalogSource;
    private List<CollectionRewardDto>? bagRewardsSource;
    private List<BagEntry> bagOwned = [];

    private List<BagEntry> OwnedBag()
    {
        if (!ReferenceEquals(bagInventorySource, trainer!.Inventory) || !ReferenceEquals(bagCatalogSource, itemCatalog)
            || !ReferenceEquals(bagRewardsSource, collectionRewards))
        {
            bagOwned = BagInventory.Owned(trainer.Inventory, itemCatalog, collectionRewards);
            bagInventorySource = trainer.Inventory; bagCatalogSource = itemCatalog; bagRewardsSource = collectionRewards;
        }
        return bagOwned;
    }

    private void DrawBag()
    {
        if (trainer is null) return;
        var owned = OwnedBag();
        DrawSectionHeader("Bag", $"{owned.Count:N0} item types / {owned.Sum(entry => (long)entry.Quantity):N0} items owned");
        DrawBagFilters(owned, BagInventory.Pockets, ref bagPocket, ref bagPage, ref bagSearch);
        var entries = GetBagItems(owned);
        DrawBagPanels(entries, ref selectedBagItem, ref bagPage,
            owned.Count == 0 ? "Your Bag is empty. Visit the Poké Mart or earn rewards to stock up." : "No owned items match this pocket and search.",
            DrawBagDetails);
    }

    private void DrawBagPanels(List<BagEntry> entries, ref string? selection, ref int page, string emptyMessage, Action<BagEntry> drawDetails)
    {
        var scale = CompanionScale;
        var requestedId = selection;
        var selected = entries.Find(entry => entry.Item.Id == requestedId);
        selection = selected?.Item.Id ?? entries.FirstOrDefault()?.Item.Id;
        ImGui.Spacing();
        var layout = CompanionLayout.Selection(ImGui.GetContentRegionAvail().X, ImGui.GetContentRegionAvail().Y, scale);
        var listHeight = layout.SideBySide ? layout.Height : Math.Min(340 * scale, Math.Max(120 * scale, layout.Height * 0.5f));
        ImGui.PushStyleVar(ImGuiStyleVar.WindowPadding, Vector2.Zero);
        ImGui.BeginChild("BagItems", new Vector2(layout.ListWidth, listHeight), false);
        DrawPager("Bag", ref page, entries.Count, 12);
        if (entries.Count == 0) ImGui.TextWrapped(emptyMessage);
        foreach (var entry in entries.Skip(page * 12).Take(12))
            if (DrawBagItemRow(entry, entry.Item.Id == selection)) selection = entry.Item.Id;
        ImGui.EndChild();
        ImGui.PopStyleVar();
        if (layout.SideBySide) ImGui.SameLine(0, 12 * scale); else ImGui.Spacing();
        ImGui.PushStyleVar(ImGuiStyleVar.WindowPadding, new Vector2(12, 12) * scale);
        ImGui.PushStyleColor(ImGuiCol.ChildBg, CompanionSurface);
        ImGui.BeginChild("BagDetails", new Vector2(layout.DetailWidth, layout.SideBySide ? layout.Height : 360 * scale), false);
        var selectedId = selection;
        selected = entries.Find(entry => entry.Item.Id == selectedId);
        if (selected is null) ImGui.TextWrapped("Select an owned item to see its details and where to use it.");
        else drawDetails(selected);
        ImGui.EndChild();
        ImGui.PopStyleColor(); ImGui.PopStyleVar();
    }

    private static void DrawBagFilters(List<BagEntry> owned, (string Label, string Id)[] pockets, ref int selected, ref int page, ref string search)
    {
        selected = Math.Clamp(selected, 0, pockets.Length - 1);
        var right = ImGui.GetCursorScreenPos().X + ImGui.GetContentRegionAvail().X;
        for (var index = 0; index < pockets.Length; index++)
        {
            var pocket = pockets[index];
            if (index > 0) SameLineIfFits(pocket.Label, right);
            if (DrawAccentSmallButton(pocket.Label, selected == index ? CompanionAccent : CompanionMuted))
            {
                selected = index;
                page = 0;
            }
            if (ImGui.IsItemHovered())
            {
                var count = pocket.Id.Length == 0 ? owned.Count : owned.Count(entry => BagInventory.Pocket(entry.Item) == pocket.Id);
                ImGui.SetTooltip($"{count:N0} item type{(count == 1 ? "" : "s")}");
            }
        }
        ImGui.Spacing();
        ImGui.SetNextItemWidth(-1);
        if (ImGui.InputTextWithHint("##BagSearch", "Search owned items or descriptions...", ref search, 100)) page = 0;
    }

    private bool DrawBagItemRow(BagEntry entry, bool selected)
    {
        var scale = CompanionScale;
        ImGui.PushID(entry.Item.Id);
        var min = ImGui.GetCursorScreenPos();
        var width = Math.Max(1, ImGui.GetContentRegionAvail().X);
        var height = Math.Max(70 * scale, ImGui.GetTextLineHeight() * 2 + 26 * scale);
        var clicked = ImGui.InvisibleButton("SelectBagItem", new Vector2(width, height));
        var hover = ImGui.IsItemHovered();
        if (hover) ImGui.SetMouseCursor(ImGuiMouseCursor.Hand);
        var after = ImGui.GetCursorScreenPos();
        var draw = ImGui.GetWindowDrawList();
        draw.AddRectFilled(min, min + new Vector2(width, height), ImGui.GetColorU32(selected ? new Vector4(0.14f, 0.17f, 0.22f, 1) : CompanionSurface), 4 * scale);
        if (selected || hover) draw.AddRect(min, min + new Vector2(width, height), ImGui.GetColorU32(CompanionAccent with { W = selected ? 0.65f : 0.4f }), 4 * scale);
        ImGui.SetCursorScreenPos(min + new Vector2(12, 14) * scale);
        DrawItemImage(entry.Item.Id, new Vector2(40 * scale));
        var quantity = $"x{entry.Quantity:N0}";
        var quantityWidth = ImGui.CalcTextSize(quantity).X;
        ImGui.SetCursorScreenPos(min + new Vector2(64, 12) * scale);
        DrawClippedText(entry.Item.Name, Math.Max(1, width - 84 * scale - quantityWidth), ImGui.GetStyle().Colors[(int)ImGuiCol.Text]);
        ImGui.SetCursorScreenPos(min + new Vector2(64, 36) * scale);
        DrawClippedText(BagInventory.PocketLabel(entry.Item), Math.Max(1, width - 76 * scale), CompanionMuted);
        ImGui.SetCursorScreenPos(new Vector2(min.X + width - quantityWidth - 12 * scale, min.Y + 12 * scale));
        ImGui.TextColored(CompanionAccent, quantity);
        ImGui.SetCursorScreenPos(after);
        ImGui.PopID();
        return clicked;
    }

    private void DrawBagItemInfo(BagEntry entry)
    {
        var item = entry.Item;
        DrawItemImage(item.Id, new Vector2(64 * CompanionScale));
        ImGui.TextWrapped(item.Name);
        ImGui.TextColored(CompanionAccent, $"Owned: {entry.Quantity:N0}");
        ImGui.TextDisabled(BagInventory.PocketLabel(item));
        ImGui.Spacing(); ImGui.Separator(); ImGui.Spacing();
        ImGui.TextWrapped(item.Description);
    }

    private void DrawBagDetails(BagEntry entry)
    {
        var item = entry.Item; var scale = CompanionScale;
        DrawBagItemInfo(entry);
        if (item.AcquisitionNote.Length > 0)
        {
            ImGui.Spacing(); ImGui.TextColored(CompanionMuted, "How to obtain");
            ImGui.TextWrapped(item.AcquisitionNote);
        }
        ImGui.Spacing(); ImGui.Separator(); ImGui.Spacing();
        var action = BagInventory.Action(item);
        if (!entry.Known) { ImGui.TextWrapped("Item details will return when the catalog is available."); return; }
        if (action == BagAction.Passive)
        {
            ImGui.TextColored(PokemonGreen, "Active while owned");
            ImGui.TextWrapped("This key item works automatically. It does not need to be used or equipped.");
        }
        else if (action == BagAction.BattleEquipment)
        {
            ImGui.TextColored(CompanionAccent, "Permanent battle equipment");
            ImGui.TextWrapped("Keep this in your Bag. Select its mechanic from Fight when the battle allows it. It is not held by a Pokémon or consumed on use.");
        }
        else if (action is BagAction.Medicine or BagAction.Catch)
        {
            var catchItem = action == BagAction.Catch;
            ImGui.TextWrapped(catchItem ? "Use from Catch during a wild battle. Boss capture opportunities still require a victory first." : "Use from Bag during PvE battles, subject to the challenge's medicine rules. Outside combat, visit the Pokémon Center from Party.");
            var available = battle is { Status: "active" } && (!catchItem || battle.Kind == "wild");
            ImGui.BeginDisabled(busy || !available);
            if (DrawAccentButton(catchItem ? "Open battle Catch" : "Open battle Bag", new Vector2(-1, 32 * scale), CompanionAccent)) OpenBattleFromBag(item, catchItem);
            ImGui.EndDisabled();
            if (ImGui.IsItemHovered(ImGuiHoveredFlags.AllowWhenDisabled)) ImGui.SetTooltip(available ? "Open the battle menu with this item selected." : catchItem ? "Start or resume a wild battle first." : "Start or resume a PvE battle first. Bag items cannot be used in PvP.");
        }
        else if (action != BagAction.None)
        {
            ImGui.TextWrapped(action switch
            {
                BagAction.Evolution => "Choose a Pokémon, then check its evolution or form requirements. The item is only consumed when you confirm a valid action.",
                BagAction.HeldItem => "Choose a Pokémon and give it a held item. Held items can be used in PvE and PvP when the format permits them.",
                BagAction.Moves => "Choose a Pokémon and open its move licenses. Compatibility and replacement choices are checked there.",
                _ => "Choose a Pokémon and open training. Stat limits and required quantities are checked before using an item."
            });
            DrawBagPokemonActions(item, action);
        }
        else ImGui.TextWrapped("This item has no direct Bag action.");
        ImGui.Spacing();
        var collectionItem = collectionRewards.Any(reward => reward.Kind == "item" && reward.Id == item.Id);
        var shopLabel = collectionItem ? "Open Collection Exchange" : item.BpOnly ? "Open BP Exchange" : item.Currency == "rank-tokens" ? "Open Rank Token Exchange" : "Open Poké Mart";
        if (DrawAccentButton(shopLabel, new Vector2(-1, 30 * scale), CompanionAccent))
        {
            if (item.BpOnly)
            {
                FrontierItems.Focus($"item-{item.Id}", item.Name, "");
                OpenFrontier(exchange: true);
            }
            else if (collectionItem) { openCollectionExchange = true; mainSection = 5; }
            else
            {
                requestedShopTab = item.Currency == "rank-tokens" ? "Rank Token Exchange" : "Items";
                if (item.Currency == "rank-tokens")
                    TokenCatalog.Focus(item.Id, item.Name, "");
                else
                {
                    var pocket = BagInventory.Pocket(item);
                    MoneyCatalog.Focus(item.Id, item.Name, pocket == "other" ? "" : pocket);
                }
                mainSection = 5;
            }
        }
    }

    private void DrawBagPokemonActions(ShopItemDto item, BagAction action)
    {
        var party = GetOrderedParty();
        var pokemon = Array.Find(party, member => member.Id == bagPokemonId) ?? party.FirstOrDefault();
        bagPokemonId = pokemon?.Id;
        ImGui.SetNextItemWidth(-1);
        if (ImGui.BeginCombo("##BagPokemon", pokemon is null ? "No party Pokémon" : $"{pokemon.Nickname} / Lv. {pokemon.Level}"))
        {
            foreach (var option in party)
                if (ImGui.Selectable($"{option.Nickname} / Lv. {option.Level}##{option.Id}", option.Id == bagPokemonId))
                {
                    pokemon = option;
                    bagPokemonId = option.Id;
                }
            ImGui.EndCombo();
        }
        ImGui.BeginDisabled(CollectionLocked || pokemon is null || pokemon.FusionHostId.Length > 0);
        var (panel, label) = action switch
        {
            BagAction.Evolution => (PokemonSummaryPanel.Evolution, "Open evolution & forms"),
            BagAction.HeldItem => (PokemonSummaryPanel.HeldItem, "Open held item"),
            BagAction.Moves => (PokemonSummaryPanel.Tutor, "Open move licenses"),
            _ => (PokemonSummaryPanel.Training, "Open training")
        };
        if (DrawAccentButton(label, new Vector2(-1, 32 * CompanionScale), CompanionAccent) && pokemon is not null)
        {
            var tool = item.TrainingEffect?.Kind switch
            {
                "iv" => PokemonTrainingTool.BottleCap,
                "ivs" => PokemonTrainingTool.GoldBottleCap,
                "ev" or "ev-reset" => PokemonTrainingTool.Evs,
                "mint" => PokemonTrainingTool.Nature,
                "ability-capsule" or "ability-patch" => PokemonTrainingTool.Ability,
                "tera" => PokemonTrainingTool.Tera,
                "gigantamax" => PokemonTrainingTool.Gigantamax,
                _ => PokemonTrainingTool.RareCandy
            };
            OpenPokemonSummary(pokemon.Id, panel, tool, item.Id);
        }
        if (item.CanBeHeld && action != BagAction.HeldItem && DrawAccentButton("Manage held item", new Vector2(-1, 30 * CompanionScale), CompanionAccent) && pokemon is not null)
            OpenPokemonSummary(pokemon.Id, PokemonSummaryPanel.HeldItem, itemId: item.Id);
        ImGui.EndDisabled();
        if (CollectionLocked) ImGui.TextWrapped("Finish your battle, run or matchmaking before changing Pokémon.");
        if (DrawAccentButton("Open PC Storage", new Vector2(-1, 30 * CompanionScale), CompanionAccent)) mainSection = 2;
        ImGui.TextWrapped("Manage boxed Pokémon from PC Storage.");
    }

    private void OpenBattleFromBag(ShopItemDto item, bool catchItem)
    {
        if (battle is not { Status: "active" } current) return;
        mainSection = current.Kind == "wild" ? 0 : BattleResultDestination(current).Section ?? 3;
        battleMenu = catchItem ? BattleMenu.Catch : BattleMenu.Bag;
        battleMenuStamp = (current.Id, current.Turn, current.PlayerActive?.Ident);
        if (catchItem) battleBallId = item.Id; else battleMedicineId = item.Id;
    }
}
