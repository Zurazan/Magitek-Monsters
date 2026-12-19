using System;
using System.Linq;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using MagitekMonsters.Models;

namespace MagitekMonsters.Windows;

public sealed partial class MainWindow
{
    private RegionalLeagueDto? communityLeague;
    private string communityCircuitId = "", communityTrainerId = "";
    private bool communityFinals;
    private int communitySeasonPage;
    private object? communitySeasonSource;

    private string SeasonTimeLeft(DateTimeOffset end)
    {
        var left = end - ServerNow;
        if (left <= TimeSpan.Zero) return "Rolling over";
        if (left.Days > 0) return $"{left.Days}d {left.Hours}h left";
        if (left.Hours > 0) return $"{left.Hours}h {left.Minutes}m left";
        return left.Minutes > 0 ? $"{left.Minutes}m left" : $"{left.Seconds}s left";
    }

    private void DrawCommunityLeague()
    {
        if (trainer is null) return;
        var activeId = communityLeague is { CurrentSeason: > 0 } currentLeague ? $"community-s{currentLeague.CurrentSeason}" : null;
        if (communityLeague is { CurrentSeason: > 0, SeasonEndsAt: { } end } calendar)
        {
            var title = calendar.CurrentSeason == 1 ? "Season 1 · Beta" : $"Season {calendar.CurrentSeason}";
            ImGui.TextColored(CompanionAccent, $"{title} · {SeasonTimeLeft(end)}");
            if (ImGui.IsItemHovered())
                ImGui.SetTooltip($"Ranked and Community League end together on {end.LocalDateTime:g}.");
            if (!calendar.Circuits.Any(circuit => circuit.Id == activeId))
                PveWarning("This season's trainer lineup is pending.");
        }
        if (communityLeague is not { Circuits.Count: > 0 } league)
        {
            DrawCompanionPanel("CommunityLeagueInfo", new Vector2(12, 10) * CompanionScale, () =>
            {
                ImGui.TextColored(CompanionAccent, "COMMUNITY LEAGUE");
                ImGui.TextWrapped("Face teams built by other players. Defeat eight trainers in any order, then take on the Elite Four and Champion in a single run.");
                ImGui.TextColored(PokemonYellow, "Lv. 100 · Expert AI · Difficulty 5/5");
                ImGui.Separator();
                if (activeId is null) ImGui.TextWrapped("No season has been published yet.");
            });
            return;
        }

        var circuit = league.Circuits.FirstOrDefault(c => c.Id == communityCircuitId) ?? league.Circuits[0];
        const int pageSize = 4;
        if (!ReferenceEquals(communitySeasonSource, league.Circuits))
        {
            communitySeasonSource = league.Circuits;
            communitySeasonPage = league.Circuits.IndexOf(circuit) / pageSize;
        }
        if (league.Circuits.Count > 1)
        {
            var right = ImGui.GetCursorScreenPos().X + ImGui.GetContentRegionAvail().X;
            if (league.Circuits.Count > pageSize) DrawPager("LeagueSeasons", ref communitySeasonPage, league.Circuits.Count, pageSize);
            DrawPveChoiceLabel("Season");
            foreach (var season in league.Circuits.Skip(communitySeasonPage * pageSize).Take(pageSize))
            {
                var current = activeId is null ? season == league.Circuits[0] : season.Id == activeId;
                ImGui.PushID(season.Id);
                var picked = PveSegment(season.Name + (current ? " · Current" : " · Archive"), season == circuit, right);
                ImGui.PopID();
                if (!picked || season == circuit) continue;
                circuit = season;
                communityFinals = false;
                communityTrainerId = "";
            }
        }
        communityCircuitId = circuit.Id;
        var archive = activeId is not null && circuit.Id != activeId;
        var info = archive ? "Archived lineup · Lv. 100 · Expert AI" : "Lv. 100 · Expert AI";
        ImGui.TextDisabled(info);
        var board = GetLeagueBoard(league, circuit, rematch: false);
        communityFinals = DrawLeagueBoardHeader(board, communityFinals);
        if (communityFinals) DrawLeagueEntry(board);
        else communityTrainerId = DrawLeagueTrainers(board, communityTrainerId);
    }
}
