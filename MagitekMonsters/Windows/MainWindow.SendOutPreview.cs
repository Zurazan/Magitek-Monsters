using System;
using System.Linq;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using MagitekMonsters.Models;
using MagitekMonsters.Services;

namespace MagitekMonsters.Windows;

public sealed partial class MainWindow
{
    private string? requestedSendOutPreview, activeSendOutPreview;
    private double? sendOutPreviewStarted;
    private PokemonDto? sendOutPreviewPartner;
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

    private bool DrawSendOutSample(PokemonDto? partner, string ballId, string? effectId, double? started, bool slow, float height)
    {
        var cue = new BattleBallCue(0, ballId, EffectId: effectId);
        var size = new Vector2(ImGui.GetContentRegionAvail().X, height * CompanionScale);
        var min = ImGui.GetCursorScreenPos();
        ImGui.Dummy(size);
        var center = min + size / 2;
        var draw = ImGui.GetWindowDrawList();
        draw.AddRectFilled(min, min + size, ImGui.GetColorU32(CompanionSurface), 4);
        var reduced = Plugin.PluginInterface?.UiBuilder?.ShouldUseReducedMotion == true;
        var time = reduced || started is not double start
            ? BattleBallCue.ReleaseTime + .065f : Math.Min(cue.Duration, (float)((ImGui.GetTime() - start) * (slow ? .25 : 1)));
        draw.PushClipRect(min, min + size, true);
        if (effectId is not null)
            SendOutEffectArtwork.Draw(draw, effectId, center, Math.Min(size.X, size.Y) * .46f, BallReleasePhase(cue, time));
        var fraction = BallSpriteFraction(cue, time);
        if (fraction > .01f && GetFrontSprite(partner?.DisplaySpecies ?? "Eevee", partner?.Shiny == true, partner?.Gender) is { } sprite)
        {
            var fitted = new Vector2(Math.Min(102, height * .74f) * CompanionScale * Mix(.18f, 1, fraction));
            DrawFittedSpriteAt(sprite.Texture, sprite.Region, center - fitted / 2, fitted, BallTint(Vector4.One, fraction));
        }
        DrawSendOutBall(draw, cue, new(center, size.Y * .83f), 24 * CompanionScale, time);
        draw.PopClipRect();
        return !reduced;
    }

    private void DrawSendOutPreview()
    {
        const string popup = "Preview send-out effect";
        if (requestedSendOutPreview is { } requested)
        {
            requestedSendOutPreview = null;
            activeSendOutPreview = requested;
            sendOutPreviewPartner = trainer is null ? null : TrainerCard.ResolvePartner(trainer,
                mainSection == 14 ? trainerCardDraft?.FeaturedPokemonId : trainer.Collection.TrainerCard?.FeaturedPokemonId);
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
            var partner = sendOutPreviewPartner;
            if (DrawSendOutSample(partner, BattleBallCue.Ball(partner?.Pokeball), id, sendOutPreviewStarted, slowSendOutPreview, 154))
            {
                if (DrawAccentSmallButton("Play send-out", CompanionAccent)) sendOutPreviewStarted = ImGui.GetTime();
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
