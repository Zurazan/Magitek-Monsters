using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using MagitekMonsters.Models;
using MagitekMonsters.Services;

namespace MagitekMonsters.Windows;

public sealed partial class MainWindow
{
    private bool openCardAppearance;
    private string? requestedCosmeticPreview, previewCosmeticId;
    private string previewBackgroundId = "", previewFoilId = "";

    private void OpenCardAppearance(string category, string itemId)
    {
        mainSection = 14;
        openTrainerProfileTab = openTrainerWallet = false;
        openCardAppearance = true;
        cardSection = category switch
        {
            TrainerCard.FoilCategory => CardSection.Foil,
            TrainerCard.SendOutCategory => CardSection.Effect,
            _ => CardSection.Background
        };
        revealCardCosmetic = itemId;
    }

    private OwnedCosmetics? ownedCosmetics;

    private sealed class OwnedCosmetics(TrainerSnapshotDto owner, List<ShopItemDto> catalog)
    {
        private readonly List<InventoryEntryDto> inventory = owner.Inventory;
        private readonly string[] titles = owner.TitleIds.ToArray();
        private readonly Dictionary<string, (string Name, string Category)> labels = [];
        public readonly Dictionary<string, List<(string Id, string Name)>> Choices = new()
        {
            [TrainerCard.BackgroundCategory] = [],
            [TrainerCard.FoilCategory] = [],
            [TrainerCard.SendOutCategory] = []
        };

        public bool Matches(TrainerSnapshotDto current, List<ShopItemDto> shop) =>
            ReferenceEquals(catalog, shop) && ReferenceEquals(inventory, current.Inventory)
            && titles.SequenceEqual(current.TitleIds);

        public void Add(string id, string name, string category)
        {
            if (labels.TryAdd(id, (name, category))) Choices[category].Add((id, name));
        }

        public string? Find(string? id, string category) =>
            id is not null && labels.TryGetValue(id, out var item) && item.Category == category ? id : null;

        public string Label(string? id, string empty) =>
            id is not null && labels.TryGetValue(id, out var item) ? item.Name : empty;
    }

    private void PrepareCardCosmetics(TrainerSnapshotDto current)
    {
        if (ownedCosmetics?.Matches(current, shop) == true) return;
        ownedCosmetics = new(current, shop);
        foreach (var award in TrainerCard.AwardCosmetics)
            if (current.TitleIds.Contains(award.TitleId)) ownedCosmetics.Add(award.Id, award.Name, award.Category);
        foreach (var item in shop)
            if (TrainerCard.IsCosmetic(item.Category) && InventoryCount(item.Id) > 0)
                ownedCosmetics.Add(item.Id, item.Name, item.Category);
    }

    private string CosmeticLabel(string? id, string empty) => ownedCosmetics!.Label(id, empty);

    private void DrawCosmeticGallery(TrainerCardPreferences preferences, string category, string label, string? selected, ref int page)
    {
        var background = category == TrainerCard.BackgroundCategory;
        var effect = category == TrainerCard.SendOutCategory;
        var scale = CompanionScale;
        var width = ImGui.GetContentRegionAvail().X;
        var columns = width < 430 * scale ? 2 : 3;
        var pageSize = columns * 2;
        var cardCosmetics = ownedCosmetics!.Choices[category];
        if (revealCardCosmetic is { Length: > 0 } reveal)
        {
            page = Math.Max(0, cardCosmetics.FindIndex(item => item.Id == reveal)) / pageSize;
            revealCardCosmetic = null;
        }
        var colours = background && cardCosmetics.Count == 0;
        var count = colours ? TrainerCard.ColorNames.Count : cardCosmetics.Count;
        CardGalleryHeader(colours ? "Card colours" : label, count, pageSize, ref page);
        var size = CardTileSize(columns, 2, footer: true);
        var line = ImGui.GetTextLineHeight();
        var artSize = size - new Vector2(4, line + 10 * scale);
        if (count == 0)
        {
            var empty = effect ? "No send-out effects unlocked yet." : "No foil frames unlocked yet.";
            CardText(empty, ImGui.GetCursorScreenPos() + new Vector2(0, size.Y - line), width, CompanionMuted, true);
        }
        for (var i = 0; i < pageSize && page * pageSize + i < count; i++)
        {
            var index = page * pageSize + i;
            var (id, name) = colours ? ("", TrainerCard.ColorNames[index]) : cardCosmetics[index];
            var active = colours ? string.IsNullOrEmpty(selected) && preferences.Color == index : id == selected;
            if (CardTile(i, columns, size, active, out var min) && !active)
            {
                if (colours) preferences.Color = index;
                Equip(id);
            }
            if (ImGui.IsItemHovered() && ImGui.CalcTextSize(name).X > size.X - 8) ImGui.SetTooltip(name);
            var draw = ImGui.GetWindowDrawList();
            var origin = min + new Vector2(2);
            draw.PushClipRect(origin, origin + artSize, true);
            if (colours)
            {
                var accent = TrainerCardColor(index);
                draw.AddRectFilled(origin, origin + artSize, ImGui.GetColorU32(Vector4.Lerp(CompanionSurface, accent, .08f)));
                draw.AddRectFilled(origin, new(origin.X + artSize.X, origin.Y + artSize.Y * .52f), ImGui.GetColorU32(accent), 2);
            }
            else DrawCosmeticSwatchAt(id, origin, artSize);
            draw.PopClipRect();
            if (active)
            {
                var check = min + new Vector2(size.X - 15 * scale, 15 * scale);
                draw.AddRectFilled(check - new Vector2(9 * scale), check + new Vector2(9 * scale), ImGui.GetColorU32(CompanionAccent), 3);
                CardIcon(FontAwesomeIcon.Check, check, CompanionSurface);
            }
            CardText(name, min + new Vector2(4, size.Y - line - 5 * scale), size.X - 8, active ? CompanionAccent : Vector4.One, true);
        }

        CardGalleryFooter();
        var exchange = width >= 480 * scale ? "RT exchange" : "Shop";
        var frame = ImGui.GetFrameHeight();
        var gap = ImGui.GetStyle().ItemSpacing.X;
        var button = ImGui.CalcTextSize(exchange).X + ImGui.GetStyle().FramePadding.X * 2;
        var right = ImGui.GetCursorPosX() + width;
        if (background && !colours)
        {
            if (width >= 490 * scale)
            {
                ImGui.AlignTextToFramePadding();
                ImGui.TextUnformatted("Card colour");
                ImGui.SameLine();
            }
            var available = ImGui.GetContentRegionAvail().X - button - gap;
            var swatch = Math.Min(frame, MathF.Floor(available / TrainerCard.ColorNames.Count) - 2 * scale);
            for (var index = 0; index < TrainerCard.ColorNames.Count; index++)
            {
                if (index > 0) ImGui.SameLine(0, 2 * scale);
                ImGui.PushID(index);
                if (ImGui.InvisibleButton("##Colour", new Vector2(swatch, frame)))
                {
                    preferences.Color = index;
                    Equip("");
                }
                var min = ImGui.GetItemRectMin();
                var draw = ImGui.GetWindowDrawList();
                draw.AddRectFilled(min + Vector2.One, min + new Vector2(swatch, frame) - Vector2.One, ImGui.GetColorU32(TrainerCardColor(index)), 3);
                if (ImGui.IsItemHovered() || string.IsNullOrEmpty(selected) && index == preferences.Color)
                    draw.AddRect(min, min + new Vector2(swatch, frame), ImGui.GetColorU32(Vector4.One), 3);
                if (ImGui.IsItemHovered()) ImGui.SetTooltip($"Use {TrainerCard.ColorNames[index]} instead of a background.");
                ImGui.PopID();
            }
            ImGui.SameLine();
        }
        else if (!background)
        {
            ImGui.BeginDisabled(string.IsNullOrEmpty(selected));
            if (DrawAccentButton(effect ? "Default" : "Remove foil", new Vector2(0, frame), CompanionMuted)) Equip("");
            ImGui.SameLine();
            if (effect)
            {
                if (DrawAccentButton("Preview", new Vector2(0, frame), CompanionAccent)) requestedSendOutPreview = selected;
                ImGui.SameLine();
            }
            ImGui.EndDisabled();
        }
        ImGui.SetCursorPosX(right - button);
        if (DrawAccentButton(exchange, new Vector2(button, frame), CompanionAccent))
        {
            TokenCatalog.Focus("", "", category);
            requestedShopTab = "Rank Token Exchange";
            mainSection = 5;
        }

        void Equip(string id)
        {
            if (background) preferences.BackgroundId = id;
            else if (effect) preferences.SendOutEffectId = id;
            else preferences.FoilId = id;
            SaveTrainerCard();
        }
    }

    private void DrawShopCosmeticPreview()
    {
        const string popup = "Preview Trainer Card cosmetic";
        if (requestedCosmeticPreview is { } requested)
        {
            requestedCosmeticPreview = null;
            if (trainer is not null && shop.FirstOrDefault(entry => entry.Id == requested && TrainerCard.IsCosmetic(entry.Category)) is { } offer)
            {
                PrepareTrainerCard();
                previewCosmeticId = requested;
                previewBackgroundId = offer.Category == TrainerCard.BackgroundCategory ? offer.Id : trainerCardDraft!.BackgroundId ?? "";
                previewFoilId = offer.Category == TrainerCard.FoilCategory ? offer.Id : trainerCardDraft!.FoilId ?? "";
                ImGui.OpenPopup(popup);
            }
        }
        if (!ImGui.IsPopupOpen(popup)) return;
        var viewport = ImGui.GetWindowViewport();
        var width = Math.Min(760 * CompanionScale, viewport.WorkSize.X * .92f);
        ImGui.SetNextWindowSize(new Vector2(width, 0), ImGuiCond.Always);
        ImGui.SetNextWindowSizeConstraints(new Vector2(width, 0), new Vector2(width, viewport.WorkSize.Y * .9f));
        if (!BeginCenteredModal(popup, ImGuiWindowFlags.AlwaysAutoResize | ImGuiWindowFlags.NoResize | ImGuiWindowFlags.NoSavedSettings)) return;
        var item = shop.FirstOrDefault(entry => entry.Id == previewCosmeticId && TrainerCard.IsCosmetic(entry.Category));
        if (trainer is not null && item is not null)
        {
            var draft = trainerCardDraft!.Copy();
            ImGui.TextColored(CompanionAccent, item.Name);
            var sideBySide = ImGui.GetContentRegionAvail().X >= 380 * CompanionScale && ImGui.BeginTable("CosmeticPreviewSlots", 2);
            if (sideBySide) ImGui.TableNextColumn();
            previewBackgroundId = DrawShopPreviewSlot("Background", TrainerCard.BackgroundCategory, "Default", previewBackgroundId)
                ?? previewBackgroundId;
            if (sideBySide) ImGui.TableNextColumn();
            previewFoilId = DrawShopPreviewSlot("Foil", TrainerCard.FoilCategory, "None", previewFoilId) ?? previewFoilId;
            if (sideBySide) ImGui.EndTable();
            draft.BackgroundId = previewBackgroundId;
            draft.FoilId = previewFoilId;
            DrawTrainerProfilePreview(TrainerCard.Profile(trainer, draft, regionalLeagues));
            if (DrawAccentButton("Back to exchange", new Vector2(-1, ImGui.GetFrameHeight()), CompanionAccent))
                ImGui.CloseCurrentPopup();
        }
        else ImGui.CloseCurrentPopup();
        ImGui.EndPopup();
    }

    private string? DrawShopPreviewSlot(string label, string category, string empty, string? selected)
    {
        var titleIds = trainer!.TitleIds;
        var awards = TrainerCard.AwardCosmetics.Where(item => item.Category == category && titleIds.Contains(item.TitleId));
        var current = awards.FirstOrDefault(item => item.Id == selected)?.Name
            ?? shop.FirstOrDefault(item => item.Id == selected && item.Category == category)?.Name;
        ImGui.TextUnformatted(label);
        ImGui.SetNextItemWidth(-1);
        if (!ImGui.BeginCombo("##CosmeticPreview" + label, current ?? empty)) return null;
        var isEmpty = string.IsNullOrEmpty(selected);
        string? change = ImGui.Selectable(empty, isEmpty) && !isEmpty ? "" : null;
        foreach (var item in awards)
            DrawChoice(item.Id, item.Name);
        foreach (var item in shop)
            if (item.Category == category) DrawChoice(item.Id, item.Name);
        ImGui.EndCombo();
        return change;

        void DrawChoice(string id, string name)
        {
            if (ImGui.Selectable(name + "##" + id, id == selected) && id != selected) change = id;
        }
    }

    private static bool DrawCosmeticSwatch(string? itemId, Vector2 size)
    {
        if (!DrawCosmeticSwatchAt(itemId, ImGui.GetCursorScreenPos(), size)) return false;
        ImGui.Dummy(size);
        return true;
    }

    private static bool DrawCosmeticSwatchAt(string? itemId, Vector2 min, Vector2 size)
    {
        if (itemId is null) return false;
        var scene = TrainerCardArtwork.Backgrounds.GetValueOrDefault(itemId);
        var foil = TrainerCardArtwork.Foils.GetValueOrDefault(itemId);
        var max = min + size;
        var draw = ImGui.GetWindowDrawList();
        if (scene is null && foil is null)
            return SendOutEffectArtwork.Draw(draw, itemId, min + size / 2, Math.Min(size.X * .33f, size.Y * .57f), .48f);
        if (scene is not null)
        {
            TrainerCardArtwork.DrawBackground(draw, scene, min, max, true);
            draw.AddRect(min, max, ImGui.GetColorU32(TrainerCardArtwork.Color(scene.Edge)));
        }
        else
        {
            var upper = ImGui.GetColorU32(new Vector4(.20f, .20f, .29f, 1));
            var lower = ImGui.GetColorU32(new Vector4(.13f, .14f, .19f, 1));
            draw.AddRectFilledMultiColor(min, max, upper, upper, lower, lower);
            TrainerCardArtwork.DrawFoil(draw, foil!, min, max, CompanionScale, true);
        }
        return true;
    }
}
