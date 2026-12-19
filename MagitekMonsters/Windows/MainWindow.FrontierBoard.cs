using System;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using MagitekMonsters.Models;
using MagitekMonsters.Services;

namespace MagitekMonsters.Windows;

public sealed partial class MainWindow
{
    private void DrawFrontierFacilities()
    {
        var scale = CompanionScale;
        var columns = ImGui.GetContentRegionAvail().X >= 540 * scale ? 2 : 1;
        ImGui.PushStyleVar(ImGuiStyleVar.CellPadding, new Vector2(4, 3) * scale);
        if (ImGui.BeginTable("FrontierFacilities", columns, ImGuiTableFlags.SizingStretchSame | ImGuiTableFlags.NoPadOuterX))
        {
            for (var index = 0; index < 2; index++)
            {
                ImGui.TableNextColumn();
                var factory = index == 1;
                var width = ImGui.GetContentRegionAvail().X;
                var compact = width < 365 * scale;
                var size = new Vector2(Math.Max(1, width), (columns == 1 ? 76 : 102) * scale);
                var title = FrontierFacilityLabel(factory);
                if (ImGui.InvisibleButton(title, size))
                {
                    frontierFactory = factory;
                    frontierFocus = 0;
                }
                var hover = ImGui.IsItemHovered();
                if (hover) ImGui.SetMouseCursor(ImGuiMouseCursor.Hand);
                var start = ImGui.GetItemRectMin();
                DrawFrontierArt(start, size, factory, false, frontierFactory == factory || hover);
                var text = start + new Vector2(12 * scale, size.Y / 2 - 30 * scale);
                var ink = factory ? new Vector4(.89f, .8f, 1, 1) : CompanionAccent;
                ImGui.GetWindowDrawList().AddText(ImGui.GetFont(), 1.22f * ImGui.GetFontSize(), text, ImGui.GetColorU32(Vector4.One), title);
                var description = factory ? "Draft rentals and swap after wins." : "Bring your party or borrow a team.";
                if (compact) description = factory ? "Draft and swap rentals." : "Party or rental team.";
                RaidText(text + new Vector2(0, 24 * scale), width * .73f, description, Vector4.One);
                RaidText(text + new Vector2(0, 44 * scale), width * .66f, factory ? "Pick 3 of 6 · Lv. 50" : "3 Pokémon · Lv. 50", ink);
            }
            ImGui.EndTable();
        }
        ImGui.PopStyleVar();
        ImGui.Spacing();
    }

    private static void DrawFrontierArt(Vector2 top, Vector2 size, bool factory, bool wide, bool highlight)
    {
        var draw = ImGui.GetWindowDrawList();
        var end = top + size;
        var shade = factory ? new Vector4(.15f, .105f, .19f, 1) : new Vector4(.066f, .11f, .19f, 1);
        var name = factory ? "FrontierFactory" : "FrontierTower";
        var asset = $"MagitekMonsters.Battlefields.{name}{(wide ? "Wide" : "")}.png";
        draw.AddRectFilled(top, end, ImGui.GetColorU32(shade));
        if (Plugin.TextureProvider?.GetFromManifestResource(typeof(MainWindow).Assembly, asset)?.GetWrapOrDefault() is { } art)
        {
            var width = Math.Min(size.X, size.Y * art.Width / art.Height * 1.45f);
            var origin = new Vector2(end.X - width, top.Y);
            DrawSpriteRegion(art, new(0, 0, art.Width, art.Height), origin, new(width, size.Y), uint.MaxValue, false);
            var fade = new Vector2(origin.X + width * .24f, top.Y);
            var tint = ImGui.GetColorU32(shade with { W = .92f });
            draw.AddRectFilledMultiColor(origin, new(fade.X, end.Y), ImGui.GetColorU32(shade), tint, tint, ImGui.GetColorU32(shade));
            draw.AddRectFilledMultiColor(fade, new(origin.X + width * .82f, end.Y), tint, 0, 0, tint);
            if (!highlight) draw.AddRectFilled(top, end, ImGui.GetColorU32(shade with { W = .35f }));
        }
        draw.AddRect(top, end, ImGui.GetColorU32(highlight ? CompanionAccent : CompanionPanelBorder), 4 * CompanionScale);
    }

    private static void DrawFrontierCheckpoint(FrontierRunDto run, bool drafting)
    {
        var scale = CompanionScale;
        var factory = run.Facility == "factory";
        var round = run.Streak + 1;
        var wins = run.Streak % 7;
        var size = new Vector2(Math.Max(1, ImGui.GetContentRegionAvail().X), (drafting ? 88 : 114) * scale);
        ImGui.Dummy(size);
        var top = ImGui.GetItemRectMin();
        DrawFrontierArt(top, size, factory, true, true);
        var pos = top + new Vector2(14, 12) * scale;
        var width = Math.Min(size.X - 28 * scale, Math.Max(232 * scale, size.X * .57f));
        var draw = ImGui.GetWindowDrawList();
        RaidText(pos, width, $"{FrontierFacilityLabel(factory)} · {FrontierBracketLabel(run.Bracket == "standard")}".ToUpperInvariant(), CompanionAccent);
        var title = drafting ? "Choose three rentals" : wins == 6 ? $"Fight {round:N0} · Boss battle" : $"Fight {round:N0}";
        draw.AddText(ImGui.GetFont(), 1.4f * ImGui.GetFontSize(), pos + new Vector2(0, 26 * scale), ImGui.GetColorU32(Vector4.One), title);
        if (drafting) return;
        var gap = 4 * scale;
        var step = (width + gap) / 7;
        for (var i = 0; i < 7; i++)
        {
            var p = pos + new Vector2(i * step, 60 * scale);
            var color = i < wins ? PokemonGreen : i == 6 ? PokemonYellow : new Vector4(.36f, .4f, .49f, 1);
            draw.AddRectFilled(p, p + new Vector2(step - gap, 5 * scale), ImGui.GetColorU32(color), 2 * scale);
        }
        pos.Y += 73 * scale;
        RaidText(pos, width / 2, $"{run.Streak:N0} straight wins", Vector4.One);
        DrawGoalRightText(pos + new Vector2(width, 0), $"Boss at fight {round + 6 - wins:N0}", PokemonYellow);
        FrontierLine(run.Status == "active" ? "Fight in progress" : "Team healed", run.Status == "active" ? "Saved fight" : "Saved checkpoint");
    }
}
