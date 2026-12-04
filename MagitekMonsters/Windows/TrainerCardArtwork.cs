using System;
using System.Collections.Generic;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using MagitekMonsters.Services;

namespace MagitekMonsters.Windows;

internal static partial class TrainerCardArtwork
{
    internal sealed record Background(uint Base, uint Accent, uint Edge, uint Sky, uint Horizon, Action<Scene> Paint, bool KeepFullHeight = false);
    internal static readonly Dictionary<string, Background> Backgrounds = new(StringComparer.Ordinal)
    {
        ["card-background-magitek-circuit"] = new(0x172331, 0xA0E5FF, 0x497C9F, 0x244458, 0x162735, Circuit, KeepFullHeight: true),
        ["card-background-moonlit-sanctuary"] = new(0x251E38, 0xE1CCFF, 0x7D6696, 0x45365F, 0x28233F, Moon),
        ["card-background-deep-sea"] = new(0x14282C, 0xA7EADB, 0x4D8C8A, 0x237A79, 0x092737, DeepSea),
        ["card-background-autumn-grove"] = new(0x2B211D, 0xFFDAB2, 0x956645, 0x4E302A, 0xA55B3D, Autumn, KeepFullHeight: true),
        ["card-background-desert-ruins"] = new(0x2B231E, 0xFFDDAE, 0xA27950, 0x694348, 0xDE9860, Desert),
        ["card-background-snowfall"] = new(0x202D3F, 0xCCE9FF, 0x708EA9, 0x3B5979, 0xA8BECC, Snow),
        ["card-background-sunset-coast"] = new(0x33232D, 0xFFDACC, 0xA87276, 0x654865, 0xF1A278, Sunset),
        ["card-background-retro-pokedex"] = new(0x222C24, 0xC9F09C, 0x769463, 0x4A613E, 0x213B2D, Retro, KeepFullHeight: true),
        ["card-background-thunderhead"] = new(0x25273A, 0xDDD5FF, 0x837BB2, 0x4D4A73, 0x252844, Thunder, KeepFullHeight: true),
        ["card-background-volcanic-core"] = new(0x30201E, 0xFFB289, 0x9B5039, 0x5E3034, 0x211E2C, Volcano, KeepFullHeight: true),
        ["card-background-crystal-cavern"] = new(0x252437, 0xE4CAFF, 0x8B75B6, 0x372E56, 0x191E35, Crystal),
        ["card-background-starlight-observatory"] = new(0x191F38, 0xBBDBFF, 0x5877A9, 0x20264F, 0x3A4B7A, Observatory),
        ["card-background-neon-city"] = new(0x2C2039, 0xFFC2EF, 0xAB6199, 0x56406D, 0xAC6586, City),
        ["card-background-koi-pond"] = new(0x20312B, 0xD0EDBD, 0x698F71, 0x638674, 0x22483F, Koi, KeepFullHeight: true),
        ["card-background-haunted-manor"] = new(0x2E2634, 0xEDCDF4, 0x896E97, 0x493852, 0x766178, Manor),
        ["card-background-cherry-blossom"] = new(0x392532, 0xFFD3E6, 0xA47389, 0x704559, 0xB3748C, Cherry, KeepFullHeight: true),
        ["card-background-wildflower-meadow"] = new(0x292E25, 0xEFF2B9, 0x879566, 0x65857B, 0xAFBD83, Meadow, KeepFullHeight: true),
        ["card-background-cloud-sea"] = new(0x28324A, 0xD5E5FF, 0x798EAA, 0x536896, 0xC7ACBA, Clouds, KeepFullHeight: true),
        ["card-background-battle-stadium"] = new(0x242638, 0xFFF0B7, 0xA89A68, 0x2C2D51, 0x55537A, Stadium, KeepFullHeight: true),
        [TrainerCard.EventHorizon] = new(0x201C32, 0xD1B4FF, 0x8A71B4, 0x1B192D, 0x302640, EventHorizon, KeepFullHeight: true),
        [TrainerCard.Daybreak] = new(0x302726, 0xFFDDA0, 0xA97857, 0x527482, 0xC09077, Daybreak, KeepFullHeight: true),
        [TrainerCard.Moonrise] = new(0x19253A, 0xC1DEF7, 0x6F8DB6, 0x1A2647, 0x253555, Moonrise, KeepFullHeight: true)
    };

    internal static Vector4 Color(uint rgb, float alpha = 1) =>
        new((rgb >> 16 & 255) / 255f, (rgb >> 8 & 255) / 255f, (rgb & 255) / 255f, alpha);

    private static uint Ink(uint rgb, float alpha = 1) => ImGui.GetColorU32(Color(rgb, alpha));

    internal static void DrawBackground(ImDrawListPtr draw, Background background, Vector2 min, Vector2 max, bool swatch)
    {
        if (max.X <= min.X || max.Y <= min.Y) return;
        var size = max - min;
        var cover = !swatch && !background.KeepFullHeight;
        var scene = new Scene(draw, min, size, swatch, cover);
        draw.PushClipRect(min, max, true);
        var crop = cover ? Math.Max(0, 1 - size.Y * 3 / size.X) / 2 : 0;
        var sky = Color(background.Sky); var horizon = Color(background.Horizon);
        var top = ImGui.GetColorU32(Vector4.Lerp(sky, horizon, crop));
        var bottom = ImGui.GetColorU32(Vector4.Lerp(sky, horizon, 1 - crop));
        draw.AddRectFilledMultiColor(min, max, top, top, bottom, bottom);
        background.Paint(scene);
        if (!swatch)
        {
            var width = max.X - min.X;
            var narrow = width < (max.Y - min.Y) * 2.45f;
            var first = narrow ? .38f : .25f;
            var last = narrow ? .88f : .80f;
            Shade(0, first, 1, .85f);
            Shade(first, .59f, .85f, .21f);
            Shade(.59f, last, .21f, 0);
            void Shade(float from, float to, float left, float right)
            {
                var a = Ink(background.Base, left); var b = Ink(background.Base, right);
                draw.AddRectFilledMultiColor(new(min.X + width * from, min.Y), new(min.X + width * to, max.Y), a, b, b, a);
            }
        }
        draw.PopClipRect();
    }

    internal readonly struct Scene(ImDrawListPtr draw, Vector2 origin, Vector2 size, bool swatch, bool cover = false,
        float? anchor = null, float minimumDetailAspect = 0)
    {
        private readonly float coverScale = Math.Max(size.X / 720, size.Y / 240);
        private readonly float scaleX = size.X / (swatch ? 500 : 720);
        private readonly float left = swatch ? 220 : 0;
        private readonly float detailScale = !swatch && minimumDetailAspect > 0 ? Math.Min(1, size.X / (size.Y * minimumDetailAspect)) : 1;
        private Vector2 Point(float x, float y)
        {
            if (cover) return origin + new Vector2((size.X - 720 * coverScale) * (size.X < size.Y * 2.45f ? .70f : 1f),
                (size.Y - 240 * coverScale) * .5f) + new Vector2(x, y) * coverScale;
            var horizontal = anchor is float center ? (center - left) * scaleX + (x - center) * Math.Min(scaleX * detailScale, Unit) : (x - left) * scaleX;
            return origin + new Vector2(horizontal, (120 + (y - 120) * detailScale) * size.Y / 240);
        }
        private float Unit => cover ? coverScale : Math.Max(.2f, size.Y / 240) * detailScale;
        public Scene FixedAspectAt(float x, float minimumAspect = 0) => new(draw, origin, size, swatch, cover, x, minimumAspect);
        public void Rect(uint color, float x, float y, float w, float h, float alpha = 1) =>
            draw.AddRectFilled(Point(x, y), Point(x + w, y + h), Ink(color, alpha));
        public void Dot(uint color, float x, float y, float radius, float alpha = 1) =>
            draw.AddCircleFilled(Point(x, y), radius * Unit, Ink(color, alpha));
        public void Ring(uint color, float x, float y, float radius, float alpha = 1) =>
            draw.AddCircle(Point(x, y), radius * Unit, Ink(color, alpha));
        public void Glow(uint color, float x, float y, float radius, float alpha) => Glow(color, x, y, radius, radius, alpha);
        public void Glow(uint color, float x, float y, float rx, float ry, float alpha)
        {
            var center = Point(x, y);
            var reach = cover ? new Vector2(rx, ry) * coverScale : new Vector2(rx * scaleX, ry * size.Y / 240);
            GradientEllipse(center, reach, Ink(color, alpha), Ink(color, 0));
        }
        public void Disc(uint centerColor, uint rimColor, float x, float y, float radius) =>
            GradientEllipse(Point(x, y), new Vector2(radius * Unit), Ink(centerColor), Ink(rimColor));
        private void GradientEllipse(Vector2 center, Vector2 reach, uint inner, uint outer)
        {
            const int segments = 36;
            var uv = ImGui.GetFontTexUvWhitePixel();
            var previous = center + new Vector2(reach.X, 0);
            draw.PrimReserve(segments * 3, segments * 3);
            for (var index = 1; index <= segments; index++)
            {
                var (sin, cos) = MathF.SinCos(index * MathF.Tau / segments);
                var next = center + new Vector2(cos, sin) * reach;
                draw.PrimVtx(center, uv, inner);
                draw.PrimVtx(previous, uv, outer);
                draw.PrimVtx(next, uv, outer);
                previous = next;
            }
        }
        public void Glint(uint color, float x, float y, float width, float height, float alpha)
        {
            var clear = Ink(color, 0);
            var bright = Ink(color, alpha);
            draw.AddRectFilledMultiColor(Point(x, y), Point(x + width * .54f, y + height), clear, bright, bright, clear);
            draw.AddRectFilledMultiColor(Point(x + width * .54f, y), Point(x + width, y + height), bright, clear, clear, bright);
        }
        public void Crescent(uint color, float x, float y, float radius, Vector2 offset, float cutoutRadius)
        {
            const int segments = 52;
            var center = Point(x, y);
            var innerSquare = cutoutRadius * cutoutRadius - offset.LengthSquared();
            var tint = Ink(color);
            var previous = new Vector2(1, 0);
            for (var index = 1; index <= segments; index++)
            {
                var (sin, cos) = MathF.SinCos(index * MathF.Tau / segments);
                var next = new Vector2(cos, sin);
                var a = Exit(previous); var b = Exit(next);
                if (a < radius || b < radius)
                    FillQuad(center + previous * (radius * Unit), center + next * (radius * Unit),
                        center + next * (b * Unit), center + previous * (a * Unit), tint);
                previous = next;
            }
            float Exit(Vector2 direction)
            {
                var projection = Vector2.Dot(direction, offset);
                return Math.Min(radius, projection + MathF.Sqrt(Math.Max(0, innerSquare + projection * projection)));
            }
        }
        public void Oval(uint color, float x, float y, float rx, float ry, float alpha = 1, bool outline = false, float tilt = 0)
        {
            var center = Point(x, y);
            Span<Vector2> points = stackalloc Vector2[24];
            var cos = MathF.Cos(tilt); var sin = MathF.Sin(tilt);
            for (var i = 0; i < points.Length; i++)
            {
                var (yOffset, xOffset) = MathF.SinCos(i * MathF.Tau / points.Length);
                points[i] = center + new Vector2((xOffset * rx * cos - yOffset * ry * sin), (xOffset * rx * sin + yOffset * ry * cos)) * Unit;
            }
            if (outline)
                for (var i = 0; i < points.Length; i++) draw.AddLine(points[i], points[(i + 1) % points.Length], Ink(color, alpha), Math.Max(1, Unit));
            else
            {
                foreach (var point in points) draw.PathLineTo(point);
                draw.PathFillConvex(Ink(color, alpha));
            }
        }
        public void Shape(uint color, float alpha, params ReadOnlySpan<(float X, float Y)> points)
        {
            foreach (var (x, y) in points) draw.PathLineTo(Point(x, y));
            draw.PathFillConvex(Ink(color, alpha));
        }
        public void Stroke(uint color, float alpha, float width, params ReadOnlySpan<(float X, float Y)> points)
        {
            for (var i = 1; i < points.Length; i++)
                draw.AddLine(Point(points[i - 1].X, points[i - 1].Y), Point(points[i].X, points[i].Y), Ink(color, alpha), Math.Max(.7f, width * Unit));
        }
        public void EllipseArc(uint color, float x, float y, float rx, float ry, float from, float to, float alpha, float width = 1, float tilt = 0)
        {
            const int segments = 22;
            var center = Point(x, y);
            var (sinTilt, cosTilt) = MathF.SinCos(tilt);
            var tint = Ink(color, alpha);
            var unit = Unit;
            var thickness = Math.Max(.7f, width * unit);
            var last = Vertex(from);
            for (var i = 1; i <= segments; i++)
            {
                var next = Vertex(from + (to - from) * i / segments);
                draw.AddLine(last, next, tint, thickness);
                last = next;
            }

            Vector2 Vertex(float angle)
            {
                var (sin, cos) = MathF.SinCos(angle);
                return center + new Vector2(rx * cos * cosTilt - ry * sin * sinTilt, rx * cos * sinTilt + ry * sin * cosTilt) * unit;
            }
        }
        public void Ridge(uint color, params ReadOnlySpan<(float X, float Y)> points)
        {
            var tint = Ink(color);
            for (var i = 1; i < points.Length; i++)
            {
                var (x, y) = points[i - 1];
                var (nextX, nextY) = points[i];
                FillQuad(Point(x, y), Point(nextX, nextY), Point(nextX, 240), Point(x, 240), tint);
            }
        }
        public void Cloud(uint color, float x, float y, float scale, float alpha)
        {
            var tint = Ink(color, alpha);
            var left = -80f;
            for (var right = -76f; right <= 80; right += 4)
            {
                FillQuad(Point(x + left * scale, y - Crown(left) * scale), Point(x + right * scale, y - Crown(right) * scale),
                    Point(x + right * scale, y + Lobe(right, 0, 80, 8) * scale), Point(x + left * scale, y + Lobe(left, 0, 80, 8) * scale), tint);
                left = right;
            }

            static float Crown(float at) => Math.Max(Math.Max(Lobe(at, -52, 28, 12), Lobe(at, -20, 33, 25)),
                Math.Max(Lobe(at, 21, 33, 20), Lobe(at, 53, 27, 11)));
            static float Lobe(float at, float center, float radius, float height)
            {
                var offset = (at - center) / radius;
                return height * MathF.Sqrt(Math.Max(0, 1 - offset * offset));
            }
        }
        public void Hills(uint color, float height, float amplitude, float pace, float phase, float alpha = 1)
        {
            const int step = 24;
            var tint = Ink(color, alpha);
            for (var x = 0; x < 720; x += step)
            {
                var next = x + step;
                FillQuad(Point(x, height + amplitude * MathF.Sin(x * pace + phase)),
                    Point(next, height + amplitude * MathF.Sin(next * pace + phase)), Point(next, 240), Point(x, 240), tint);
            }
        }
        public void CloudDeck(uint color, float height, float amplitude, float phase, bool ceiling = false)
        {
            const int step = 8;
            var tint = Ink(color);
            for (var x = 0; x < 720; x += step)
            {
                var next = x + step;
                var a = Point(x, Crest(x)); var b = Point(next, Crest(next));
                if (ceiling) FillQuad(Point(x, 0), Point(next, 0), b, a, tint);
                else FillQuad(a, b, Point(next, 240), Point(x, 240), tint);
            }
            float Crest(float x) => height + (ceiling ? amplitude : -amplitude) * MathF.Sqrt(.5f + .5f * MathF.Cos(x * .046f + phase))
                + 6 * MathF.Sin(x * .014f + phase);
        }
        public void Beam(uint color, float alpha, (float X, float Y) a, (float X, float Y) b, (float X, float Y) c, (float X, float Y) d)
        {
            var uv = ImGui.GetFontTexUvWhitePixel();
            var bright = Ink(color, alpha); var dim = Ink(color, .02f);
            draw.PrimReserve(6, 6);
            draw.PrimVtx(Point(a.X, a.Y), uv, bright); draw.PrimVtx(Point(b.X, b.Y), uv, bright); draw.PrimVtx(Point(c.X, c.Y), uv, dim);
            draw.PrimVtx(Point(a.X, a.Y), uv, bright); draw.PrimVtx(Point(c.X, c.Y), uv, dim); draw.PrimVtx(Point(d.X, d.Y), uv, dim);
        }
        private void FillQuad(Vector2 a, Vector2 b, Vector2 c, Vector2 d, uint tint)
        {
            var uv = ImGui.GetFontTexUvWhitePixel();
            draw.PrimReserve(6, 6);
            draw.PrimVtx(a, uv, tint); draw.PrimVtx(b, uv, tint); draw.PrimVtx(c, uv, tint);
            draw.PrimVtx(a, uv, tint); draw.PrimVtx(c, uv, tint); draw.PrimVtx(d, uv, tint);
        }
        public void Speckles(uint color, uint seed, int count, float minY, float maxY, float radius, float alpha)
        {
            for (var i = 0; i < count; i++) Dot(color, 120 + Next(ref seed) * 594, minY + Next(ref seed) * (maxY - minY),
                .5f + Next(ref seed) * radius, alpha);
        }
        public void CloudBank(uint color, uint seed, float y, float alpha)
        {
            for (var i = 0; i < 13; i++) Oval(color, 160 + i * 48, y + Next(ref seed) * 22, 38 + Next(ref seed) * 43, 9 + Next(ref seed) * 12, alpha);
        }
    }

    private static float Next(ref uint seed)
    {
        seed = unchecked(seed * 1664525u + 1013904223u);
        return (seed >> 8) / 16777216f;
    }

    private static void Circuit(Scene s)
    {
        s.Glow(0x438EAF, 542, 111, 190, .53f);
        for (var x = 190; x < 720; x += 19)
            for (var y = 15; y < 240; y += 19) s.Dot(0xB8E4ED, x, y, 1.15f, .29f);
        Trace(54, 350, 459, 638, -21);
        Trace(87, 292, 430, 608, -20);
        Trace(159, 298, 425, 576, 23);
        Trace(193, 351, 465, 644, 21);
        s.Stroke(0xD4F6FF, .38f, 1.2f, (460, 103), (485, 103), (498, 115), (545, 115));
        s.Ring(0xD4F6FF, 545, 115, 3.8f, .62f);
        void Trace(float y, float start, float bend, float end, float change)
        {
            s.Stroke(0x81DCF8, .61f, 2, (start, y), (bend, y), (bend + 27, y + change), (end, y + change), (end + 20, y));
            s.Dot(0xB5EFFF, start, y, 3.2f, .78f);
            s.Ring(0x9DE4FC, end + 20, y, 3.8f, .62f);
        }
    }

    private static void Moon(Scene s)
    {
        s.Glow(0xB797DE, 495, 78, 139, .41f);
        s.Speckles(0xEDD9FF, 71, 46, 9, 180, 1.4f, .61f);
        s.Crescent(0xF1DEFF, 496, 83, 38, new(16, -10), 34);
        s.Shape(0x49395E, 1, (200, 197), (323, 178), (389, 130), (460, 174), (470, 240), (200, 240));
        s.Shape(0x49395E, 1, (460, 174), (529, 143), (581, 177), (597, 240), (460, 240));
        s.Shape(0x49395E, 1, (581, 177), (655, 128), (720, 151), (720, 240), (581, 240));
        s.Hills(0x2C2644, 209, 15, .016f, 2.4f);
        s.Hills(0x302746, 233, 8, .018f, 2.5f);
    }

    private static void DeepSea(Scene s)
    {
        s.Glow(0x99F3CA, 452, 2, 185, .53f);
        s.Shape(0x8DE7CD, .17f, (371, 0), (411, 0), (322, 214), (232, 216));
        s.Shape(0xC8FAE3, .14f, (466, 0), (495, 0), (561, 201), (484, 209));
        s.Hills(0x2C8190, 131, 13, .019f, 1.3f, .42f); s.Hills(0x1C5563, 162, 15, .016f, 2.4f, .47f);
        s.Hills(0x153F51, 200, 15, .017f, 4.1f, .78f); s.Hills(0x0E3041, 222, 9, .018f, 2.2f);
        uint seed = 181;
        for (var i = 0; i < 35; i++) s.Ring(0xB7FFF3, 160 + Next(ref seed) * 539, 20 + Next(ref seed) * 181, 1 + Next(ref seed) * 4, .44f);
        ReadOnlySpan<(int X, int Y, int Size)> fish = [(393, 102, 19), (427, 119, 15), (459, 90, 11), (479, 111, 12)];
        foreach (var (x, y, size) in fish) Fish(s, 0xA9DDC9, x, y, size * .72f, .73f);
        ReadOnlySpan<int> reeds = [342, 531, 580, 687, 700];
        foreach (var x in reeds)
            for (var branch = 0; branch < 3; branch++)
                s.Stroke(0x38908D, .61f, 2.4f, (x, 240), (x + branch * 4 - 4, 212), (x + branch * 11 - 6, 186 - branch * 10));
    }

    private static void Fish(Scene s, uint color, float x, float y, float length, float alpha)
    {
        s.Oval(color, x, y, length, length * .31f, alpha);
        s.Shape(color, alpha, (x - length * .7f, y), (x - length * 1.46f, y - length * .38f), (x - length * 1.46f, y + length * .38f));
    }

    private static void Autumn(Scene s)
    {
        s.Glow(0xFFC980, 526, 106, 157, .46f);
        s.Hills(0x915840, 163, 16, .015f, 2.5f); s.Hills(0x6E4033, 188, 18, .018f, .6f);
        s.Hills(0x4D2E2B, 224, 10, .016f, 1.9f);
        Pine(s, 385, 208, 38, 0x583B36); Pine(s, 407, 209, 49, 0x5D3C35);
        s.Shape(0x4F3129, 1, (652, 233), (671, 223), (687, 224), (700, 233));
        s.Shape(0x4F3129, 1, (671, 224), (674, 157), (688, 157), (687, 224));
        s.Shape(0x4F3129, 1, (674, 159), (657, 86), (665, 83), (688, 159));
        s.Stroke(0x58342A, 1, 8, (674, 163), (653, 126), (622, 92), (586, 75), (568, 52));
        s.Stroke(0x59372B, 1, 5, (642, 111), (649, 77), (671, 48));
        s.Stroke(0x69402D, .86f, 3, (619, 91), (605, 60), (576, 34));
        ReadOnlySpan<uint> leaves = [0xA34E38, 0xCB6D46, 0xE79755, 0xB65C3E, 0xF0AD64];
        uint seed = 93;
        for (var i = 0; i < 44; i++)
        {
            var x = 419 + Next(ref seed) * 295;
            var curve = 20 * MathF.Cos((x - 542) * .015f);
            s.Oval(leaves[i % leaves.Length], x, 20 + curve + Next(ref seed) * 53,
                11 + Next(ref seed) * 26, 5 + Next(ref seed) * 11, .77f, tilt: -.29f);
        }
        for (var i = 0; i < 24; i++)
            s.Oval(leaves[(i + 2) % leaves.Length], 327 + Next(ref seed) * 336, 85 + Next(ref seed) * 127,
                2.7f + Next(ref seed) * 4.5f, 1.1f + Next(ref seed) * 2, .75f, tilt: Next(ref seed) * MathF.Tau);
    }

    private static void Desert(Scene s)
    {
        s.Glow(0xFFC680, 576, 77, 96, .44f);
        s.Dot(0xFFD392, 576, 71, 32);
        s.Hills(0xB6714B, 124, 19, .013f, 2.4f); s.Hills(0x995439, 176, 21, .013f, 3);
        s.Shape(0xB37B5E, 1, (374, 192), (380, 117), (401, 111), (402, 191));
        s.Shape(0xD39B6C, 1, (380, 117), (417, 90), (467, 95), (482, 116), (413, 113));
        s.Shape(0x9C664F, 1, (467, 95), (501, 124), (516, 192), (483, 193), (475, 139));
        s.Rect(0x98604F, 325, 148, 23, 55); s.Rect(0x98604F, 543, 168, 19, 40);
        s.Hills(0x976045, 224, 10, .018f, 1);
    }

    private static void Pine(Scene scene, float x, float y, float size, uint color)
    {
        scene.Shape(color, 1, (x, y-size), (x+size*.22f, y-size*.38f), (x-size*.22f, y-size*.38f));
        scene.Shape(color, 1, (x, y-size*.65f), (x+size*.32f, y), (x-size*.32f, y));
        scene.Rect(color, x-size*.04f, y, size*.08f, size*.12f);
    }

    private static void Snow(Scene s)
    {
        s.Glow(0xDCEBFA, 466, 62, 123, .47f);
        s.Shape(0xB7CFDD, 1, (207, 204), (405, 54), (532, 204));
        s.Shape(0xB7CFDD, 1, (448, 204), (590, 62), (720, 160), (720, 204));
        s.Shape(0xEDF5F9, 1, (355, 93), (405, 54), (443, 99), (404, 85));
        s.Shape(0xEDF5F9, 1, (553, 99), (590, 62), (631, 94), (594, 88));
        s.Hills(0x718F9E, 173, 12, .016f, 2.5f); s.Hills(0x4B6478, 205, 11, .019f, 2.6f);
        ReadOnlySpan<(int X, int Y, int Size)> trees = [(276, 225, 47), (317, 234, 64), (353, 223, 40),
            (544, 226, 53), (574, 232, 69), (617, 228, 47), (683, 235, 68)];
        foreach (var (x, y, size) in trees)
            Pine(s, x, y, size, 0x2C4458);
        s.Speckles(0xEFFFFF, 383, 62, 0, 233, 2, .7f);
    }

    private static void Sunset(Scene s)
    {
        s.Glow(0xFFB17D, 480, 112, 148, .52f);
        s.Dot(0xFFD298, 476, 105, 47);
        s.Rect(0x774D73, 0, 148, 720, 92);
        s.Rect(0xE6A180, 0, 148, 720, 2, .7f);
        for (var y = 156; y < 232; y += 8)
        {
            var spread = 14 + (y - 153) * .68f;
            s.Stroke(0xFFC69B, .58f, 1.7f, (473 - spread, y), (486 + spread, y));
        }
        s.Shape(0x53405B, 1, (550, 240), (572, 183), (623, 154), (681, 137), (720, 143), (720, 240));
        s.Stroke(0x473449, 1, 3, (558, 78), (568, 74), (576, 78), (583, 72), (594, 72));
    }

    private static void Retro(Scene s)
    {
        s.Glow(0xB6CF87, 487, 114, 226, .21f);
        var lcd = s.FixedAspectAt(488);
        lcd.Shape(0x21342B, 1, (314, 42), (334, 23), (642, 23), (661, 44), (661, 197), (642, 216), (335, 216), (314, 197));
        lcd.Shape(0x78966D, 1, (326, 50), (341, 35), (624, 35), (642, 52), (642, 187), (622, 202), (342, 202), (326, 184));
        lcd.Rect(0x405D41, 338, 48, 291, 141); lcd.Rect(0x749654, 347, 57, 273, 123);
        for (var x = 354; x < 619; x += 12) lcd.Stroke(0x203C2E, .39f, 1, (x, 58), (x, 179));
        for (var y = 64; y < 179; y += 8) lcd.Stroke(0x203C2E, .44f, 1, (348, y), (619, y));
        ReadOnlySpan<ushort> pixels = [0x03C0, 0x0C30, 0x1008, 0x2004, 0x2184, 0x4242, 0x7FFE, 0x4242, 0x2184, 0x2004, 0x1008, 0x0C30, 0x03C0];
        for (var y = 0; y < pixels.Length; y++)
            for (var x = 0; x < 16; x++)
                if ((pixels[y] & (1 << x)) != 0) lcd.Rect(0xDBED9C, 437 + x * 6, 79 + y * 6, 6, 6);
        lcd.Stroke(0xC8DB8C, .88f, 2, (367, 83), (367, 71), (383, 71));
        lcd.Stroke(0xC8DB8C, .88f, 2, (603, 154), (603, 166), (587, 166));
        lcd.Rect(0xD6836F, 353, 195, 33, 3); lcd.Rect(0xD5C578, 394, 195, 13, 3);
        for (var y = 69; y < 174; y += 20) lcd.Rect(0xAFCB82, 670, y, 26 + y % 4 * 4, 3, .48f);
    }

    private static void Thunder(Scene s)
    {
        s.Glow(0xAA8DFF, 487, 101, 154, .46f);
        s.CloudDeck(0x3C3954, 33, 22, 1.3f, ceiling: true);
        s.CloudDeck(0x2B2940, 17, 18, 3.8f, ceiling: true);
        s.Hills(0x2B2C46, 216, 11, .016f, 2.5f);
        ReadOnlySpan<(float X, float Y)> bolt = [(532, 42), (483, 88), (495, 92), (461, 131), (477, 128),
            (447, 165), (455, 167), (428, 199)];
        s.Stroke(0xA88AFF, .37f, 6, bolt);
        s.Stroke(0xF1DFFF, .98f, 2.2f, bolt);
        s.Stroke(0xDDCBFF, .75f, 1.35f, (493, 77), (526, 77), (548, 63), (583, 70));
        s.Stroke(0xDDCBFF, .64f, 1.15f, (473, 118), (442, 122), (414, 148), (392, 151), (376, 174));
        s.Stroke(0xDDCBFF, .54f, 1, (449, 161), (421, 177), (412, 192));
        uint seed = 59;
        for (var i = 0; i < 47; i++)
        {
            var x = 180 + Next(ref seed) * 539;
            var y = 54 + Next(ref seed) * 146;
            s.Stroke(0xCDCAFF, .23f, 1, (x, y), (x - 5, y + 11 + Next(ref seed) * 9));
        }
    }

    private static void Volcano(Scene s)
    {
        s.Glow(0xFF7135, 511, 147, 178, .44f);
        s.Shape(0x4B3037, 1, (285, 152), (343, 102), (399, 136), (425, 211), (285, 211));
        s.Shape(0x473035, 1, (357, 151), (448, 97), (525, 153), (525, 211), (357, 211));
        s.Shape(0x472B33, 1, (491, 163), (548, 117), (602, 142), (602, 217), (491, 217));
        s.Shape(0x472B33, 1, (552, 174), (650, 89), (720, 121), (720, 217), (552, 217));
        s.Hills(0x35252D, 172, 18, .017f, 1);
        s.Hills(0x29222B, 208, 23, .015f, 3);
        ReadOnlySpan<(float X, float Y, float Width)> river =
            [(446, 125, 3), (469, 144, 4), (459, 157, 5), (505, 177, 8), (490, 190, 10),
            (573, 212, 15), (559, 228, 19), (612, 240, 26)];
        for (var i = 1; i < river.Length; i++)
        {
            var (x, y, w) = river[i - 1];
            var (nextX, nextY, nextW) = river[i];
            s.Shape(0x8B3E3A, 1, (x - w - 4, y), (x + w + 4, y), (nextX + nextW + 7, nextY), (nextX - nextW - 7, nextY));
            s.Shape(0xEE7551, 1, (x - w, y), (x + w, y), (nextX + nextW, nextY), (nextX - nextW, nextY));
        }
        s.Stroke(0xFFCC88, .88f, 2.6f, (447, 125), (469, 144), (460, 156), (506, 177), (489, 190), (574, 212), (558, 227), (612, 240));
        s.Stroke(0xE97051, .69f, 2.7f, (492, 188), (465, 195), (428, 213), (408, 217));
        s.Stroke(0xBD4B42, .61f, 2, (570, 211), (608, 203), (628, 192), (668, 187));
        s.Speckles(0xFFA264, 677, 33, 39, 193, 1.9f, .62f);
    }

    private static void Crystal(Scene s)
    {
        s.Glow(0xA779FD, 505, 159, 174, .50f);
        s.Hills(0x3B345C, 194, 19, .018f, 5);
        s.Speckles(0xCFC1EF, 250, 32, 18, 175, 1.5f, .53f);
        ReadOnlySpan<(int X, int Y, int Width, int Height, int Tilt)> gems = [(356, 232, 32, 100, -29),
            (410, 237, 49, 138, -7), (479, 230, 46, 155, 31), (523, 229, 33, 109, 35), (570, 233, 29, 86, 27), (657, 235, 24, 73, -16)];
        foreach (var (x, y, w, h, tilt) in gems)
        {
            s.Shape(0x8F6EBE, 1, (x - w / 3, y), (x - w / 2 + tilt, y - h * .71f), (x + tilt, y - h), (x + w / 2 + tilt, y - h * .76f), (x + w / 3, y));
            s.Shape(0xD4BAF3, 1, (x - w / 2 + tilt, y - h * .71f), (x + tilt, y - h), (x + w / 2 + tilt, y - h * .76f), (x + tilt, y - h * .59f));
            s.Shape(0x6552A1, 1, (x + tilt, y - h * .59f), (x + w / 2 + tilt, y - h * .76f), (x + w / 3, y), (x, y));
        }
    }

    private static void Observatory(Scene s)
    {
        s.Glow(0x829DEB, 506, 110, 156, .41f);
        s.Speckles(0xE6E9FF, 66, 54, 8, 174, 1.6f, .67f);
        s.Dot(0x9B95C1, 477, 112, 43);
        s.Oval(0xEFE0FF, 477, 112, 74, 16, .77f, true, -.27f);
        s.Oval(0xC3C6EE, 477, 112, 86, 22, .58f, true, -.27f);
        s.Oval(0xA4A8D4, 477, 112, 116, 59, .38f, true, .32f);
        s.Hills(0x293654, 194, 13, .018f, 1.9f);
        s.Oval(0x182439, 582, 226, 39, 43);
        s.Rect(0x182439, 543, 228, 78, 12);
        s.Stroke(0xA3B8DF, .65f, 2, (563, 201), (570, 186), (589, 181), (605, 188));
    }

    private static void City(Scene s)
    {
        s.Glow(0xFF8DCC, 510, 132, 174, .57f);
        ReadOnlySpan<int> heights = [93, 136, 101, 152, 127, 170, 80, 134, 158, 116, 147];
        for (var i = 0; i < heights.Length; i++)
        {
            var x = 180 + i * 51;
            var y = 240 - heights[i];
            s.Rect(i % 2 == 0 ? 0x3E2D4Du : 0x2D2944u, x, y, 46, heights[i]);
            s.Rect(i % 2 == 0 ? 0xDDA1E0u : 0x8FC7E8u, x, y, 46, 2, .65f);
            for (var row = y + 13; row < 232; row += 12)
                for (var column = 6; column < 42; column += 10)
                    if ((column + row + i) % 5 > 1) s.Rect(i % 3 == 0 ? 0x8CD7EDu : 0xEB9BBCu, x + column, row, 3, 4, .56f);
        }
    }

    private static void Koi(Scene s)
    {
        s.Glow(0xC4E0AA, 491, 104, 198, .34f);
        ReadOnlySpan<(int X, int Y, int Radius)> pads = [(356, 65, 27), (610, 72, 29), (648, 181, 35), (409, 184, 37)];
        foreach (var (x, y, r) in pads)
        {
            s.Oval(0xCEE6CE, x, y, r, r * .50f, .37f, true, -.13f);
            s.Oval(0xCEE6CE, x, y, r * 1.28f, r * .62f, .23f, true, -.13f);
            s.Oval(0x95AE68, x, y, r * .47f, r * .26f, .85f, tilt: -.13f);
            var pad = s.FixedAspectAt(x);
            pad.Shape(0x4F785E, .92f, (x, y), (x + r * .31f, y - r * .31f), (x + r * .49f, y - r * .12f));
            pad.Stroke(0xD1D98A, .5f, 1, (x - r * .36f, y + 1), (x - r * .11f, y - r * .17f));
        }
        KoiFish(449, 106, 28, -.42f, 0xF5C78E, 0xD96951);
        KoiFish(544, 152, 24, .46f, 0xF8DEC5, 0xD58259);
        KoiFish(482, 183, 16, .16f, 0xE7B777, 0xBD6055);
        void KoiFish(float x, float y, float length, float angle, uint body, uint marking)
        {
            var fish = s.FixedAspectAt(x);
            var (sin, cos) = MathF.SinCos(angle);
            var tailX = x - length * .82f * cos; var tailY = y - length * .82f * sin;
            var finX = x + length * .10f * cos; var finY = y + length * .10f * sin;
            fish.Oval(marking, tailX - 7 * cos - 4 * sin, tailY - 7 * sin + 4 * cos, length * .42f, length * .14f, .83f, tilt: angle - .37f);
            fish.Oval(body, tailX - 7 * cos + 3 * sin, tailY - 7 * sin - 3 * cos, length * .38f, length * .14f, .88f, tilt: angle + .31f);
            fish.Oval(body, finX - 7 * sin, finY + 7 * cos, length * .48f, length * .15f, .78f, tilt: angle -.54f);
            fish.Oval(body, finX + 6 * sin, finY - 6 * cos, length * .4f, length * .13f, .73f, tilt: angle + .48f);
            fish.Oval(body, x, y, length, length * .31f, tilt: angle);
            fish.Oval(marking, x - length * .28f * cos, y - length * .28f * sin, length * .27f, length * .25f, .93f, tilt: angle -.18f);
            fish.Oval(marking, x + length * .48f * cos, y + length * .48f * sin, length * .22f, length * .18f, .87f, tilt: angle);
            fish.Dot(0x422C28, x + length * .77f * cos - 2 * sin, y + length * .77f * sin + 2 * cos, 1.4f, .85f);
        }
    }

    private static void Manor(Scene s)
    {
        s.Glow(0xD2AFD2, 457, 137, 156, .38f);
        s.Hills(0x352B42, 192, 13, .016f, 3);
        ReadOnlySpan<(int X, int Y, int Width)> wings = [(394, 104, 45), (460, 77, 65), (548, 105, 47)];
        foreach (var (x, y, w) in wings)
        {
            s.Rect(0x3E3048, x, y, w, 208 - y);
            s.Shape(0x332840, 1, (x - 7, y), (x + w / 2, y - 32), (x + w + 7, y));
            for (var window = x + 10; window < x + w - 9; window += 18)
                for (var offset = 29; offset <= 63; offset += 34)
                {
                    s.Oval(0xD5A28B, window + 4, y + offset, 4, 7, .66f);
                    s.Rect(0xD5A28B, window, y + offset, 8, 12, .66f);
                }
        }
        s.Stroke(0x342A40, 1, 4, (358, 210), (353, 163), (355, 116));
        s.Stroke(0x342A40, 1, 2, (353, 153), (332, 136), (325, 120));
        s.Stroke(0x342A40, 1, 2, (354, 136), (376, 118), (383, 98));
        s.CloudBank(0xCFB7D1, 92, 198, .18f); s.CloudBank(0xCFC0D1, 21, 223, .16f);
    }

    private static void Blossom(Scene s, float x, float y, float size, uint color)
    {
        for (var i = 0; i < 5; i++)
        {
            var angle = i * MathF.Tau / 5;
            var (sin, cos) = MathF.SinCos(angle);
            s.Oval(color, x + cos * size*.74f, y + sin * size*.74f, size, size*.6f, .88f, false, angle);
        }
        s.Dot(0xFFE8B6, x, y, size*.37f);
    }

    private static void Cherry(Scene s)
    {
        s.Glow(0xF7BDCE, 493, 102, 174, .49f);
        s.Hills(0x874F68, 203, 12, .019f, 2.5f, .55f); s.Hills(0x72435A, 226, 11, .014f, 1.5f, .83f);
        s.Shape(0x58384B, 1, (438, 129), (494, 110), (494, 116), (438, 131));
        s.Shape(0x58384B, 1, (494, 110), (555, 77), (558, 87), (494, 116));
        s.Shape(0x523447, 1, (555, 77), (632, 65), (635, 78), (558, 87));
        s.Shape(0x513346, 1, (632, 65), (720, 42), (720, 64), (635, 78));
        s.Stroke(0x5C394E, .97f, 4.5f, (624, 73), (581, 52), (544, 48), (514, 28));
        s.Stroke(0x5C394E, .94f, 3, (551, 82), (534, 106), (528, 134), (510, 155));
        ReadOnlySpan<(int X, int Y)> flowers = [(491, 107), (533, 91), (560, 77), (600, 66), (656, 61), (692, 52),
            (565, 50), (519, 30), (544, 49), (530, 119), (510, 152), (448, 125), (471, 115), (583, 52)];
        foreach (var (x, y) in flowers)
            Blossom(s, x, y, 5.3f + x % 4, x % 3 == 0 ? 0xFFD3E2u : 0xF6A9C5u);
        uint seed = 152;
        for (var i = 0; i < 31; i++)
            s.Oval(0xFFD3E9, 335 + Next(ref seed) * 377, 65 + Next(ref seed) * 144,
                2.1f + Next(ref seed) * 3.4f, 1.3f + Next(ref seed) * 1.1f, .66f, tilt: Next(ref seed) * MathF.Tau);
    }

    private static void Meadow(Scene s)
    {
        s.Glow(0xFCFBB9, 487, 69, 137, .56f);
        s.Hills(0xA2AD70, 122, 15, .012f, 1.4f); s.Hills(0x89965E, 147, 15, .015f, 5);
        s.Hills(0x758654, 171, 13, .019f, 1); s.Hills(0x566C48, 214, 10, .018f, 3.8f);
        s.Shape(0xBEA876, .80f, (395, 240), (431, 207), (459, 207), (447, 240));
        s.Shape(0xBEA876, .80f, (431, 207), (479, 186), (495, 188), (459, 207));
        s.Shape(0xBEA876, .80f, (479, 186), (541, 178), (550, 181), (495, 188));
        s.Shape(0xBEA876, .71f, (541, 178), (581, 159), (584, 160), (550, 181));
        ReadOnlySpan<uint> petals = [0xF5D17A, 0xF7EED1, 0xDFAAC3, 0xD7BADF];
        uint seed = 977;
        for (var i = 0; i < 53; i++)
        {
            var x = 278 + Next(ref seed) * 436;
            var y = 156 + Next(ref seed) * 81;
            if (x > 375 && x < 565 && y > 169 && Math.Abs(x - (768 - y * 1.43f)) < 22) continue;
            var radius = 1.4f + (y - 156) * .028f + Next(ref seed) * 1.7f;
            var height = radius * 2.5f;
            s.Stroke(0x354F3C, .8f, 1.5f, (x - 2, y + height), (x, y));
            s.Dot(petals[i % petals.Length], x, y, radius, .94f);
            if (radius > 3.4f) s.Dot(0xF5E0A1, x, y, radius * .32f);
        }
    }

    private static void Clouds(Scene s)
    {
        s.Glow(0xFFF0C3, 490, 65, 174, .59f);
        s.CloudDeck(0xD3B7BF, 149, 30, .65f);
        s.CloudDeck(0xAFA9C0, 187, 30, 2.2f);
        s.CloudDeck(0xC2B9CF, 212, 26, 4.5f);
        s.CloudDeck(0x8B99B6, 236, 22, .58f);
        var ship = s.FixedAspectAt(494);
        ship.Oval(0x5A6D96, 494, 91, 61, 19);
        ship.Oval(0x879AC0, 489, 84, 48, 12);
        ship.Oval(0xB1BBCE, 486, 77, 28, 4.5f, .68f);
        ship.Shape(0x536582, 1, (545, 90), (571, 76), (562, 91));
        ship.Shape(0x536582, 1, (545, 90), (562, 91), (571, 101));
        ship.Stroke(0x4A5875, .93f, 1.7f, (469, 101), (477, 123));
        ship.Stroke(0x4A5875, .93f, 1.7f, (514, 103), (506, 123));
        ship.Shape(0x4A5875, 1, (467, 123), (519, 123), (508, 134), (478, 134));
        ship.Stroke(0xDBCFB6, .75f, 1.4f, (471, 124), (515, 124));
        for (var i = 0; i < 3; i++) ship.Dot(0xE9D1A8, 482 + i * 10, 128, 1.85f);
        s.Stroke(0xF0DEE1, .53f, 2, (564, 111), (613, 114), (665, 111));
        s.Stroke(0xE9E0E6, .38f, 1.3f, (581, 119), (635, 122), (694, 119));
    }

    private static void Stadium(Scene s)
    {
        s.Glow(0xD3C4B8, 527, 106, 181, .38f);
        s.Hills(0x383B58, 140, 11, .011f, 3.6f);
        s.Hills(0x444760, 153, 10, .012f, 3.6f);
        s.Hills(0x333C53, 173, 8, .013f, 3.8f);
        s.Speckles(0xF2D89E, 51, 61, 142, 179, 1.55f, .57f);
        s.Speckles(0xA4B3D8, 31, 35, 141, 174, 1.3f, .49f);
        s.Shape(0x56716C, 1, (274, 240), (358, 181), (650, 181), (720, 240));
        s.Shape(0x658078, .77f, (360, 240), (412, 181), (466, 181), (444, 240));
        s.Shape(0x658078, .77f, (535, 240), (522, 181), (574, 181), (618, 240));
        s.Stroke(0xE5E0BD, .78f, 2, (324, 239), (379, 191), (634, 191), (690, 239), (324, 239));
        s.Stroke(0xE5E0BD, .73f, 1.6f, (505, 191), (505, 240));
        s.Oval(0xE5E0BD, 505, 214, 36, 16, .73f, true);
        s.Beam(0xE3DCB6, .28f, (369, 51), (391, 51), (490, 213), (283, 213));
        s.Beam(0xEFDDAC, .25f, (611, 49), (633, 49), (718, 214), (525, 214));
        for (var x = 378; x <= 619; x += 241)
        {
            var lights = s.FixedAspectAt(x);
            lights.Glow(0xF6DEA5, x, 47, 42, .30f);
            lights.Stroke(0x35384F, 1, 4, (x, 129), (x, 38));
            lights.Rect(0x34364D, x - 23, 36, 46, 20);
            for (var i = 0; i < 5; i++) lights.Rect(0xFFF1C5, x - 18 + i * 8, 42, 5, 7);
        }
    }
}
