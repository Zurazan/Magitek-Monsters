using System;

namespace MagitekMonsters.Windows;

internal static partial class TrainerCardArtwork
{
    private const float AwardSymbolX = 526;
    private const float AwardSymbolY = 132;

    private static void EventHorizon(Scene scene)
    {
        scene.Glow(0x8963AC, 558, 67, 315, .34f);
        scene.Speckles(0xC5BEF6, 412, 84, 8, 226, 1.8f, .50f);
        scene.Ridge(0x252137, (0, 240), (239, 240), (307, 218), (409, 196), (511, 187), (609, 191), (720, 210));
        scene.Stroke(0xAAA0EC, .40f, 1.9f, (239, 240), (307, 218), (409, 196), (511, 187), (609, 191), (720, 210));
        Star(318, 44);
        Star(596, 51);
        Star(658, 34);
        Star(698, 108);

        var console = DrawAwardConsole(scene, 0x121328, 0xC1ABFF, 0xD5C4FF, 0x9CE7ED);
        const float holeX = AwardSymbolX;
        const float holeY = AwardSymbolY;
        console.Glow(0xCD79AA, holeX, holeY, 72, .36f);
        console.Oval(0x9D64AE, holeX, holeY, 106, 20, .58f, true, -.16f);
        console.Oval(0xF5A77D, holeX, holeY, 90, 12, .74f, true, -.16f);
        Bend(0xD7899F, 42, 44, MathF.PI, MathF.Tau, .61f, 10);
        Bend(0xFFD18B, 39, 43, MathF.PI, MathF.Tau, 1, 4);
        Bend(0xFFF0BD, 37, 41, 3.7f, 5.86f, .92f, 1.4f);
        console.Oval(0x080711, holeX, holeY - 1, 34, 39);
        Bend(0x956696, 35, 38, .1f, 3.04f, .58f, 2);
        Bend(0xBD78A5, 107, 17, 0, MathF.PI, .61f, 8);
        Bend(0xDF958D, 102, 14, .03f, 3.11f, .75f, 5);
        Bend(0xFFE2AC, 97, 11, .13f, 3.02f, .96f, 3);
        Bend(0xFFF4C8, 94, 10, .71f, 2.22f, 1, 1.4f);
        Bend(0xA981CB, 110, 22, .45f, 3.04f, .70f, 1.3f);

        void Bend(uint color, float rx, float ry, float from, float to, float alpha, float width) =>
            console.EllipseArc(color, holeX, holeY, rx, ry, from, to, alpha, width, -.16f);
        void Star(float x, float y) => scene.Shape(0xDED6FF, .72f, (x, y - 5), (x + 3, y), (x, y + 5), (x - 3, y));
    }

    private static Scene DrawAwardConsole(Scene scene, uint screen, uint edge, uint prompt, uint signal)
    {
        var console = scene.FixedAspectAt(468, 4.6f);
        console.Stroke(edge, .38f, 1.5f, (222, 52), (246, 52), (270, 27), (652, 27), (689, 59), (689, 184), (660, 209), (266, 209), (230, 178));
        ReadOnlySpan<(float, float)> frame = [(268, 38), (648, 38), (676, 66), (676, 179), (654, 196), (270, 196), (242, 171), (242, 65)];
        console.Shape(screen, 1, frame);
        console.Stroke(edge, .82f, 2, frame);
        console.Stroke(edge, .82f, 2, frame[^1], frame[0]);
        console.Stroke(edge, .38f, 1.4f, (242, 75), (675, 75));
        console.Dot(edge, 271, 57, 2.8f);
        console.Dot(prompt, 286, 57, 2.8f);
        console.Dot(signal, 301, 57, 2.8f);
        console.Stroke(edge, .68f, 1.7f, (620, 57), (650, 57));
        console.Stroke(prompt, 1, 3.2f, (276, 103), (290, 115), (276, 127));
        console.Stroke(signal, 1, 2.5f, (302, 127), (320, 127));
        console.Stroke(edge, .49f, 2, (276, 147), (346, 147));
        console.Stroke(edge, .49f, 2, (276, 158), (323, 158));
        console.Stroke(edge, .49f, 2, (276, 169), (335, 169));
        console.Stroke(edge, .38f, 1.5f, (388, 95), (388, 175));
        console.Stroke(edge, .48f, 1.5f, (676, 157), (700, 157), (719, 138));
        console.Stroke(edge, .40f, 1.65f, (420, 163), (447, 163), (467, 178), (501, 178));
        console.Stroke(edge, .40f, 1.65f, (578, 93), (592, 93), (611, 86), (637, 86));
        console.Dot(prompt, 421, 163, 2.2f, .8f);
        console.Dot(prompt, 638, 86, 2.2f, .8f);
        return console;
    }

    private static void Daybreak(Scene scene)
    {
        scene.Glow(0xFFD38A, 505, 183, 350, 155, .63f);
        scene.Cloud(0xF6DDD6, 327, 60, 1, .34f);
        scene.Cloud(0xFFE4BD, 654, 70, .83f, .64f);
        scene.Cloud(0xF6D4B2, 607, 174, 1.22f, .54f);
        scene.Cloud(0xF5CAAC, 482, 207, .91f, .58f);
        scene.Cloud(0xD7AFB2, 295, 175, 1.15f, .48f);
        var console = DrawAwardConsole(scene, 0x423436, 0xFFE1AD, 0xFFD79A, 0xFFAD79);
        console.Glow(0xFFBB6D, AwardSymbolX, AwardSymbolY, 55, 54, .34f);
        for (var i = 0; i < 12; i++)
        {
            var (sin, cos) = MathF.SinCos(i * MathF.Tau / 12);
            var outer = i % 3 == 0 ? 53 : 47;
            console.Stroke(0xFFD393, .81f, 2, (AwardSymbolX + 41 * cos, AwardSymbolY + 41 * sin),
                (AwardSymbolX + outer * cos, AwardSymbolY + outer * sin));
        }
        console.Disc(0xFFF3BB, 0xF5BA72, AwardSymbolX, AwardSymbolY, 35);
        console.Cloud(0xFFDEAE, 584, 157, .30f, .54f);
        console.Cloud(0xEFBC98, 467, 145, .23f, .51f);
    }

    private static void Moonrise(Scene scene)
    {
        scene.Glow(0x52699E, 533, 84, 280, 180, .55f);
        scene.Speckles(0xC7E3FF, 4114, 49, 9, 165, 1.6f, .48f);
        scene.Cloud(0x172D4B, 350, 178, 1.15f, .87f);
        scene.Cloud(0x263953, 531, 202, 1.36f, .62f);
        scene.Cloud(0x597193, 674, 154, .86f, .40f);

        var console = DrawAwardConsole(scene, 0x15223C, 0xA6C8EF, 0xC2DFFF, 0xA0C8FF);
        const float x = AwardSymbolX;
        const float y = AwardSymbolY;
        console.Glow(0x94B9ED, x, y, 80, 56, .28f);
        console.Dot(0xC6DDFA, x, y, 41, .50f);
        console.Disc(0xF0F5FF, 0xA8BED9, x, y, 39.5f);
        console.Shape(0x7287A8, .50f, (x-34,y-12), (x-22,y-29), (x-10,y-26), (x-6,y-16), (x-11,y-1), (x-27,y+4), (x-34,y-1));
        console.Oval(0x7287A8, x - 16, y + 1, 13, 8, .39f, tilt: -.4f);
        console.Shape(0x768DAC, .54f, (x-7,y-14), (x+3,y-28), (x+16,y-26), (x+23,y-13), (x+13,y+1), (x+1,y+4));
        console.Oval(0x8798B3, x + 24, y - 20, 7, 5, .47f, tilt: .18f);
        console.Oval(0x8092AD, x + 18, y + 15, 14, 8, .54f, tilt: .28f);
        console.Oval(0x9DAEC5, x - 12, y + 21, 12, 6, .61f, tilt: -.05f);
        ReadOnlySpan<(float X, float Y, float Radius)> craters = [(-24,-17,4.1f), (12,-9,2.7f), (22,20,4.4f),
            (-4,27,5), (-18,20,3.8f), (23,-25,3), (-26,5,3), (12,25,2.7f)];
        foreach (var (dx, dy, radius) in craters)
        {
            console.Oval(0xEFF5FF, x + dx + 1, y + dy + 1, radius, radius * .75f, .60f);
            console.Oval(0x7389A6, x + dx, y + dy, radius * .80f, radius * .57f, .61f);
        }
        uint seed = 49;
        for (var i = 0; i < 25; i++)
        {
            var angle = Next(ref seed) * MathF.Tau;
            var r = MathF.Sqrt(Next(ref seed)) * 37;
            var (sin, cos) = MathF.SinCos(angle);
            console.Dot(i % 2 == 0 ? 0xF3F6FFu : 0x697F9Fu, x + cos * r, y + sin * r, .7f + Next(ref seed) * 1.15f, .59f);
        }
        console.Shape(0xC9E6FF, .82f, (578, 113), (582, 120), (578, 127), (574, 120));
        console.Shape(0xC9E6FF, .73f, (468, 102), (471, 107), (468, 112), (465, 107));
        console.Dot(0xC9E6FF, 565, 166, 2.1f, .75f);
        console.Dot(0xC9E6FF, 476, 161, 1.7f, .66f);
    }
}
