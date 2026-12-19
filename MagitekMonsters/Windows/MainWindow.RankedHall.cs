using System;
using System.Collections.Generic;
using System.Linq;
using System.Net.Http;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using MagitekMonsters.Models;
using MagitekMonsters.Services;

namespace MagitekMonsters.Windows;

public sealed partial class MainWindow
{
    private bool hallOpen, hallPending, hallLoadRequested;
    private RankedHallDto? hall;
    private string? requestedHallSeason, hallError;
    private TrainerProfileDto? hallCard;
    private int hallCardPlace;
    private DateTimeOffset hallFreshUntil, hallRetry, hallBackoff;
    private sealed record HallPreview(HallSeasonDto Season, HallEntryDto? First);
    private HallPreview? hallPreview;
    private string? hallPreviewSeason;
    private DateTimeOffset hallPreviewRetry, hallPreviewFreshUntil;

    private bool ShouldRefreshHallPreview(DateTimeOffset now) =>
        IsOpen && mainSection == 4 && !hallOpen && !pvpRecoveryPending
        && pvpStatus is { State: "idle", Battle: null } status
        && now >= hallBackoff && (hallPreviewSeason != status.Profile.Season.Id || now >= hallPreviewRetry);

    private static HallSeasonDto? FeaturedSeason(RankedHallDto standings) =>
        standings.Seasons.FirstOrDefault(season => !season.Active)
        ?? standings.Seasons.FirstOrDefault(season => season.Id == standings.SeasonId);

    private void BackgroundHallPreview(string activeId)
    {
        if (hallPreviewSeason != activeId) hallPreview = null;
        hallPreviewSeason = activeId;
        RunBackground(async token =>
        {
            var standings = await plugin.Api.GetHallPreview(token);
            var season = FeaturedSeason(standings);
            var preview = season is not null && season.Id == standings.SeasonId
                ? new HallPreview(season, standings.Entries.FirstOrDefault(e => e.Place == 1)) : null;
            return () =>
            {
                if (pvpStatus?.Profile.Season.Id != activeId) return;
                hallPreview = preview;
                hallPreviewRetry = hallPreviewFreshUntil = DateTimeOffset.UtcNow + PublicCardFreshness;
            };
        }, () => hallPreviewRetry = DateTimeOffset.UtcNow.AddSeconds(15),
            until => ExtendRetry(ref hallBackoff, until),
            deferLiveUpdates: false);
    }

    private void CloseHall()
    {
        hallOpen = hallPending = hallLoadRequested = false;
        requestedHallSeason = hallError = null;
        hall = null;
        hallCard = null;
    }

    private void OpenHall(string? season = null)
    {
        if (busy) return;
        hallOpen = true;
        hallPending = false;
        hallLoadRequested = false;
        hallRetry = default;
        requestedHallSeason = season;
        hallError = null;
        hall = null;
        hallCard = null;
        if (DateTimeOffset.UtcNow < hallBackoff)
        {
            hallLoadRequested = true;
            return;
        }
        Run(async () =>
        {
            RankedHallDto result;
            try { result = await InSession(plugin.Api.GetRankedHall(season, disposeCancellation.Token)); }
            catch (ApiException ex) when (ex.Code is "podium_pending" or "podium_unavailable")
            {
                if (hallOpen && requestedHallSeason == season) ApplyHallUnavailable(ex);
                return;
            }
            catch (Exception ex) when (!disposeCancellation.IsCancellationRequested
                && ex is HttpRequestException or (OperationCanceledException and not StaleSessionException)
                    or ApiException { StatusCode: 408 or 429 or >= 500 })
            {
                ExtendRetry(ref hallBackoff, ApiRetry.BackgroundRetryAt(DateTimeOffset.UtcNow, ex, 15));
                if (hallOpen && requestedHallSeason == season)
                {
                    hallLoadRequested = true;
                    hallError = "Hall of Fame is temporarily unavailable. Retrying…";
                }
                return;
            }
            if (!hallOpen || requestedHallSeason != season) return;
            if (season is not null && result.SeasonId != season)
            {
                hallError = "Results are unavailable for this season.";
                return;
            }
            ApplyHall(result);
        }, "Loading Hall of Fame...");
    }

    private void ApplyHall(RankedHallDto result)
    {
        if (hallCard is { } selected)
        {
            hallCard = result.SeasonId == hall?.SeasonId
                ? result.Entries.FirstOrDefault(e => e.Card is { } card && (!string.IsNullOrEmpty(selected.TrainerId)
                    ? card.TrainerId == selected.TrainerId : e.Place == hallCardPlace && card.DisplayName == selected.DisplayName))?.Card
                : null;
        }
        hall = result;
        hallPending = hallLoadRequested = false;
        hallError = null;
        hallFreshUntil = DateTimeOffset.UtcNow + PublicCardFreshness;
        if (FeaturedSeason(result) is { } featured && featured.Id == result.SeasonId)
        {
            hallPreview = new(featured, result.Entries.FirstOrDefault(e => e.Place == 1));
            hallPreviewSeason = pvpStatus?.Profile.Season.Id;
            hallPreviewRetry = hallPreviewFreshUntil = hallFreshUntil;
        }
    }

    private void ApplyHallUnavailable(ApiException failure)
    {
        hallLoadRequested = false;
        hallPending = failure.Code == "podium_pending";
        hallRetry = ApiRetry.BackgroundRetryAt(DateTimeOffset.UtcNow, failure, 15);
        hall = null;
        hallCard = null;
        hallError = failure.Message;
    }

    private bool ShouldRefreshHall(DateTimeOffset now) =>
        hallOpen && initialized && !busy && !backgroundRefreshing && now >= hallRetry && now >= hallBackoff
        && (hallLoadRequested || hallPending || hall is not null && now >= hallFreshUntil);

    private void RefreshHall(RankedHallDto? previous)
    {
        var season = requestedHallSeason;
        hallRetry = DateTimeOffset.UtcNow.AddSeconds(15);
        RunBackground(async token =>
        {
            try
            {
                var response = await plugin.Api.GetRankedHall(season, token);
                return () =>
                {
                    if (hallOpen && requestedHallSeason == season && ReferenceEquals(hall, previous)
                        && (season is null || response.SeasonId == season))
                        ApplyHall(response);
                };
            }
            catch (ApiException ex) when (ex.Code is "podium_pending" or "podium_unavailable")
            {
                return () =>
                {
                    if (hallOpen && requestedHallSeason == season && ReferenceEquals(hall, previous)) ApplyHallUnavailable(ex);
                };
            }
        }, () => { }, until => ExtendRetry(ref hallBackoff, until), deferLiveUpdates: false);
    }

    private void DrawRankedHall()
    {
        var now = DateTimeOffset.UtcNow;
        var fresh = now < hallFreshUntil;
        if (ShouldRefreshHall(now)) RefreshHall(hall);
        if (DrawAccentButton(hallCard is null ? "< Battle lobby" : "< Hall of Fame", new Vector2(0, 30 * CompanionScale), CompanionAccent))
        {
            if (hallCard is null) CloseHall();
            else hallCard = null;
            return;
        }
        ImGui.SameLine();
        ImGui.AlignTextToFramePadding();
        ImGui.TextColored(PokemonYellow, hallCard is null ? "HALL OF FAME" : "TRAINER CARD");
        ImGui.Separator();
        if (hallCard is not null)
        {
            if (fresh) DrawTrainerProfilePreview(hallCard);
            else ImGui.TextDisabled("Checking Trainer Card visibility...");
            return;
        }
        var selected = hall?.Seasons.FirstOrDefault(s => s.Id == hall.SeasonId);
        if (hall is null || selected is null)
        {
            ImGui.TextUnformatted(busy ? "Loading standings..." : hallLoadRequested ? "Waiting to refresh standings..." : hallError ?? "No standings available.");
            if (!busy && ImGui.Button("Refresh")) OpenHall(requestedHallSeason);
            if (!busy && requestedHallSeason is not null)
            {
                ImGui.SameLine();
                if (ImGui.Button("Current season")) OpenHall();
            }
            return;
        }
        var scale = CompanionScale;
        var right = ImGui.GetCursorScreenPos().X + ImGui.GetContentRegionAvail().X;
        string? nextSeason = null;
        var index = hall.Seasons.IndexOf(selected);
        ImGui.BeginDisabled(busy);
        if (index + 1 < hall.Seasons.Count)
        {
            if (DrawAccentButton("< Older", Vector2.Zero, CompanionMuted)) nextSeason = hall.Seasons[index + 1].Id;
            ImGui.SameLine();
        }
        if (DrawAccentButton(LobbySeasonName(selected.Name) + "##HallSeason", Vector2.Zero, PokemonYellow))
            ImGui.OpenPopup("Hall seasons");
        if (ImGui.BeginPopup("Hall seasons"))
        {
            foreach (var season in hall.Seasons)
                if (ImGui.Selectable(LobbySeasonName(season.Name) + "##" + season.Id, selected == season)) nextSeason = season.Id;
            ImGui.EndPopup();
        }
        if (index > 1)
        {
            SameLineIfFits("Newer >", right);
            if (DrawAccentButton("Newer >", Vector2.Zero, CompanionMuted)) nextSeason = hall.Seasons[index - 1].Id;
        }
        if (!selected.Active && hall.Seasons.FirstOrDefault(s => s.Active) is { } live)
        {
            SameLineIfFits("Current season", right);
            if (DrawAccentButton("Current season", Vector2.Zero, CompanionAccent)) nextSeason = live.Id;
        }
        SameLineIfFits("Top 100", right);
        if (DrawAccentButton("Top 100", Vector2.Zero, PokemonYellow))
        {
            CloseHall();
            OpenLeaderboard(0, selected.Active ? null : selected.Id);
            ImGui.EndDisabled();
            return;
        }
        SameLineIfFits("Refresh", right);
        if (DrawAccentButton("Refresh", Vector2.Zero, CompanionMuted)) nextSeason = selected.Id;
        ImGui.EndDisabled();
        if (nextSeason is not null) { OpenHall(nextSeason); return; }
        var status = selected.Active ? "Provisional standings" : "Final standings";
        SameLineIfFits(status, right);
        ImGui.AlignTextToFramePadding();
        ImGui.TextColored(CompanionMuted, status);
        if (ImGui.IsItemHovered()) ImGui.SetTooltip("Eligible ranked matches only. At least one win required.\nOrdered by points, then wins, fewer losses and earliest last match.");
        ImGui.Spacing();
        var width = ImGui.GetContentRegionAvail().X;
        if (hall.Entries.Count == 0) ImGui.TextWrapped("The first eligible ranked win of the season opens the podium.");
        var split = width >= 688 * scale;
        foreach (var entry in hall.Entries)
        {
            if (split && entry.Place == 3 && hall.Entries.Any(e => e.Place == 2)) ImGui.SameLine();
            DrawPodiumEntry(fresh ? entry : entry with { Card = null }, split && entry.Place > 1 ? (width - ImGui.GetStyle().ItemSpacing.X) / 2 : width, selected.Active);
        }
        ImGui.Spacing();
        ImGui.TextWrapped("The top three earn ribbons. First place also earns the Season Champion title.");
        OnlineText("Only shared Trainer Cards are visible.", CompanionMuted);
        ImGui.Spacing();
        ImGui.Separator();
        ImGui.Spacing();
        var profile = pvpStatus!.Profile;
        if (selected.Active)
        {
            OnlineText($"YOUR SEASON    /    {profile.RankPoints:N0} points", PokemonYellow);
            if (!string.IsNullOrWhiteSpace(profile.Season.Description)) OnlineText(profile.Season.Description, CompanionMuted);
            DrawRankTokenProgress(profile);
        }
        else if (profile.RankTokens?.History.FirstOrDefault(entry => entry.SeasonId == selected.Id) is { } result)
            OnlineText($"Your result    /    Rank {result.Rank}    /    {result.TotalTokens:N0} RT earned", PokemonYellow);
    }

    private static TrainerCardArtwork.Background PodiumBackground(TrainerProfileDto? card, int place) =>
        TrainerCardArtwork.Backgrounds.GetValueOrDefault(card?.BackgroundId ?? "") ??
        TrainerCardArtwork.Backgrounds[place switch
        {
            2 => "card-background-moonlit-sanctuary",
            3 => "card-background-cherry-blossom",
            _ => "card-background-sunset-coast"
        }];

    private void DrawPodiumEntry(HallEntryDto entry, float width, bool live)
    {
        var card = entry.Card;
        var gold = entry.Place == 1;
        var medal = entry.Place switch { 1 => new Vector4(1, .82f, .43f, 1), 2 => new(.8f, .89f, 1, 1), _ => new(1, .68f, .48f, 1) };
        var scale = CompanionScale;
        var line = ImGui.GetTextLineHeight();
        var height = Math.Max((gold ? 180 : 145) * scale, 8 * line);
        var min = ImGui.GetCursorScreenPos();
        var size = new Vector2(width, height + Math.Max(58 * scale, line * 3.5f));
        var max = min + size;
        var clicked = ImGui.InvisibleButton("##HallPlace" + entry.Place, size);
        if (!ImGui.IsItemVisible()) return;
        var hover = card is not null && ImGui.IsItemHovered();
        if (clicked && card is not null)
        {
            hallCard = card;
            hallCardPlace = entry.Place;
        }
        if (hover) { ImGui.SetMouseCursor(ImGuiMouseCursor.Hand); ImGui.SetTooltip("View Trainer Card"); }
        var draw = ImGui.GetWindowDrawList();
        var scene = PodiumBackground(card, entry.Place);
        var foil = TrainerCardArtwork.Foils.GetValueOrDefault(card?.FoilId ?? "");
        draw.PushClipRect(min, max, true);
        draw.AddRectFilled(min, max, ImGui.GetColorU32(Vector4.Lerp(CompanionSurface, medal, .05f)), 5 * scale);
        var edge = new Vector2(max.X, min.Y + height);
        TrainerCardArtwork.DrawBackground(draw, scene, min, edge, false);
        var shade = ImGui.GetColorU32(new Vector4(.045f, .06f, .13f, .65f));
        draw.AddRectFilledMultiColor(min, edge, shade, 0, 0, shade);
        if (foil is not null) TrainerCardArtwork.DrawFoil(draw, foil, min, max, scale, false);
        var pad = 16 * scale;
        var side = Math.Min(width * .32f, height * .84f);
        if (card?.Partner is { } p)
        {
            var partner = new PokemonDto { Species = p.Species, Form = p.Form, Shiny = p.Shiny };
            DrawPokemonImageAt(partner.Appearance, p.Shiny, new(max.X - side - pad, min.Y + (height - side) / 2), new(side), p.Gender);
        }
        var white = Vector4.One;
        var top = (height - 6 * line) * .5f;
        draw.PushClipRect(min, new(max.X - side - pad, edge.Y), true);
        var ribbon = TrainerCard.Podium[entry.Place - 1];
        DrawAchievementIconAt(ribbon.Id, min + new Vector2(pad, top - .5f * line), new(2 * line));
        var title = gold && live ? "SEASON LEADER" : ribbon.Name.ToUpperInvariant();
        var place = $"#{entry.Place}  {title}";
        var labelWidth = width - side - 2 * pad - 2.5f * line;
        Label(ImGui.CalcTextSize(place).X <= labelWidth ? place : $"#{entry.Place}", pad + 2.5f * line, top, medal);
        Label(card?.DisplayName ?? "Private trainer", pad, top + line * 1.65f, white, gold ? 1.65f : 1.38f);
        if (card is not null) Label(card.Title, pad, top + 3.55f * line, CompanionMuted);
        if (card?.Partner is { } mon) Label($"{(mon.Shiny ? "★ " : "")}{mon.Species}{(mon.Form.Length > 0 ? "-" + mon.Form : "")} / Lv. {mon.Level}", pad, top + 5 * line, white);
        draw.PopClipRect();
        var y = height + (size.Y - height - line * 2.35f) / 2;
        Metric(pad, "Rank", entry.Rank);
        Metric(width * .225f, "Points", $"{entry.Points:N0}");
        Metric(width * .46f, "Record", $"{entry.Wins} W  {entry.Losses} L  {entry.Draws} D");
        if (card is not null) Label(width > 590 * scale ? "Trainer Card  >" : ">", width - (width > 590 * scale ? 114 : 23) * scale, y + .65f * line, medal);
        draw.AddRect(min, max, ImGui.GetColorU32(medal), 5 * scale, ImDrawFlags.None, hover ? 2 * scale : 1);
        draw.PopClipRect();

        void Metric(float x, string key, string value)
        {
            Label(key, x, y, CompanionMuted);
            Label(value, x, y + line * 1.35f, white);
        }
        void Label(string text, float x, float offset, Vector4 color, float factor = 1) =>
            draw.AddText(ImGui.GetFont(), ImGui.GetFontSize() * factor, min + new Vector2(x, offset), ImGui.GetColorU32(color), text);
    }
}
