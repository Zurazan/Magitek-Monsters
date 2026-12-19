using System;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using MagitekMonsters.Services;

namespace MagitekMonsters.Windows;

public sealed partial class MainWindow
{
    private void DrawBattleReaction(BattleMoveFrame frame, int slot, Vector2 center)
    {
        var anchor = moveEffectAnchors?[slot] ?? default;
        if (anchor.Size > 0) center = anchor.Center;
        var scale = CompanionScale;
        var side = Math.Clamp(anchor.Size, 34 * scale, 175 * scale);
        var draw = ImGui.GetWindowDrawList();
        var min = draw.GetClipRectMin() + new Vector2(3 * scale);
        var max = draw.GetClipRectMax() - new Vector2(3 * scale);
        var line = ImGui.GetTextLineHeight() + 6 * scale;
        if (max.X - min.X < 36 * scale || max.Y - min.Y < line) return;
        var reactions = frame.Reactions!;
        var top = min.Y;
        if (frame.ImpactAge >= 0)
        {
            var ability = default(BattleReaction);
            var nearby = false;
            foreach (var reaction in reactions)
            {
                if (reaction.AbilityActor is null) continue;
                if (reaction.Slot == slot) ability = reaction;
                else if (reaction.Slot / 4 == slot / 4) nearby = true;
            }
            if (ability.AbilityActor is { } actor)
            {
                var width = (max.X - min.X) * (nearby ? .21f : .46f);
                top = DrawAbilityBanner(actor, ability.Label, center, side, width, min, max);
            }
        }
        var labels = 0;
        foreach (var reaction in reactions)
        {
            if (reaction.Slot != slot || reaction.AbilityActor is not null || !reaction.Transform && frame.ImpactAge < 0) continue;
            var t = reaction.Transform ? frame.Progress : Math.Clamp(frame.ImpactAge * 2, 0, 1);
            if (reaction.Effect is { } effect && anchor.Size > 0 && t < 1)
                DrawReactionArt(effect, center, side, t, reaction.Transform);
            if (labels >= 2) continue;
            var textWidth = ImGui.CalcTextSize(reaction.Label).X;
            var padding = new Vector2(6, 3) * scale;
            var limit = Math.Min(max.X - min.X, Math.Max(115 * scale, side * 1.4f));
            var zoom = Math.Min(1, (limit - 2 * padding.X) / Math.Max(1, textWidth));
            var width = textWidth * zoom + 2 * padding.X;
            var x = Math.Clamp(center.X - width / 2, min.X, Math.Max(min.X, max.X - width));
            var y = Math.Clamp(center.Y - side * .47f - line, top, Math.Max(top, max.Y - line * 2));
            y += labels++ * (line + scale);
            if (y + line > max.Y) continue;
            var color = reaction.Blocked ? CommandGold : reaction.Transform ? CompanionAccent : Vector4.One;
            draw.AddRectFilled(new(x, y), new(x + width, y + line), 0xef281d14, 4 * scale);
            draw.AddText(ImGui.GetFont(), ImGui.GetFontSize() * zoom,
                new(x + padding.X, y + (line - ImGui.GetTextLineHeight() * zoom) / 2), ImGui.GetColorU32(color), reaction.Label);
        }
    }

    private static float DrawAbilityBanner(string actor, string ability, Vector2 center, float side, float availableWidth, Vector2 min, Vector2 max)
    {
        var scale = CompanionScale;
        var width = Math.Min(156 * scale, availableWidth);
        var compact = width < 64 * scale;
        var height = compact ? ImGui.GetTextLineHeight() + 4 * scale : width * (28f / 104);
        if (height > max.Y - min.Y) return min.Y;
        var x = Math.Clamp(center.X - width / 2, min.X, max.X - width);
        var y = Math.Clamp(center.Y - side * .45f - height - ImGui.GetTextLineHeight(), min.Y, max.Y - height);
        var pos = new Vector2(x, y);
        var size = new Vector2(width, height);
        var draw = ImGui.GetWindowDrawList();
        var art = !compact && EmeraldUi.Draw("ability/banner", pos, size);
        if (!art) draw.AddRectFilled(pos, pos + size, ImGui.GetColorU32(CommandNavy), 4 * scale);
        if (!compact) DrawLine(actor, .27f, Vector4.One);
        DrawLine(ability, compact ? .5f : .73f, art ? CommandInk : CommandGold);
        return y + height + 2 * scale;

        void DrawLine(string text, float row, Vector4 ink)
        {
            var textWidth = ImGui.CalcTextSize(text).X;
            var font = ImGui.GetFontSize();
            var padding = (compact ? 3 : 10) * scale;
            var zoom = Math.Min(1, Math.Min((width - padding) / Math.Max(1, textWidth), height * (compact ? .75f : .37f) / font));
            draw.AddText(ImGui.GetFont(), font * zoom, pos + new Vector2((width - textWidth * zoom) / 2, height * row - font * zoom / 2),
                ImGui.GetColorU32(ink), text);
        }
    }

    private static void DrawReactionArt(string effect, Vector2 center, float side, float t, bool transform)
    {
        var strength = Math.Clamp(Math.Min(t, 1 - t) * 6, 0, 1);
        void Draw(string key, float x, float y, float amount)
        {
            var size = new Vector2(side * amount);
            EmeraldUi.Draw(key, center + new Vector2(x, y) * side - size / 2, size, t,
                ImGui.GetColorU32(Vector4.One with { W = strength }));
        }
        if (transform)
        {
            var emblem = effect switch
            {
                "mega" => "battle/mega_symbol", "alpha" => "battle/alpha_symbol", "omega" => "battle/omega_symbol",
                "tera" => "battle/tera_symbol", _ => "modifier/dynamax1"
            };
            var particle = effect switch
            {
                "tera" => "battle/tera_shatter", "max" => "battle/pink_cloud", _ => "battle/mega_particles"
            };
            for (var i = 0; i < 6; i++)
            {
                var angle = i * MathF.Tau / 6 + t * 1.9f;
                var radius = .14f + MathF.Abs(t - .46f) * .78f;
                Draw(particle, MathF.Cos(angle) * radius, MathF.Sin(angle) * radius, effect == "max" ? .33f : .16f);
            }
            Draw(emblem, 0, -.13f, .32f + MathF.Sin(t * MathF.PI) * .22f);
            return;
        }
        if (effect == "par") { Draw("battle/shock", 0, 0, .9f); return; }
        for (var i = 0; i < 3; i++)
        {
            var angle = i * MathF.Tau / 3 + t * 4;
            var x = (i - 1) * .24f;
            var y = .2f - .51f * t - .08f * (i % 2);
            switch (effect)
            {
                case "confusion": Draw("battle/duck", MathF.Cos(angle) * .34f, -.26f + MathF.Sin(angle) * .1f, .2f); break;
                case "psn": Draw("battle/poison_bubble", x, y, .21f); break;
                case "brn": Draw("fx/fireball", x, y, .29f); break;
                case "slp": Draw("battle/z", .2f + i * .09f, y - i * .12f, .12f + i * .04f); break;
                case "frz": Draw("battle/ice_crystals_0", x, -.16f + .3f * (i % 2), .35f); break;
            }
        }
    }
}
