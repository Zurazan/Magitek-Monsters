using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using MagitekMonsters.Models;
using MagitekMonsters.Services;

namespace MagitekMonsters.Windows;

public sealed partial class MainWindow
{
    private BattleLogFollow? battleLogFollow;
    private IReadOnlyList<string>? battleLogSource;
    private (string Text, Vector4 Color)[] battleLogLines = [];
    private Dictionary<(string Line, string? Previous), (string Text, Vector4 Color)>? battleLogRows;
    private Dictionary<string, float>? battleLogRowHeights;
    private int battleLogSourceCount;
    private string battleLogOutcome = string.Empty;
    private (string Text, Vector4 Color)[]? measuredBattleLog;
    private ImFontPtr battleLogFont;
    private (float Width, float Line, float Spacing) battleLogMetrics;
    private float[] battleLogOffsets = [];
    private int pveOpponentPage;


    private void DrawCompanionBattleLog(BattleSnapshotDto current, float height)
        => DrawPermanentBattleLog(current.Id, current.Log, height, current.Status);

    private void ResetBattleLog()
    {
        battleLogFollow = null; battleLogSource = null; battleLogLines = []; battleLogSourceCount = 0; battleLogOutcome = string.Empty;
        measuredBattleLog = null; battleLogOffsets = [];
        battleLogRows = null; battleLogRowHeights = null;
        battleMoveEffects = null;
        moveEffectFrame = null;
        consoleActorSource = null;
        readConsoleActors = null;
    }

    private void DrawPermanentBattleLog(string id, IReadOnlyList<string> lines, float height, string outcome = "active")
    {
        battleLogFollow ??= new();
        var newBattle = battleLogFollow.Begin(trainer?.User.Id + ":" + id);
        if (newBattle || battleLogSourceCount != lines.Count || battleLogOutcome != outcome
            || !ReferenceEquals(battleLogSource, lines) && (battleLogSource is null || !battleLogSource.SequenceEqual(lines)))
        {
            var cache = battleLogRows ??= new();
            if (newBattle || battleLogOutcome != outcome || cache.Count > 1000) cache.Clear();
            battleLogSourceCount = lines.Count; battleLogOutcome = outcome;
            var rows = new List<(string Text, Vector4 Color)>(lines.Count);
            for (var index = 0; index < lines.Count; index++)
            {
                var line = lines[index];
                var previous = index > 0 && (line.StartsWith("|-mega|", StringComparison.Ordinal) || line.StartsWith("|-burst|", StringComparison.Ordinal))
                    ? lines[index - 1] : null;
                var key = (line, previous);
                if (!cache.TryGetValue(key, out var row))
                    cache[key] = row = FormatBattleLine(BattleResultPresentation.LogLine(line, outcome), previous);
                if (!string.IsNullOrWhiteSpace(row.Text)) rows.Add(row);
            }
            battleLogLines = rows.ToArray();
        }
        battleLogSource = lines;
        var start = ImGui.GetCursorPosY();
        var right = ImGui.GetCursorScreenPos().X + ImGui.GetContentRegionAvail().X;
        ImGui.TextColored(CompanionAccent, "Battle log");
        if (lines.Count > 0 && battleLogArchive is not null)
        {
            SameLineIfFits("Copy log", right);
            DrawCopyBattleLog(id);
        }
        var following = battleLogFollow.Following;
        if (ImGui.Checkbox("Follow latest", ref following)) battleLogFollow.Following = following;
        if (ImGui.IsItemHovered()) ImGui.SetTooltip("Scroll up to read earlier messages. Enable Follow latest to jump back to the newest message.");
        ImGui.PushStyleVar(ImGuiStyleVar.WindowPadding, new Vector2(8, 6) * CompanionScale);
        ImGui.BeginChild("CompanionTurnHistory", new Vector2(0, Math.Max(1, height - (ImGui.GetCursorPosY() - start))), true);
        if (!newBattle) battleLogFollow.Observe(ImGui.GetScrollY(), ImGui.GetScrollMaxY(),
            ImGui.IsWindowHovered(ImGuiHoveredFlags.AllowWhenBlockedByActiveItem), ImGui.GetIO().MouseWheel, ImGui.IsMouseDown(ImGuiMouseButton.Left));
        DrawVisibleBattleLogRows();
        if (battleLogFollow.Following) ImGui.SetScrollHereY(1f);
        ImGui.EndChild();
        ImGui.PopStyleVar();
    }

    private void DrawVisibleBattleLogRows()
    {
        var width = Math.Max(1, ImGui.GetContentRegionAvail().X - 2 * CompanionScale);
        ImGui.PushTextWrapPos(ImGui.GetCursorPosX() + width);
        if (battleLogLines.Length == 0) ImGui.TextWrapped("Battle events will appear here.");
        else
        {
            var spacing = ImGui.GetStyle().ItemSpacing.Y;
            var metrics = (width, ImGui.GetTextLineHeight(), spacing);
            var font = ImGui.GetFont();
            if (!ReferenceEquals(measuredBattleLog, battleLogLines) || metrics != battleLogMetrics || font != battleLogFont)
            {
                var heights = battleLogRowHeights ??= new(StringComparer.Ordinal);
                if (metrics != battleLogMetrics || font != battleLogFont || heights.Count > 1000) heights.Clear();
                measuredBattleLog = battleLogLines;
                battleLogMetrics = metrics;
                battleLogFont = font;
                if (battleLogOffsets.Length != battleLogLines.Length + 1)
                    battleLogOffsets = new float[battleLogLines.Length + 1];
                for (var i = 0; i < battleLogLines.Length; i++)
                {
                    var text = battleLogLines[i].Text;
                    if (!heights.TryGetValue(text, out var height))
                        heights[text] = height = ImGui.CalcTextSize(text, false, width).Y;
                    battleLogOffsets[i + 1] = battleLogOffsets[i] + MathF.Floor(height + spacing) + MathF.Floor(spacing);
                }
            }

            var top = ImGui.GetScrollY() - ImGui.GetCursorPosY();
            var bottom = top + ImGui.GetWindowHeight();
            var first = BattleLogRowAt(top);
            var last = Math.Min(BattleLogRowAt(bottom) + 1, battleLogLines.Length);
            if (first > 0) ImGui.Dummy(new Vector2(0, Math.Max(0, battleLogOffsets[first] - spacing)));
            for (var i = first; i < last; i++)
            {
                var line = battleLogLines[i];
                ImGui.TextColored(line.Color, line.Text);
                ImGui.Spacing();
            }
            if (last < battleLogLines.Length)
                ImGui.Dummy(new Vector2(0, Math.Max(0, battleLogOffsets[^1] - battleLogOffsets[last] - spacing)));
        }
        ImGui.PopTextWrapPos();
    }

    private int BattleLogRowAt(float offset)
    {
        var index = Array.BinarySearch(battleLogOffsets, offset);
        return index >= 0 ? index : Math.Max(0, ~index - 1);
    }

    private int pveView;

    private void DrawCompanionPveDirectory()
    {
        var resetScroll = openRegionalLeagueTab;
        if (openRegionalLeagueTab)
        {
            pveView = 1;
            openRegionalLeagueTab = false;
        }
        var previous = pveView;
        DrawPveDirectoryHeader();
        if (ImGui.BeginChild("PveLeagueBoard", Vector2.Zero, false))
        {
            if (resetScroll || previous != pveView) ImGui.SetScrollY(0);
            switch (pveView)
            {
                case 1: DrawRegionalLeagues(); break;
                case 2: DrawSpecialTrials(); break;
                case 3: DrawCommunityLeague(); break;
                default: DrawPveTrainerBoard(); break;
            }
        }
        ImGui.EndChild();
        DrawPveChallengeSetup();
    }
}
