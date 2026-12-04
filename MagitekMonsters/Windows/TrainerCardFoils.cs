using System;
using System.Collections.Generic;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using MagitekMonsters.Services;

namespace MagitekMonsters.Windows;

internal static partial class TrainerCardArtwork
{
    internal enum Finish
    {
        Prism, Etched, Stars, Brushed, Facets, Shards, Circuit, Patina, Current, Ripple,
        Petals, Embers, Frozen, Gems, Lunar, Cracked, Sunburst, Pulse, Lace, Checker, Surface
    }

    internal sealed record Foil(Finish Pattern, uint Dark = 0, uint Tone = 0, uint Bright = 0, uint Mid = 0, uint Light = 0,
        Action<Scene>? PaintSurface = null);

    internal static readonly Dictionary<string, Foil> Foils = new(StringComparer.Ordinal)
    {
        ["card-foil-prism"] = new(Finish.Prism, 0xF9B59B, 0xCAAEEF, 0x93E1EC, 0xFFF1AD, 0x8BDDE7),
        ["card-foil-gold-etch"] = new(Finish.Etched, 0x8E5D2F, 0xF3D37E, 0xFFF2C2, 0xB98342, 0xF3D88E),
        ["card-foil-stardust"] = new(Finish.Stars, 0x505887, 0xBAC3FA, 0xE9D8FF, 0x7A7FB5, 0xBDD6FF),
        ["card-foil-frosted-silver"] = new(Finish.Brushed, 0x536D8A, 0xA7BFD1, 0xECF5F9, 0xA4B2C2, 0xC9E6F4),
        ["card-foil-rose-quartz"] = new(Finish.Facets, 0x8B536C, 0xE29DB7, 0xFFC8D3, 0xBC748F, 0xF1B6C7),
        ["card-foil-obsidian"] = new(Finish.Shards, 0x332F42, 0x6F648D, 0xAAA2BD, 0x464156, 0x72628A),
        ["card-foil-copper-circuit"] = new(Finish.Circuit, 0x764227, 0xD98B60, 0xFFCC96, 0xA86042, 0xE2A479),
        ["card-foil-verdigris"] = new(Finish.Patina, 0x43685D, 0x6DAE9B, 0xACCCB2, 0xB9885B, 0x58A697),
        ["card-foil-aurora"] = new(Finish.Current, 0x518675, 0x96EAC2, 0xA8F3D9, 0xAA9CF0, 0xD3C3FA),
        ["card-foil-pearlescent"] = new(Finish.Ripple, 0x8D8BA9, 0xEAB5D3, 0xFFF1EE, 0xADE2DD, 0xDDD1F2),
        ["card-foil-sakura-petals"] = new(Finish.Petals, 0x95587C, 0xEF8BBC, 0xFFDEEB, 0xE28CAB, 0xFFC6DE),
        ["card-foil-ember"] = new(Finish.Embers, 0x702B34, 0xD55632, 0xFFC67B, 0xEB6C44, 0xFF9D59),
        ["card-foil-glacier"] = new(Finish.Frozen, 0x397B9D, 0x76C5DA, 0xD5FAFF, 0x7AAAD1, 0xB2E8FD),
        ["card-foil-amethyst"] = new(Finish.Gems, 0x624282, 0xA182D4, 0xE7C7FF, 0x916DCC, 0xCBADF6),
        ["card-foil-lunar-silver"] = new(Finish.Lunar, 0x545D83, 0x90A9CC, 0xF5EAFA, 0x8898BB, 0xC1CCED),
        ["card-foil-kintsugi"] = new(Finish.Cracked, 0x4B3432, 0xA8723C, 0xFCEABE, 0x4E4050, 0xDCBB79),
        ["card-foil-solar-flare"] = new(Finish.Sunburst, 0x9E5639, 0xF8B96D, 0xFFF3B7, 0xF5C382, 0xDA7C57),
        ["card-foil-neon-pulse"] = new(Finish.Pulse, 0x496BCB, 0x55DAFF, 0xD9C4FF, 0xF182D3, 0x689DFF),
        ["card-foil-midnight-lace"] = new(Finish.Lace, 0x484267, 0x8B79AE, 0xD0BFF0, 0x695487, 0xAB92C9),
        ["card-foil-checker-foil"] = new(Finish.Checker, 0x476B77, 0x9BC4CE, 0xD3F0E9, 0x638B9F, 0xACCECD),
        [TrainerCard.BlackChrome] = new(Finish.Surface, PaintSurface: BlackChrome),
        [TrainerCard.BurnishedGold] = new(Finish.Surface, PaintSurface: BurnishedGold),
        [TrainerCard.MoonlightReflection] = new(Finish.Surface, PaintSurface: MoonlightReflection)
    };

    internal static void DrawFoil(ImDrawListPtr draw, Foil foil, Vector2 min, Vector2 max, float scale, bool swatch)
    {
        var size = max - min;
        if (size.X < 12 || size.Y < 12) return;
        draw.PushClipRect(min, max, true);
        var scene = new Scene(draw, min, size, false);
        if (foil.PaintSurface is { } paint)
        {
            paint(scene);
            draw.PopClipRect();
            return;
        }
        var band = swatch ? Math.Clamp(size.Y * .10f, 2, 6) : Math.Clamp(4 * scale, 2, 8);
        if (foil.Pattern == Finish.Prism)
        {
            scene.Shape(foil.Tone, .15f, (497, 0), (526, 0), (382, 240), (353, 240));
            scene.Shape(foil.Bright, .18f, (533, 0), (547, 0), (403, 240), (389, 240));
            scene.Shape(0xE6A5E0, .15f, (562, 0), (598, 0), (461, 240), (425, 240));
        }
        else if (foil.Pattern is Finish.Current or Finish.Ripple)
        {
            var x = foil.Pattern == Finish.Current ? 518 : 648;
            var angle = foil.Pattern == Finish.Current ? -.29f : -.53f;
            for (var i = 0; i < 5; i++)
                scene.Oval(i % 2 == 0 ? foil.Light : foil.Mid, x, 16 + i * 13, 135, 23 + i * 3, .38f, true, angle);
        }
        else if (foil.Pattern is Finish.Stars or Finish.Patina or Finish.Embers)
        {
            uint seed = 42;
            for (var i = 0; i < (swatch ? 13 : 25); i++)
            {
                var x = 440 + Next(ref seed) * 272;
                var y = 6 + Next(ref seed) * 82;
                var radius = 1 + Next(ref seed) * 2.4f;
                var color = i % 2 == 0 ? foil.Bright : foil.Tone;
                if (foil.Pattern == Finish.Stars && i % 4 == 0)
                {
                    scene.Shape(color, .66f, (x, y - radius * 2), (x + radius * .4f, y), (x, y + radius * 2), (x - radius * .4f, y));
                    scene.Shape(color, .66f, (x - radius * 2, y), (x, y - radius * .4f), (x + radius * 2, y), (x, y + radius * .4f));
                }
                else scene.Dot(color, x, y, radius, .43f);
            }
        }
        else if (foil.Pattern is Finish.Facets or Finish.Frozen or Finish.Gems)
        {
            scene.Shape(foil.Tone, .16f, (485, 0), (608, 0), (566, 51), (393, 104));
            scene.Shape(foil.Bright, .18f, (608, 0), (711, 0), (678, 49), (566, 51));
        }
        else scene.Glow(foil.Bright, 605, 24, 178, .14f);
        ReadOnlySpan<uint> stops = foil.Pattern == Finish.Prism
            ? [foil.Dark, foil.Tone, foil.Bright, foil.Mid, 0xE6A5E0, foil.Light]
            : [foil.Dark, foil.Tone, foil.Bright, foil.Mid, foil.Light];
        const int steps = 20;
        for (var i = 1; i <= steps; i++)
        {
            var from = (i - 1f) / steps;
            var to = i / (float)steps;
            var left = min.X + from * size.X;
            var right = min.X + to * size.X;
            var upperLeft = FoilColor(stops, from * .86f); var upperRight = FoilColor(stops, to * .86f);
            var lowerLeft = FoilColor(stops, .14f + from * .86f); var lowerRight = FoilColor(stops, .14f + to * .86f);
            draw.AddRectFilledMultiColor(new(left, min.Y), new(right, min.Y + band), upperLeft, upperRight, upperRight, upperLeft);
            draw.AddRectFilledMultiColor(new(left, max.Y - band), new(right, max.Y), lowerLeft, lowerRight, lowerRight, lowerLeft);
        }
        var leftTop = FoilColor(stops, 0); var leftBottom = FoilColor(stops, .14f);
        var rightTop = FoilColor(stops, .86f); var rightBottom = FoilColor(stops, 1);
        draw.AddRectFilledMultiColor(min, new(min.X + band, max.Y), leftTop, leftTop, leftBottom, leftBottom);
        draw.AddRectFilledMultiColor(new(max.X - band, min.Y), max, rightTop, rightTop, rightBottom, rightBottom);
        draw.AddRect(min + new Vector2(band), max - new Vector2(band), Ink(foil.Bright, .48f), 3 * scale);
        DrawEdgeTexture(draw, foil, min, max, band);
        var cornerScale = Math.Min(scale, Math.Min(size.X, size.Y) / 39);
        for (var i = 0; i < 4; i++)
            DrawCorner(draw, foil, new(i % 2 == 0 ? min.X : max.X, i < 2 ? min.Y : max.Y),
                new(i % 2 == 0 ? cornerScale : -cornerScale, i < 2 ? cornerScale : -cornerScale));
        draw.PopClipRect();
    }

    private static uint FoilColor(ReadOnlySpan<uint> stops, float position)
    {
        var index = position * (stops.Length - 1);
        var left = Math.Min((int)index, stops.Length - 2);
        return ImGui.GetColorU32(Vector4.Lerp(Color(stops[left]), Color(stops[left + 1]), index - left));
    }

    private static void DrawEdgeTexture(ImDrawListPtr draw, Foil foil, Vector2 min, Vector2 max, float band)
    {
        var bright = Ink(foil.Bright, .77f); var shade = Ink(foil.Dark, .74f);
        var interval = foil.Pattern == Finish.Checker ? band : Math.Clamp((max.X - min.X) / 32, 8, 24);
        for (float x = min.X + band; x < max.X - interval - band; x += interval)
        {
            var bottom = max.Y - band;
            switch (foil.Pattern)
            {
                case Finish.Checker:
                    var shadeFirst = (int)MathF.Round((x - min.X) / band) % 2 == 0;
                    for (var edge = 0; edge < 2; edge++)
                    {
                        var y = edge == 0 ? min.Y : bottom;
                        draw.AddRectFilled(new(x, y), new(x + band, y + band / 2), shadeFirst ? shade : bright);
                        draw.AddRectFilled(new(x, y + band / 2), new(x + band, y + band), shadeFirst ? bright : shade);
                    }
                    break;
                case Finish.Pulse:
                    draw.AddLine(new(x, min.Y + 1), new(x + interval * .61f, min.Y + 1), bright);
                    draw.AddLine(new(x, max.Y - 1), new(x + interval * .61f, max.Y - 1), Ink(foil.Mid));
                    break;
                case Finish.Stars or Finish.Petals or Finish.Embers or Finish.Patina:
                    draw.AddCircleFilled(new(x, min.Y + band / 2), band * .3f, bright, 5);
                    draw.AddCircleFilled(new(x + interval / 2, max.Y - band / 2), band * .26f, shade, 5);
                    break;
                case Finish.Brushed:
                    draw.AddLine(new(x, min.Y + band * .36f), new(x + interval, min.Y + band * .36f), bright);
                    draw.AddLine(new(x, max.Y - band * .33f), new(x + interval, max.Y - band * .33f), shade);
                    break;
                case Finish.Facets or Finish.Frozen or Finish.Gems or Finish.Shards:
                    draw.AddTriangleFilled(new(x, min.Y), new(x + interval * .67f, min.Y + band), new(x + interval, min.Y), bright);
                    draw.AddTriangleFilled(new(x, bottom), new(x + interval * .44f, max.Y), new(x + interval * .84f, max.Y), shade);
                    break;
                case Finish.Cracked:
                    draw.AddLine(new(x, min.Y), new(x + interval * .28f, min.Y + band), shade, 1.4f);
                    draw.AddLine(new(x + interval * .28f, min.Y + band), new(x + interval * .46f, min.Y + band * .3f), shade, 1.4f);
                    draw.AddLine(new(x, max.Y), new(x + interval * .29f, bottom), bright);
                    draw.AddLine(new(x + interval * .29f, bottom), new(x + interval * .55f, max.Y - band * .27f), bright);
                    break;
                default:
                    draw.AddLine(new(x, min.Y + band), new(x + band * 1.8f, min.Y), bright);
                    draw.AddLine(new(x, bottom), new(x + band * 1.8f, max.Y), shade);
                    break;
            }
        }
    }

    private static void DrawCorner(ImDrawListPtr draw, Foil foil, Vector2 origin, Vector2 transform)
    {
        var bright = Ink(foil.Bright, .92f);
        var tone = Ink(foil.Tone, .86f);
        var mid = Ink(foil.Mid, .83f);
        Vector2 At(float x, float y) => origin + new Vector2(x, y) * transform;
        void Stroke(uint color, params ReadOnlySpan<(float X, float Y)> points)
        {
            for (var i = 1; i < points.Length; i++)
                draw.AddLine(At(points[i - 1].X, points[i - 1].Y), At(points[i].X, points[i].Y), color, Math.Max(.7f, Math.Abs(transform.X)));
        }
        void Gem(float x, float y, float radius, uint color) =>
            draw.AddQuadFilled(At(x, y - radius), At(x + radius, y), At(x, y + radius), At(x - radius, y), color);
        void Bead(float x, float y, float radius, uint color) =>
            draw.AddCircleFilled(At(x, y), radius * Math.Abs(transform.X), color, 9);
        void Arc(float radius, uint color)
        {
            var before = At(4 + radius, 4);
            for (var i = 1; i <= 8; i++)
            {
                var angle = i * MathF.PI / 16;
                var next = At(4 + MathF.Cos(angle)*radius, 4 + MathF.Sin(angle)*radius);
                draw.AddLine(before, next, color, Math.Max(.7f, Math.Abs(transform.X)));
                before = next;
            }
        }
        switch (foil.Pattern)
        {
            case Finish.Prism:
                Stroke(bright, (6, 14), (6, 8), (9, 5), (24, 5)); Gem(10, 9, 2, bright); break;
            case Finish.Etched:
                Stroke(bright, (6, 17), (6, 9), (9, 6), (27, 6));
                Stroke(tone, (9, 20), (9, 11), (12, 9), (22, 9)); Gem(11, 12, 2.8f, bright); break;
            case Finish.Stars:
                Gem(9, 9, 4.8f, bright); Gem(21, 8, 2.1f, tone); Bead(8, 20, 1.4f, mid); break;
            case Finish.Brushed:
                Stroke(bright, (6, 16), (6, 8), (9, 6), (23, 6)); Bead(10, 10, 1.6f, bright); break;
            case Finish.Facets:
                draw.AddTriangleFilled(At(6, 6), At(27, 6), At(6, 19), tone);
                draw.AddTriangleFilled(At(6, 6), At(27, 6), At(15, 11), bright); break;
            case Finish.Shards:
                Stroke(bright, (24, 6), (16, 10), (13, 16), (7, 20)); Stroke(tone, (14, 14), (10, 12), (6, 14)); break;
            case Finish.Circuit:
                Stroke(tone, (6, 15), (6, 9), (9, 6), (30, 6)); Stroke(bright, (9, 22), (9, 15), (15, 9), (25, 9));
                Bead(9, 22, 1.8f, bright); Bead(25, 9, 1.65f, bright); break;
            case Finish.Patina:
                Bead(7, 9, 2.7f, tone); Bead(12, 8, 1.4f, bright); Bead(8, 16, 2.2f, mid); Bead(18, 8, 1.6f, tone); break;
            case Finish.Current or Finish.Ripple:
                Arc(17, tone); Arc(13, bright); if (foil.Pattern == Finish.Ripple) Arc(9, mid); break;
            case Finish.Petals:
                for (var p = 0; p < 5; p++)
                {
                    var (sin, cos) = MathF.SinCos(p * MathF.Tau / 5);
                    Bead(11 + cos * 3.6f, 11 + sin * 3.6f, 2.65f, bright);
                }
                Bead(11, 11, 1.4f, tone); break;
            case Finish.Embers:
                Stroke(mid, (6, 18), (9, 9), (16, 11), (24, 6)); Stroke(bright, (12, 14), (16, 11), (18, 16)); break;
            case Finish.Frozen:
                draw.AddTriangleFilled(At(5, 5), At(24, 5), At(5, 22), tone);
                Stroke(bright, (6, 20), (11, 11), (21, 5)); Stroke(bright, (11, 11), (7, 8)); break;
            case Finish.Gems:
                Gem(12, 11, 5.2f, mid);
                draw.AddTriangleFilled(At(12, 6), At(12, 11), At(7, 11), bright); break;
            case Finish.Lunar:
                Bead(12, 11, 5.4f, bright);
                Bead(14.2f, 9.5f, 4.35f, Ink(foil.Dark)); Gem(22, 8, 1.8f, tone); break;
            case Finish.Cracked:
                Stroke(bright, (5, 19), (10, 14), (8, 9), (14, 11), (17, 6), (26, 6)); Stroke(mid, (10, 14), (15, 17), (13, 23)); break;
            case Finish.Sunburst:
                Arc(11, bright); Arc(8, mid); Stroke(bright, (12, 12), (16, 16)); Stroke(bright, (16, 7), (22, 8)); break;
            case Finish.Pulse:
                Stroke(tone, (6, 16), (6, 9), (10, 5), (24, 5)); Stroke(mid, (9, 21), (9, 15), (15, 9), (27, 9)); break;
            case Finish.Lace:
                for (var k = 6; k < 25; k += 5)
                {
                    draw.AddCircle(At(k, 6), 3.1f * Math.Abs(transform.X), tone, 10);
                    draw.AddCircle(At(6, k), 3.1f * Math.Abs(transform.X), bright, 10);
                }
                break;
            case Finish.Checker:
                Gem(11, 9, 3.6f, bright); Gem(17, 9, 3.6f, mid); break;
        }
    }
}
