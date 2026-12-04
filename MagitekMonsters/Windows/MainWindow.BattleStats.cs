using System.Collections.Generic;
using System.Linq;
using Dalamud.Bindings.ImGui;

namespace MagitekMonsters.Windows;

public sealed partial class MainWindow
{
    private static readonly (string Id, string Label)[] BattleStatLabels =
    [
        ("atk", "Atk"), ("spa", "Sp. Atk"), ("def", "Def"), ("spd", "Sp. Def"),
        ("spe", "Speed"), ("accuracy", "Accuracy"), ("evasion", "Evasion"),
    ];

    private static void DrawBattleStatStages(Dictionary<string, int> stages, float width)
    {
        var stats = BattleStatLabels.Select(stat => (stat.Label, Stage: stages.GetValueOrDefault(stat.Id)))
            .Where(stat => stat.Stage != 0)
            .Select(stat => (Text: $"{stat.Label} {stat.Stage:+0;-0}", stat.Stage)).ToArray();
        if (stats.Length == 0) return;

        var details = "Stat stages\n" + string.Join("\n", stats.Select(stat => stat.Text));
        var gap = ImGui.GetStyle().ItemSpacing.X;
        var remaining = width;
        for (var index = 0; index < stats.Length; index++)
        {
            var stat = stats[index];
            var textWidth = ImGui.CalcTextSize(stat.Text).X;
            var more = $"+{stats.Length - index}";
            var reserve = index + 1 < stats.Length ? gap + ImGui.CalcTextSize(more).X : 0;
            if (textWidth + reserve > remaining)
            {
                if (index > 0) ImGui.SameLine();
                DrawClippedText(index == 0 ? "Stats" : more, remaining, CompanionMuted);
                if (ImGui.IsItemHovered()) ImGui.SetTooltip(details);
                break;
            }

            if (index > 0) ImGui.SameLine();
            DrawClippedText(stat.Text, textWidth, stat.Stage > 0 ? PokemonGreen : PokemonRed);
            if (ImGui.IsItemHovered()) ImGui.SetTooltip(details);
            remaining -= textWidth + gap;
        }
    }
}
