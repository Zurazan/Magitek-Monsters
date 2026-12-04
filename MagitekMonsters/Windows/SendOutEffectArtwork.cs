using System;
using System.Collections.Generic;
using System.Numerics;
using Dalamud.Bindings.ImGui;

namespace MagitekMonsters.Windows;

internal static class SendOutEffectArtwork
{
    private const string Prefix = "send-out-effect-";
    private static readonly Dictionary<string, (uint Main, uint Accent, uint Pale)> Palettes = new(StringComparer.Ordinal)
    {
        ["starfall"] = (0xb9d8ff, 0x798fff, 0xf7dfb4),
        ["aurora-veil"] = (0x78ffe1, 0x78a7ff, 0xd1afff),
        ["ember-bloom"] = (0xffaf62, 0xfa5064, 0xffd895),
        ["tidal-ring"] = (0x72d7ff, 0x529cfa, 0xd3fffb),
        ["frost-shatter"] = (0xa5eaff, 0x719cfc, 0xe7fcff),
        ["thunder-snap"] = (0xffe888, 0xf2aa48, 0xfff5d5),
        ["venom-bubbles"] = (0xd99cfb, 0x9a57dc, 0xf7baff),
        ["petal-drift"] = (0xffb1d0, 0xef719f, 0xffe4eb),
        ["butterfly-wake"] = (0x86eaff, 0xbc9bff, 0xe1fbff),
        ["prism-split"] = (0xff96b9, 0x87e5eb, 0xa79bff),
        ["pixel-warp"] = (0xa7f68b, 0x69d0a4, 0xdcffad),
        ["circuit-pulse"] = (0x7df1e8, 0x4a9cf7, 0xd1fbff),
        ["chrome-sweep"] = (0xe6f4ff, 0x8d9cb5, 0xfff7dc),
        ["ink-splash"] = (0xa394c6, 0x51456d, 0xd6a8f3),
        ["ghost-lantern"] = (0xb9f4d0, 0x72bfa6, 0xdfd2ff),
        ["confetti-pop"] = (0xff9bbd, 0xffe081, 0x90e6ec),
        ["golden-crest"] = (0xffdc9a, 0xd7a455, 0xfff0cf),
        ["soundwave"] = (0xff95bb, 0xec64aa, 0xffe1f4),
        ["sand-vortex"] = (0xeec39a, 0xb8794c, 0xffebc1),
        ["paper-cranes"] = (0xf8eadd, 0xe99e82, 0xb4dadd),
        ["event-horizon"] = (0xc4a0ff, 0x855dea, 0xed9dd6),
        ["solar-flare"] = (0xffdb75, 0xfa723b, 0xfff1cc),
        ["lunar-halo"] = (0xe5e9ff, 0xa3afff, 0xf1dbff),
    };
    private static readonly uint[] Prism = [0xff96b9, 0x87e5eb, 0xa79bff, 0xffde91, 0xb4ffa5, 0x9db9ff];
    private static readonly uint[] Confetti = [0xff9bbd, 0xffe081, 0x90e6ec, 0xb69aff, 0xb0ec98];

    internal static bool Draw(ImDrawListPtr draw, string? id, Vector2 center, float extent, float phase)
    {
        if (id is null || !id.StartsWith(Prefix, StringComparison.Ordinal) || !Palettes.TryGetValue(id[Prefix.Length..], out var palette)) return false;
        if (phase is <= 0 or >= 1 || extent <= 0) return true;
        var scale = extent / 90;
        var expand = 1 - (1 - phase) * (1 - phase);
        var radius = 17 + 74 * expand;
        var fade = MathF.Min(1, phase * 9) * (1 - Math.Clamp((phase - .68f) / .32f, 0, 1));
        var main = Tint(palette.Main);
        var accent = Tint(palette.Accent);
        var pale = Tint(palette.Pale);

        draw.AddCircleFilled(center, radius * scale, Tint(palette.Main, .055f), 24);
        draw.AddCircleFilled(center, radius * scale * .53f, Tint(palette.Main, .13f), 24);

        switch (id)
        {
            case Prefix + "starfall":
                for (var i = 0; i < 3; i++)
                {
                    var x = 26 - expand * 115 + i * 48;
                    var y = -63 + phase * 101 + i % 2 * 18;
                    Line(x + 33, y - 28, x, y, accent, 4);
                    Line(x + 24, y - 20, x, y, main, 2);
                    Star(x, y, i == 1 ? 12 : 7, pale);
                }
                for (var i = 0; i < 6; i++)
                    Star(MathF.Cos(i * 3.5f) * radius, MathF.Sin(i * 4.7f) * radius * .72f, 3, accent);
                break;
            case Prefix + "aurora-veil":
                for (var ribbon = 0; ribbon < 3; ribbon++)
                {
                    var color = ribbon == 0 ? main : ribbon == 1 ? accent : pale;
                    WindingRibbon(ribbon, color);
                }
                break;
            case Prefix + "ember-bloom":
                for (var i = -3; i <= 3; i++)
                {
                    var x = i * radius * .30f;
                    var y = -26 - (3 - Math.Abs(i)) * 11 * expand;
                    Shape(i % 2 == 0 ? accent : main, x - 14, 23, x + i * 5, y, x + 19, 17);
                    Shape(main, x - 5, 26, x + i * 3, y + 15, x + 15, 23);
                }
                for (var i = 0; i < 11; i++)
                    Dot(MathF.Cos(i * 3.1f) * radius * .87f, 7 - (i % 5 + 2) * 18 * expand, i % 3 + 1, pale);
                break;
            case Prefix + "tidal-ring":
                Arc(0, 26, radius * 1.24f, radius * .31f, accent, 5);
                Arc(0, 25, radius * 1.12f, radius * .24f, main, 2.5f);
                for (var side = -1; side <= 1; side += 2)
                {
                    Arc(side * radius * .60f, 10, radius * .52f, radius * .43f, main, 5, side * -.30f,
                        side > 0 ? -1.65f : -2.95f, side > 0 ? 1.25f : -.25f);
                    for (var i = 0; i < 5; i++)
                        Dot(side * (radius * .85f + i * 4), -29 * expand + i * i * 1.3f, 2.2f, pale);
                }
                break;
            case Prefix + "frost-shatter":
                for (var i = 0; i < 11; i++)
                {
                    var angle = i * MathF.Tau / 11 + .16f;
                    var distance = radius * (.61f + i % 3 * .13f);
                    var direction = Direction(angle);
                    var tip = direction * (distance + 19);
                    var tail = direction * (distance - 13);
                    var edge = direction * distance + new Vector2(-direction.Y, direction.X) * (7 + i % 3);
                    draw.AddTriangleFilled(At(tail), At(tip), At(edge), i % 3 == 0 ? accent : main);
                    draw.AddLine(At(edge), At(tip), pale, Stroke(1));
                }
                Star(-radius * .49f, -radius * .6f, 9, pale);
                break;
            case Prefix + "thunder-snap":
                for (var side = -1; side <= 1; side += 2)
                {
                    Zigzag(side, accent, 7);
                    Zigzag(side, main, 3);
                    Line(side * radius * .51f, 0, side * radius * .80f, 16, pale, 2);
                    Line(side * radius * .80f, 16, side * radius * 1.02f, 12, pale, 2);
                }
                break;
            case Prefix + "venom-bubbles":
                for (var i = 0; i < 10; i++)
                {
                    var x = MathF.Cos(i * 2.4f) * radius * (i % 3 + 2) * .31f;
                    var y = 10 - 63 * expand + MathF.Sin(i * 2.4f) * 28;
                    var size = (4 + i % 4 * 3) * MathF.Max(.45f, expand);
                    Dot(x, y, size, Tint(palette.Accent, .42f));
                    Arc(x, y, size, size, main, 1.5f);
                    Dot(x - size * .29f, y - size * .36f, 1.6f, pale);
                }
                break;
            case Prefix + "petal-drift":
                for (var i = 0; i < 17; i++)
                {
                    var angle = i * 2.399f + phase * .85f;
                    Leaf(MathF.Cos(angle) * radius * (.67f + i % 4 * .16f),
                        MathF.Sin(angle) * radius * .51f - 23 * expand, 4 + i % 4 * 1.25f, angle + i * .24f,
                        i % 3 == 0 ? pale : i % 3 == 1 ? main : accent);
                }
                break;
            case Prefix + "butterfly-wake":
                for (var side = -1; side <= 1; side += 2)
                {
                    var x = side * radius * .80f;
                    var y = -24 * expand + side * 12;
                    Arc(0, 13, MathF.Abs(x), 28, accent, 2, side * .17f, side < 0 ? 1.84f : 4.18f, side < 0 ? 3.84f : 6.05f);
                    Leaf(x - 9, y - 7, 13, .72f, accent);
                    Leaf(x + 9, y - 7, 13, -.72f, main);
                    Leaf(x - 6, y + 4, 8, -.56f, pale);
                    Leaf(x + 6, y + 4, 8, .56f, pale);
                    Star(x - side * 26, y + 20, 4, main);
                }
                break;
            case Prefix + "prism-split":
                for (var i = 0; i < Prism.Length; i++)
                {
                    var tip = Direction(-1.05f + i * .43f) * radius * (1.01f + i % 3 * .10f);
                    draw.AddTriangleFilled(center, At(tip - new Vector2(0, 5)), At(tip * .94f + new Vector2(0, 8)), Tint(Prism[i], .85f));
                    Star(tip.X, tip.Y, 4 + i % 2 * 2, Tint(Prism[i]));
                }
                break;
            case Prefix + "pixel-warp":
                for (var i = 0; i < 24; i++)
                {
                    var x = (i % 6 - 2.5f) * (12 + expand * (8 + i % 3 * 5)) + i % 3 * 4;
                    var y = (i / 6 - 1.5f) * (11 + expand * 14) + (i % 2 - .5f) * 8;
                    var size = (i % 4 + 3) * 1.2f;
                    draw.AddRectFilled(P(x, y), P(x + size, y + size), i % 3 == 0 ? accent : main);
                }
                break;
            case Prefix + "circuit-pulse":
                for (var i = 0; i < 8; i++)
                {
                    var side = i % 2 == 0 ? 1 : -1;
                    var y = (i / 2 - 1.5f) * 24;
                    var x = side * radius * (1.06f + i % 3 * .13f);
                    var color = i % 3 == 0 ? accent : main;
                    Line(side * 14, y * .28f, side * 29, y * .28f, color, 2);
                    Line(side * 29, y * .28f, x - side * 21, y, color, 2);
                    Line(x - side * 21, y, x, y, color, 2);
                    Arc(x, y, 4, 4, pale, 1.5f);
                }
                break;
            case Prefix + "chrome-sweep":
                var sweep = -72 + expand * 106;
                Shape(accent, sweep - radius, 29, sweep + radius * 1.15f, -35, sweep + radius * .43f, 4);
                Shape(main, sweep - radius, 28, sweep + radius * 1.15f, -35, sweep + radius * .65f, -12);
                Arc(0, 0, radius * 1.22f, 32, accent, 2, -.24f, -.35f, 3);
                Star(sweep + radius * .85f, -26, 13, pale);
                Star(sweep - radius * .63f, 11, 5, main);
                break;
            case Prefix + "ink-splash":
                for (var i = 0; i < 9; i++)
                {
                    var angle = i * MathF.Tau / 9 + .2f;
                    var x = MathF.Cos(angle) * radius * (.77f + i % 3 * .13f);
                    var y = MathF.Sin(angle) * radius * .67f;
                    Leaf(x * .70f, y * .70f, 15 + i % 3 * 5, angle, accent);
                    Dot(x, y, 4 + i % 3 * 2, main);
                    if (i % 2 == 1) Dot(x * 1.14f, y * 1.14f, 2, pale);
                }
                break;
            case Prefix + "ghost-lantern":
                for (var i = -1; i <= 1; i++)
                {
                    var x = i * radius * .73f;
                    var y = -22 * expand + Math.Abs(i) * 25;
                    Leaf(x, y, 22, MathF.PI / 2 + i * .32f, accent);
                    Leaf(x, y + 4, 13, MathF.PI / 2, main);
                    Dot(x, y + 6, 5, pale);
                }
                break;
            case Prefix + "confetti-pop":
                for (var i = 0; i < 24; i++)
                {
                    var angle = i * 2.399f;
                    var x = MathF.Cos(angle) * radius * (i % 4 + 2) * .27f;
                    var y = -MathF.Abs(MathF.Sin(angle)) * radius * (i % 4 + 2) * .28f + phase * phase * 33;
                    var direction = Direction(angle + phase * (i % 2 == 0 ? 3 : -4)) * (4 + i % 3);
                    draw.AddLine(P(x - direction.X, y - direction.Y), P(x + direction.X, y + direction.Y), Tint(Confetti[i % 5]), Stroke(2.8f));
                }
                break;
            case Prefix + "golden-crest":
                for (var side = -1; side <= 1; side += 2)
                {
                    var last = new Vector2(0, 38);
                    for (var i = 1; i <= 8; i++)
                    {
                        var x = side * MathF.Sin(i * .19f) * radius;
                        var y = 38 - i * radius * .134f;
                        Line(last.X, last.Y, x, y, accent, 2);
                        Leaf(x + side * 7, y - 5, 10 - i * .5f, -side * (.32f + i * .13f), main);
                        last = new(x, y);
                    }
                }
                Star(0, -radius * .76f, 11, pale);
                Star(-18, -radius * .66f, 4, main);
                Star(18, -radius * .66f, 4, main);
                break;
            case Prefix + "soundwave":
                for (var side = -1; side <= 1; side += 2)
                {
                    for (var i = 0; i < 7; i++)
                    {
                        var x = side * (19 + radius * (i + 1) * .14f);
                        var volume = 6 + MathF.Abs(MathF.Sin(i * 1.17f - phase * 7)) * (27 - i * 2.5f);
                        Line(x, -volume, x, volume, Tint(palette.Accent, .38f), 8);
                        Line(x, -volume, x, volume, i % 2 == 0 ? main : pale, 3);
                    }
                    var angle = side == 1 ? 0 : MathF.PI;
                    Arc(0, 0, radius * 1.26f + 16, radius * .60f, main, 2, 0, angle - .64f, angle + .64f);
                }
                break;
            case Prefix + "sand-vortex":
                for (var i = 0; i < 3; i++)
                {
                    var y = 27 - 58 * expand + i * 14;
                    var spin = phase * 5 + i * 1.6f;
                    var width = radius * (.86f + i * .15f);
                    Arc(0, y, width, 10 + i * 2, accent, 5 - i, -.09f, spin, spin + 3.8f);
                    Arc(0, y, width, 10 + i * 2, main, 1.5f, -.09f, spin + .2f, spin + 3.4f);
                    for (var grain = 0; grain < 7; grain++)
                    {
                        var angle = spin + grain * .73f;
                        Dot(MathF.Cos(angle) * width * (1 + grain % 3 * .07f),
                            y + MathF.Sin(angle) * 13 + (grain % 3 - 1) * 6, 1 + grain % 3 * .6f, pale);
                    }
                }
                break;
            case Prefix + "paper-cranes":
                for (var i = -1; i <= 1; i++)
                {
                    var x = i * radius;
                    var y = 12 - 55 * expand + Math.Abs(i) * 21;
                    var side = i < 0 ? -1 : 1;
                    var wing = 13 + MathF.Cos(phase * 7 + i) * 5;
                    Shape(accent, x - side * 29, y - 3, x + side * 9, y - 4, x + side * 6, y + 9);
                    Shape(main, x - side * 21, y - wing, x + side * 9, y - 3, x + side * 6, y + 8);
                    Shape(pale, x - side * 2, y + 4, x + side * 12, y + wing, x + side * 17, y);
                    Shape(main, x + side * 9, y + 2, x + side * 15, y - 14, x + side * 24, y - 15);
                }
                break;
            case Prefix + "event-horizon":
                Dot(0, 0, radius * .45f, Tint(0x100d1c, .9f));
                Arc(0, 0, radius * .47f, radius * .47f, accent, 2.5f);
                Arc(0, 0, radius * 1.12f, radius * .28f, accent, 7, -.30f);
                Arc(0, 0, radius * 1.09f, radius * .25f, pale, 2, -.30f);
                Arc(0, 0, radius * .67f, radius * .56f, main, 2.6f, 1.13f, .32f, MathF.PI + phase);
                break;
            case Prefix + "solar-flare":
                Arc(0, 0, radius * .53f, radius * .53f, accent, 5);
                Arc(0, 0, radius * .58f, radius * .58f, main, 2);
                for (var i = 0; i < 10; i++)
                {
                    var angle = i * MathF.Tau / 10 + phase * .22f;
                    var root = Direction(angle) * (radius * .55f);
                    var tip = Direction(angle - .21f) * radius * (i % 3 == 0 ? 1.17f : .91f);
                    var bend = Direction(angle - .26f) * radius * .79f;
                    draw.AddLine(At(root), At(bend), accent, Stroke(3));
                    draw.AddLine(At(bend), At(tip), main, Stroke(2));
                }
                break;
            case Prefix + "lunar-halo":
                var lunarSize = radius * .65f;
                for (var i = 0; i < 15; i++)
                {
                    var angle = -.99f + i * .20f;
                    var start = Direction(angle);
                    var end = Direction(angle + .20f);
                    var offset = new Vector2(-radius * .29f, -5);
                    draw.AddQuadFilled(At(offset + start * lunarSize), At(offset + end * lunarSize),
                        At(offset + end * lunarSize * .65f - new Vector2(8, 1)),
                        At(offset + start * lunarSize * .65f - new Vector2(8, 1)), main);
                }
                Arc(4, 3, radius * 1.22f, radius * .38f, accent, 2, -.41f);
                Star(radius * .77f, -radius * .45f, 7, pale);
                Star(-radius * .82f, radius * .33f, 4, pale);
                break;
        }
        return true;

        Vector2 At(Vector2 point) => center + point * scale;
        Vector2 P(float x, float y) => At(new(x, y));
        uint Tint(uint color, float opacity = 1) => ToColor(color, opacity * fade);
        float Stroke(float width) => MathF.Max(.65f, width * scale);
        void Line(float x, float y, float toX, float toY, uint color, float width) =>
            draw.AddLine(P(x, y), P(toX, toY), color, Stroke(width));
        void Dot(float x, float y, float size, uint color) => draw.AddCircleFilled(P(x, y), size * scale, color, 12);
        void Shape(uint color, float x, float y, float x2, float y2, float x3, float y3) =>
            draw.AddTriangleFilled(P(x, y), P(x2, y2), P(x3, y3), color);
        void Star(float x, float y, float size, uint color)
        {
            draw.AddQuadFilled(P(x, y - size), P(x + size * .24f, y), P(x, y + size), P(x - size * .24f, y), color);
            draw.AddQuadFilled(P(x - size, y), P(x, y - size * .24f), P(x + size, y), P(x, y + size * .24f), color);
        }
        void Leaf(float x, float y, float size, float angle, uint color)
        {
            var origin = new Vector2(x, y);
            var tip = Direction(angle) * size;
            var width = new Vector2(-tip.Y, tip.X) * .44f;
            draw.AddQuadFilled(At(origin - tip), At(origin - width), At(origin + tip), At(origin + width), color);
        }
        void Arc(float x, float y, float wide, float high, uint color, float width, float rotation = 0,
            float start = 0, float end = MathF.Tau)
        {
            var right = Direction(rotation);
            var down = new Vector2(-right.Y, right.X);
            for (var point = 0; point <= 24; point++)
            {
                var angle = start + (end - start) * point / 24;
                var position = new Vector2(x, y) + wide * MathF.Cos(angle) * right + high * MathF.Sin(angle) * down;
                draw.PathLineTo(At(position));
            }
            draw.PathStroke(color, ImDrawFlags.None, Stroke(width));
        }
        void WindingRibbon(int ribbon, uint color)
        {
            for (var i = 0; i <= 20; i++)
            {
                var x = -radius * 1.23f + radius * 2.46f * i / 20;
                var y = MathF.Sin(i * .29f + phase * 7 + ribbon * .43f) * (16 + ribbon * 3) - 16 + ribbon * 15 - x * .24f;
                draw.PathLineTo(P(x, y));
            }
            draw.PathStroke(color, ImDrawFlags.None, Stroke(2.8f));
        }
        void Zigzag(int side, uint color, float width)
        {
            draw.PathLineTo(center);
            draw.PathLineTo(P(side * radius * .32f, -22));
            draw.PathLineTo(P(side * radius * .51f, 0));
            draw.PathLineTo(P(side * radius * .79f, -31));
            draw.PathLineTo(P(side * radius * 1.24f, -35));
            draw.PathStroke(color, ImDrawFlags.None, Stroke(width));
        }
    }

    private static Vector2 Direction(float angle) => new(MathF.Cos(angle), MathF.Sin(angle));
    private static uint ToColor(uint rgb, float alpha) => ImGui.GetColorU32(new Vector4(
        (rgb >> 16 & 255) / 255f, (rgb >> 8 & 255) / 255f, (rgb & 255) / 255f, alpha));
}
