using System;
using System.Globalization;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using MagitekMonsters.Models;
using MagitekMonsters.Services;

namespace MagitekMonsters.Windows;

public sealed partial class MainWindow
{
    private static string LobbySeasonName(string name, bool shortMonth = false)
    {
        if (name.StartsWith("Ranked ", StringComparison.Ordinal)
            && DateTime.TryParseExact(name[7..], "yyyy-MM", CultureInfo.InvariantCulture, DateTimeStyles.None, out var month))
            return month.ToString(shortMonth ? "MMMM" : "MMMM yyyy", CultureInfo.InvariantCulture);
        return name;
    }

    private static void LobbyLabel(Vector2 at, float width, string text, Vector4 color, float factor = 1)
    {
        if (width <= 0 || text.Length == 0) return;
        var draw = ImGui.GetWindowDrawList();
        var font = ImGui.GetFont();
        var size = ImGui.GetFontSize() * factor;
        if (ImGui.CalcTextSize(text).X * factor > width)
        {
            var limit = width / factor - ImGui.CalcTextSize("...").X;
            var count = text.Length;
            while (count > 0 && ImGui.CalcTextSize(text.AsSpan(0, count)).X > limit) count--;
            if (count > 0 && char.IsHighSurrogate(text[count - 1])) count--;
            text = string.Concat(text.AsSpan(0, count), "...");
        }
        draw.AddText(font, size, at, ImGui.GetColorU32(color), text);
    }

    private void DrawStadiumBanner(PvpProfileDto profile, int mode)
    {
        var scale = CompanionScale;
        var line = ImGui.GetTextLineHeight();
        var width = ImGui.GetContentRegionAvail().X;
        var narrow = width < 525 * scale;
        var height = Math.Max((narrow ? 145 : 165) * scale, line * 5 + 56 * scale);
        var min = ImGui.GetCursorScreenPos();
        var size = new Vector2(width, height);
        var max = min + size;
        ImGui.Dummy(size);
        var end = DateTimeOffset.TryParse(profile.Season.EndsAt, out var expiry) ? SeasonTimeLeft(expiry) : "";
        if (mode == 1 && ImGui.IsItemHovered())
            ImGui.SetTooltip(profile.Season.Name + (end.Length == 0 ? "" : $"\nEnds {expiry.LocalDateTime:g}"));
        var draw = ImGui.GetWindowDrawList();
        draw.PushClipRect(min, max, true);
        var shade = ImGui.GetColorU32(new Vector4(.055f, .083f, .167f, 1));
        draw.AddRectFilled(min, max, shade);
        DrawStadiumImage(min, max, .059f, .637f);
        var fade = min.X + width * (narrow ? .46f : .22f);
        draw.AddRectFilled(min, new(fade, max.Y), shade);
        draw.AddRectFilledMultiColor(new(fade, min.Y), new(min.X + width * (narrow ? .83f : .72f), max.Y), shade, 0, 0, shade);
        var (left, right) = mode switch
        {
            1 => ("Lucario", "Garchomp"),
            2 => ("Espeon", "Umbreon"),
            _ => ("Pikachu", "Sylveon")
        };
        if (!narrow) DrawStadiumFighter(left, min + size * new Vector2(.565f, .91f), Math.Min(width * .24f, height * .56f), flip: true);
        DrawStadiumFighter(right, min + size * new Vector2(narrow ? .83f : .855f, .835f), Math.Min(width * (narrow ? .32f : .24f), height * .77f));
        var pad = (narrow ? 12 : 22) * scale;
        var x = min.X + pad;
        var y = min.Y + (height - (mode == 1 ? 4.7f : 4.35f) * line - 32 * scale) / 2;
        var textWidth = width * (narrow ? .64f : .46f) - pad;
        var heading = mode switch { 1 => LobbySeasonName(profile.Season.Name).ToUpperInvariant(), 2 => "DIRECT CHALLENGE", _ => "UNRANKED" };
        LobbyLabel(new(x, y), textWidth, heading, CommandGold);
        y += line + 8 * scale;
        var title = mode switch { 1 => $"Rank {profile.Rank}", 2 => "Friendly battle", _ => "Casual battle" };
        var factor = Math.Min(1.7f, textWidth / Math.Max(1, ImGui.CalcTextSize(title).X));
        LobbyLabel(new(x, y), textWidth, title, Vector4.One, factor);
        y += 1.7f * line + 9 * scale;
        if (mode == 1)
        {
            var numeric = profile.NextRankAt is int next ? $"{profile.RankPoints:N0} / {next:N0} pts" : $"{profile.RankPoints:N0} pts";
            var ranks = pvpStatus!.Ranks;
            var index = ranks.IndexOf(profile.Rank);
            var target = profile.NextRankAt is null ? "Highest rank" : index >= 0 && index + 1 < ranks.Count ? "Rank " + ranks[index + 1] + " >" : "";
            var barWidth = Math.Min(300 * scale, textWidth);
            LobbyLabel(new(x, y), textWidth, numeric, Vector4.One);
            var targetWidth = ImGui.CalcTextSize(target).X;
            if (targetWidth + ImGui.CalcTextSize(numeric).X + 8 * scale <= barWidth)
                LobbyLabel(new(x + barWidth - targetWidth, y), targetWidth, target, Vector4.One);
            y += line + 6 * scale;
            var progress = profile.NextRankAt is int threshold
                ? Math.Clamp((profile.RankPoints - profile.CurrentRankStart) / (float)Math.Max(1, threshold - profile.CurrentRankStart), 0, 1) : 1f;
            draw.AddRectFilled(new(x, y), new(x + barWidth, y + 6 * scale), ImGui.GetColorU32(CompanionPanelBorder), 2 * scale);
            if (progress > 0) draw.AddRectFilled(new(x, y), new(x + barWidth * progress, y + 6 * scale), ImGui.GetColorU32(CommandGold), 2 * scale);
            y += 13 * scale;
            var record = $"{profile.RankedWins} W   {profile.RankedDraws} D   {profile.RankedLosses} L";
            if (ImGui.CalcTextSize(record + "     " + end).X <= textWidth) record += "     " + end;
            else if (end.Length > 0) record = end;
            LobbyLabel(new(x, y), textWidth, record, Vector4.One);
        }
        else
        {
            LobbyLabel(new(x, y), textWidth, mode == 2 ? "Invite a friend or enter a UID." : "Test your team without risking rank.", Vector4.One);
            LobbyLabel(new(x, y + line + 5 * scale), textWidth, mode == 2 ? "No season points at stake." :
                $"{profile.CasualWins} W   {profile.CasualDraws} D   {profile.CasualLosses} L", Vector4.One);
        }
        draw.PopClipRect();
        draw.AddRect(min, max, ImGui.GetColorU32(CompanionAccent with { W = .45f }), 4 * scale);
    }

    private static void DrawStadiumImage(Vector2 min, Vector2 max, float top, float bottom)
    {
        if (Plugin.TextureProvider?.GetFromManifestResource(typeof(MainWindow).Assembly, "MagitekMonsters.Battlefields.Stadium.png")?.GetWrapOrDefault() is { } art)
            ImGui.GetWindowDrawList().AddImage(art.Handle, min, max, new(0, top), new Vector2(1, bottom));
    }

    private void DrawStadiumFighter(string species, Vector2 feet, float side, bool shiny = false, string? gender = null, bool flip = false)
    {
        if (Plugin.TextureProvider is null || GetFrontSprite(species, shiny, gender) is not { } sprite) return;
        var draw = ImGui.GetWindowDrawList();
        var fitted = sprite.Region.Fit(new(side));
        for (var i = 0; i < 24; i++)
        {
            var (sin, cos) = MathF.SinCos(i * MathF.Tau / 24);
            draw.PathLineTo(feet + new Vector2(fitted.X * .53f * cos, side * .04f * sin));
        }
        draw.PathFillConvex(ImGui.GetColorU32(new Vector4(.025f, .03f, .09f, .69f)));
        DrawSpriteRegion(sprite.Texture, sprite.Region, feet - new Vector2(fitted.X / 2, fitted.Y), fitted, uint.MaxValue, flip);
    }

    private void DrawHallSpotlight(PvpProfileDto profile, float height)
    {
        var preview = hallPreviewSeason == profile.Season.Id ? hallPreview : null;
        var season = preview?.Season;
        var first = preview?.First;
        var fresh = DateTimeOffset.UtcNow < hallPreviewFreshUntil;
        var card = fresh ? first?.Card : null;
        var scale = CompanionScale;
        var line = ImGui.GetTextLineHeight();
        var min = ImGui.GetCursorScreenPos();
        var size = new Vector2(ImGui.GetContentRegionAvail().X, Math.Max(height, 6 * line + 34 * scale));
        var max = min + size;
        var clicked = ImGui.InvisibleButton("OpenRankedHall", size);
        var hover = ImGui.IsItemHovered();
        if (hover) ImGui.SetMouseCursor(ImGuiMouseCursor.Hand);
        if (clicked) OpenHall(season?.Id);
        if (!ImGui.IsItemVisible()) return;
        var draw = ImGui.GetWindowDrawList();
        var gold = new Vector4(1, .85f, .56f, 1);
        draw.PushClipRect(min, max, true);
        TrainerCardArtwork.DrawBackground(draw, PodiumBackground(card, 1), min, max, false);
        var dark = ImGui.GetColorU32(new Vector4(.045f, .06f, .13f, .87f));
        draw.AddRectFilledMultiColor(min, new(min.X + size.X * .88f, max.Y), dark, 0, 0, dark);
        var side = card?.Partner is not null ? Math.Min(size.X * .30f, size.Y * .74f) : 0;
        if (card?.Partner is { } p && Plugin.TextureProvider is not null)
        {
            var mon = new PokemonDto { Species = p.Species, Form = p.Form, Shiny = p.Shiny };
            DrawPokemonImageAt(mon.Appearance, p.Shiny, new(max.X - side - 9 * scale, min.Y + (size.Y - side) / 2), new(side), p.Gender);
        }
        var x = min.X + 14 * scale;
        var y = min.Y + (size.Y - 4.25f * line - 23 * scale) / 2;
        var available = size.X - 28 * scale - side;
        var icon = 1.42f * line;
        DrawAchievementIconAt(TrainerCard.Podium[0].Id, new(x, y - .21f * line), new(icon));
        LobbyLabel(new(x + icon + 4 * scale, y), available - icon - 4 * scale, "HALL OF FAME", gold);
        y += line + 6 * scale;
        var archived = season is { Active: false };
        var title = archived ? LobbySeasonName(season!.Name, true) + (first is null ? " podium" : " champion")
            : first is null ? "Season podium" : "Season leader";
        if (archived && ImGui.CalcTextSize(title).X * 1.1f > available) title = first is null ? "Past podium" : "Past champion";
        LobbyLabel(new(x, y), available, title, Vector4.One, Math.Clamp(available / Math.Max(1, ImGui.CalcTextSize(title).X), 1, 1.25f));
        y += 1.25f * line + 5 * scale;
        var detail = first is null ? "Standings and rewards"
            : $"{(fresh ? card?.DisplayName ?? "Private trainer" : "Trainer")} · {first.Points:N0} pts";
        LobbyLabel(new(x, y), available, detail, Vector4.One);
        LobbyLabel(new(x, y + line + 12 * scale), available, "View podium  >", gold);
        draw.PopClipRect();
        draw.AddRect(min, max, ImGui.GetColorU32(gold with { W = hover ? 1f : .65f }), 4 * scale, ImDrawFlags.None, hover ? 2 * scale : 1);
        if (hover && season is not null) ImGui.SetTooltip($"{season.Name}\n{detail}");
    }
}
