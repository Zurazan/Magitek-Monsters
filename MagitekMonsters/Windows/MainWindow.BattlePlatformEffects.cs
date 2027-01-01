using System;
using System.Collections.Generic;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Textures.TextureWraps;
using MagitekMonsters.Models;
using MagitekMonsters.Services;

namespace MagitekMonsters.Windows;

public sealed partial class MainWindow
{
    private readonly record struct PlatformEdge(Vector2 Center, float Radius, float Depth)
    {
        public Vector2 At(float across, float depth) => Center + new Vector2(Radius * across, Depth * depth);
    }

    private static readonly Vector2[] SpikePositions = [new(-.62f, .29f), new(.54f, .37f), new(.91f, .25f)];
    private static readonly Vector2[] ToxicSpikePositions = [new(.78f, .11f), new(-.88f, .14f)];

    private void DrawBattlePlatformEffects(BattleHazardsDto? hazards, float left, Vector2 size,
        float playerEdge, float foeEdge, float depth, float screenTop, bool doubles)
    {
        var conditions = battleMoveEffects?.Conditions;
        var playerScreens = conditions?.Screens(ours: true) ?? BattleScreens.None;
        var foeScreens = conditions?.Screens(ours: false) ?? BattleScreens.None;
        if (hazards?.Player is not { Count: > 0 } && hazards?.Opponent is not { Count: > 0 }
            && (playerScreens | foeScreens) == BattleScreens.None) return;
        if (depth <= 0 || EmeraldUi.Texture is not { } texture) return;

        var scale = CompanionScale;
        var radius = size.X * (doubles ? .222f : .199f);
        var marker = Math.Min(38 * scale, Math.Min(size.X * .044f, size.Y * .083f));
        var screenSize = new Vector2(Math.Min(62 * scale, size.X * .084f), Math.Min(122 * scale, size.Y * .26f));
        var player = new PlatformEdge(new(left + size.X * .25f, playerEdge - depth * .49f), radius, depth);
        var foe = new PlatformEdge(new(left + size.X * .75f, foeEdge), radius, depth);
        DrawPlatformScreens(texture, player, playerScreens, screenSize, screenTop, ours: true);
        DrawPlatformScreens(texture, foe, foeScreens, screenSize * .85f, screenTop, ours: false);
        DrawPlatformHazards(texture, player, hazards?.Player, marker);
        DrawPlatformHazards(texture, foe, hazards?.Opponent, marker * .82f);
    }

    private static void DrawPlatformHazards(IDalamudTextureWrap texture, PlatformEdge edge,
        IReadOnlyList<BattleHazardDto>? hazards, float size)
    {
        if (hazards is not { Count: > 0 } || size < 2) return;
        // Keep the web flat beneath the upright hazards.
        foreach (var hazard in hazards)
            if (hazard.Id == "stickyweb") DrawPlatformHazard(texture, "hazard/stickyweb", edge.At(.03f, .32f),
                new(edge.Radius * .82f, edge.Depth * .43f), 0xcfffffff);

        foreach (var hazard in hazards)
        {
            switch (hazard.Id)
            {
                case "stealthrock":
                    DrawPlatformHazard(texture, "hazard/stealthrock", edge.At(-.92f, -.06f), new(size * .86f));
                    DrawPlatformHazard(texture, "hazard/stealthrock", edge.At(.75f, -.13f), new(size * .71f));
                    break;
                case "spikes":
                    for (var layer = 0; layer < Math.Min(hazard.Layers, SpikePositions.Length); layer++)
                    {
                        var spot = SpikePositions[layer];
                        DrawPlatformHazard(texture, "hazard/spikes", edge.At(spot.X, spot.Y), new(size));
                    }
                    break;
                case "toxicspikes":
                    for (var layer = 0; layer < Math.Min(hazard.Layers, ToxicSpikePositions.Length); layer++)
                    {
                        var spot = ToxicSpikePositions[layer];
                        DrawPlatformHazard(texture, "hazard/toxicspikes", edge.At(spot.X, spot.Y), new(size));
                    }
                    break;
                case "gmaxsteelsurge":
                    DrawPlatformHazard(texture, "hazard/gmaxsteelsurge", edge.At(-.32f, .25f), new(size * .53f, size * .82f));
                    break;
            }
        }
    }

    private static void DrawPlatformHazard(IDalamudTextureWrap texture, string key, Vector2 center, Vector2 size,
        uint tint = uint.MaxValue)
    {
        if (EmeraldAtlas.Region(key, 0, out var region))
            DrawSpriteRegion(texture, region, center - size / 2, size, tint, false);
    }

    private static void DrawPlatformScreens(IDalamudTextureWrap texture, PlatformEdge edge,
        BattleScreens screens, Vector2 size, float top, bool ours)
    {
        if ((screens & BattleScreens.Reflect) != 0)
            DrawPlatformScreen(texture, "screen/reflect", edge.At(-.82f, -.08f), size, top, 1, 0xaaffffff);
        if ((screens & BattleScreens.LightScreen) != 0)
            DrawPlatformScreen(texture, "screen/lightscreen", edge.At(.82f, -.08f), size, top, -1, 0xaaffffff);
        if ((screens & BattleScreens.AuroraVeil) == 0) return;

        var reflect = (screens & BattleScreens.Reflect) != 0;
        var light = (screens & BattleScreens.LightScreen) != 0;
        var side = light && !reflect ? -1 : reflect && !light ? 1 : ours ? 1 : -1;
        var stacked = light && reflect;
        DrawPlatformScreen(texture, "screen/lightscreen", edge.At(side * (stacked ? .98f : .82f), stacked ? .04f : -.08f),
            size * (stacked ? .83f : 1.12f), top, -side, 0x8fe7ffff, veil: true);
    }

    private static void DrawPlatformScreen(IDalamudTextureWrap texture, string key, Vector2 foot,
        Vector2 size, float top, int lean, uint tint, bool veil = false)
    {
        size.Y = Math.Min(size.Y, foot.Y - top);
        if (size.X < 3 || size.Y < 9 * CompanionScale || !EmeraldAtlas.Region(key, 0, out var region)) return;
        var draw = ImGui.GetWindowDrawList();
        var tilt = size.X * .14f;
        var floorLeft = foot - new Vector2(size.X * .5f, 0);
        var floorRight = foot + new Vector2(size.X * .5f, tilt);
        var up = new Vector2(lean * tilt, -size.Y);
        var topLeft = floorLeft + up;
        var topRight = floorRight + up;
        var inset = new Vector2(.5f / texture.Width, .5f / texture.Height);
        var uv0 = region.UvMin(texture.Width, texture.Height) + inset;
        var uv1 = region.UvMax(texture.Width, texture.Height) - inset;
        draw.AddImageQuad(texture.Handle, topLeft, topRight, floorRight, floorLeft, uv0,
            new(uv1.X, uv0.Y), uv1, new(uv0.X, uv1.Y), tint);
        if (veil)
            draw.AddQuadFilled(Vector2.Lerp(topLeft, floorLeft, .52f), Vector2.Lerp(topRight, floorRight, .26f),
                floorRight, floorLeft, 0x4fe46dc5);
        draw.AddLine(topLeft, topRight, veil ? 0xb4e4ffb9 : key == "screen/reflect" ? 0xb482dbff : 0xb4ffc891);
    }
}
