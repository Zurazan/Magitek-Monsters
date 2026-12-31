using System;
using System.Linq;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using MagitekMonsters.Models;
using MagitekMonsters.Services;

namespace MagitekMonsters.Windows;

public sealed partial class MainWindow
{
    private FieldReportsDto? fieldReports;
    private DateTimeOffset fieldReportsLoadedAt;
    private DateTimeOffset nextFieldReportsAt;
    private DateTimeOffset fieldReportRetryAt;
    private FieldReportDto? trackedReport;
    private FieldReportDto? highlightedReport;
    private static readonly string[] ReportHighlights = ["Wishlist", "Rare sightings", "All", "Off"];

    private void ResetFieldReports()
    {
        fieldReports = null;
        trackedReport = highlightedReport = null;
        nextFieldReportsAt = fieldReportRetryAt = default;
    }

    private DateTimeOffset FieldNow => fieldReports is { } board
        ? board.ServerTime + (DateTimeOffset.UtcNow - fieldReportsLoadedAt) : DateTimeOffset.UtcNow;

    private int ActiveReportCount()
    {
        if (fieldReports is null) return 0;
        var now = FieldNow;
        var count = 0;
        foreach (var report in fieldReports.Reports)
            if (report.EndsAt > now) count++;
        return count;
    }

    private FieldReportDto? LocalFieldReport(uint territory)
    {
        if (fieldReports is not null)
            foreach (var report in fieldReports.Reports)
                if (report.TerritoryId == territory && report.EndsAt > FieldNow) return report;
        return null;
    }

    private void RefreshFieldReports()
    {
        var now = DateTimeOffset.UtcNow;
        if (now < fieldReportRetryAt) return;
        uint? reveal = null;
        if (fieldReports is not null)
            foreach (var report in fieldReports.Reports)
                if (report is { Rare: true, Species: null } && report.EndsAt > FieldNow &&
                    report.TerritoryId == Plugin.ClientState?.TerritoryType) reveal = (uint)report.TerritoryId;
        if (reveal is null && now < nextFieldReportsAt) return;
        FetchFieldReports(reveal);
    }

    private void FetchFieldReports(uint? reveal)
    {
        RunBackground(async token =>
        {
            var board = await plugin.Api.GetFieldReports(reveal, token);
            return () => ApplyFieldReports(board);
        }, () => fieldReportRetryAt = DateTimeOffset.UtcNow.AddSeconds(30),
            until => ExtendRetry(ref fieldReportRetryAt, until), deferLiveUpdates: false);
    }

    private void ApplyFieldReports(FieldReportsDto board)
    {
        // Keep a visitor identified for this session after leaving the area.
        for (var i = 0; i < board.Reports.Length; i++)
        {
            var report = board.Reports[i];
            if (report.Species is null && fieldReports?.Reports.FirstOrDefault(r =>
                r.Rare && r.EndsAt == report.EndsAt && r.TerritoryId == report.TerritoryId) is { Species: not null } known)
                board.Reports[i] = known;
        }
        fieldReports = board;
        fieldReportsLoadedAt = DateTimeOffset.UtcNow;
        nextFieldReportsAt = fieldReportsLoadedAt.AddSeconds(Math.Clamp(board.RefreshAfterSeconds, 1, 900));
        if (trackedReport is { } tracked)
            trackedReport = board.Reports.FirstOrDefault(r => r.Rare == tracked.Rare && r.EndsAt == tracked.EndsAt);
        UpdateReportHighlight();
    }

    private void UpdateReportHighlight() =>
        highlightedReport = fieldReports?.Reports.FirstOrDefault(r => r.EndsAt > FieldNow && HighlightReport(r));

    private bool HighlightReport(FieldReportDto report) => plugin.Configuration.FieldReportHighlights switch
    {
        0 => report.Species is { } name && CollectionWishlist.MatchAppearance(LocalWishlist(), name) != WishlistAvailability.None,
        1 => report.Rare,
        2 => true,
        _ => false
    };

    private static string ReportName(FieldReportDto report) => report.Species is { } name
        ? SpeciesDisplayCatalog.Name(name) : $"Unknown {report.Type}-type";

    private static string ReportTitle(bool rare) => rare ? "Rare Sighting" : "Mass Outbreak";

    private static Vector4 ReportAccent(bool rare) => rare ? new(.81f, .69f, 1, 1) : new(1, .76f, .45f, 1);

    private static string ReportTime(FieldReportDto report, DateTimeOffset now)
    {
        var minutes = Math.Max(1, (int)Math.Ceiling((report.EndsAt - now).TotalMinutes));
        return minutes >= 60 ? $"{minutes / 60}h {minutes % 60:00}m" : $"{minutes}m";
    }

    private HeaderRegion DrawFieldReportHeader(Vector2 origin, HeaderRegion region)
    {
        var count = ActiveReportCount();
        if (count == 0) return region;
        var now = FieldNow;
        if (highlightedReport?.EndsAt <= now) UpdateReportHighlight();
        var focus = trackedReport?.EndsAt > now ? trackedReport : highlightedReport;
        var scale = CompanionScale;
        var label = $"Field reports ({count})";
        var maxLabelWidth = region.Width - 94 * scale;
        var single = count == 1 ? fieldReports?.Reports.FirstOrDefault(report => report.EndsAt > now) : null;
        if (plugin.Configuration.FieldReportHighlights != 3)
        {
            var title = single is not null ? ReportTitle(single.Rare) : "Outbreak + Sighting";
            if (ImGui.CalcTextSize(title).X <= maxLabelWidth) label = title;
        }
        if (focus is not null)
        {
            var summary = $"{ReportName(focus)} · {focus.TerritoryName} · {ReportTime(focus, now)} left";
            if (ImGui.CalcTextSize(summary).X + 66 * scale <= maxLabelWidth) label = summary;
        }
        var width = ImGui.CalcTextSize(label).X + 18 * scale;
        if (region.Width < width + 76 * scale) return region;
        ImGui.SetCursorScreenPos(origin + new Vector2(region.X + region.Width - width, region.Y));
        if (DrawAccentButton(label + "###FieldReportHeader", new Vector2(width, region.Height),
            focus is null ? CompanionAccent : PokemonYellow)) ImGui.OpenPopup("FieldReportList");
        if (ImGui.IsItemHovered()) ImGui.SetTooltip((focus ?? single) is { } report
            ? $"{ReportTitle(report.Rare)}\n{ReportName(report)} · {report.TerritoryName} · {ReportTime(report, now)} left"
            : "View active field reports and pin a location.");
        DrawFieldReportPopup();
        return region with { Width = region.Width - width - 10 * scale };
    }

    private void DrawFieldReportPopup(bool settingsOnly = false)
    {
        ImGui.SetNextWindowSize(new Vector2(Math.Min(500 * CompanionScale, ImGui.GetIO().DisplaySize.X * .94f), 0));
        if (!ImGui.BeginPopup(settingsOnly ? "FieldReportSettings" : "FieldReportList")) return;
        ImGui.TextColored(CompanionAccent, "FIELD REPORTS");
        if (!settingsOnly) DrawFieldReportCards((uint)(Plugin.ClientState?.TerritoryType ?? 0), allowJoin: false);
        ImGui.TextWrapped("Join a Mass Outbreak in its area for guaranteed encounters, even without Tracking. Normal shiny odds apply.");
        ImGui.TextWrapped("Visit a Rare Sighting to identify the visitor. Each search there has a 20% chance to find it, even while Tracking.");
        ImGui.TextWrapped("Rare visitors get 3× shiny rolls, at least 3 perfect IVs and a 50% chance of a hidden ability if available.");
        ImGui.Separator();
        DrawReportHighlights();
        ImGui.EndPopup();
    }

    private void DrawFieldReportCards(uint territory, bool allowJoin)
    {
        var now = FieldNow;
        FieldReportDto? outbreak = null, sighting = null;
        if (fieldReports is not null)
            foreach (var report in fieldReports.Reports)
            {
                if (report.EndsAt <= now) continue;
                if (report.Rare) sighting = report;
                else outbreak = report;
            }

        var scale = CompanionScale;
        var width = ImGui.GetContentRegionAvail().X;
        var gap = 8 * scale;
        var pair = width >= 440 * scale;
        var size = new Vector2(pair ? (width - gap) / 2 : width, 88 * scale);
        DrawFieldReportCard(outbreak, false, territory, now, size, allowJoin);
        if (pair) ImGui.SameLine(0, gap);
        DrawFieldReportCard(sighting, true, territory, now, size, allowJoin);
    }

    private void DrawFieldReportCard(FieldReportDto? report, bool rare, uint territory, DateTimeOffset now, Vector2 size, bool allowJoin)
    {
        var scale = CompanionScale;
        var start = ImGui.GetCursorScreenPos();
        var end = start + size;
        var draw = ImGui.GetWindowDrawList();
        var accent = ReportAccent(rare);
        var here = report?.TerritoryId == territory;
        var pinned = report is not null && trackedReport == report;
        var joined = report is not null && joinedOutbreak == report;
        var active = report is not null;
        var right = end.X - 10 * scale;
        var compact = size.X < 296 * scale;
        var art = (compact ? 25 : size.X >= 365 * scale ? 57 : 42) * scale;
        var nameX = start.X + art + 19 * scale;
        var x = compact ? start.X + 10 * scale : nameX;
        var line = ImGui.GetTextLineHeight();
        var title = ReportTitle(rare);
        var top = start.Y + (active ? 8 : 21) * scale;
        var nameY = top + 23 * scale;
        ImGui.PushID(rare ? "RareSighting" : "MassOutbreak");
        draw.AddRectFilled(start, end, ImGui.GetColorU32(Vector4.Lerp(CompanionSurface, accent, active ? .14f : .018f)), 5 * scale);
        draw.AddRect(start, end, ImGui.GetColorU32(pinned || joined ? accent : active ? accent with { W = .65f } : CompanionPanelBorder), 5 * scale);
        draw.AddRectFilled(start + new Vector2(0, 3 * scale), new(start.X + 3 * scale, end.Y - 3 * scale),
            ImGui.GetColorU32(accent with { W = active ? 1f : .46f }));
        var center = new Vector2(start.X + 10 * scale + art / 2, compact ? nameY + line / 2 : start.Y + size.Y / 2);
        if (report?.Species is { } species)
            DrawPokemonImageAt(species, false, center - new Vector2(art / 2), new Vector2(art));
        else
        {
            var side = Math.Min(art, 38 * scale);
            EmeraldUi.Draw(rare ? "item/dreamball" : "item/repeatball", center - new Vector2(side / 2), new Vector2(side),
                tint: active ? uint.MaxValue : ImGui.GetColorU32(Vector4.One with { W = .58f }));
        }

        var clock = report is null ? "" : ReportTime(report, now) + " left";
        var timeWidth = ImGui.CalcTextSize(clock).X;
        ImGui.SetCursorScreenPos(new(x, top));
        DrawClippedText(title, right - x - timeWidth - 5 * scale, active ? accent : accent with { W = .83f });
        if (report is null)
        {
            var status = fieldReportRetryAt > DateTimeOffset.UtcNow ? "Checking again soon" :
                fieldReports is null ? "Checking reports..." : rare ? "No sightings right now" : "No outbreak right now";
            ImGui.SetCursorScreenPos(new(nameX, nameY));
            DrawClippedText(status, right - nameX, CompanionMuted);
        }
        else
        {
            draw.AddText(new(right - timeWidth, top), ImGui.GetColorU32(accent), clock);
            var name = report.Species is null ? here ? "Identifying..." : "Visit to reveal" : ReportName(report);
            var wanted = report.Species is { } known && AdventureWishlistLabel(known).Length > 0;
            if (wanted) name = "★ " + name;
            var textWidth = ImGui.CalcTextSize(name).X;
            var types = report.Species is { } revealed ? SpeciesDisplayCatalog.Get(revealed)?.Types : null;
            var badgeSpace = right - nameX - textWidth;
            var badges = types is { Length: > 1 } && badgeSpace >= 77 * scale ? 2 :
                report.Species is null || badgeSpace >= 40 * scale ? 1 : 0;
            ImGui.SetCursorScreenPos(new(nameX, nameY));
            DrawClippedText(name, right - nameX - (badges == 0 ? 0 : badges * 37 + 3) * scale, wanted ? PokemonYellow : Vector4.One);
            for (var i = 0; i < badges; i++)
            {
                var badgeX = Math.Min(nameX + textWidth + 8 * scale, right - 32 * scale) + i * 37 * scale;
                DrawInlineType(badges == 2 ? types![i] : report.Type, new(badgeX, nameY), 32 * scale, Vector4.One);
            }

            var buttonTop = end.Y - 34 * scale;
            var pinWidth = Math.Max(49 * scale, ImGui.CalcTextSize("Unpin").X + 16 * scale);
            var actionX = right - pinWidth;
            ImGui.SetCursorScreenPos(new(actionX, buttonTop));
            if (DrawAccentButton(pinned ? "Unpin" : "Pin", new(pinWidth, 26 * scale), pinned ? PokemonYellow : accent))
                trackedReport = pinned ? null : report;
            if (ImGui.IsItemHovered()) ImGui.SetTooltip(pinned ? "Remove from the header." : "Show this location and time remaining on other tabs.");
            if (!rare && here && allowJoin)
            {
                var label = joined ? "Leave" : "Join";
                if (size.X >= 400 * scale) label += " outbreak";
                var width = ImGui.CalcTextSize(label).X + 22 * scale;
                actionX -= width + 6 * scale;
                ImGui.SetCursorScreenPos(new(actionX, buttonTop));
                ImGui.BeginDisabled(adventureOffer is not null || busy);
                if (DrawAccentButton(label, new(width, 26 * scale), joined ? PokemonGreen : accent))
                {
                    joinedOutbreak = joined ? null : report;
                    adventureWishlistOnly = adventureNotCaughtOnly = false;
                    inspectedSpecies = 0;
                    walk = default;
                }
                ImGui.EndDisabled();
                if (ImGui.IsItemHovered(ImGuiHoveredFlags.AllowWhenDisabled))
                    ImGui.SetTooltip(adventureOffer is not null ? "Finish or ignore the current encounter first." :
                        joined ? "Return to your previous encounter mode." : "Guaranteed encounters, even before Tracking unlocks. Normal shiny odds apply.");
            }
            var location = !here ? report.TerritoryName : rare ? "Here · 20% per search" : joined ? "Joined · 100%" : "In this area";
            if (here && ImGui.CalcTextSize(location).X > actionX - x - 6 * scale)
                location = rare ? "Here · 20%" : joined ? "Joined" : "Here";
            ImGui.SetCursorScreenPos(new(x, buttonTop + (26 * scale - line) / 2));
            DrawClippedText(location, actionX - x - 6 * scale, here ? PokemonGreen : Vector4.One);
            if (ImGui.IsItemHovered()) ImGui.SetTooltip(report.TerritoryName + "\n" + (rare
                ? report.Species is null ? "Visit the area to identify the visitor. 20% chance per search." : "20% chance per search, even while Tracking."
                : "Join in the reported area for guaranteed encounters."));
        }
        ImGui.SetCursorScreenPos(start);
        ImGui.Dummy(size);
        ImGui.PopID();
    }

    private void DrawReportHighlights()
    {
        var right = ImGui.GetCursorScreenPos().X + ImGui.GetContentRegionAvail().X;
        ImGui.TextColored(CompanionMuted, "Highlight in header");
        for (var i = 0; i < ReportHighlights.Length; i++)
        {
            SameLineIfFits(ReportHighlights[i], right);
            if (!DrawAccentSmallButton(ReportHighlights[i] + "##ReportHighlight", plugin.Configuration.FieldReportHighlights == i
                ? PokemonYellow : CompanionMuted)) continue;
            plugin.Configuration.FieldReportHighlights = i;
            UpdateReportHighlight();
            plugin.Configuration.Save();
        }
    }
}
