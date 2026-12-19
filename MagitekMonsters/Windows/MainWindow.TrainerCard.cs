using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Threading;
using Dalamud.Bindings.ImGui;
using MagitekMonsters.Services;
using MagitekMonsters.Models;

namespace MagitekMonsters.Windows;

public sealed partial class MainWindow
{
    private string trainerCardSearch = string.Empty;
    private string trainerCardOwner = string.Empty;

    private void DrawTrainerCard()
    {
        if (trainer is null) return;
        PrepareTrainerCard();
        var preferences = trainerCardDraft!;
        var tabStart = ImGui.GetCursorScreenPos();
        if (!ImGui.BeginTabBar("TrainerCardTabs")) return;
        var cardFlags = openCardAppearance ? ImGuiTabItemFlags.SetSelected : ImGuiTabItemFlags.None;
        if (ImGui.BeginTabItem("Your card", cardFlags))
        {
            openCardAppearance = false;
            var frame = ImGui.GetFrameCount();
            var now = DateTimeOffset.UtcNow;
            if (initialized && frame != lastCardEditorFrame + 1 && now >= nextCardReentryCheck)
            {
                refreshState.Trainer();
                nextCardReentryCheck = now + PublicCardFreshness;
            }
            lastCardEditorFrame = frame;
            var tabWidth = ImGui.CalcTextSize("Your cardProgress & currencyOther trainers").X + 80 * CompanionScale;
            var space = ImGui.GetContentRegionAvail().X;
            var toolsWidth = ImGui.CalcTextSize("Share my cardCopy summary").X + 2 * ImGui.GetFrameHeight() + 24 * CompanionScale;
            var belowTabs = ImGui.GetCursorScreenPos();
            var inline = space > tabWidth + toolsWidth;
            if (inline) ImGui.SetCursorScreenPos(tabStart + new Vector2(space - toolsWidth, 0));
            var shared = preferences.Shared;
            ImGui.BeginDisabled(busy);
            if (ImGui.Checkbox("Share my card", ref shared))
            {
                preferences.Shared = shared;
                SaveTrainerCard();
            }
            ImGui.EndDisabled();
            if (ImGui.IsItemHovered())
                ImGui.SetTooltip("Show your card to other trainers and your vanity code or UID on leaderboards.\nTurning this off hides your Hall of Fame card, including past seasons.");
            ImGui.SameLine();
            if (DrawAccentButton("Copy summary", new Vector2(0, ImGui.GetFrameHeight()), CompanionMuted))
            {
                Interlocked.Exchange(ref pendingClipboard, TrainerCard.Summary(trainer, TrainerCard.Resolve(trainer, preferences, regionalLeagues)));
                SetStatus("Trainer card summary copied.");
            }
            if (inline) ImGui.SetCursorScreenPos(belowTabs);
            DrawYourTrainerCard(preferences);
            ImGui.EndTabItem();
        }
        var progressFlags = openTrainerWallet ? ImGuiTabItemFlags.SetSelected : ImGuiTabItemFlags.None;
        if (ImGui.BeginTabItem("Progress & currency", progressFlags))
        {
            DrawTrainerRecords();
            ImGui.EndTabItem();
        }
        var flags = openTrainerProfileTab ? ImGuiTabItemFlags.SetSelected : ImGuiTabItemFlags.None;
        if (ImGui.BeginTabItem("Other trainers", flags))
        {
            openTrainerProfileTab = false;
            DrawTrainerProfileLookup();
            ImGui.EndTabItem();
        }
        ImGui.EndTabBar();
        DrawSendOutPreview();
    }

    private static Vector4 TrainerCardColor(int color) => color switch
    {
        1 => PokemonRed,
        2 => PokemonGreen,
        3 => PokemonYellow,
        4 => new Vector4(0.64f, 0.42f, 0.92f, 1f),
        5 => new Vector4(1f, 0.46f, 0.70f, 1f),
        6 => new Vector4(0.16f, 0.74f, 0.64f, 1f),
        7 => PokemonOrange,
        8 => new Vector4(0.76f, 0.80f, 0.86f, 1f),
        9 => new Vector4(0.24f, 0.78f, 0.96f, 1f),
        10 => new Vector4(0.72f, 0.65f, 0.96f, 1f),
        11 => new Vector4(0.85f, 0.32f, 0.45f, 1f),
        _ => PokemonBlue
    };

    private void DrawTrainerProfilePreview(TrainerProfileDto card) => DrawCardPreview(card, editable: false);

    private void DrawCardPreview(TrainerProfileDto card, bool editable, PokemonDto? partner = null)
    {
        if (partner is null && card.Partner is not null) partner = new PokemonDto {
            Species = card.Partner.Species, Form = card.Partner.Form, Nickname = card.Partner.Nickname,
            Level = card.Partner.Level, Shiny = card.Partner.Shiny, Gender = card.Partner.Gender };
        var scale = CompanionScale;
        var line = ImGui.GetTextLineHeight();
        var gap = ImGui.GetStyle().ItemSpacing.Y;
        var scene = TrainerCardArtwork.Backgrounds.GetValueOrDefault(card.BackgroundId ?? "");
        var foil = TrainerCardArtwork.Foils.GetValueOrDefault(card.FoilId ?? "");
        var compact = editable && CompactCardEditor();
        var decorated = editable || scene is not null || foil is not null;
        var width = Math.Max(1, ImGui.GetContentRegionAvail().X - 36 * scale);
        var columns = width >= (decorated ? 390 : 620) * scale ? 4 : 2;
        var badgeColumns = Math.Clamp((int)(width / ((decorated ? 142 : 180) * scale)), 1, TrainerCard.MaximumBadges);
        var slotCount = editable ? TrainerCard.MaximumBadges : card.Badges.Count;
        var badgeRows = Math.Max(1, (slotCount + badgeColumns - 1) / badgeColumns);
        var badgeSize = (decorated ? 24 : 36) * scale;
        var badgeRowHeight = decorated && slotCount == 0 ? line : Math.Max(badgeSize, line);
        var artworkHeight = compact ? 90 : editable ? 126 : decorated ? width >= 470 * scale ? 166 : 151 : 112;
        var headerHeight = Math.Max(artworkHeight * scale, (compact ? 4.55f : decorated ? 5.55f : 5) * line + 6 * gap);
        var height = (editable ? 12 : decorated ? 16 : 36) * scale + headerHeight + (4 / columns) * (2 * line + 3 * gap)
            + 2 * line + 6 * gap + badgeRows * (badgeRowHeight + gap);
        var accent = scene is null ? TrainerCardColor(card.Color) : TrainerCardArtwork.Color(scene.Accent);
        var parentDraw = ImGui.GetWindowDrawList();
        var parentMin = parentDraw.GetClipRectMin();
        var parentMax = parentDraw.GetClipRectMax();
        ImGui.PushStyleVar(ImGuiStyleVar.WindowPadding, new Vector2(18, decorated ? 3 : 16) * scale);
        ImGui.PushStyleColor(ImGuiCol.ChildBg, scene is null ? Vector4.Lerp(CompanionSurface, accent, 0.08f) : TrainerCardArtwork.Color(scene.Base));
        ImGui.PushStyleColor(ImGuiCol.Border, scene is null ? accent with { W = 0.65f } : TrainerCardArtwork.Color(scene.Edge));
        if (ImGui.BeginChild("TrainerCardPreview", new Vector2(0, height), true, ImGuiWindowFlags.NoScrollbar | ImGuiWindowFlags.NoScrollWithMouse))
        {
            var headerStart = ImGui.GetCursorPosY();
            if (decorated)
            {
                var artDraw = ImGui.GetWindowDrawList();
                var min = ImGui.GetWindowPos() + Vector2.One;
                var max = ImGui.GetWindowPos() + ImGui.GetWindowSize() - Vector2.One;
                artDraw.PushClipRect(Vector2.Max(parentMin, min), Vector2.Min(parentMax, max), false);
                if (scene is not null)
                    TrainerCardArtwork.DrawBackground(artDraw, scene, min, new(max.X, Math.Min(max.Y, ImGui.GetCursorScreenPos().Y + headerHeight)), false);
                if (foil is not null) TrainerCardArtwork.DrawFoil(artDraw, foil, min, max, scale, false);
                artDraw.PopClipRect();
            }
            if (ImGui.BeginTable("TrainerCardIdentity", 2, ImGuiTableFlags.SizingStretchProp))
            {
                var nameScale = decorated ? 1.55f : 1.35f;
                var partnerColumn = decorated ? Math.Clamp(width * .18f, 68 * scale, 148 * scale) : 100 * scale;
                var portraitSize = decorated ? Math.Min(partnerColumn - 6 * scale, Math.Min(headerHeight - 4 * scale, 108 * scale)) : 96 * scale;
                ImGui.TableSetupColumn("Identity", ImGuiTableColumnFlags.WidthStretch);
                ImGui.TableSetupColumn("Partner", ImGuiTableColumnFlags.WidthFixed, partnerColumn);
                ImGui.TableNextColumn();
                var lines = (compact ? 2 : 3) + (card.VanityCode is null ? 0 : 1);
                if (decorated) ImGui.SetCursorPosY(headerStart + Math.Max(0, (headerHeight - line * (lines + nameScale) - gap * lines) / 2));
                if (!compact) ImGui.TextColored(accent, "TRAINER CARD");
                var nameStart = ImGui.GetCursorScreenPos();
                var nameSize = new Vector2(Math.Max(1, ImGui.GetContentRegionAvail().X), line * nameScale);
                var draw = ImGui.GetWindowDrawList();
                draw.PushClipRect(nameStart, nameStart + nameSize, true);
                draw.AddText(ImGui.GetFont(), ImGui.GetFontSize() * nameScale, nameStart, ImGui.GetColorU32(ImGuiCol.Text), card.DisplayName);
                draw.PopClipRect();
                ImGui.Dummy(nameSize);
                if (editable && card.VanityCode is null && ImGui.IsItemHovered())
                {
                    ImGui.SetMouseCursor(ImGuiMouseCursor.Hand);
                    ImGui.SetTooltip("Click to copy your UID");
                    if (ImGui.IsItemClicked()) ImGui.SetClipboardText(card.TrainerId);
                }
                else if (ImGui.IsItemHovered() && ImGui.CalcTextSize(card.DisplayName).X * nameScale > nameSize.X) ImGui.SetTooltip(card.DisplayName);
                DrawTrainerTitle(card.Title, card.TitleId, ImGui.GetContentRegionAvail().X, accent);
                if (editable) CardShortcut(CardSection.Title);
                if (editable && card.VanityCode is not null && card.TrainerId.Length > 0)
                    DrawCopyableTrainerId(card.TrainerId, ImGui.GetContentRegionAvail().X);
                else if (card.VanityCode is not null && card.TrainerId.Length > 0)
                    DrawClippedText(card.TrainerId, ImGui.GetContentRegionAvail().X, CompanionMuted);
                var caption = partner is null ? "No partner selected" : $"{(partner.Shiny ? "★ " : "")}{CardPartnerName(partner)} / Lv. {partner.Level}";
                DrawClippedText(partner is null || editable ? caption : TrainerCard.PartnerLabel(partner), ImGui.GetContentRegionAvail().X, CompanionMuted);
                if (editable) CardShortcut(CardSection.Partner);
                ImGui.TableNextColumn();
                if (decorated)
                {
                    ImGui.SetCursorPosY(headerStart + Math.Max(0, (headerHeight - portraitSize) / 2));
                    ImGui.SetCursorPosX(ImGui.GetCursorPosX() + Math.Max(0, (partnerColumn - portraitSize) / 2));
                }
                if (partner is not null) DrawPokemonImage(partner.Appearance, partner.Shiny, new Vector2(portraitSize), partner.Gender);
                else ImGui.Dummy(new Vector2(portraitSize));
                if (editable) CardShortcut(CardSection.Partner);
                ImGui.EndTable();
            }
            ImGui.SetCursorPosY(Math.Max(ImGui.GetCursorPosY(), headerStart + headerHeight));
            ImGui.Separator(); ImGui.Spacing();
            if (ImGui.BeginTable("TrainerCardStats", columns, ImGuiTableFlags.SizingStretchSame))
            {
                CardMetric("Registered", card.RegisteredSpecies.ToString("N0"));
                CardMetric("Shiny species", card.ShinySpecies.ToString("N0"));
                CardMetric("Trainer wins", card.TrainerWins.ToString("N0"));
                CardMetric("Frontier wins", card.FrontierWins.ToString("N0"));
                ImGui.EndTable();
            }
            ImGui.Spacing(); ImGui.Separator(); ImGui.Spacing();
            ImGui.TextColored(accent, "ACHIEVEMENT SHOWCASE");
            if (slotCount == 0) DrawClippedText("No showcase badges selected.", ImGui.GetContentRegionAvail().X, CompanionMuted);
            else if (ImGui.BeginTable("TrainerCardShowcase", badgeColumns, ImGuiTableFlags.SizingStretchSame))
            {
                for (var index = 0; index < slotCount && index <= card.Badges.Count; index++)
                {
                    ImGui.TableNextColumn();
                    if (editable) DrawCardBadgeSlot(card.Badges.ElementAtOrDefault(index), index, badgeSize);
                    else DrawTrainerCardBadge(card.Badges[index], badgeSize);
                }
                ImGui.EndTable();
            }
        }
        ImGui.EndChild(); ImGui.PopStyleColor(2); ImGui.PopStyleVar();

        static void CardMetric(string label, string value)
        {
            ImGui.TableNextColumn();
            DrawClippedText(label, ImGui.GetContentRegionAvail().X, CompanionMuted);
            DrawClippedText(value, ImGui.GetContentRegionAvail().X, ImGui.GetStyle().Colors[(int)ImGuiCol.Text]);
        }
    }

    private void DrawTrainerCardBadge(TrainerCardBadge badge, float imageSize)
    {
        var scale = CompanionScale;
        var size = Math.Max(imageSize, ImGui.GetTextLineHeight());
        var width = ImGui.GetContentRegionAvail().X;
        var min = ImGui.GetCursorScreenPos();
        ImGui.BeginGroup();
        ImGui.Dummy(new Vector2(size));
        DrawAchievementIconAt(badge.Id, min, new Vector2(size));
        ImGui.SameLine(0, 6 * scale);
        DrawClippedText(badge.Name, Math.Max(1, width - size - 6 * scale), ImGui.GetStyle().Colors[(int)ImGuiCol.Text]);
        ImGui.EndGroup();
        if (ImGui.IsItemHovered()) ImGui.SetTooltip($"{badge.Name}\n{badge.Detail}");
    }

    private void SaveTrainerCard() => trainerCardDirty = !TrainerCard.Same(trainerCardBaseline ?? trainer?.Collection.TrainerCard, trainerCardDraft);

    private sealed record MedalGroup(string Label, string Medals);
    private (List<PveMedalDto> Medals, int Count, List<OpponentDto> Trainers, List<RegionalLeagueDto> Regions) medalSource;
    private MedalGroup[] medalGroups = [];

    private MedalGroup[] ChallengeMedals(List<PveMedalDto> medals)
    {
        var source = (medals, medals.Count, opponents, regionalLeagues);
        if (source == medalSource) return medalGroups;
        var duplicates = opponents.GroupBy(o => o.Name).Where(group => group.Count() > 1).Select(group => group.Key).ToHashSet();
        medalGroups = medals.GroupBy(entry => entry.OpponentId).Select(group =>
        {
            var opponent = PvePresentation.Find(opponents, group.Key);
            var label = opponent?.Name ?? group.Key;
            if (opponent is not null && duplicates.Contains(label))
            {
                var id = opponent.RematchOf ?? opponent.Id;
                var circuit = LeagueRegion(opponent.RegionId)?.Circuits.FirstOrDefault(c => c.PreferredLeaderIds.Contains(id) || c.OpponentIds.Contains(id));
                label += $" / {opponent.TrainerClass}";
                if (circuit is not null) label += $" / {circuit.Name}";
                if (opponent.RematchOf is not null) label += " / Rematch";
            }
            return new MedalGroup($"{label}###medals-{group.Key}", string.Join(" / ", group.Select(entry => MedalLabel(entry.MedalId))));
        }).ToArray();
        medalSource = source;
        return medalGroups;
    }

    private void DrawTrainerRecords()
    {
        if (trainer is null) return;
        DrawTrainerWallet();
        DrawFrontierProfile();
        if (ImGui.CollapsingHeader("Regional badge case", ImGuiTreeNodeFlags.DefaultOpen)) DrawRegionalBadgeCase();
        if (ImGui.CollapsingHeader($"Challenge medals ({trainer.PveProgress.Medals.Count})", ImGuiTreeNodeFlags.DefaultOpen))
        {
            foreach (var group in ChallengeMedals(trainer.PveProgress.Medals))
            {
                if (!ImGui.TreeNode(group.Label)) continue;
                ImGui.TextWrapped(group.Medals);
                ImGui.TreePop();
            }
            if (trainer.PveProgress.Medals.Count == 0) ImGui.TextWrapped("Clear a trainer normally, then return for optional challenges.");
        }
        if (ImGui.CollapsingHeader("Battle records", ImGuiTreeNodeFlags.DefaultOpen)) DrawTrainerBattleRecords();
        ImGui.Spacing();
        ImGui.TextWrapped($"Collection: {trainer.CollectionPoints.CompletedObjectives:N0} objectives completed / {trainer.CollectionPoints.TotalEarned:N0} lifetime CP");
        if (DrawAccentSmallButton("Open collection goals", PokemonBlue)) mainSection = 7;
    }
}
