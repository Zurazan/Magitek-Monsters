using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using MagitekMonsters.Models;

namespace MagitekMonsters.Windows;

public sealed partial class MainWindow
{
    private static readonly (string Key, string Name, string Unit, string Detail)[] Boards =
    [
        ("points", "Hall of Fame", "Points", "Ranked points across all formats. At least one eligible win is required."),
        ("ranked", "Ranked wins", "Wins", "Only wins eligible for Ranked rewards count. Early forfeits and repeat-opponent limits apply."),
        ("casual", "Casual wins", "Wins", "Wins in Casual matchmaking. Friendly invitations are excluded."),
        ("shinies", "Shinies caught", "Catches", "Every shiny caught counts, including duplicates. Trades, gifts and purchases are excluded."),
        ("tower", "Battle Tower", "Best streak", "Longest Standard Tower streak with an owned or rental team. Only wins this season count."),
        ("factory", "Battle Factory", "Best streak", "Longest Standard Factory streak with drafted rentals. Only wins this season count."),
        ("dens", "5-star Dens", "Clears", "Five-star Cooperative Den victories. Catching the boss is optional."),
        ("sanctuaries", "Sanctuaries", "Victories", "Sanctuary boss victories, including rematches. The capture battle is separate."),
        ("regional", "Regional League", "Clears", "Complete an Elite Four and Champion run in any region. Repeat clears and rematches count."),
        ("community", "Community League", "Clears", "Complete an Elite Four and Champion run from the previous season's lineup. Repeat clears count."),
        ("rogue", "Rogue Endless", "Endless bosses", "Most bosses defeated after the standard run. Equal scores share a place.")
    ];

    private LeaderboardDto? leaderboard;
    private Dictionary<(string Category, string? Season), CachedStandings>? leaderboardCache;
    private sealed record CachedStandings(LeaderboardDto Board, DateTimeOffset FreshUntil);
    private int leaderboardIndex;
    private int leaderboardPage;
    private bool leaderboardRequested;
    private string? leaderboardSeason;
    private DateTimeOffset leaderboardRetry, leaderboardBackoff;
    private DateTimeOffset leaderboardFreshUntil;

    private void ResetLeaderboard()
    {
        leaderboard = null;
        leaderboardCache?.Clear();
        leaderboardIndex = leaderboardPage = 0;
        leaderboardSeason = null;
        leaderboardRequested = false;
        leaderboardRetry = leaderboardBackoff = leaderboardFreshUntil = default;
    }

    private void OpenLeaderboard(int index = 0, string? seasonId = null)
    {
        mainSection = 18;
        leaderboardIndex = index;
        leaderboardPage = 0;
        leaderboardSeason = seasonId;
        var saved = leaderboardCache?.GetValueOrDefault((Boards[index].Key, seasonId));
        leaderboard = saved?.Board;
        leaderboardFreshUntil = saved?.FreshUntil ?? default;
        leaderboardRequested = saved is null;
    }

    private const int StandingsPageSize = 15;

    private void ApplyStandings(LeaderboardDto response, DateTimeOffset freshUntil)
    {
        if (leaderboard?.SeasonId != response.SeasonId || leaderboard.Category != response.Category) leaderboardPage = 0;
        leaderboardPage = Math.Clamp(leaderboardPage, 0, Math.Max(0, response.Entries.Count - 1) / StandingsPageSize);
        leaderboard = response;
        leaderboardFreshUntil = freshUntil;
    }

    private void RememberStandings(string category, string? seasonId, LeaderboardDto response, DateTimeOffset freshUntil)
    {
        leaderboardCache ??= new();
        leaderboardCache[(category, seasonId)] = new(response, freshUntil);
        if (leaderboardCache.Count > Boards.Length * 2)
            leaderboardCache.Remove(leaderboardCache.MinBy(entry => entry.Value.FreshUntil).Key);
    }

    private void DrawLeaderboards()
    {
        var category = Boards[leaderboardIndex];
        var board = leaderboard;
        var season = board?.Seasons.FirstOrDefault(s => s.Id == board.SeasonId);
        var visible = board is not null && season is not null && board.Category == category.Key
            && (leaderboardSeason is null ? season.Active : season.Id == leaderboardSeason);
        var now = DateTimeOffset.UtcNow;
        var ended = season?.Active == true && board?.EndsAt <= ServerNow;
        var fresh = now < leaderboardFreshUntil && !ended;
        var closing = season?.Active == false && board?.RankedFinalized == false;
        if (initialized && !busy && !backgroundRefreshing && now >= leaderboardBackoff
            && (leaderboardRequested || (!visible || !fresh || closing) && now >= leaderboardRetry))
        {
            leaderboardRequested = false;
            var requested = leaderboardSeason;
            var key = category.Key;
            leaderboardRetry = now.AddSeconds(15);
            RunBackground(async token =>
            {
                var response = await plugin.Api.GetLeaderboard(key, requested, token);
                return () =>
                {
                    var freshUntil = DateTimeOffset.UtcNow.AddMinutes(1);
                    RememberStandings(key, requested, response, freshUntil);
                    if (mainSection == 18 && Boards[leaderboardIndex].Key == key && leaderboardSeason == requested)
                    {
                        leaderboardRequested = false;
                        ApplyStandings(response, freshUntil);
                    }
                };
            }, () => { }, until => ExtendRetry(ref leaderboardBackoff, until), deferLiveUpdates: false);
        }

        var scale = CompanionScale;
        var right = ImGui.GetCursorScreenPos().X + ImGui.GetContentRegionAvail().X;
        ImGui.BeginDisabled(busy);
        if (season is not null && board is not null)
        {
            var index = board.Seasons.IndexOf(season);
            if (index + 1 < board.Seasons.Count)
            {
                if (DrawAccentButton("< Older", Vector2.Zero, CompanionMuted))
                    OpenLeaderboard(leaderboardIndex, board.Seasons[index + 1].Id);
                SameLineIfFits("Current season", right);
            }
            if (index > 1)
            {
                if (DrawAccentButton("Newer >", Vector2.Zero, CompanionMuted))
                    OpenLeaderboard(leaderboardIndex, board.Seasons[index - 1].Id);
                SameLineIfFits("Current season", right);
            }
            if (!season.Active)
            {
                if (DrawAccentButton("Current season", Vector2.Zero, CompanionAccent)) OpenLeaderboard(leaderboardIndex);
                SameLineIfFits("Refresh", right);
            }
        }
        if (DrawAccentButton("Refresh", Vector2.Zero, CompanionMuted))
        {
            leaderboardPage = 0;
            leaderboardRequested = true;
        }
        if (visible && season is not null && category.Key == "points" && board!.Entries.Count > 0)
        {
            SameLineIfFits("View podium", right);
            if (DrawAccentButton("View podium", Vector2.Zero, PokemonYellow))
            {
                mainSection = 4;
                OpenHall(season.Id);
            }
        }
        ImGui.EndDisabled();

        var available = ImGui.GetContentRegionAvail().X;
        var cols = available >= 560 * scale ? 4 : 2;
        var width = MathF.Floor((available - (cols - 1) * ImGui.GetStyle().ItemSpacing.X) / cols);
        DrawStandingsBanner(visible ? board : null, visible ? season : null, category.Name, category.Unit);
        ImGui.BeginDisabled(busy);
        for (var i = 0; i < Boards.Length; i++)
        {
            if (i % cols != 0) ImGui.SameLine();
            if (DrawCompanionSegment(Boards[i].Name, i == leaderboardIndex, width) && i != leaderboardIndex)
                OpenLeaderboard(i, Boards[i].Key == "rogue" || category.Key == "rogue" ? null : leaderboardSeason);
        }
        ImGui.EndDisabled();
        OnlineText(category.Detail, CompanionMuted);
        if (!visible || board is null || season is null)
        {
            ImGui.TextDisabled(leaderboardRequested || backgroundRefreshing ? "Loading standings..." : "Standings unavailable. Try Refresh.");
            return;
        }
        if (!fresh) ImGui.TextDisabled("Last known standings. Trainer Codes are hidden until refreshed.");
        if (board.TrackingSince is { } since && board.EndsAt is { } end && since > end.AddMonths(-3))
            OnlineText(since >= end ? "Tracking was unavailable this season." : $"Tracking began {since.LocalDateTime:g}.", PokemonYellow);
        if (board.Entries.Count == 0)
        {
            ImGui.TextDisabled(category.Key == "rogue" ? "No finished Endless runs yet." : "No qualifying results for this season.");
            if (category.Key == "rogue") DrawRogueHistory(rogueState);
            return;
        }
        const int pageSize = StandingsPageSize;
        if (board.Entries.Count > pageSize) DrawPager("Standings", ref leaderboardPage, board.Entries.Count, pageSize);
        var showRecord = category.Key is "points" or "ranked" && available >= 490 * scale;
        ImGui.PushStyleVar(ImGuiStyleVar.CellPadding, new Vector2(8, 6) * scale);
        if (ImGui.BeginTable("SeasonStandings", showRecord ? 5 : 3, ImGuiTableFlags.RowBg | ImGuiTableFlags.BordersOuter | ImGuiTableFlags.SizingStretchProp))
        {
            ImGui.TableSetupColumn("Place", ImGuiTableColumnFlags.WidthFixed, 48 * scale);
            ImGui.TableSetupColumn("Trainer", ImGuiTableColumnFlags.WidthStretch);
            if (showRecord)
            {
                ImGui.TableSetupColumn("Rank", ImGuiTableColumnFlags.WidthFixed, 54 * scale);
                ImGui.TableSetupColumn("W / L / D", ImGuiTableColumnFlags.WidthFixed, 126 * scale);
            }
            ImGui.TableSetupColumn(category.Unit, ImGuiTableColumnFlags.WidthFixed, 90 * scale);
            ImGui.TableHeadersRow();
            var start = leaderboardPage * pageSize;
            for (var i = start; i < Math.Min(start + pageSize, board.Entries.Count); i++)
            {
                var row = board.Entries[i];
                ImGui.TableNextRow();
                if (row.IsMe) ImGui.TableSetBgColor(ImGuiTableBgTarget.RowBg0, ImGui.GetColorU32(new Vector4(.17f, .27f, .38f, 1)));
                ImGui.TableNextColumn();
                var medal = row.Place switch { 1 => CommandGold, 2 => new Vector4(.8f, .89f, 1, 1), 3 => new Vector4(1, .68f, .48f, 1), _ => CompanionMuted };
                ImGui.TextColored(medal, $"#{row.Place}");
                ImGui.TableNextColumn();
                if (!fresh) ImGui.TextDisabled(row.IsMe ? "You" : "Trainer");
                else if (row.IsMe) ImGui.TextColored(CompanionAccent, row.Code is null ? "You (private)" : $"{row.Code} (you)");
                else if (row.Code is null) ImGui.TextDisabled("Private trainer");
                else ImGui.TextUnformatted(row.Code);
                if (showRecord)
                {
                    ImGui.TableNextColumn();
                    ImGui.TextUnformatted(row.Rank ?? "");
                    ImGui.TableNextColumn();
                    ImGui.TextUnformatted($"{row.Wins} / {row.Losses} / {row.Draws}");
                }
                ImGui.TableNextColumn();
                ImGui.TextColored(row.IsMe ? CompanionAccent : Vector4.One, $"{row.Score:N0}");
            }
            ImGui.EndTable();
        }
        ImGui.PopStyleVar();
        OnlineText("Only trainers sharing their Trainer Card display a vanity code or UID.", CompanionMuted);
        if (category.Key == "rogue") DrawRogueHistory(rogueState);
    }

    private void DrawStandingsBanner(LeaderboardDto? board, HallSeasonDto? season, string title, string unit)
    {
        var scale = CompanionScale;
        var line = ImGui.GetTextLineHeight();
        var min = ImGui.GetCursorScreenPos();
        var size = new Vector2(ImGui.GetContentRegionAvail().X, line * 3.5f + 36 * scale);
        ImGui.Dummy(size);
        var max = min + size;
        var draw = ImGui.GetWindowDrawList();
        var shade = ImGui.GetColorU32(new Vector4(.055f, .083f, .167f, 1));
        draw.AddRectFilled(min, max, shade);
        DrawStadiumImage(min, max, .15f, .50f);
        draw.AddRectFilledMultiColor(min, max, shade, 0x70140703, 0x70140703, shade);
        var x = min.X + 14 * scale;
        var y = min.Y + 10 * scale;
        var width = size.X - 28 * scale;
        var when = season?.Active == true && board?.EndsAt is { } end ? SeasonTimeLeft(end)
            : board?.RankedFinalized == false ? "Results pending" : "Archive";
        var caption = season is null ? "LEADERBOARDS" : board?.Category == "rogue" ? "ALL TIME" : $"{LobbySeasonName(season.Name)}   /   {when}";
        LobbyLabel(new(x, y), width, caption, CommandGold);
        y += line + 8 * scale;
        LobbyLabel(new(x, y), width, title + "   /   Top 100", Vector4.One, 1.4f);
        y += line * 1.4f + 8 * scale;
        var mine = board?.Mine;
        var result = mine is null ? "Unranked" : $"#{mine.Place:N0}   /   {mine.Score:N0} {unit.ToLowerInvariant()}";
        if (board is not null) LobbyLabel(new(x, y), width, "Your place   " + result, CompanionAccent);
    }
}
