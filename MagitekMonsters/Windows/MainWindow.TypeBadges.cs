using System;
using System.Collections.Generic;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using MagitekMonsters.Services;

namespace MagitekMonsters.Windows;

public sealed partial class MainWindow
{
    private bool DrawTypeBadgeAt(string type, Vector2 origin, float width, bool tera = false)
    {
        var size = new Vector2(width, width / 2);
        if (EmeraldAtlas.TypeRegion(type, tera, out var region) && EmeraldUi.Draw(region, origin, size, uint.MaxValue)) return true;
        var path = plugin.Assets.TypeBadge(type, tera);
        if (path.Length == 0 || Plugin.TextureProvider?.GetFromFile(path).GetWrapOrDefault() is not { } texture) return false;
        var start = new Vector2(MathF.Round(origin.X), MathF.Round(origin.Y));
        ImGui.GetWindowDrawList().AddImage(texture.Handle, start, start + size);
        return true;
    }

    private void DrawInlineType(string type, Vector2 start, float available, Vector4 color, bool tera = false)
    {
        if (string.IsNullOrEmpty(type)) return;
        var width = 32 * CompanionScale;
        var offset = (ImGui.GetTextLineHeight() - width / 2) / 2;
        if (available >= width && DrawTypeBadgeAt(type, start + new Vector2(0, offset), width, tera)) return;
        if (ImGui.CalcTextSize(type).X <= available)
            ImGui.GetWindowDrawList().AddText(start, ImGui.GetColorU32(color), type);
    }

    private void DrawTypeBadge(string type, float width, bool tera = false, bool showHint = true)
    {
        if (string.IsNullOrEmpty(type)) return;
        width = Math.Max(1, width);
        if (DrawTypeBadgeAt(type, ImGui.GetCursorScreenPos(), width, tera)) ImGui.Dummy(new Vector2(width, width / 2));
        else DrawClippedText(type, width, TypeColor(type));
        if (showHint && ImGui.IsItemHovered()) ImGui.SetTooltip(tera ? $"Tera type: {type}" : type);
    }

    private float DrawTypeBadges(IReadOnlyList<string> types, float? available = null, bool tera = false, bool showHint = true)
    {
        if (types.Count == 0) return 0;
        var scale = CompanionScale;
        var width = available ?? ImGui.GetContentRegionAvail().X;
        var layout = BattleLayout.Types(width, scale, types.Count);
        for (var index = 0; index < types.Count; index++)
        {
            if (index > 0) ImGui.SameLine(0, Math.Min(5 * scale, width / 4));
            DrawTypeBadge(types[index], layout.BadgeWidth, tera, showHint);
        }
        return layout.Width;
    }

    private void DrawTeraBadge(string type, bool showHint = true)
    {
        if (string.IsNullOrEmpty(type)) return;
        DrawTypeBadge(type, Math.Min(32 * CompanionScale, ImGui.GetContentRegionAvail().X), true, showHint);
    }
}
