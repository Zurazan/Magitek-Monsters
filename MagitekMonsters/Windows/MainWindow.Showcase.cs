using System;
using System.Linq;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using MagitekMonsters.Services;

namespace MagitekMonsters.Windows;

public sealed partial class MainWindow
{
    private readonly ShowcaseCatalog showcaseCatalog = new();
    private static readonly string[] ShowcaseAvailability = ["All", "Unlocked", "Locked"];
    private string showcaseSearch = "";
    private int showcaseCategory, showcaseAvailability = 1, showcasePage, showcaseSlot;

    private void ResetShowcase()
    {
        showcaseCatalog.Clear();
        showcaseSearch = "";
        showcaseCategory = showcasePage = showcaseSlot = 0;
        showcaseAvailability = 1;
    }

    private bool ChangeShowcaseBadge(TrainerCardPreferences preferences, string id, int replacement = -1)
    {
        if (busy || trainer is null) return false;
        var card = TrainerCard.Resolve(trainer, preferences, regionalLeagues);
        if (!card.EarnedBadges.Any(badge => badge.Id == id)) return false;
        var selected = card.Badges.Select(badge => badge.Id).ToList();
        var prior = selected.IndexOf(id);
        if (replacement >= 0)
        {
            if (replacement >= selected.Count || prior == replacement) return false;
            if (prior >= 0) selected[prior] = selected[replacement];
            selected[replacement] = id;
        }
        else
        {
            if (prior >= 0 || selected.Count >= TrainerCard.MaximumBadges) return false;
            selected.Add(id);
        }
        preferences.BadgeIds = selected; SaveTrainerCard(); return true;
    }
    private void RemoveShowcaseBadge(TrainerCardPreferences preferences, string id)
    {
        if (busy || trainer is null) return;
        var selected = TrainerCard.Resolve(trainer, preferences, regionalLeagues).Badges.Select(badge => badge.Id).ToList();
        if (!selected.Remove(id)) return;
        preferences.BadgeIds = selected; SaveTrainerCard();
    }

    private static string BadgeLabel(string name)
    {
        const string community = "Community League / Season ";
        if (name.StartsWith(community, StringComparison.Ordinal)) return "Community League S" + name[community.Length..];
        var prefix = name.IndexOf(" / ", StringComparison.Ordinal);
        return prefix < 0 ? name : name[(prefix + 3)..];
    }

    private void DrawCardBadgeSlot(TrainerCardBadge? badge, int index, float iconSize)
    {
        var scale = CompanionScale;
        var min = ImGui.GetCursorScreenPos();
        var size = new Vector2(Math.Max(1, ImGui.GetContentRegionAvail().X), iconSize);
        ImGui.PushID(index);
        if (ImGui.InvisibleButton("##EditBadge", size))
        {
            cardSection = CardSection.Badges;
            showcaseSlot = index;
        }
        ImGui.PopID();
        var hovered = ImGui.IsItemHovered();
        if (hovered || cardSection == CardSection.Badges && index == showcaseSlot)
            CardTileFrame(min, size, true, hovered);
        if (badge is not null) DrawAchievementIconAt(badge.Id, min + new Vector2(3 * scale, 0), new(iconSize));
        var name = badge is null ? "Add badge" : BadgeLabel(badge.Name);
        var pen = badge is null ? FontAwesomeIcon.Plus : FontAwesomeIcon.Pen;
        var offset = badge is null ? 6 * scale : iconSize + 8 * scale;
        var space = Math.Max(1, size.X - offset - 22 * scale);
        var center = min + new Vector2(offset, iconSize / 2);
        CardText(name, center - new Vector2(0, ImGui.GetTextLineHeight() / 2), space, badge is null ? CompanionMuted : Vector4.One);
        CardIcon(pen, center + new Vector2(Math.Min(space, ImGui.CalcTextSize(name).X) + 10 * scale, 0), CompanionMuted);
        if (hovered && badge is not null) ImGui.SetTooltip($"{badge.Name}\n{badge.Detail}");
    }

    private void DrawBadgeSlotButtons(int occupied)
    {
        for (var i = 0; i < TrainerCard.MaximumBadges; i++)
        {
            ImGui.SameLine();
            ImGui.BeginDisabled(i > occupied);
            if (DrawAccentButton((i + 1).ToString(), new Vector2(ImGui.GetFrameHeight()), i == showcaseSlot ? CompanionAccent : CompanionMuted))
                showcaseSlot = i;
            ImGui.EndDisabled();
        }
    }

    private void DrawShowcaseCatalog(TrainerCardPreferences preferences, TrainerCardView card)
    {
        showcaseSlot = Math.Min(showcaseSlot, card.Badges.Count);
        showcaseCatalog.Read(trainer!, regionalLeagues, opponents);
        var scale = CompanionScale;
        var width = ImGui.GetContentRegionAvail().X;
        var columns = Math.Clamp((int)(width / (94 * scale)), 2, 6);
        var pageSize = columns * 2;
        var badges = Filter();
        CardGalleryHeader(width >= 416 * scale ? "Showcase badges    Slot" : "Slot", badges.Count, pageSize, ref showcasePage, card.Badges.Count);
        var filterWidth = MathF.Floor((width - 2 * ImGui.GetStyle().ItemSpacing.X) * .32f);
        ImGui.SetNextItemWidth(filterWidth);
        var changed = ImGui.Combo("##Category", ref showcaseCategory, ShowcaseCatalog.Categories, ShowcaseCatalog.Categories.Length);
        ImGui.SameLine();
        ImGui.SetNextItemWidth(filterWidth);
        changed |= ImGui.Combo("##Availability", ref showcaseAvailability, ShowcaseAvailability, ShowcaseAvailability.Length);
        ImGui.SameLine();
        ImGui.SetNextItemWidth(-1);
        changed |= ImGui.InputTextWithHint("##BadgeSearch", "Search badges...", ref showcaseSearch, 100);
        if (changed)
        {
            showcasePage = 0;
            badges = Filter();
        }

        if (badges.Count == 0) ImGui.TextDisabled("No matching badges.");
        var size = CardTileSize(columns, 2, footer: true);
        var line = ImGui.GetTextLineHeight();
        var icon = Math.Clamp(size.Y - line * 2 - 9 * scale, 16 * scale, 36 * scale);
        for (var i = 0; i < pageSize && showcasePage * pageSize + i < badges.Count; i++)
        {
            var badge = badges[showcasePage * pageSize + i];
            var slot = -1;
            for (var j = 0; j < card.Badges.Count; j++)
                if (badge.Id == card.Badges[j].Id) slot = j;
            var occupied = showcaseSlot < card.Badges.Count;
            if (CardTile(i, columns, size, slot >= 0, out var min, !badge.Unlocked))
            {
                if (slot >= 0 && !occupied) showcaseSlot = slot;
                else if (ChangeShowcaseBadge(preferences, badge.Id, occupied ? showcaseSlot : -1) && !occupied)
                    showcaseSlot = Math.Min(showcaseSlot + 1, TrainerCard.MaximumBadges - 1);
            }
            if (ImGui.IsItemHovered())
            {
                var hint = !badge.Unlocked ? badge.ProgressLabel : slot == showcaseSlot || slot >= 0 && !occupied
                    ? $"Displayed in slot {slot + 1}" : slot >= 0 ? $"Swap slots {slot + 1} and {showcaseSlot + 1}" : $"Use in slot {showcaseSlot + 1}";
                ImGui.SetTooltip($"{badge.Name} / {badge.Source}\n{badge.Requirement}\n{hint}");
            }
            var name = BadgeLabel(badge.Name);
            var textWidth = size.X - 10 * scale;
            var lines = ImGui.CalcTextSize(name).X <= textWidth ? 1 : 2;
            var top = Math.Max(scale, (size.Y - icon - lines * line - 2 * scale) / 2);
            DrawAchievementIconAt(badge.Id, min + new Vector2((size.X - icon) / 2, top), new Vector2(icon), badge.Unlocked);
            if (slot >= 0) CardText((slot + 1).ToString(), min + new Vector2(size.X - 14 * scale, 2 * scale), 14 * scale, CompanionAccent);
            else if (!badge.Unlocked) CardIcon(FontAwesomeIcon.Lock, min + new Vector2(size.X - 12 * scale, 12 * scale), CompanionMuted);
            var start = min + new Vector2(5 * scale, top + icon + 2 * scale);
            var ink = badge.Unlocked ? Vector4.One : CompanionMuted;
            if (lines == 1) CardText(name, start, textWidth, ink, true);
            else
            {
                var draw = ImGui.GetWindowDrawList();
                draw.PushClipRect(start, min + size - Vector2.One, true);
                draw.AddText(ImGui.GetFont(), ImGui.GetFontSize(), start, ImGui.GetColorU32(ink), name, textWidth);
                draw.PopClipRect();
            }
        }

        CardGalleryFooter();
        var active = card.Badges.ElementAtOrDefault(showcaseSlot);
        var automatic = preferences.BadgeIds is null;
        var remove = ImGui.CalcTextSize("Remove").X + ImGui.GetStyle().FramePadding.X * 2;
        var auto = ImGui.CalcTextSize("Automatic").X + ImGui.GetStyle().FramePadding.X * 2;
        var space = width - remove - auto - 2 * ImGui.GetStyle().ItemSpacing.X;
        DrawClippedText($"Slot {showcaseSlot + 1} / {(active is null ? "Empty" : BadgeLabel(active.Name))}", Math.Max(1, space), CompanionMuted);
        ImGui.SameLine();
        if (DrawAccentButton("Automatic", new Vector2(auto, ImGui.GetFrameHeight()), automatic ? PokemonGreen : CompanionMuted) && !automatic)
        {
            preferences.BadgeIds = null;
            SaveTrainerCard();
        }
        if (ImGui.IsItemHovered()) ImGui.SetTooltip("Use the first three unlocked badges.");
        ImGui.SameLine();
        ImGui.BeginDisabled(active is null);
        if (DrawAccentButton("Remove", new Vector2(remove, ImGui.GetFrameHeight()), CompanionMuted) && active is not null)
            RemoveShowcaseBadge(preferences, active.Id);
        ImGui.EndDisabled();

        System.Collections.Generic.IReadOnlyList<ShowcaseBadge> Filter() =>
            showcaseCatalog.Filter(showcaseSearch, ShowcaseCatalog.Categories[showcaseCategory], showcaseAvailability);
    }

}
