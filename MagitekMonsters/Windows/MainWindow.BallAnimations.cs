using System;
using System.Linq;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using MagitekMonsters.Services;

namespace MagitekMonsters.Windows;

public sealed partial class MainWindow
{
    private bool CaptureResultVisible => moveEffectFrame is not { Balls: [{ CaptureShakes: not null } ball], Progress: var progress }
        || progress * ball.Duration >= ball.OutcomeTime;

    private string? BallEffectMessage
    {
        get
        {
            if (moveEffectFrame is not { Balls: [{ CaptureShakes: not null } ball] }) return null;
            if (CaptureResultVisible) return ball.Caught ? "Caught!" : "Broke free!";
            var name = itemCatalog.FirstOrDefault(item => item.Id == ball.BallId)?.Name ?? "Poké Ball";
            return $"Threw a {name}!";
        }
    }

    private void DrawBallAnimationActor(int slot, string species, bool shiny, Vector2 size, BattleBallCue[] balls, float progress)
    {
        var center = ImGui.GetCursorScreenPos() + size / 2;
        MarkMoveEffectActor(slot, center, size.X);
        foreach (var ball in balls)
        {
            if (ball.Slot != slot) continue;
            ImGui.Dummy(size);
            var time = progress * ball.Duration;
            if (ball.EffectId is not null)
                SendOutEffectArtwork.Draw(ImGui.GetWindowDrawList(), ball.EffectId, center, Math.Min(size.X, size.Y) * .63f, BallReleasePhase(ball, time));
            var fraction = BallSpriteFraction(ball, time);
            if (fraction <= .01f || GetBattleSprite(species, shiny) is not { } sprite) return;
            var fitted = size * Mix(.18f, 1, fraction);
            DrawFittedSpriteAt(sprite.Texture, sprite.Region, center - fitted / 2, fitted, BallTint(Vector4.One, fraction));
            return;
        }
        DrawPokemonBattleImage(species, shiny, size);
    }

    private static float BallSpriteFraction(BattleBallCue ball, float time)
    {
        if (ball.CaptureShakes is not null)
        {
            if (time < ball.OutcomeTime) return 1 - Ease((time - BattleBallCue.CaptureThrowTime + .03f) / .10f);
            return ball.Caught ? 0 : Ease((time - ball.OutcomeTime) / .13f);
        }
        if (time < ball.SendOutStart) return 1 - Ease(time / .115f);
        return Ease((time - ball.SendOutStart - BattleBallCue.ReleaseTime + .02f) / .13f);
    }

    private void DrawBallAnimationField(Vector2 min, Vector2 max, MoveEffectAnchor[] anchors, BattleBallCue[] balls, float progress)
    {
        if (min.X >= max.X || min.Y >= max.Y) return;
        moveEffectLayer.PushClipRect(min, max, false);
        foreach (var ball in balls)
        {
            var target = anchors[ball.Slot];
            if (target.Size <= 0) continue;
            var size = Math.Clamp(target.Size * .25f, 14 * CompanionScale, 28 * CompanionScale);
            var time = progress * ball.Duration;
            if (ball.CaptureShakes is not null)
                DrawCaptureBall(ball, target, anchors[0], size, time);
            else
                DrawSendOutBall(moveEffectLayer, ball, target, size, time);
        }
        moveEffectLayer.PopClipRect();
    }

    private void DrawSendOutBall(ImDrawListPtr draw, BattleBallCue ball, MoveEffectAnchor target, float size, float time)
    {
        var center = target.Center;
        var side = ball.Slot < 4 ? -1 : 1;
        var origin = center + new Vector2(side * target.Size * .57f, target.Size * .29f);
        if (time < ball.SendOutStart && ball.RecallBallId is { } recalled)
        {
            var retract = Math.Clamp(time / BattleBallCue.RecallTime, 0, 1);
            DrawBallFlash(draw, center, size * .77f, retract, CompanionAccent);
            var travel = Ease((retract - .29f) / .71f);
            DrawBallImage(draw, recalled, BallArc(center, origin, travel, size * .48f), size * .88f, -side * travel * 2.2f, 1 - .55f * travel);
            return;
        }

        var released = time - ball.SendOutStart;
        if (released < BattleBallCue.ReleaseTime)
        {
            var travel = released / BattleBallCue.ReleaseTime;
            DrawBallImage(draw, ball.BallId, BallArc(origin, center, travel, size * .85f), size, -side * travel * MathF.Tau, 1);
        }
        else
        {
            DrawBallFlash(draw, center, size, BallReleasePhase(ball, time), CompanionAccent);
        }
    }

    private void DrawCaptureBall(BattleBallCue ball, MoveEffectAnchor target, MoveEffectAnchor player, float size, float time)
    {
        var center = target.Center;
        var ground = center + new Vector2(0, target.Size * .20f);
        if (time < BattleBallCue.CaptureThrowTime)
        {
            var origin = player.Size > 0 ? player.Center + new Vector2(player.Size * .20f, player.Size * .12f) : center - new Vector2(target.Size, 0);
            var travel = time / BattleBallCue.CaptureThrowTime;
            DrawBallImage(moveEffectLayer, ball.BallId, BallArc(origin, center, travel, Math.Min(37 * CompanionScale, size * 1.45f)), size, travel * MathF.Tau, 1);
            return;
        }

        var elapsed = time - BattleBallCue.CaptureThrowTime;
        var settled = Vector2.Lerp(center, ground, Ease(elapsed / .07f));
        if (time < ball.OutcomeTime)
        {
            var shake = Math.Max(0, elapsed - .07f) / BattleBallCue.ShakeTime;
            var motion = MathF.Sin((shake - MathF.Floor(shake)) * MathF.Tau) * .32f;
            DrawBallFlash(moveEffectLayer, center, size * .9f, elapsed / .12f, CompanionAccent);
            DrawBallImage(moveEffectLayer, ball.BallId, settled + new Vector2(motion * size * .14f, 0), size, motion, 1);
            return;
        }

        var result = (time - ball.OutcomeTime) / .25f;
        if (ball.Caught)
        {
            var click = MathF.Sin(Math.Clamp(result * 3, 0, 1) * MathF.PI);
            DrawBallImage(moveEffectLayer, ball.BallId, ground, size * (1 - click * .13f), 0, 1);
        }
        DrawBallFlash(moveEffectLayer, ball.Caught ? ground : center, size, result, ball.Caught ? PokemonGreen : PokemonOrange);
    }

    private void DrawBallImage(ImDrawListPtr draw, string id, Vector2 center, float size, float rotation, float opacity)
    {
        var path = ItemArtworkPath(id);
        if (path.Length == 0 && id != "pokeball") path = ItemArtworkPath("pokeball");
        if (path.Length > 0 && Plugin.TextureProvider?.GetFromFile(path).GetWrapOrDefault() is { } texture)
        {
            var (sin, cos) = MathF.SinCos(rotation);
            var right = new Vector2(cos, sin) * (size / 2);
            var down = new Vector2(-sin, cos) * (size / 2);
            draw.AddImageQuad(texture.Handle, center - right - down, center + right - down, center + right + down,
                center - right + down, Vector2.Zero, Vector2.UnitX, Vector2.One, Vector2.UnitY, BallTint(Vector4.One, opacity));
            return;
        }

        var radius = size * .38f;
        draw.AddCircleFilled(center, radius, BallTint(Vector4.One, opacity), 16);
        draw.PathArcTo(center, radius, MathF.PI + rotation, MathF.Tau + rotation, 12);
        draw.PathFillConvex(BallTint(PokemonRed, opacity));
        draw.AddCircleFilled(center, radius * .25f, BallTint(CompanionSurface, opacity), 10);
    }

    private static void DrawBallFlash(ImDrawListPtr draw, Vector2 center, float size, float progress, Vector4 color)
    {
        if (progress is < 0 or >= 1) return;
        var fade = 1 - progress;
        draw.AddCircleFilled(center, size * (.26f + .30f * progress), BallTint(color, fade * .35f), 18);
        draw.AddCircle(center, size * (.34f + .62f * progress), BallTint(color, fade * .78f), 24, 1.6f * CompanionScale);
    }

    private static Vector2 BallArc(Vector2 from, Vector2 to, float progress, float height) =>
        Vector2.Lerp(from, to, progress) - new Vector2(0, MathF.Sin(progress * MathF.PI) * height);

    private static float BallReleasePhase(BattleBallCue ball, float time) =>
        (time - ball.SendOutStart - BattleBallCue.ReleaseTime) / (ball.Duration - ball.SendOutStart - BattleBallCue.ReleaseTime);

    private static float Ease(float value)
    {
        var t = Math.Clamp(value, 0, 1);
        return t * t * (3 - 2 * t);
    }

    private static uint BallTint(Vector4 color, float alpha) => ImGui.GetColorU32(color with { W = alpha });
}
