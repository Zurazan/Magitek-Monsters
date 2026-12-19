using System;
using System.Linq;
using Dalamud.Bindings.ImGui;
using MagitekMonsters.Models;
using MagitekMonsters.Services;

namespace MagitekMonsters.Windows;

public sealed partial class MainWindow
{
    private static readonly (string Label, string Id)[] MartCategories = BagInventory.Pockets[..^1];
    private static readonly (string Label, string Id)[] TokenCategories =
        [("All", ""), ("Poké Balls", "ball"), ("Backgrounds", TrainerCard.BackgroundCategory), ("Foils", TrainerCard.FoilCategory),
            ("Send-out effects", TrainerCard.SendOutCategory), ("Box skins", BoxSkins.Category)];
    private ShopCatalogBrowser<ShopItemDto>? moneyCatalog, tokenCatalog;
    private ShopCatalogBrowser<ShopItemDto> MoneyCatalog => moneyCatalog ??= new(item => item.Id, DrawCatalogArtwork);
    private ShopCatalogBrowser<ShopItemDto> TokenCatalog => tokenCatalog ??= new(item => item.Id, DrawCatalogArtwork);
    private string purchaseOwner = string.Empty;
    private int purchaseUnitPrice;
    private string purchaseCurrency = string.Empty;
    private int shopExchange;
    private bool shopCompact;
    private static readonly string[] ShopExchanges = ["Items", "Rank Token Exchange", "Prize Exchange", "Collection Exchange"];

    private void ResetMartCatalog()
    {
        moneyCatalog = tokenCatalog = null;
        pendingPurchase = null; requestPurchase = false; purchaseOwner = purchaseCurrency = string.Empty;
        pendingShopPurchase = null;
        shopExchange = 0; shopCompact = false;
        prizeExchange = collectionExchange = null;
        pendingExchangePurchase = null;
        pendingPrizePurchase = null;
        requestExchangePurchase = false;
        openCollectionExchange = false;
        requestedCosmeticPreview = previewCosmeticId = null;
        previewBackgroundId = previewFoilId = "";
        requestedSendOutPreview = activeSendOutPreview = null;
        previewBoxSkinId = null;
    }

    private void DrawCompactShop()
    {
        var requested = Array.IndexOf(ShopExchanges, requestedShopTab);
        if (requested >= 0) shopExchange = requested;
        if (openCollectionExchange) { shopExchange = 3; openCollectionExchange = false; }
        requestedShopTab = null;
        ImGui.SetNextItemWidth(-1);
        if (ImGui.BeginCombo("##ShopExchange", ShopExchanges[shopExchange]))
        {
            for (var index = 0; index < ShopExchanges.Length; index++)
                if (ImGui.Selectable(ShopExchanges[index], shopExchange == index)) shopExchange = index;
            ImGui.EndCombo();
        }
        if (shopExchange == 0) DrawCompanionItemShop(rankTokensOnly: false);
        else if (shopExchange == 1) DrawCompanionItemShop(true);
        else if (shopExchange == 2) DrawPrizeExchange();
        else DrawCollectionExchange();
        DrawPurchaseConfirmation();
    }

    private void DrawCompanionItemShop(bool rankTokensOnly)
    {
        if (trainer is not { } current) return;
        var browser = rankTokensOnly ? TokenCatalog : MoneyCatalog;
        var currency = rankTokensOnly ? "RT" : "¥";
        var balance = rankTokensOnly ? current.PvpProfile.RankTokens?.Balance ?? 0 : current.Currency;
        ImGui.PushID(rankTokensOnly ? "TokenCatalog" : "MoneyCatalog");
        if (!rankTokensOnly)
        {
            if (DrawAccentSmallButton("BP Exchange", CompanionMuted)) OpenFrontier(exchange: true);
            if (ImGui.IsItemHovered()) ImGui.SetTooltip("Competitive rewards are in Battle Frontier > BP Exchange.");
            ImGui.SameLine();
        }
        ImGui.BeginDisabled(busy);
        if (DrawAccentSmallButton("Refresh shop", CompanionMuted)) Run(RefreshShop, "Refreshing shop...");
        ImGui.EndDisabled();
        ImGui.Spacing();
        if (!rankTokensOnly) browser.DrawCategories(MartCategories);
        else if (shop.Any(item => BoxSkins.IsCosmeticUnlock(item.Category))) browser.DrawCategories(TokenCategories);
        browser.DrawSearch(rankTokensOnly ? "Search Rank Token rewards..." : "Search items, descriptions or moves...");
        var items = GetMartItems(rankTokensOnly, browser.Category, browser.Search);
        browser.Draw(items, "items", Tile, Details, Buy, CatalogFooterHeight(quantities: true));
        ImGui.PopID();
        if (rankTokensOnly)
        {
            DrawShopCosmeticPreview();
            DrawSendOutPreview();
        }

        CatalogTile Tile(ShopItemDto item) => new(item.Name, item.Description, item.Id, null, CatalogPrice(currency, item.Price),
            BoxSkins.IsCosmeticUnlock(item.Category) ? InventoryCount(item.Id) > 0 ? "Unlocked" : "Permanent unlock" : $"Bag {InventoryCount(item.Id):N0}",
            CompanionMuted, WideArtwork: BoxSkins.IsCosmeticUnlock(item.Category));

        void Details(ShopItemDto item)
        {
            if (!BoxSkins.IsCosmeticUnlock(item.Category))
            {
                DrawItemCatalogDetails(item, item.Description, item.BpPrice is int bp ? $"Also available for {bp:N0} BP in Battle Frontier." : null);
                return;
            }
            if (item.Category == BoxSkins.Category)
            {
                DrawGoalText(item.Description, CompanionMuted);
                if (InventoryCount(item.Id) == 0 && DrawAccentSmallButton("Preview in PC Storage", CompanionAccent))
                    PreviewBoxSkin(item.Id, fromExchange: true);
                return;
            }
            if (item.Category == TrainerCard.SendOutCategory)
            {
                ImGui.TextDisabled("Poké Ball send-out effect");
                DrawGoalText(item.Description, CompanionMuted);
                if (DrawAccentSmallButton("Preview send-out", CompanionAccent)) requestedSendOutPreview = item.Id;
                return;
            }
            ImGui.TextDisabled(item.Category == TrainerCard.BackgroundCategory ? "Trainer Card background" : "Trainer Card foil");
            DrawGoalText(item.Description, CompanionMuted);
            if (DrawAccentSmallButton("Preview on my card", CompanionAccent)) requestedCosmeticPreview = item.Id;
        }

        void Buy(ShopItemDto item)
        {
            var owned = InventoryCount(item.Id);
            var disabled = busy || pendingShopPurchase is not null;
            int quantity;
            if (BoxSkins.IsCosmeticUnlock(item.Category))
            {
                if (owned > 0)
                {
                    ImGui.TextColored(PokemonGreen, "Unlocked");
                    if (item.Category == BoxSkins.Category)
                    {
                        if (DrawAccentSmallButton("Open in PC Storage", CompanionAccent)) PreviewBoxSkin(item.Id, fromExchange: true);
                    }
                    else if (DrawAccentSmallButton("Open card editor", CompanionAccent)) OpenCardAppearance(item.Category, item.Id);
                    return;
                }
                var quote = MartCatalog.Quote(item, owned, 1, balance);
                DrawClippedText(CatalogPrice(currency, item.Price), ImGui.GetContentRegionAvail().X, PokemonYellow);
                DrawCatalogBalance(currency, quote, ImGui.GetContentRegionAvail().X);
                if (!DrawCatalogBuyButton("Unlock", quote, disabled)) return;
                quantity = 1;
            }
            else
            {
                var cost = new CatalogCost(item.Price, item.MaxOwned, owned, balance, currency);
                if (DrawCatalogPurchase(cost, MartQuantities, ref browser.Quantity, disabled) is not int count) return;
                quantity = count;
            }
            pendingPurchase = item;
            pendingPurchaseQuantity = quantity;
            requestPurchase = true;
            purchaseOwner = current.User.Id;
            purchaseUnitPrice = item.Price;
            purchaseCurrency = item.Currency;
        }
    }
}
