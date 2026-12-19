using System;
using Dalamud.Bindings.ImGui;
using MagitekMonsters.Models;
using MagitekMonsters.Services;

namespace MagitekMonsters.Windows;

public sealed partial class MainWindow
{
    private string? summaryBallFrom, summaryBallId;
    private double? summaryBallStarted;
    private int summaryBallPage;
    private bool summaryBallConfirm;

    private void ResetSummaryBall(string? current = null, int page = 0)
    {
        summaryBallFrom = current;
        summaryBallId = null;
        summaryBallStarted = null;
        summaryBallPage = page;
        summaryBallConfirm = false;
    }

    private void DrawSummaryBall(PokemonDto pokemon, bool locked)
    {
        var current = BattleBallCue.Ball(pokemon.Pokeball);
        var balls = GetBattleBalls();
        var index = summaryBallId is null ? -1 : balls.FindIndex(x => x.Id == summaryBallId);
        if (summaryBallFrom != current || summaryBallId is not null && index < 0)
        {
            ResetSummaryBall(current);
            index = -1;
        }
        if (locked) summaryBallConfirm = false;
        var compact = StackSummaryColumns;

        SummaryColumns("BallChoices", () =>
        {
            ImGui.TextColored(CompanionAccent, "IN YOUR BAG");
            if (balls.Count == 0)
            {
                ImGui.TextWrapped("You have no Poké Balls. Visit the Poké Mart to buy some.");
                return;
            }
            var columns = Math.Clamp((int)(ImGui.GetContentRegionAvail().X / (162 * CompanionScale)), 1, 3);
            var size = columns * (compact ? 2 : 5);
            if (index >= 0) summaryBallPage = index / size;
            summaryBallPage = Math.Clamp(summaryBallPage, 0, (balls.Count - 1) / size);
            var start = summaryBallPage * size;
            if (ImGui.BeginTable("OwnedBalls", columns, ImGuiTableFlags.SizingStretchSame))
            {
                for (var i = start; i < Math.Min(balls.Count, start + size); i++)
                {
                    ImGui.TableNextColumn();
                    var ball = balls[i];
                    var count = $"×{InventoryCount(ball.Id)}";
                    if (SummaryTile(ball.Name, ball.Id == current ? $"Current / {count}" : count, ball.Id,
                        selected: ball.Id == (summaryBallId ?? current)))
                    {
                        summaryBallId = ball.Id;
                        summaryBallStarted = ImGui.GetTime();
                        summaryBallConfirm = false;
                    }
                }
                ImGui.EndTable();
            }
            var page = SummaryPager(summaryBallPage, balls.Count, size);
            if (page != summaryBallPage) ResetSummaryBall(current, page);
        }, bottom =>
        {
            var target = summaryBallId ?? current;
            var changing = target != current;
            var name = TradingItemName(target);
            ImGui.TextColored(CompanionAccent, changing ? "PREVIEW" : "CURRENT BALL");
            SummaryItemHeading(target, name, changing ? $"Replaces {TradingItemName(current)}" : null);
            if (DrawSendOutSample(pokemon, target, EquippedSendOutEffect(), summaryBallStarted, slow: true, height: compact ? 75 : 110)
                && DrawAccentSmallButton("Replay send-out (¼ speed)", CompanionAccent))
                summaryBallStarted = ImGui.GetTime();

            if (!changing)
            {
                if (balls.Count > 0) ImGui.TextWrapped(balls.Count == 1 && balls[0].Id == current
                    ? "You need a different ball to make a change."
                    : "Choose another ball to preview it. Previews are free.");
                return;
            }

            ImGui.TextWrapped("Uses one ball from your Bag. You won't get the old ball back.");
            if (target == "luxuryball") ImGui.TextWrapped("Doubles future friendship gains.");
            if (current == "luxuryball") ImGui.TextWrapped("Removes the Luxury Ball friendship bonus.");
            if (target == "friendball") ImGui.TextWrapped("Changing balls won't raise friendship.");
            if (target == "healball") ImGui.TextWrapped("Changing balls won't restore HP.");

            var master = current == "masterball" || target == "masterball";
            if (summaryBallConfirm)
            {
                ImGui.TextColored(PokemonOrange, target == "masterball" ? "Spend a Master Ball?" : "Lose the Master Ball?");
                SameLineIfFits("Cancel", ImGui.GetCursorScreenPos().X + ImGui.GetContentRegionAvail().X);
                if (DrawAccentSmallButton("Cancel", CompanionMuted)) summaryBallConfirm = false;
            }
            var label = summaryBallConfirm ? "Confirm change" : $"Use 1 {name}";
            if (!SummaryApply(label, !locked && InventoryCount(target) > 0, caution: master, bottom: bottom)) return;
            if (master && !summaryBallConfirm)
            {
                summaryBallConfirm = true;
                return;
            }
            summaryBallConfirm = false;
            Run(async () =>
            {
                await UpdateCollection(plugin.Api.ChangePokeball(pokemon.Id, target, current), $"Changed ball to {name}.");
                if (pokemonSummaryId == pokemon.Id && pokemonSummaryPanel == PokemonSummaryPanel.Ball)
                    ShowSummaryPanel(PokemonSummaryPanel.None);
            }, "Changing ball...");
        });
    }
}
