using System;
using System.Collections.Generic;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using MagitekMonsters.Models;
using MagitekMonsters.Services;

namespace MagitekMonsters.Windows;

public sealed partial class MainWindow
{
    private BattleMenu DrawCommandHome(BattleSnapshotDto current, bool pvp, int slot, List<BattleSidePokemonDto> party,
        bool canSwitch, bool canUseBag, float height)
    {
        var scale = CompanionScale;
        var gap = 8 * scale;
        var origin = ImGui.GetCursorScreenPos();
        var width = ImGui.GetContentRegionAvail().X;
        var panel = Math.Max(1, width * .50f - gap);
        var buttonHeight = Math.Max(1, (height - gap) / 2);
        var draw = ImGui.GetWindowDrawList();
        var margin = Math.Min(17 * scale, panel * .065f);
        var wild = !pvp && current.Kind == "wild";
        var menu = BattleMenu.Command;
        var active = ConsoleCombatant(current, true, slot);
        var name = active?.Name ?? "your Pokémon";
        var title = $"What will {name} do?";
        var body = panel - 2 * margin;
        draw.AddRectFilled(origin, origin + new Vector2(panel, height), ImGui.GetColorU32(CommandCream), gap);
        draw.AddRect(origin + Vector2.One, origin + new Vector2(panel, height) - Vector2.One,
            ImGui.GetColorU32(new Vector4(.66f, .72f, .8f, 1)), gap, ImDrawFlags.None, 2 * scale);
        var font = ImGui.GetFontSize() * Math.Clamp(body / Math.Max(1, ImGui.CalcTextSize(title).X), .94f, 1.34f);
        var rowHeight = Math.Min(36 * scale, height * .23f);
        var rowY = origin.Y + height * .63f - rowHeight * .5f;
        var textPos = origin + new Vector2(margin, Math.Max(1, (rowY - origin.Y - font) * .5f));
        draw.PushClipRect(origin, origin + new Vector2(panel, rowY - origin.Y), true);
        draw.AddText(ImGui.GetFont(), font, textPos, ImGui.GetColorU32(CommandInk), title, body);
        draw.PopClipRect();
        var stride = Math.Min(45 * scale, body / 6);
        for (var index = 0; index < Math.Min(party.Count, 6); index++)
        {
            var member = party[index];
            var hp = BattleBag.Health(member.Condition);
            var position = new Vector2(origin.X + margin + index * stride, rowY);
            var icon = new Vector2(Math.Min(stride - 2 * scale, rowHeight));
            var species = member.Details.Split(',')[0];
            var shiny = member.Details.Contains(", shiny", StringComparison.OrdinalIgnoreCase);
            DrawMiniAt(species, shiny, position, icon, GenderFromDetails(member.Details), hp.Fainted, hp.Fainted ? 0x55999999u : uint.MaxValue);
            DrawHeldMark(member.Item, position, icon);
            var bar = position + new Vector2(0, icon.Y + 2 * scale);
            draw.AddRectFilled(bar, bar + new Vector2(icon.X, 3 * scale), 0xffc7c9c9, scale);
            if (hp.Ratio > 0) draw.AddRectFilled(bar, bar + new Vector2(icon.X * hp.Ratio, 3 * scale),
                hp.Ratio > .5f ? 0xff60902du : hp.Ratio > .2f ? 0xff1477ccu : 0xff3d42e2u, scale);
            if (ImGui.IsMouseHoveringRect(position, position + icon))
                ImGui.SetTooltip($"{CleanIdent(member.Ident)} / {hp.Label}");
        }
        bool Option(int index, string label, Vector4 color, bool enabled = true, string? reason = null)
        {
            var bottom = index >= 2;
            var columns = wild && bottom ? 3 : 2;
            var buttonWidth = Math.Max(1, (width - panel - columns * gap) / columns);
            ImGui.SetCursorScreenPos(origin + new Vector2(
                panel + gap + (buttonWidth + gap) * (bottom ? index - 2 : index), bottom ? buttonHeight + gap : 0));
            ImGui.BeginDisabled(!enabled);
            var pressed = CommandButton(label, new(buttonWidth, buttonHeight), color);
            ImGui.EndDisabled();
            if (!enabled && reason is not null && ImGui.IsItemHovered(ImGuiHoveredFlags.AllowWhenDisabled))
                ImGui.SetTooltip(reason);
            return pressed;
        }
        if (Option(0, "Fight", new(1, .56f, .53f, 1))) menu = BattleMenu.Fight;
        if (Option(1, "Pokémon", new(.54f, .86f, .7f, 1), canSwitch, "No available switch this turn.")) menu = BattleMenu.Switch;
        if (pvp)
        {
            if (Option(2, "Field", CommandGold)) ImGui.OpenPopup("Battle field");
            DrawFieldOverview(current);
        }
        else if (wild)
        {
            if (Option(2, "Catch", CommandGold, canUseBag, "No Bag action available this turn.")) menu = BattleMenu.Catch;
            if (Option(3, "Bag", new(.63f, .78f, .98f, 1), canUseBag, "No Bag action available this turn.")) menu = BattleMenu.Bag;
        }
        else if (Option(2, "Bag", CommandGold, canUseBag, "No Bag action available this turn.")) menu = BattleMenu.Bag;
        var exit = Option(wild ? 4 : 3, wild ? "Run" : "Forfeit", new(.77f, .7f, .99f, 1));
        if (!wild) DrawForfeitConfirmation(pvp, exit);
        else if (exit) Run(() => ChooseBattle("run"), "Trying to escape...");
        else if (ImGui.IsItemHovered()) ImGui.SetTooltip("A failed escape costs a turn. Repeated attempts improve your odds.");
        ImGui.SetCursorScreenPos(origin);
        ImGui.Dummy(new(width, height));
        return menu;
    }

    private static bool CommandButton(string label, Vector2 size, Vector4 color)
    {
        ImGui.PushStyleVar(ImGuiStyleVar.FrameRounding, 6 * CompanionScale);
        ImGui.PushStyleVar(ImGuiStyleVar.FrameBorderSize, 0f);
        ImGui.PushStyleColor(ImGuiCol.Text, CommandInk);
        ImGui.PushStyleColor(ImGuiCol.Button, color);
        ImGui.PushStyleColor(ImGuiCol.ButtonHovered, Vector4.Lerp(color, Vector4.One, .24f));
        ImGui.PushStyleColor(ImGuiCol.ButtonActive, Vector4.Lerp(color, CommandNavy, .18f));
        var pressed = ImGui.Button(label, size);
        ImGui.PopStyleColor(4);
        ImGui.PopStyleVar(2);
        return pressed;
    }
}
