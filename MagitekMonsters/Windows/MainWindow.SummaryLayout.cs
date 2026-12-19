using System;
using System.Collections.Generic;
using System.Numerics;
using Dalamud.Bindings.ImGui;

namespace MagitekMonsters.Windows;

public sealed partial class MainWindow
{
    private static unsafe string SummaryGlyph(char glyph, string fallback) =>
        ImGui.GetFont().FindGlyphNoFallback(glyph) != null ? glyph.ToString() : fallback;

    private static string SummaryArrow => SummaryGlyph('→', "to");

    private static int SummarySegments(string id, IReadOnlyList<string> labels, int active, int count = 0)
    {
        if (count == 0) count = labels.Count;
        var available = ImGui.GetContentRegionAvail().X;
        var gap = ImGui.GetStyle().ItemSpacing.X;
        var min = 0f;
        for (var i = 0; i < count; i++) min = Math.Max(min, ImGui.CalcTextSize(labels[i]).X);
        var columns = Math.Clamp((int)((available + gap) / (min + 14 * CompanionScale + gap)), 1, count);
        if (columns < count) columns = (count + 1) / 2 <= columns ? (count + 1) / 2 : columns;
        var width = Math.Max(1, MathF.Floor((available - (columns - 1) * gap) / columns));
        var clicked = -1;
        ImGui.PushID(id);
        for (var i = 0; i < count; i++)
        {
            if (i % columns != 0) ImGui.SameLine();
            if (DrawCompanionSegment(labels[i], i == active, width)) clicked = i;
            if (i != active) continue;
            var max = ImGui.GetItemRectMax();
            ImGui.GetWindowDrawList().AddRectFilled(new Vector2(ImGui.GetItemRectMin().X, max.Y - 2 * CompanionScale),
                max, ImGui.GetColorU32(CompanionAccent));
        }
        ImGui.PopID();
        return clicked;
    }

    private static bool StackSummaryColumns => ImGui.GetContentRegionAvail().X < 574 * CompanionScale;

    private static void SummaryColumns(string id, Action left, Action<float> right, float ratio = 1.55f)
    {
        var scale = CompanionScale;
        if (StackSummaryColumns)
        {
            left();
            ImGui.Separator();
            right(0);
            return;
        }
        ImGui.PushStyleVar(ImGuiStyleVar.CellPadding, new Vector2(6, 3) * scale);
        if (ImGui.BeginTable(id, 2, ImGuiTableFlags.SizingStretchProp | ImGuiTableFlags.BordersInnerV))
        {
            ImGui.TableSetupColumn("Choices", ImGuiTableColumnFlags.WidthStretch, ratio);
            ImGui.TableSetupColumn("Details", ImGuiTableColumnFlags.WidthStretch, 1);
            ImGui.TableNextColumn();
            left();
            var bottom = ImGui.GetCursorPosY() - ImGui.GetStyle().ItemSpacing.Y;
            ImGui.TableNextColumn();
            if (ratio > 1) ImGui.TableSetBgColor(ImGuiTableBgTarget.CellBg, ImGui.GetColorU32(CompanionSurface));
            ImGui.PushID("Inspector");
            right(bottom);
            ImGui.PopID();
            ImGui.EndTable();
        }
        ImGui.PopStyleVar();
    }

    private static int SummaryPager(int page, int total, int size)
    {
        var last = (total - 1) / size;
        if (last == 0) return 0;
        var w = ImGui.GetFrameHeight();
        var gap = ImGui.GetStyle().ItemSpacing.X;
        var room = ImGui.GetContentRegionAvail().X - 2 * (w + gap);
        ImGui.AlignTextToFramePadding();
        DrawClippedText($"{page * size + 1} - {Math.Min(total, (page + 1) * size)} of {total}", room, CompanionMuted);
        ImGui.SameLine();
        ImGui.BeginDisabled(page == 0);
        if (ImGui.ArrowButton("##Previous", ImGuiDir.Left)) page--;
        ImGui.EndDisabled();
        ImGui.SameLine();
        ImGui.BeginDisabled(page == last);
        if (ImGui.ArrowButton("##Next", ImGuiDir.Right)) page++;
        ImGui.EndDisabled();
        return page;
    }

    private bool SummaryTile(string label, string detail, string? item = null, string? type = null, string? trailing = null,
        bool selected = false, string? tooltip = null, float height = 50, bool tera = false, string? category = null)
    {
        var scale = CompanionScale;
        var line = ImGui.GetTextLineHeight();
        var size = new Vector2(Math.Max(1, ImGui.GetContentRegionAvail().X), Math.Max(height * scale, line * 2 + 14 * scale));
        var pos = ImGui.GetCursorScreenPos();
        var clicked = ImGui.InvisibleButton(label, size);
        var hover = ImGui.IsItemHovered();
        var after = ImGui.GetCursorScreenPos();
        var draw = ImGui.GetWindowDrawList();
        if (hover) ImGui.SetMouseCursor(ImGuiMouseCursor.Hand);
        draw.AddRectFilled(pos, pos + size, ImGui.GetColorU32(selected || hover ? new Vector4(.16f, .21f, .29f, 1) : CompanionSurface), 4 * scale);
        draw.AddRect(pos, pos + size, ImGui.GetColorU32(selected || hover ? CompanionAccent : new Vector4(.23f, .24f, .28f, 1)), 4 * scale);
        var x = pos.X + 8 * scale;
        if (!string.IsNullOrEmpty(item) && size.X > 120 * scale)
        {
            var art = 31 * scale;
            ImGui.SetCursorScreenPos(new Vector2(x, pos.Y + (size.Y - art) / 2));
            DrawItemImage(item, new Vector2(art));
            x += art + 5 * scale;
        }
        var y = pos.Y + (size.Y - line * 2 - 3 * scale) / 2;
        var room = Math.Max(1, pos.X + size.X - 8 * scale - x);
        var suffix = string.IsNullOrEmpty(trailing) ? 0 : ImGui.CalcTextSize(trailing).X;
        if (suffix > 0 && suffix < room - 35 * scale)
            draw.AddText(new Vector2(x + room - suffix, y), ImGui.GetColorU32(CompanionMuted), trailing!);
        else suffix = 0;
        var textWidth = Math.Max(1, room - suffix - 5 * scale);
        ImGui.SetCursorScreenPos(new Vector2(x, y));
        DrawClippedText(label, textWidth, selected ? CompanionAccent : ImGui.GetStyle().Colors[(int)ImGuiCol.Text]);
        var second = new Vector2(x, y + line + 3 * scale);
        if (!string.IsNullOrWhiteSpace(type) && room >= (tera ? 96 : 120) * scale)
        {
            ImGui.SetCursorScreenPos(second);
            DrawTypeBadge(type, 32 * scale, tera);
            second.X += 38 * scale;
            room -= 38 * scale;
        }
        if (room >= 104 * scale && DrawCategory(category, second))
        {
            second.X += 20 * scale;
            room -= 20 * scale;
        }
        ImGui.SetCursorScreenPos(second);
        DrawClippedText(detail, room, CompanionMuted);
        ImGui.SetCursorScreenPos(after);
        if (hover && (tooltip is not null || ImGui.CalcTextSize(label).X > textWidth || ImGui.CalcTextSize(detail).X > room))
        {
            ImGui.BeginTooltip();
            ImGui.PushTextWrapPos(340 * scale);
            ImGui.TextUnformatted(label);
            ImGui.TextUnformatted(tooltip ?? detail);
            ImGui.PopTextWrapPos();
            ImGui.EndTooltip();
        }
        return clicked;
    }

    private void SummaryItemHeading(string itemId, string name, string? quantity = null)
    {
        if (itemId.Length > 0)
        {
            DrawItemImage(itemId, new Vector2(34 * CompanionScale));
            ImGui.SameLine();
        }
        ImGui.BeginGroup();
        ImGui.TextWrapped(name);
        if (quantity is not null) ImGui.TextColored(CompanionMuted, quantity);
        ImGui.EndGroup();
    }

    private static bool SummaryApply(string label, bool allowed, bool caution = false, float bottom = 0)
    {
        var height = Math.Max(ImGui.GetFrameHeight(), 33 * CompanionScale);
        if (bottom > ImGui.GetCursorPosY() + height) ImGui.SetCursorPosY(bottom - height);
        ImGui.BeginDisabled(!allowed);
        var pressed = DrawAccentButton(label, new Vector2(-1, height),
            caution ? PokemonOrange : PokemonGreen);
        if (ImGui.IsItemHovered(ImGuiHoveredFlags.AllowWhenDisabled) && ImGui.CalcTextSize(label).X > ImGui.GetItemRectSize().X - 10)
            ImGui.SetTooltip(label);
        ImGui.EndDisabled();
        return pressed;
    }
}
