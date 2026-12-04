using System;
using System.Linq;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using MagitekMonsters.Services;

namespace MagitekMonsters.Windows;

public sealed partial class MainWindow
{
    private string? requestedSendOutPreview, activeSendOutPreview;
    private double? sendOutPreviewStarted;
    private bool slowSendOutPreview = true;

    private string? EquippedSendOutEffect()
    {
        var current = trainer;
        var id = current?.Collection.TrainerCard?.SendOutEffectId;
        if (current is null || string.IsNullOrEmpty(id)) return null;
        var award = TrainerCard.AwardCosmetics.FirstOrDefault(entry => entry.Id == id && entry.Category == TrainerCard.SendOutCategory);
        if (award is not null) return current.TitleIds.Contains(award.TitleId) ? id : null;
        return InventoryCount(id) > 0 ? id : null;
    }

    private void DrawSendOutSlot(TrainerCardPreferences preferences)
    {
        if (!shop.Any(item => item.Category == TrainerCard.SendOutCategory)) return;
        if (DrawCosmeticSlot("Send-out effect", TrainerCard.SendOutCategory, "Default", preferences.SendOutEffectId) is { } effect)
        {
            preferences.SendOutEffectId = effect;
            SaveTrainerCard();
        }
        if (!string.IsNullOrEmpty(preferences.SendOutEffectId) && DrawAccentSmallButton("Preview equipped effect", CompanionAccent))
            requestedSendOutPreview = preferences.SendOutEffectId;
    }

    private void DrawSendOutPreview()
    {
        const string popup = "Preview send-out effect";
        if (requestedSendOutPreview is { } requested)
        {
            requestedSendOutPreview = null;
            activeSendOutPreview = requested;
            sendOutPreviewStarted = null;
            ImGui.OpenPopup(popup);
        }
        if (!ImGui.IsPopupOpen(popup)) return;
        var width = Math.Min(460 * CompanionScale, ImGui.GetWindowViewport().WorkSize.X * .90f);
        ImGui.SetNextWindowSize(new Vector2(width, 0), ImGuiCond.Always);
        if (!BeginCenteredModal(popup, ImGuiWindowFlags.AlwaysAutoResize | ImGuiWindowFlags.NoResize | ImGuiWindowFlags.NoSavedSettings)) return;
        var id = activeSendOutPreview;
        var item = shop.FirstOrDefault(entry => entry.Id == id && entry.Category == TrainerCard.SendOutCategory);
        var award = TrainerCard.AwardCosmetics.FirstOrDefault(entry => entry.Id == id && entry.Category == TrainerCard.SendOutCategory);
        if (trainer is { } current && id is not null && (item is not null || award is not null && current.TitleIds.Contains(award.TitleId)))
        {
            ImGui.TextColored(CompanionAccent, item?.Name ?? award!.Name);
            if (item is not null) DrawGoalText(item.Description, CompanionMuted);
            var partner = current.Party.FirstOrDefault(pokemon => pokemon.Id == current.Collection.TrainerCard?.FeaturedPokemonId)
                ?? current.Party.FirstOrDefault();
            var cue = new BattleBallCue(0, BattleBallCue.Ball(partner?.Pokeball), EffectId: id);
            var size = new Vector2(ImGui.GetContentRegionAvail().X, 154 * CompanionScale);
            var min = ImGui.GetCursorScreenPos();
            ImGui.Dummy(size);
            var center = min + size / 2;
            var draw = ImGui.GetWindowDrawList();
            draw.AddRectFilled(min, min + size, ImGui.GetColorU32(CompanionSurface), 4);
            var reduced = Plugin.PluginInterface?.UiBuilder?.ShouldUseReducedMotion == true;
            var now = ImGui.GetTime();
            var time = reduced || sendOutPreviewStarted is not double start
                ? BattleBallCue.ReleaseTime + .065f : Math.Min(cue.Duration, (float)((now - start) * (slowSendOutPreview ? .25 : 1)));
            draw.PushClipRect(min, min + size, true);
            SendOutEffectArtwork.Draw(draw, id, center, Math.Min(size.X, size.Y) * .46f, BallReleasePhase(cue, time));
            var fraction = BallSpriteFraction(cue, time);
            if (fraction > .01f && GetFrontSprite(partner?.DisplaySpecies ?? "Eevee", partner?.Shiny == true) is { } sprite)
            {
                var fitted = new Vector2(102 * CompanionScale * Mix(.18f, 1, fraction));
                DrawFittedSpriteAt(sprite.Texture, sprite.Region, center - fitted / 2, fitted, BallTint(Vector4.One, fraction));
            }
            DrawSendOutBall(draw, cue, new(center, size.Y * .83f), 24 * CompanionScale, time);
            draw.PopClipRect();
            if (!reduced)
            {
                if (DrawAccentSmallButton("Play send-out", CompanionAccent)) sendOutPreviewStarted = now;
                ImGui.SameLine();
                if (ImGui.Checkbox("¼ speed", ref slowSendOutPreview)) sendOutPreviewStarted = null;
                ImGui.SameLine();
            }
            if (DrawAccentSmallButton("Close", CompanionMuted)) ImGui.CloseCurrentPopup();
        }
        else ImGui.CloseCurrentPopup();
        ImGui.EndPopup();
    }
}
