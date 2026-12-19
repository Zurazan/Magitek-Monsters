using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Dalamud.Bindings.ImGui;

namespace MagitekMonsters.Windows;

public sealed partial class MainWindow
{
    private static readonly (string Id, string Label)[] BattleStatLabels =
    [
        ("atk", "Atk"), ("spa", "Sp. Atk"), ("def", "Def"), ("spd", "Sp. Def"),
        ("spe", "Speed"), ("accuracy", "Accuracy"), ("evasion", "Evasion"),
    ];

    private static readonly string[][] StageLabels = BattleStatLabels.Select(stat =>
        Enumerable.Range(-6, 13).Select(value => $"{stat.Label} {value:+0;-0}").ToArray()).ToArray();
    private static readonly string[] MoreStages = Enumerable.Range(0, BattleStatLabels.Length + 1).Select(value => $"+{value}").ToArray();
    private static string StageLabel(int index, int stage) => stage is >= -6 and <= 6
        ? StageLabels[index][stage + 6] : $"{BattleStatLabels[index].Label} {stage:+0;-0}";

    private static float StatArrowWidth => Math.Min(12 * CompanionScale, ImGui.GetTextLineHeight() * .8f) + 3 * CompanionScale;

    private static float DrawStatArrow(Vector2 pos, int stage, float available)
    {
        if (stage == 0 || available < StatArrowWidth) return 0;
        var size = new Vector2(StatArrowWidth - 3 * CompanionScale, ImGui.GetTextLineHeight());
        return EmeraldUi.Draw(stage > 0 ? "stat/up" : "stat/down", pos, size) ? StatArrowWidth : 0;
    }

    private static void DrawBattleStatStages(Dictionary<string, int> stages, float width)
    {
        if (stages.Count == 0) return;
        Span<(int Index, int Stage)> stats = stackalloc (int, int)[BattleStatLabels.Length];
        var count = 0;
        for (var i = 0; i < BattleStatLabels.Length; i++)
            if (stages.TryGetValue(BattleStatLabels[i].Id, out var value) && value != 0) stats[count++] = (i, value);
        stats = stats[..count];

        var gap = ImGui.GetStyle().ItemSpacing.X;
        var remaining = width;
        for (var index = 0; index < stats.Length; index++)
        {
            var stat = stats[index];
            var text = StageLabel(stat.Index, stat.Stage);
            var textWidth = ImGui.CalcTextSize(text).X;
            var more = MoreStages[stats.Length - index];
            var reserve = index + 1 < stats.Length ? gap + ImGui.CalcTextSize(more).X : 0;
            if (textWidth + reserve > remaining)
            {
                if (index > 0) ImGui.SameLine();
                DrawClippedText(index == 0 ? "Stats" : more, remaining, CompanionMuted);
                if (ImGui.IsItemHovered())
                {
                    var hidden = new string[stats.Length - index];
                    for (var i = index; i < stats.Length; i++) hidden[i - index] = StageLabel(stats[i].Index, stats[i].Stage);
                    ImGui.SetTooltip(string.Join("\n", hidden));
                }
                break;
            }

            if (index > 0) ImGui.SameLine();
            var pos = ImGui.GetCursorScreenPos();
            var arrow = DrawStatArrow(pos, stat.Stage, remaining - reserve - textWidth);
            if (arrow > 0) ImGui.SetCursorScreenPos(pos + new Vector2(arrow, 0));
            DrawClippedText(text, textWidth, stat.Stage > 0 ? PokemonGreen : PokemonRed);
            remaining -= arrow + textWidth + gap;
        }
    }
}
