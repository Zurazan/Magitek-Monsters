using System;
using System.Numerics;
using Dalamud.Bindings.ImGui;

namespace MagitekMonsters.Windows;

public sealed partial class MainWindow
{
    private readonly record struct GenderMark(string Key, string Label);

    private static GenderMark? PokemonGenderMark(string? gender) => gender switch
    {
        "M" => new("gender/m", "Male"),
        "F" => new("gender/f", "Female"),
        _ => null
    };

    private static void DrawGenderedPokemonText(string name, string? gender, Vector4 color, bool centered = false)
    {
        var mark = PokemonGenderMark(gender);
        var iconSize = ImGui.GetTextLineHeight();
        var iconSpace = mark is null ? 0 : iconSize + 4 * CompanionScale;
        var available = Math.Max(1, ImGui.GetContentRegionAvail().X);
        var wrap = Math.Max(1, available - iconSpace);
        var textSize = ImGui.CalcTextSize(name, false, wrap);
        var width = Math.Min(wrap, textSize.X) + iconSpace;
        if (centered) ImGui.SetCursorPosX(ImGui.GetCursorPosX() + Math.Max(0, (available - width) / 2));
        var origin = ImGui.GetCursorScreenPos();
        ImGui.Dummy(new Vector2(width, Math.Max(textSize.Y, iconSize)));
        var draw = ImGui.GetWindowDrawList();
        draw.AddText(ImGui.GetFont(), ImGui.GetFontSize(), origin, ImGui.GetColorU32(color), name, wrap);
        if (mark is not { } icon) return;
        var iconPosition = origin + new Vector2(width - iconSize, 0);
        DrawPokemonGenderMark(icon, iconPosition, iconSize);
        if (ImGui.IsItemHovered() && ImGui.IsMouseHoveringRect(iconPosition, iconPosition + new Vector2(iconSize)))
            ImGui.SetTooltip(icon.Label);
    }

    private static void DrawClippedGenderedPokemonText(string name, string? gender, float width, Vector4 color, string suffix = "")
    {
        if (PokemonGenderMark(gender) is not { } mark)
        {
            DrawClippedText(name + suffix, width, color);
            return;
        }

        width = Math.Max(1, width);
        var line = ImGui.GetTextLineHeight();
        var iconSize = Math.Min(width, line);
        var gap = Math.Min(width - iconSize, 3 * CompanionScale);
        var textWidth = width - iconSize - gap;
        var nameWidth = ImGui.CalcTextSize(name).X;
        var suffixWidth = ImGui.CalcTextSize(suffix).X;
        var clippedNameWidth = Math.Min(nameWidth, Math.Max(textWidth / 2, textWidth - suffixWidth));
        var origin = ImGui.GetCursorScreenPos();
        var icon = origin + new Vector2(clippedNameWidth + gap, (line - iconSize) / 2);
        var suffixX = icon.X + iconSize;
        ImGui.Dummy(new Vector2(width, line));
        var draw = ImGui.GetWindowDrawList();
        var tint = ImGui.GetColorU32(color);
        draw.PushClipRect(origin, origin + new Vector2(clippedNameWidth, line), true);
        draw.AddText(origin, tint, name);
        draw.PopClipRect();
        DrawPokemonGenderMark(mark, icon, iconSize);
        if (suffix.Length > 0 && suffixX < origin.X + width)
        {
            draw.PushClipRect(new Vector2(suffixX, origin.Y), origin + new Vector2(width, line), true);
            draw.AddText(new Vector2(suffixX, origin.Y), tint, suffix);
            draw.PopClipRect();
        }
        if ((nameWidth > clippedNameWidth || suffixX + suffixWidth > origin.X + width) && ImGui.IsItemHovered())
            ImGui.SetTooltip(name + suffix);
    }

    private static void DrawPokemonGenderMark(GenderMark mark, Vector2 position, float size) =>
        EmeraldUi.Draw(mark.Key, position, new Vector2(size), preferNative: true);

    private static string GenderFromDetails(string details) =>
        details.Contains(", F", StringComparison.Ordinal) ? "F" : details.Contains(", M", StringComparison.Ordinal) ? "M" : "";
}
