using System;
using System.Linq;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using MagitekMonsters.Models;

namespace MagitekMonsters.Windows;

public sealed partial class MainWindow
{
    private void DrawHabitatJournal(HabitatJournal journal, uint territoryId)
    {
        var scale = CompanionScale;
        var width = ImGui.GetContentRegionAvail().X;
        if (DrawAccentSmallButton("Back to Adventure", CompanionAccent)) showHabitatJournal = false;
        var heading = $"HABITATS   {journal.Completed}/{journal.Total} complete";
        SameLineIfFits(heading, ImGui.GetCursorScreenPos().X + width);
        ImGui.TextColored(CompanionAccent, heading);
        ImGui.TextWrapped("Catches from anywhere count. Named forms count separately. Visit an area to see what you're missing.");
        ImGui.Spacing();
        if (ImGui.BeginTable("HabitatAwards", width >= 585 * scale ? 3 : 1, ImGuiTableFlags.SizingStretchSame))
        {
            foreach (var award in journal.Awards)
            {
                ImGui.TableNextColumn();
                var min = ImGui.GetCursorScreenPos();
                var icon = new Vector2(32 * scale);
                ImGui.BeginGroup();
                ImGui.Dummy(icon);
                DrawAchievementIconAt("habitat:" + award.Id, min, icon, award.Earned);
                ImGui.SameLine();
                ImGui.BeginGroup();
                DrawClippedText(award.Name, ImGui.GetContentRegionAvail().X, award.Earned ? PokemonGreen : CompanionAccent);
                var unit = award.Target == 1 ? "habitat" : award.Id == "eorzean-naturalist" ? "regions" : "habitats";
                ImGui.TextColored(CompanionMuted, award.Earned ? "Title & ribbon earned" : $"{award.Progress}/{award.Target} {unit}");
                ImGui.EndGroup();
                ImGui.EndGroup();
                if (ImGui.IsItemHovered()) ImGui.SetTooltip($"{award.Name}\n{award.Requirement}\nEquip the title and ribbon on your Trainer Card.");
            }
            ImGui.EndTable();
        }
        ImGui.Spacing();
        ImGui.Separator();
        ImGui.Checkbox("Incomplete habitats only", ref incompleteHabitatsOnly);
        if (ImGui.BeginChild("HabitatRegions", Vector2.Zero, false))
        {
            if (incompleteHabitatsOnly && journal.Completed == journal.Total)
                ImGui.TextColored(PokemonGreen, "All permanent habitats complete.");
            foreach (var region in journal.Regions)
            {
                var complete = region.Completed == region.Areas.Length;
                if (complete && incompleteHabitatsOnly) continue;
                var here = region.Areas.Any(entry => entry.Area.Id == territoryId);
                var percent = region.Registered * 100 / Math.Max(1, region.Total);
                var label = $"{region.Name}   {region.Completed}/{region.Areas.Length}   {percent}%{(here ? "   / Here" : "")}";
                ImGui.PushStyleColor(ImGuiCol.Text, complete ? PokemonGreen : here ? CompanionAccent : ImGui.GetStyle().Colors[(int)ImGuiCol.Text]);
                var open = ImGui.CollapsingHeader($"{label}###HabitatRegion{region.Name}", here ? ImGuiTreeNodeFlags.DefaultOpen : ImGuiTreeNodeFlags.None);
                ImGui.PopStyleColor();
                if (!open) continue;
                ImGui.Indent(12 * scale);
                foreach (var entry in region.Areas)
                {
                    if (entry.Complete && incompleteHabitatsOnly) continue;
                    var area = entry.Area;
                    var count = area.Size;
                    ImGui.PushStyleColor(ImGuiCol.Text, entry.Complete ? PokemonGreen : CompanionAccent);
                    ImGui.TextWrapped($"{area.Name}{(area.Id == territoryId ? "  (here)" : "")}   {entry.Caught}/{count}   {(entry.Complete ? "Complete" : $"{entry.Caught * 100 / count}%")}");
                    ImGui.PopStyleColor();
                    if (!entry.Complete)
                    {
                        DrawProgressBar((float)entry.Caught / count, new Vector2(-1, 4 * scale), "", ExpBarBlue);
                        if (area.Id == territoryId && loadedTerritory == territoryId && habitat is not null &&
                            DrawAccentSmallButton("Show missing Pokémon", CompanionAccent))
                        {
                            showHabitatJournal = adventureWishlistOnly = false;
                            adventureNotCaughtOnly = true;
                        }
                    }
                    ImGui.Spacing();
                }
                ImGui.Unindent(12 * scale);
            }
        }
        ImGui.EndChild();
    }
}
