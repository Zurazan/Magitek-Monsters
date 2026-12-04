using System;

namespace MagitekMonsters.Windows;

internal static partial class TrainerCardArtwork
{
    private static void BlackChrome(Scene scene)
    {
        scene.Glow(0x1C1C3B, 626, 194, 327, 151, .35f);
        scene.Glow(0xADB9E0, 605, 177, 130, 93, .26f);
        ReadOnlySpan<(float Offset, uint Color)> curves = [(-4, 0xBEC9E5), (8, 0xA8A4D3), (22, 0x9B93C9)];
        foreach (var (offset, color) in curves)
        {
            var last = ReflectionPoint(0, offset);
            for (var i = 1; i <= 24; i++)
            {
                var progress = i / 24f;
                var next = ReflectionPoint(progress, offset);
                var opacity = MathF.Sin(progress * MathF.PI) * MathF.Sin(progress * MathF.PI * .74f);
                scene.Stroke(color, opacity * .042f, 12, last, next);
                scene.Stroke(color, opacity * .061f, 6, last, next);
                scene.Stroke(color, opacity * .102f, 2, last, next);
                last = next;
            }
        }

        uint seed = 539;
        for (var i = 0; i < 44; i++)
        {
            var x = 458 + Next(ref seed) * 253;
            var y = 138 + Next(ref seed) * 100;
            var length = 2 + Next(ref seed) * 5;
            scene.Stroke(0xCAD5F1, i % 7 == 0 ? .19f : .10f, .9f, (x, y), (x + length, y - length * .28f));
        }

        static (float X, float Y) ReflectionPoint(float t, float offset)
        {
            var remaining = 1 - t;
            var a = remaining * remaining * remaining;
            var b = 3 * remaining * remaining * t;
            var c = 3 * remaining * t * t;
            var d = t * t * t;
            return (a * 331 + b * 475 + c * 655 + d * 691, a * 244 + b * 235 + c * 178 + d * 98 + offset);
        }
    }

    private static void BurnishedGold(Scene scene)
    {
        scene.Glow(0xA56B48, 635, 177, 370, 168, .31f);
        scene.Glow(0xE6AB65, 577, 181, 219, 140, .33f);
        scene.Glow(0xFFDAA5, 577, 176, 88, 125, .23f);
        uint seed = 367;
        for (var i = 0; i < 128; i++)
        {
            var x = 380 + Next(ref seed) * 336;
            var y = 115 + Next(ref seed) * 123;
            var length = 1.1f + Next(ref seed) * 4;
            var opacity = (.4f + .6f * (x - 380) / 336) * (i % 5 == 0 ? .25f : .14f);
            scene.Stroke(i % 2 == 0 ? 0xFFE4B6u : 0xBC814Fu, opacity, .85f, (x, y), (x + length * .17f, y + length));
        }
    }

    private static void MoonlightReflection(Scene scene)
    {
        scene.Glow(0xA9C8EE, 540, 158, 310, 146, .23f);
        scene.Glow(0x7387BF, 551, 196, 209, 94, .13f);
        ReadOnlySpan<float> widths = [.34f, .74f, .50f, .92f, .60f, .39f, .86f, .54f, .67f, .91f, .46f, .66f, .97f, .56f, .79f, .43f, .84f, .59f, .78f];
        uint seed = 218;
        for (var i = 0; i < widths.Length; i++)
        {
            var progress = i / (float)(widths.Length - 1);
            var y = 96 + 139 * progress + Next(ref seed) * 2.7f;
            var center = 540 + (Next(ref seed) - .5f) * 47;
            var width = (47 + 180 * progress) * widths[i];
            var left = center - width * .55f;
            var split = .28f + Next(ref seed) * .27f;
            var gap = 2 + Next(ref seed) * width * .095f;
            var thickness = 1 + Next(ref seed) * 2.6f;
            scene.Glint(0xA6BDEA, left, y, width * split, thickness * .74f, .18f);
            scene.Glint(i % 3 == 0 ? 0xE5F1FFu : 0xC7DCFFu, left + width * split + gap, y,
                width * (1 - split) - gap, thickness, i % 3 == 0 ? .46f : .33f);
            if (i % 3 == 1) scene.Glint(0xC9DDF8, left - width * .22f, y + thickness * 1.8f, width * 1.37f, .8f, .19f);
        }
        for (var i = 0; i < 26; i++)
        {
            var x = 314 + Next(ref seed) * 390;
            var y = 110 + Next(ref seed) * 125;
            scene.Glint(0xACCAF0, x, y, 4 + Next(ref seed) * 16, .95f, .10f);
        }
    }
}
