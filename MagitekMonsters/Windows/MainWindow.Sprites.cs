using System;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Textures.TextureWraps;
using MagitekMonsters.Models;
using MagitekMonsters.Services;

namespace MagitekMonsters.Windows;

public sealed partial class MainWindow
{
    private bool SpriteAnimationsEnabled =>
        plugin.Configuration.BattleMoveAnimationsEnabled && Plugin.PluginInterface?.UiBuilder?.ShouldUseReducedMotion != true;

    private (IDalamudTextureWrap Texture, SpriteRegion Region)? GetFrontSprite(string species, bool shiny, string? gender = null) =>
        LoadPortrait(plugin.Assets.PokemonFront(species, shiny, gender));

    private (IDalamudTextureWrap Texture, SpriteRegion Region)? LoadPortrait(string path)
    {
        var texture = path.Length > 0 ? Plugin.TextureProvider.GetFromFile(path).GetWrapOrDefault() : null;
        if (texture is null) return null;
        var region = plugin.Assets.PokemonRegion(path, texture.Width, texture.Height);
        return (texture, region);
    }

    private (IDalamudTextureWrap Texture, SpriteRegion Region, bool Flip)? GetBattleSprite(string species, bool shiny, bool back, string? gender)
    {
        if (back && plugin.Assets.PokemonBack(species, shiny, gender) is { } path)
            return LoadPortrait(path) is { } rear ? (rear.Texture, rear.Region, false) : null;
        return GetFrontSprite(species, shiny, gender) is { } front ? (front.Texture, front.Region, back) : null;
    }

    private void DrawPokemonIcon(string species, bool shiny, Vector2 size, string? gender = null, bool fainted = false)
    {
        DrawPokemonIconAt(species, shiny, ImGui.GetCursorScreenPos(), size, gender, fainted);
        ImGui.Dummy(size);
    }

    private void DrawPokemonIconAt(string species, bool shiny, Vector2 origin, Vector2 size, string? gender = null, bool fainted = false)
    {
        DrawMiniAt(species, shiny, origin, size, gender, fainted);
        DrawAlcremieBadgeAt(species, size, origin + size);
    }

    private void DrawMiniAt(string species, bool shiny, Vector2 pos, Vector2 size, string? gender, bool fainted, uint tint = uint.MaxValue)
    {
        if (size.X <= 0 || size.Y <= 0) return;
        var motion = !fainted && SpriteAnimationsEnabled
            ? BattleSpriteMotion.Miniature(ImGui.GetTime(), species, ImGui.IsMouseHoveringRect(pos, pos + size))
            : default;
        var hop = MathF.Round(Math.Min(size.X, size.Y) / 22);
        pos += new Vector2(hop / 2, hop - MathF.Round(hop * motion.Lift));
        size -= new Vector2(hop);
        if (!shiny && EmeraldAtlas.MiniatureRegion(species, gender == "F", motion.SecondPose, out var region)
            && EmeraldUi.Draw(region, pos, size, tint)) return;

        // Emerald's menu icons have no shiny palettes.
        if (GetFrontSprite(species, shiny, gender) is { } sprite)
            DrawFittedSpriteAt(sprite.Texture, sprite.Region, pos + size / 16, size * .875f, tint);
    }

    private void DrawPokemonImage(string species, bool shiny, Vector2 size, string? gender = null)
    {
        DrawPokemonImageAt(species, shiny, ImGui.GetCursorScreenPos(), size, gender);
        ImGui.Dummy(size);
    }

    private void DrawPokemonImageAt(string species, bool shiny, Vector2 origin, Vector2 size, string? gender = null)
    {
        if (GetFrontSprite(species, shiny, gender) is { } sprite)
            DrawFittedSpriteAt(sprite.Texture, sprite.Region, origin, size);
        DrawAlcremieBadgeAt(species, size, origin + size);
    }

    private void DrawStoragePortraitAt(PokemonDto pokemon, Vector2 origin, Vector2 size) =>
        DrawPokemonImageAt(pokemon.Appearance, pokemon.Shiny, origin, size, pokemon.Gender);

    private static void DrawFittedSpriteAt(IDalamudTextureWrap texture, SpriteRegion region, Vector2 origin, Vector2 size, uint tint = uint.MaxValue, bool flip = false)
    {
        var fitted = region.Fit(size);
        var min = origin + (size - fitted) / 2;
        DrawSpriteRegion(texture, region, min, fitted, tint, flip);
    }

    private static void DrawSpriteRegion(IDalamudTextureWrap texture, SpriteRegion region, Vector2 min, Vector2 fitted, uint tint, bool flip)
    {
        var width = texture.Width;
        var height = texture.Height;
        var start = region.UvMin(width, height);
        var end = region.UvMax(width, height);
        // Keep filtering inside the frame. Pixel-aligned 1:1 draws already sample texel centers.
        if (fitted != new Vector2(region.Width, region.Height) || min.X != (int)min.X || min.Y != (int)min.Y)
        {
            var inset = new Vector2(.5f / width, .5f / height);
            start += inset;
            end -= inset;
        }
        if (flip) (start.X, end.X) = (end.X, start.X);
        ImGui.GetWindowDrawList().AddImage(texture.Handle, min, min + fitted, start, end, tint);
    }
}
