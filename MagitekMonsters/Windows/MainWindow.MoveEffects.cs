using System;
using System.Collections.Generic;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using MagitekMonsters.Models;
using MagitekMonsters.Services;

namespace MagitekMonsters.Windows;

public sealed partial class MainWindow
{
    private readonly record struct MoveEffectAnchor(Vector2 Center, float Size);
    private BattleMoveEffects? battleMoveEffects;
    private BattleMoveFrame? moveEffectFrame;
    private MoveEffectAnchor[]? moveEffectAnchors;
    private ImDrawListPtr moveEffectLayer;
    private int lastMoveEffectFrame;
    private bool lastMoveAnimationsEnabled;
    private string? lastBattleEffectsId;
    private (string Species, bool Hover)[]? idleSprites;

    private bool UpdateMoveEffects(string id, int revision, IReadOnlyList<string> log, Func<BattleCombatantDto?[]>? readActors,
        BattleBallPlayback? balls = null, bool raidOpening = false, BattleTeamCountDto? opponentTeam = null)
    {
        var frame = ImGui.GetFrameCount();
        var playback = battleMoveEffects ??= new();
        var animate = SpriteAnimationsEnabled;
        if (frame > lastMoveEffectFrame + 1 || animate != lastMoveAnimationsEnabled) playback.Reset();
        lastMoveEffectFrame = frame;
        lastMoveAnimationsEnabled = animate;
        var now = ImGui.GetTime();
        playback.Observe(id, revision, log, now, readActors, animate, lastBattleEffectsId != id, animate ? balls : null, opponentTeam);
        if (animate && raidOpening && lastBattleEffectsId != id) playback.StartRaidEntry(now);
        lastBattleEffectsId = id;
        moveEffectFrame = playback.Frame(now);
        return moveEffectFrame is not null;
    }

    private string? MoveEffectMessage => moveEffectFrame?.Cue is { } cue ? $"{cue.SourceName} used {cue.MoveName}!" :
        moveEffectFrame?.Reactions is [{ } effect, ..] ? effect.AbilityActor is { } actor ? $"{actor}'s {effect.Label}!" : effect.Label : null;

    private bool HasFieldEffects => moveEffectFrame is { Cue: not null } or { Balls: not null } or { Before: not null } or { Reactions: not null };

    private BattleHealth AnimatedHealth(int slot, BattleHealth hp) => moveEffectFrame?.Health(slot, hp) ?? hp;

    private void BeginMoveEffectField()
    {
        if (!HasFieldEffects) return;
        moveEffectAnchors ??= new MoveEffectAnchor[8];
        Array.Clear(moveEffectAnchors);
        moveEffectLayer = ImGui.GetWindowDrawList();
    }

    private void MarkMoveEffectActor(int slot, Vector2 center, float size)
    {
        if (HasFieldEffects && moveEffectAnchors is not null && (uint)slot < (uint)moveEffectAnchors.Length)
            moveEffectAnchors[slot] = new(center, size);
    }

    private void DrawBattleMoveSprite(int slot, string species, string name, bool shiny, Vector2 size, bool back = false, bool stage = false, bool mirror = false, string? gender = null)
    {
        var origin = ImGui.GetCursorScreenPos();
        var center = origin + size / 2;
        var baseline = origin.Y + size.Y;
        ImGui.Dummy(size);
        var portrait = GetBattleSprite(species, shiny, back, gender);
        var region = portrait?.Region ?? default;
        var onField = stage && plugin.Assets.HasBattleBacks;
        var animate = onField && lastMoveAnimationsEnabled;
        var time = ImGui.GetTime();
        if (onField && portrait is { } art)
        {
            if (!back && animate)
                region = BattleSpriteMotion.Pose(region, art.Texture.Width, art.Texture.Height,
                    battleMoveEffects?.ShowingEntryPose(slot, time) == true);
            center.Y = baseline - region.Fit(size).Y / 2;
        }
        MarkMoveEffectActor(slot, center, size.X);
        var fade = moveEffectFrame?.FaintProgress(slot) ?? 0;
        if (fade >= 1) return;
        var tint = uint.MaxValue;
        var inBall = false;
        if (moveEffectFrame is { Balls: { } balls } ballFrame)
        {
            var fraction = DrawBallAnimationActor(slot, center, size, balls, ballFrame.Progress);
            if (fraction <= .01f) return;
            inBall = fraction < 1;
            size *= Mix(.18f, 1, fraction);
            tint = BallTint(Vector4.One, fraction);
        }
        else if (moveEffectFrame is { Cue: { } cue } frame)
        {
            var source = slot == cue.Source && string.Equals(cue.SourceName, name, StringComparison.Ordinal);
            var actor = source ? "@source" : !frame.Blocked(slot) && Array.IndexOf(cue.Targets, slot) >= 0 ? "@target" : null;
            if (actor is not null) tint = ApplyMoveTrack(frame, cue, actor, slot, ref center, ref size);
        }
        if (portrait is not { } sprite) return;
        if (fade > 0)
        {
            var fittedSize = region.Fit(size);
            var pos = center - fittedSize / 2 + new Vector2(0, fittedSize.Y * fade * fade);
            var draw = ImGui.GetWindowDrawList();
            draw.PushClipRect(draw.GetClipRectMin(), new Vector2(draw.GetClipRectMax().X, baseline), true);
            DrawSpriteRegion(sprite.Texture, region, pos, fittedSize, ImGui.GetColorU32(Vector4.One with { W = 1 - fade }), sprite.Flip ^ mirror);
            draw.PopClipRect();
            return;
        }
        if (!animate)
        {
            DrawFittedSpriteAt(sprite.Texture, region, center - size / 2, size, tint, sprite.Flip ^ mirror);
            if (shiny && lastMoveAnimationsEnabled && !inBall) DrawShinyEntry(slot, center, size, time);
            return;
        }

        idleSprites ??= new (string, bool)[8];
        ref var idle = ref idleSprites[slot];
        if (idle.Species != species) idle = (species, BattleSpriteMotion.Hovers(species));
        var fitted = region.Fit(size);
        var motion = BattleSpriteMotion.Idle(fitted, slot, time, idle.Hover);
        var min = center - fitted / 2 + motion.Position;
        // The bottom of a back sprite is a cut edge. Keep it behind the foreground.
        if (back && !inBall)
            min.Y = Math.Max(min.Y, baseline - motion.Size.Y + (idle.Hover ? motion.Position.Y : 0));
        DrawSpriteRegion(sprite.Texture, region, min, motion.Size, tint, sprite.Flip ^ mirror);
        if (shiny && !inBall) DrawShinyEntry(slot, min + motion.Size / 2, size, time);
    }

    private static readonly string[] ShinyFrames = ["shiny/0", "shiny/1", "shiny/2", "shiny/3"];

    private void DrawShinyEntry(int slot, Vector2 center, Vector2 size, double time)
    {
        var age = battleMoveEffects?.EntryAge(slot, time) ?? -1;
        if (age is < 0 or >= .6) return;
        var side = Math.Min(size.X, size.Y);
        for (var i = 0; i < 2; i++)
        {
            var phase = age - i * .12;
            if (phase is < 0 or >= .48) continue;
            var offset = new Vector2(i == 0 ? -.22f : .22f, i == 0 ? -.10f : .06f) * side;
            var extent = new Vector2(side * .56f);
            EmeraldUi.Draw(ShinyFrames[(int)(phase / .12)], center + offset - extent / 2, extent);
        }
    }

    private static float MoveDirection(int source, int target)
    {
        // Den allies 2 and 3 stand to the right of the boss in slot 4.
        static int Lane(int slot) => slot is 2 or 3 ? slot + 3 : slot;
        if (source == target) return source < 2 ? 1f : -1f;
        return Lane(source) < Lane(target) ? 1f : -1f;
    }

    private static uint ApplyMoveTrack(BattleMoveFrame frame, BattleMoveCue cue, string actor, int slot, ref Vector2 position, ref Vector2 size)
    {
        var source = actor == "@source";
        var direction = MoveDirection(cue.Source, source && cue.Targets.Length == 1 ? cue.Targets[0] : slot);
        var alpha = 1f;
        foreach (var track in frame.Tracks)
        {
            if (track.Name != actor || !TrackProgress(track, frame.Milliseconds, out var progress)) continue;
            var x = Mix(track.From[1], track.To[1], progress) - (source ? 0 : 140);
            var y = Mix(track.From[2], track.To[2], progress);
            position += new Vector2(Math.Clamp(x / 160, -.36f, .36f) * size.X * direction, -Math.Clamp(y / 150, -.28f, .28f) * size.Y);
            size *= new Vector2(Math.Clamp(Mix(track.From[3], track.To[3], progress), .45f, 1.25f),
                Math.Clamp(Mix(track.From[4], track.To[4], progress), .45f, 1.25f));
            alpha = Math.Clamp(Mix(track.From[5], track.To[5], progress), .28f, 1f);
            break;
        }
        return ImGui.GetColorU32(new Vector4(1, 1, 1, alpha));
    }

    private void DrawMoveEffectField(Vector2 min, Vector2 max, Vector2 clipMin, Vector2 clipMax)
    {
        if (moveEffectFrame is { Balls: { } balls } ballFrame && moveEffectAnchors is { } ballAnchors)
        {
            DrawBallAnimationField(Vector2.Max(min, clipMin), Vector2.Min(max, clipMax), ballAnchors, balls, ballFrame.Progress);
            return;
        }
        if (moveEffectFrame is not { Cue: { } cue } frame || moveEffectAnchors is not { } anchors) return;
        min = Vector2.Max(min, clipMin);
        max = Vector2.Min(max, clipMax);
        if (min.X >= max.X || min.Y >= max.Y || anchors[cue.Source].Size <= 0 || EmeraldUi.Texture is not { } sheet) return;
        var source = anchors[cue.Source];
        moveEffectLayer.PushClipRect(min, max, false);
        foreach (var slot in cue.Targets)
        {
            if (frame.Blocked(slot)) continue;
            var target = anchors[slot];
            if (target.Size <= 0) continue;
            var unit = Math.Clamp(Math.Min(source.Size, target.Size) / 88f, .47f * CompanionScale, 1.1f * CompanionScale);
            var direction = target.Center.X >= source.Center.X ? 1f : -1f;
            if (frame.Tracks.Length == 0)
            {
                var radius = new Vector2(18 * unit);
                if (!cue.Blocked) EmeraldUi.Draw("fx/impact", target.Center - radius, radius * 2, frame.Progress,
                    ImGui.GetColorU32(Vector4.One with { W = 1 - frame.Progress }));
                continue;
            }
            foreach (var track in frame.Tracks)
            {
                if (track.Name[0] == '@' || !TrackProgress(track, frame.Milliseconds, out var progress)) continue;
                var image = MoveEffectCatalog.Data.Value.Effects.GetValueOrDefault(track.Name);
                if (image is null) continue;
                var alpha = Math.Clamp(Mix(track.From[5], track.To[5], progress), 0f, .9f);
                if (alpha <= .01f) continue;
                var from = MoveEffectPoint(track.From, source.Center, target.Center, unit, direction);
                var to = MoveEffectPoint(track.To, source.Center, target.Center, unit, direction);
                var center = Vector2.Lerp(from, to, progress);
                if (track.Ease.StartsWith("ballistic", StringComparison.Ordinal))
                    center.Y += MathF.Sin(progress * MathF.PI) * 24 * unit * (track.Ease.Contains("Under", StringComparison.Ordinal) ? 1 : -1);
                var size = new Vector2(image.W * MathF.Abs(Mix(track.From[3], track.To[3], progress)),
                    image.H * MathF.Abs(Mix(track.From[4], track.To[4], progress))) * unit;
                if (size.X < 1 || size.Y < 1) continue;
                size = Vector2.Min(size, new Vector2(200 * unit));
                if (!EmeraldAtlas.Region(image.AtlasKey, progress, out var region)) continue;
                if (track.Name is "lightning" or "pinkicicle") size = region.Fit(size);
                var a = region.UvMin(sheet.Width, sheet.Height);
                var b = region.UvMax(sheet.Width, sheet.Height);
                if (track.Name.StartsWith("left", StringComparison.Ordinal)) (a.X, b.X) = (b.X, a.X);
                if (track.Name == "bottombite") (a.Y, b.Y) = (b.Y, a.Y);
                moveEffectLayer.AddImage(sheet.Handle, center - size / 2, center + size / 2, a, b,
                    ImGui.GetColorU32(new Vector4(1, 1, 1, alpha)));
            }
        }
        moveEffectLayer.PopClipRect();
    }

    private void DrawBattleStatCaptions(int slot, string name, Vector2 center)
    {
        if (moveEffectFrame is { Reactions: not null } feedback) DrawBattleReaction(feedback, slot, center);
        if (moveEffectFrame is not { Captions: { } captions, CaptionOffset: var offset } || captions[slot] is not { } card) return;
        var count = Math.Min(BattleMoveEffects.CaptionsPerCard, card.Length - offset);
        if (count <= 0) return;

        var draw = ImGui.GetWindowDrawList();
        var scale = CompanionScale;
        var padding = new Vector2(6, 3) * scale;
        var min = draw.GetClipRectMin() + new Vector2(3 * scale);
        var max = draw.GetClipRectMax() - new Vector2(3 * scale);
        if (max.X - min.X <= 2 * padding.X || max.Y <= min.Y) return;
        var height = ImGui.GetTextLineHeight() + 2 * padding.Y;
        var gap = 2 * scale;
        var total = count * height + (count - 1) * gap;
        var y = Math.Clamp(center.Y - total / 2, min.Y, Math.Max(min.Y, max.Y - total));
        for (var index = offset; index < offset + count; index++)
        {
            var change = card[index];
            if (!string.Equals(change.Actor, name, StringComparison.Ordinal)) continue;
            var textWidth = ImGui.CalcTextSize(change.Text).X;
            var available = max.X - min.X - 2 * padding.X;
            var arrow = change.Direction != 0 && available >= textWidth + StatArrowWidth ? StatArrowWidth : 0;
            var fontScale = Math.Min(1, available / Math.Max(1, textWidth));
            var width = textWidth * fontScale + arrow + 2 * padding.X;
            var position = new Vector2(Math.Clamp(center.X - width / 2, min.X, Math.Max(min.X, max.X - width)), y);
            var color = change.Direction > 0 ? PokemonGreen : change.Direction < 0 ? PokemonRed : CompanionAccent;
            draw.AddRectFilled(position, position + new Vector2(width, height), ImGui.GetColorU32(new Vector4(.07f, .09f, .13f, .97f)), 4 * scale);
            draw.AddRect(position, position + new Vector2(width, height), ImGui.GetColorU32(color with { W = .75f }), 4 * scale);
            var offsetX = DrawStatArrow(position + padding, change.Direction, arrow);
            draw.AddText(ImGui.GetFont(), ImGui.GetFontSize() * fontScale, position + padding + new Vector2(offsetX, ImGui.GetTextLineHeight() * (1 - fontScale) / 2),
                ImGui.GetColorU32(color), change.Text);
            y += height + gap;
        }
    }

    private static Vector2 MoveEffectPoint(float[] point, Vector2 source, Vector2 target, float unit, float direction)
    {
        var far = point[1] >= 70;
        return (far ? target : source) + new Vector2((point[1] - (far ? 140 : 0)) * direction, -point[2]) * unit;
    }

    private static bool TrackProgress(MoveEffectTrack track, float time, out float progress)
    {
        progress = 0;
        if (time < track.From[0] || time >= track.To[0]) return false;
        var t = (time - track.From[0]) / (track.To[0] - track.From[0]);
        progress = track.Ease switch
        {
            "accel" => t * t,
            "decel" => 1 - (1 - t) * (1 - t),
            "swing" => (1 - MathF.Cos(t * MathF.PI)) / 2,
            _ => t,
        };
        return true;
    }

    private static float Mix(float from, float to, float progress) => from + (to - from) * progress;
}
