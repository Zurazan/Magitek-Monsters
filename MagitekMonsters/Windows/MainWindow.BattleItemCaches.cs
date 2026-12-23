using System;
using System.Collections.Generic;
using MagitekMonsters.Models;
using MagitekMonsters.Services;

namespace MagitekMonsters.Windows;

public sealed partial class MainWindow
{
    private static readonly string[] BattlePockets = ["Healing", "Status", "PP"];
    private List<ShopItemDto>? battleItemCatalog;
    private List<InventoryEntryDto>? battleItemInventory;
    private Dictionary<string, int>? battleItemRogueBag;
    private List<ShopItemDto> battleMedicine = [], battleHealing = [], battleStatus = [], battlePp = [], battleBalls = [], battleHeld = [];

    private void EnsureBattleItems()
    {
        var rogueBag = mainSection == RogueSection && rogueState?.Run?.Battle is not null ? rogueState.Run.Bag : null;
        var inventory = rogueBag is null ? trainer?.Inventory : null;
        var sameRogueStock = ReferenceEquals(battleItemRogueBag, rogueBag) || SameRogueStock(battleItemRogueBag, rogueBag);
        battleItemRogueBag = rogueBag;
        if (ReferenceEquals(battleItemCatalog, itemCatalog) && ReferenceEquals(battleItemInventory, inventory) && sameRogueStock) return;
        battleItemCatalog = itemCatalog; battleItemInventory = inventory;
        battleMedicine = []; battleHealing = []; battleStatus = []; battlePp = []; battleBalls = []; battleHeld = [];
        if (inventory is null && rogueBag is null) return;
        foreach (var item in itemCatalog)
        {
            if (BattleItemCount(item.Id) <= 0) continue;
            if (item.Category == "ball") battleBalls.Add(item);
            if (item.Category == "held" || item.CanBeHeld) battleHeld.Add(item);
            if (item.Category != "healing" || string.IsNullOrWhiteSpace(item.BattleEffect)) continue;
            battleMedicine.Add(item);
            switch (BattleBag.Pocket(item))
            {
                case "Status": battleStatus.Add(item); break;
                case "PP": battlePp.Add(item); break;
                default: battleHealing.Add(item); break;
            }
        }
    }

    private static bool SameRogueStock(Dictionary<string, int>? old, Dictionary<string, int>? current)
    {
        if (old is null || current is null || old.Count != current.Count) return false;
        foreach (var (id, count) in old)
            if (!current.TryGetValue(id, out var quantity) || (quantity > 0) != (count > 0)) return false;
        return true;
    }

    private int BattleItemCount(string id) => mainSection == RogueSection && rogueState?.Run?.Battle is not null
        ? rogueState.Run.Bag.GetValueOrDefault(id) : InventoryCount(id);
    private List<ShopItemDto> GetBattleMedicine() { EnsureBattleItems(); return battleMedicine; }
    private List<ShopItemDto> GetBattlePocket(string pocket)
    {
        EnsureBattleItems();
        return pocket switch { "Status" => battleStatus, "PP" => battlePp, _ => battleHealing };
    }
    private List<ShopItemDto> GetBattleBalls() { EnsureBattleItems(); return battleBalls; }
    private List<ShopItemDto> GetHeldItems() { EnsureBattleItems(); return battleHeld; }
    private void ResetBattleItemCaches()
    {
        battleItemCatalog = null; battleItemInventory = null; battleItemRogueBag = null;
        battleMedicine = []; battleHealing = []; battleStatus = []; battlePp = []; battleBalls = []; battleHeld = [];
        inventoryCountSource = null; inventoryCounts = new(StringComparer.Ordinal);
    }
}
