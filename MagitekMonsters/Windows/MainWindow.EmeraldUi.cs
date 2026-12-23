using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Textures.TextureWraps;
using MagitekMonsters.Models;
using MagitekMonsters.Services;

namespace MagitekMonsters.Windows;

public sealed partial class MainWindow
{
    private static class EmeraldUi
    {
        public static IDalamudTextureWrap? Texture => Plugin.TextureProvider?.GetFromManifestResource(
            typeof(MainWindow).Assembly, EmeraldAtlas.TextureName)?.GetWrapOrDefault();

        public static bool Draw(string key, Vector2 origin, Vector2 size, float progress = 0, uint tint = uint.MaxValue, bool preferNative = false)
        {
            return size.X > 0 && size.Y > 0 && EmeraldAtlas.Region(key, progress, out var region)
                && Draw(region, origin, size, tint, preferNative);
        }

        public static bool Draw(SpriteRegion region, Vector2 origin, Vector2 size, uint tint, bool preferNative = false)
        {
            if (Texture is not { } texture) return false;
            Draw(texture, region, origin, size, tint, preferNative);
            return true;
        }

        public static void Draw(IDalamudTextureWrap texture, SpriteRegion region, Vector2 origin, Vector2 size, uint tint, bool preferNative)
        {
            var fitted = region.Fit(size);
            if (preferNative && region.Width <= size.X && region.Height <= size.Y + 1 && fitted.Y < region.Height * 1.25f)
                fitted = new(region.Width, region.Height);
            var position = origin + (size - fitted) / 2;
            DrawSpriteRegion(texture, region, new(MathF.Round(position.X), MathF.Round(position.Y)), fitted, tint, false);
        }
    }

    private static readonly HashSet<string> BattleMegaForms = SpeciesDisplayCatalog.MegaEvolutions
        .Select(route => route.Species).ToHashSet(StringComparer.OrdinalIgnoreCase);

    private static string? BattleFormIcon(string species) => species switch
    {
        "Kyogre-Primal" => "form/kyogre",
        "Groudon-Primal" => "form/groudon",
        _ => BattleMegaForms.Contains(species) ? "form/mega" : null
    };

    private static float DrawBattleFormIcon(string? icon, Vector2 pos, float available)
    {
        if (icon is null) return 0;
        var line = ImGui.GetTextLineHeight();
        if (available < line * 3 || !EmeraldUi.Draw(icon, pos, new(line), preferNative: true)) return 0;
        return line + 3 * CompanionScale;
    }

    private static bool DrawAilment(string status, Vector2 pos, float width)
    {
        if (status.Length == 0 || width < 21 * CompanionScale) return false;
        var (icon, label) = status.ToLowerInvariant() switch
        {
            "psn" => ("status/psn", "Poisoned"),
            "tox" => ("status/psn", "Badly poisoned"),
            "brn" => ("status/brn", "Burned"),
            "par" => ("status/par", "Paralyzed"),
            "slp" => ("status/slp", "Asleep"),
            "frz" => ("status/frz", "Frozen"),
            "frb" => ("status/frb", "Frostbite"),
            "fnt" => ("status/fnt", "Fainted"),
            _ => (null, null)
        };
        var size = new Vector2(width, ImGui.GetTextLineHeight());
        if (icon is null || !EmeraldUi.Draw(icon, pos, size)) return false;
        if (ImGui.IsWindowHovered() && ImGui.IsMouseHoveringRect(pos, pos + size))
            ImGui.SetTooltip(label!);
        return true;
    }

    private static bool DrawCategory(string? category, Vector2 start)
    {
        if (string.IsNullOrEmpty(category)) return false;
        var side = 16 * CompanionScale;
        return EmeraldUi.Draw("category/" + category, start + new Vector2(0, (ImGui.GetTextLineHeight() - side) / 2), new(side));
    }

    private static void DrawHeldMark(string? item, Vector2 origin, Vector2 area)
    {
        if (string.IsNullOrEmpty(item)) return;
        var side = Math.Min(16 * CompanionScale, Math.Min(area.X, area.Y) * .32f);
        if (side >= 8) EmeraldUi.Draw("held", origin + new Vector2(area.X - side, area.Y - side), new(side));
    }

    private List<(string Id, string Label)>? modifierOptions;
    private List<(string Id, string Label)> ModifierOptions()
    {
        var options = modifierOptions ??= new(5);
        options.Clear();
        return options;
    }

    private List<(string Id, string Label)> BattleModifiers(BattleActiveDto? active, bool allowMax)
    {
        var options = ModifierOptions();
        if (active is null) return options;
        if (active.CanMegaEvo) options.Add(("mega", "Mega Evolve"));
        if (active.CanUltraBurst) options.Add(("ultra", "Ultra Burst"));
        if (!string.IsNullOrWhiteSpace(active.CanTerastallize)) options.Add(("terastallize", $"Terastallize: {active.CanTerastallize}"));
        if (active.CanZMove?.Exists(move => move is not null) == true) options.Add(("zmove", "Use Z-Move"));
        if (allowMax && active.CanDynamax)
            options.Add(("dynamax", active.MaxMoves?.Gigantamax is { Length: > 0 } ? "Gigantamax" : "Dynamax"));
        return options;
    }

    private static string DrawModifierButtons(List<(string Id, string Label)> options, string selected, float width, string title = "")
    {
        if (options.Count == 0)
        {
            DrawClippedText(title, width, Vector4.One);
            return "";
        }

        static string ShortLabel(string id) => id switch
        {
            "mega" => "Mega", "ultra" => "Ultra", "terastallize" => "Tera", "zmove" => "Z-Move", _ => "Max"
        };

        var style = ImGui.GetStyle();
        var padding = style.FramePadding;
        var gap = Math.Min(style.ItemSpacing.X, width / (options.Count * 5));
        var icon = ImGui.GetFrameHeight() * 1.2f;
        var space = Math.Max(1, width - gap * (options.Count - 1));
        var full = 0f;
        var compact = 0f;
        var available = false;
        foreach (var (id, label) in options)
        {
            full += ImGui.CalcTextSize(label).X + 2 * padding.X;
            compact += ImGui.CalcTextSize(ShortLabel(id)).X + 2 * padding.X;
            available |= id == selected;
        }
        if (!available) selected = "";

        var shorten = full > space;
        var onlyIcons = shorten && compact > space;
        var textWidth = shorten ? compact : full;
        var withIcons = onlyIcons || textWidth + icon * options.Count <= space;
        var required = onlyIcons ? space : textWidth + (withIcons ? icon * options.Count : 0);
        var titleWidth = space - required - style.ItemSpacing.X;
        if (title.Length > 0 && titleWidth >= ImGui.CalcTextSize(title).X)
        {
            DrawClippedText(title, titleWidth, Vector4.One);
            ImGui.SameLine();
        }

        for (var i = 0; i < options.Count; i++)
        {
            if (i > 0) ImGui.SameLine(0, gap);
            var (id, label) = options[i];
            var text = shorten ? ShortLabel(id) : label;
            var size = onlyIcons ? space / options.Count : ImGui.CalcTextSize(text).X + padding.X * 2 + (withIcons ? icon : 0);
            var active = selected == id;
            var color = active ? PokemonYellow : CompanionAccent;
            PushAccentButtonStyle(color);
            if (active) ImGui.PushStyleColor(ImGuiCol.Button, Vector4.Lerp(CompanionSurface, PokemonYellow, .32f));
            ImGui.PushID(id);
            var clicked = ImGui.Button("##Modifier", new Vector2(size, 0));
            ImGui.PopID();
            ImGui.PopStyleColor(active ? 6 : 5);
            ImGui.PopStyleVar();

            var pos = ImGui.GetItemRectMin();
            var artWidth = onlyIcons ? size : icon;
            var inset = CompanionScale;
            var drawn = withIcons && EmeraldUi.Draw("modifier/" + id + (active ? "1" : "0"),
                pos + new Vector2(inset), new(artWidth - 2 * inset, ImGui.GetFrameHeight() - 2 * inset), preferNative: true);
            if (!onlyIcons || !drawn)
            {
                if (onlyIcons && ImGui.CalcTextSize(text).X > size) text = text[..1];
                var offset = drawn ? icon : 0;
                var left = offset + Math.Max(0, (size - offset - ImGui.CalcTextSize(text).X) / 2);
                RaidText(pos + new Vector2(left, padding.Y), size - left, text, color);
            }
            if (ImGui.IsItemHovered())
                ImGui.SetTooltip(active ? $"{label} selected. Click again to cancel." : $"Select {label}, then choose a move.");
            if (clicked) selected = active ? "" : id;
        }
        return selected;
    }
}
