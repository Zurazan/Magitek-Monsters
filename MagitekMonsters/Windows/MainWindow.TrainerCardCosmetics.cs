using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using MagitekMonsters.Services;

namespace MagitekMonsters.Windows;

public sealed partial class MainWindow
{
    private bool openCardAppearance;
    private string? requestedCosmeticPreview, previewCosmeticId;
    private string previewBackgroundId = "", previewFoilId = "";

    private void OpenCardAppearance()
    {
        mainSection = 14;
        openTrainerProfileTab = openTrainerWallet = false;
        openCardAppearance = true;
    }

    private void DrawTrainerCardCosmetics(TrainerCardPreferences preferences)
    {
        var hasShopCosmetics = shop.Any(item => TrainerCard.IsCosmetic(item.Category));
        if (!hasShopCosmetics && !TrainerCard.AwardCosmetics.Any(item => trainer!.TitleIds.Contains(item.TitleId))) return;
        if (DrawCosmeticSlot("Background", TrainerCard.BackgroundCategory, "Default", preferences.BackgroundId) is { } background)
        {
            preferences.BackgroundId = background;
            SaveTrainerCard();
        }
        if (DrawCosmeticSlot("Foil", TrainerCard.FoilCategory, "None", preferences.FoilId) is { } foil)
        {
            preferences.FoilId = foil;
            SaveTrainerCard();
        }
        DrawSendOutSlot(preferences);
        if (hasShopCosmetics && DrawAccentSmallButton("Browse Rank Token cosmetics", CompanionAccent))
        {
            TokenCatalog.Focus("", "", TrainerCard.BackgroundCategory);
            requestedShopTab = "Rank Token Exchange";
            mainSection = 5;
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
            previewBackgroundId = DrawCosmeticSlot("Background", TrainerCard.BackgroundCategory, "Default", previewBackgroundId, preview: true)
                ?? previewBackgroundId;
            if (sideBySide) ImGui.TableNextColumn();
            previewFoilId = DrawCosmeticSlot("Foil", TrainerCard.FoilCategory, "None", previewFoilId, preview: true) ?? previewFoilId;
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

    private string? DrawCosmeticSlot(string label, string category, string empty, string? selected, bool preview = false)
    {
        var titleIds = trainer!.TitleIds;
        var awards = TrainerCard.AwardCosmetics.Where(item => item.Category == category && titleIds.Contains(item.TitleId));
        var current = awards.FirstOrDefault(item => item.Id == selected)?.Name
            ?? shop.FirstOrDefault(item => item.Id == selected && item.Category == category && (preview || InventoryCount(item.Id) > 0))?.Name;
        ImGui.TextUnformatted(label);
        ImGui.SetNextItemWidth(-1);
        if (!ImGui.BeginCombo((preview ? "##CosmeticPreview" : "##TrainerCard") + label, current ?? empty)) return null;
        var isEmpty = string.IsNullOrEmpty(selected);
        string? change = ImGui.Selectable(empty, isEmpty) && !isEmpty ? "" : null;
        foreach (var item in awards)
            DrawChoice(item.Id, item.Name);
        foreach (var item in shop)
            if (item.Category == category && (preview || InventoryCount(item.Id) > 0)) DrawChoice(item.Id, item.Name);
        ImGui.EndCombo();
        return change;

        void DrawChoice(string id, string name)
        {
            if (ImGui.Selectable(name + "##" + id, id == selected) && id != selected) change = id;
        }
    }

    private static bool DrawCosmeticSwatch(string? itemId, Vector2 size)
    {
        if (itemId is null) return false;
        var scene = TrainerCardArtwork.Backgrounds.GetValueOrDefault(itemId);
        var foil = TrainerCardArtwork.Foils.GetValueOrDefault(itemId);
        var min = ImGui.GetCursorScreenPos();
        var max = min + size;
        var draw = ImGui.GetWindowDrawList();
        if (scene is null && foil is null)
        {
            if (!SendOutEffectArtwork.Draw(draw, itemId, min + size / 2, Math.Min(size.X * .33f, size.Y * .57f), .48f)) return false;
            ImGui.Dummy(size);
            return true;
        }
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
        ImGui.Dummy(size);
        return true;
    }
}
