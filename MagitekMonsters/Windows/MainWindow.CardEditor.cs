using System;
using System.Linq;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using MagitekMonsters.Models;
using MagitekMonsters.Services;

namespace MagitekMonsters.Windows;

public sealed partial class MainWindow
{
    private enum CardSection { Background, Foil, Title, Partner, Effect, Badges }
    private CardSection cardSection;
    private int backgroundPage, foilPage, effectPage, partnerPage, titlePage;
    private string titleSearch = "";
    private bool unlockedTitlesOnly;
    private string? revealCardCosmetic;
    private bool revealCardPartner;
    private TrainerCardEditorCache? cardEditorCache;
    private Vector4 cardSaveBounds;

    private void ResetCardEditor()
    {
        cardSection = CardSection.Background;
        backgroundPage = foilPage = effectPage = partnerPage = titlePage = 0;
        titleSearch = trainerCardSearch = "";
        unlockedTitlesOnly = false;
        revealCardCosmetic = null;
        revealCardPartner = false;
        cardEditorCache = null;
        ownedCosmetics = null;
        ResetShowcase();
    }

    private static bool CompactCardEditor()
    {
        var space = ImGui.GetContentRegionAvail() / CompanionScale;
        return space.Y < (space.X < 500 ? 1050 : space.X < 542 ? 850 : 680);
    }

    private void DrawYourTrainerCard(TrainerCardPreferences preferences)
    {
        if (trainer is not { } current) return;
        var (card, profile) = (cardEditorCache ??= new()).Read(current, preferences, regionalLeagues);
        PrepareCardCosmetics(current);
        var effectId = ownedCosmetics!.Find(preferences.SendOutEffectId, TrainerCard.SendOutCategory);
        var scale = CompanionScale;
        var gap = ImGui.GetStyle().ItemSpacing;
        var compact = CompactCardEditor();
        if (compact)
        {
            gap.Y = 2 * scale;
            ImGui.PushStyleVar(ImGuiStyleVar.ItemSpacing, gap);
            ImGui.PushStyleVar(ImGuiStyleVar.CellPadding, new Vector2(4, 2) * scale);
        }
        var line = ImGui.GetTextLineHeight();
        var frame = ImGui.GetFrameHeight();
        var width = ImGui.GetContentRegionAvail().X;
        var stacked = width < 500 * scale;
        var splitAccounts = width >= 542 * scale;
        var accountHeight = MathF.Ceiling(2 * line + 21 * scale);
        var accountWidth = splitAccounts ? MathF.Floor((width - gap.X) / 2) : width;
        DrawCardPreview(profile, editable: true, card.Partner);
        var remaining = ImGui.GetContentRegionAvail().Y - frame - 4 * gap.Y - 2
            - (splitAccounts ? accountHeight : 2 * accountHeight + gap.Y);
        if (stacked) remaining -= 3 * (2 * line + 10 * scale + gap.Y);
        var minRow = MathF.Ceiling(2 * line + (compact ? 6 : 9) * scale);
        var height = MathF.Floor(Math.Clamp(remaining, Math.Max(250 * scale, 6 * minRow + 5 * gap.Y), 396 * scale));
        var navWidth = stacked ? width : Math.Clamp(width * .27f, 160 * scale, 274 * scale);
        DrawCardNavigation(effectId, card, navWidth, height, stacked);
        if (!stacked) ImGui.SameLine();
        ImGui.PushStyleVar(ImGuiStyleVar.WindowPadding, new Vector2(9, 8) * scale);
        if (ImGui.BeginChild("CardGallery", new Vector2(0, height), true))
        {
            ImGui.PushID((int)cardSection);
            ImGui.BeginDisabled(busy);
            switch (cardSection)
            {
                case CardSection.Background:
                    DrawCosmeticGallery(preferences, TrainerCard.BackgroundCategory, "Backgrounds", card.BackgroundId, ref backgroundPage);
                    break;
                case CardSection.Foil:
                    DrawCosmeticGallery(preferences, TrainerCard.FoilCategory, "Foil frames", card.FoilId, ref foilPage);
                    break;
                case CardSection.Effect:
                    DrawCosmeticGallery(preferences, TrainerCard.SendOutCategory, "Send-out effects", effectId, ref effectPage);
                    break;
                case CardSection.Title: DrawTitleGallery(preferences, card); break;
                case CardSection.Partner: DrawPartnerGallery(preferences); break;
                case CardSection.Badges: DrawShowcaseCatalog(preferences, card); break;
            }
            ImGui.EndDisabled();
            ImGui.PopID();
        }
        ImGui.EndChild();
        ImGui.PopStyleVar();

        ImGui.PushStyleVar(ImGuiStyleVar.WindowPadding, new Vector2(10, 7) * scale);
        if (ImGui.BeginChild("CardVanity", new Vector2(accountWidth, accountHeight), true, ImGuiWindowFlags.NoScrollbar | ImGuiWindowFlags.NoScrollWithMouse))
            DrawTrainerIdentity();
        ImGui.EndChild();
        if (splitAccounts) ImGui.SameLine();
        if (ImGui.BeginChild("CardDiscord", new Vector2(0, accountHeight), true, ImGuiWindowFlags.NoScrollbar | ImGuiWindowFlags.NoScrollWithMouse))
            DrawDiscordVerification();
        ImGui.EndChild();
        ImGui.PopStyleVar();

        ImGui.Separator();
        var status = trainerCardDirty ? "Unsaved changes" : preferences.Shared ? "Your card is shared" : "Your card is private";
        var actions = ImGui.CalcTextSize("DiscardSave card").X + 4 * ImGui.GetStyle().FramePadding.X + 2 * gap.X;
        ImGui.AlignTextToFramePadding();
        DrawClippedText(status, Math.Max(1, width - actions), trainerCardDirty ? PokemonYellow : CompanionMuted);
        ImGui.SameLine();
        ImGui.BeginDisabled(busy || !trainerCardDirty);
        if (DrawAccentButton("Discard", new Vector2(0, frame), CompanionMuted))
        {
            trainerCardDirty = false;
            trainerCardDraft = null;
        }
        ImGui.EndDisabled();
        ImGui.SameLine();
        ImGui.BeginDisabled(busy || trainerCardDraft is null || !trainerCardDirty && current.Collection.TrainerCard is not null);
        if (DrawAccentButton("Save card", new Vector2(-1, frame), PokemonGreen))
            Run(PublishTrainerCard, "Saving trainer card...");
        var min = ImGui.GetItemRectMin();
        var max = ImGui.GetItemRectMax();
        cardSaveBounds = new(min.X, min.Y, max.X, max.Y);
        ImGui.EndDisabled();
        if (compact) ImGui.PopStyleVar(2);
    }

    private void OpenCardSection(CardSection section)
    {
        revealCardPartner = section == CardSection.Partner;
        cardSection = section;
    }

    private void CardShortcut(CardSection section)
    {
        if (!ImGui.IsItemHovered()) return;
        ImGui.SetMouseCursor(ImGuiMouseCursor.Hand);
        if (ImGui.IsMouseClicked(ImGuiMouseButton.Left)) OpenCardSection(section);
    }

    private static void CardIcon(FontAwesomeIcon icon, Vector2 center, Vector4 color)
    {
        if (Plugin.PluginInterface?.UiBuilder is not { } ui) return;
        using (ui.IconFontFixedWidthHandle.Push())
        {
            var glyph = icon.ToIconString();
            ImGui.GetWindowDrawList().AddText(center - ImGui.CalcTextSize(glyph) / 2, ImGui.GetColorU32(color), glyph);
        }
    }

    private static void CardText(string text, Vector2 at, float width, Vector4 color, bool centered = false)
    {
        var draw = ImGui.GetWindowDrawList();
        draw.PushClipRect(at, at + new Vector2(Math.Max(1, width), ImGui.GetTextLineHeight() + 1), true);
        if (centered) at.X += Math.Max(0, (width - ImGui.CalcTextSize(text).X) / 2);
        draw.AddText(at, ImGui.GetColorU32(color), text);
        draw.PopClipRect();
    }

    private void DrawCardNavigation(string? effectId, TrainerCardView card, float width, float height, bool stacked)
    {
        var scale = CompanionScale;
        var line = ImGui.GetTextLineHeight();
        var gap = ImGui.GetStyle().ItemSpacing;
        var size = stacked ? new Vector2(MathF.Floor((width - gap.X) / 2), 2 * line + 10 * scale)
            : new Vector2(MathF.Floor(width), MathF.Floor((height - gap.Y * 5) / 6));
        var top = ImGui.GetCursorScreenPos();
        ImGui.BeginGroup();
        Section(CardSection.Background, "Background", CosmeticLabel(card.BackgroundId, "Default"), FontAwesomeIcon.Image);
        Section(CardSection.Foil, "Foil frame", CosmeticLabel(card.FoilId, "None"), FontAwesomeIcon.LayerGroup);
        Section(CardSection.Title, "Title", card.Title.Name, FontAwesomeIcon.Award);
        Section(CardSection.Partner, "Partner", card.Partner is null ? "Party leader" : CardPartnerName(card.Partner), FontAwesomeIcon.Star);
        Section(CardSection.Effect, "Send-out effect", CosmeticLabel(effectId, "Default"), FontAwesomeIcon.Magic);
        Section(CardSection.Badges, "Showcase badges", $"{card.Badges.Count} / {TrainerCard.MaximumBadges} displayed", FontAwesomeIcon.Medal);
        ImGui.EndGroup();

        void Section(CardSection section, string name, string detail, FontAwesomeIcon icon)
        {
            if (stacked && (int)section % 2 == 1) ImGui.SameLine();
            if (!stacked) ImGui.SetCursorScreenPos(top + new Vector2(0, MathF.Floor((height - size.Y) * (int)section / 5)));
            var min = ImGui.GetCursorScreenPos();
            if (ImGui.InvisibleButton(name, size)) OpenCardSection(section);
            var active = cardSection == section;
            var hover = ImGui.IsItemHovered();
            var draw = ImGui.GetWindowDrawList();
            var max = min + size;
            var mid = (min.Y + max.Y) / 2;
            var icons = size.X >= 184 * scale;
            var indent = (icons ? 40 : 9) * scale;
            var textWidth = size.X - indent - (icons ? 25 : 8) * scale;
            CardTileFrame(min, size, active, hover);
            if (active) draw.AddRectFilled(min, new(min.X + 3 * scale, max.Y), ImGui.GetColorU32(CompanionAccent), 2);
            if (icons)
            {
                if (section == CardSection.Partner && card.Partner is { } partner)
                    DrawPokemonImageAt(partner.Appearance, partner.Shiny, new(min.X + 7 * scale, mid - 13 * scale), new Vector2(26 * scale), partner.Gender);
                else CardIcon(icon, new(min.X + 20 * scale, mid), CompanionAccent);
                CardIcon(FontAwesomeIcon.ChevronRight, new(max.X - 14 * scale, mid), CompanionMuted);
            }
            CardText(name, new(min.X + indent, mid - line - scale), textWidth, active ? CompanionAccent : Vector4.One);
            CardText(detail, new(min.X + indent, mid + scale), textWidth, CompanionMuted);
            if (hover && Math.Max(ImGui.CalcTextSize(name).X, ImGui.CalcTextSize(detail).X) > textWidth)
                ImGui.SetTooltip($"{name}\n{detail}");
        }
    }

    private static void CardTileFrame(Vector2 min, Vector2 size, bool selected, bool hovered)
    {
        var draw = ImGui.GetWindowDrawList();
        draw.AddRectFilled(min, min + size, ImGui.GetColorU32(selected ? new Vector4(.14f, .18f, .26f, 1)
            : hovered ? new Vector4(.17f, .18f, .22f, 1) : CompanionSurface), 4);
        draw.AddRect(min, min + size, ImGui.GetColorU32(selected || hovered ? CompanionAccent : CompanionMuted with { W = .24f }), 4);
        if (hovered) ImGui.SetMouseCursor(ImGuiMouseCursor.Hand);
    }

    private static bool CardAccountAction(FontAwesomeIcon icon, string label, string detail, string action, Vector4 color, bool disabled)
    {
        var scale = CompanionScale;
        var min = ImGui.GetCursorScreenPos();
        var line = ImGui.GetTextLineHeight();
        var width = ImGui.GetContentRegionAvail().X;
        var button = Math.Min(width, ImGui.CalcTextSize(action).X + ImGui.GetStyle().FramePadding.X * 2 + 8 * scale);
        var indent = width - button >= 178 * scale ? 27 * scale : 0;
        var space = width - button - indent - 7 * scale;
        var middle = line + 3 * scale;
        if (indent > 0) CardIcon(icon, min + new Vector2(10 * scale, middle), CompanionAccent);
        CardText(label, min + new Vector2(indent, scale), space, Vector4.One);
        CardText(detail, min + new Vector2(indent, middle + scale), space, color);
        if (ImGui.IsMouseHoveringRect(min, min + new Vector2(width - button, middle * 2)) && ImGui.CalcTextSize(detail).X > space)
            ImGui.SetTooltip(detail);
        ImGui.SetCursorScreenPos(min + new Vector2(width - button, Math.Max(0, middle - ImGui.GetFrameHeight() / 2)));
        ImGui.BeginDisabled(disabled);
        var clicked = DrawAccentButton(action, new Vector2(button, ImGui.GetFrameHeight()), CompanionAccent);
        ImGui.EndDisabled();
        return clicked;
    }

    private void CardGalleryHeader(string label, int count, int pageSize, ref int page, int? slots = null)
    {
        var right = ImGui.GetCursorPosX() + ImGui.GetContentRegionAvail().X;
        ImGui.AlignTextToFramePadding();
        ImGui.TextColored(CompanionAccent, label);
        if (slots is int occupied) DrawBadgeSlotButtons(occupied);
        if (count > pageSize)
        {
            var pages = (count + pageSize - 1) / pageSize;
            var controls = ImGui.CalcTextSize($"<>{pages}/{pages}").X + 6 * CompanionScale + 4 * ImGui.GetStyle().FramePadding.X + 2 * ImGui.GetStyle().ItemSpacing.X;
            ImGui.SameLine(Math.Max(ImGui.GetCursorPosX() + ImGui.GetItemRectSize().X + ImGui.GetStyle().ItemSpacing.X, right - controls));
        }
        DrawBattleTrayPager(count, pageSize, ref page);
    }

    private static Vector2 CardTileSize(int columns, int rows, bool footer = false)
    {
        var gap = ImGui.GetStyle().ItemSpacing;
        var space = ImGui.GetContentRegionAvail();
        if (footer) space.Y -= ImGui.GetFrameHeight() + gap.Y;
        return new(MathF.Floor((space.X + gap.X) / columns - gap.X),
            Math.Max(1, MathF.Floor((space.Y + gap.Y) / rows - gap.Y)));
    }

    private static bool CardTile(int index, int columns, Vector2 size, bool selected, out Vector2 min, bool locked = false)
    {
        if (index % columns != 0) ImGui.SameLine();
        min = ImGui.GetCursorScreenPos();
        ImGui.PushID(index);
        var clicked = ImGui.InvisibleButton("##tile", size);
        ImGui.PopID();
        CardTileFrame(min, size, selected, !locked && ImGui.IsItemHovered());
        return clicked && !locked;
    }

    private static void CardGalleryFooter()
    {
        ImGui.SetCursorPosY(ImGui.GetCursorPosY() + ImGui.GetContentRegionAvail().Y - ImGui.GetFrameHeight());
    }

    private static string CardPartnerName(PokemonDto pokemon) =>
        string.IsNullOrWhiteSpace(pokemon.Nickname) ? pokemon.DisplaySpecies : pokemon.Nickname;

    private void DrawPartnerGallery(TrainerCardPreferences preferences)
    {
        var scale = CompanionScale;
        var width = ImGui.GetContentRegionAvail().X;
        var columns = Math.Clamp((int)(width / (114 * scale)), 2, 6);
        var pageSize = columns * 2;
        var matches = GetCardPartners();
        if (revealCardPartner && string.IsNullOrWhiteSpace(trainerCardSearch))
            partnerPage = Math.Max(0, matches.FindIndex(choice => choice.Pokemon.Id == preferences.FeaturedPokemonId)) / pageSize;
        revealCardPartner = false;
        CardGalleryHeader("Partner", matches.Count, pageSize, ref partnerPage);
        var follow = preferences.FeaturedPokemonId.Length == 0;
        const string leader = "Use party leader";
        var button = ImGui.CalcTextSize(leader).X + ImGui.GetStyle().FramePadding.X * 2;
        ImGui.SetNextItemWidth(Math.Max(1, width - button - ImGui.GetStyle().ItemSpacing.X));
        if (ImGui.InputTextWithHint("##PartnerSearch", "Search by name, box or slot...", ref trainerCardSearch, 100))
        {
            partnerPage = 0;
            matches = GetCardPartners();
        }
        ImGui.SameLine();
        if (DrawAccentButton(leader, new Vector2(button, ImGui.GetFrameHeight()), follow ? PokemonGreen : CompanionMuted) && !follow)
        {
            preferences.FeaturedPokemonId = "";
            SaveTrainerCard();
        }
        if (ImGui.IsItemHovered()) ImGui.SetTooltip("Automatically follow the first Pokémon in your party.");
        if (matches.Count == 0) ImGui.TextDisabled("No matching Pokémon.");
        var size = CardTileSize(columns, 2);
        var line = ImGui.GetTextLineHeight();
        var portrait = Math.Clamp(size.Y - 2 * line - 10 * scale, 16 * scale, 72 * scale);
        for (var i = 0; i < pageSize && partnerPage * pageSize + i < matches.Count; i++)
        {
            var choice = matches[partnerPage * pageSize + i];
            var pokemon = choice.Pokemon;
            var selected = preferences.FeaturedPokemonId == pokemon.Id;
            if (CardTile(i, columns, size, selected, out var min) && !selected)
            {
                preferences.FeaturedPokemonId = pokemon.Id;
                SaveTrainerCard();
            }
            if (ImGui.IsItemHovered()) ImGui.SetTooltip($"{choice.Label}\n{choice.Location}");
            var art = min + new Vector2((size.X - portrait) / 2, (size.Y - portrait - 2 * line) / 2);
            DrawStoragePortraitAt(pokemon, art, new Vector2(portrait));
            var name = min + new Vector2(4, art.Y - min.Y + portrait + scale);
            var position = pokemon.PartySlot is int slot ? $"Party {slot}" : $"Box {pokemon.BoxNumber} #{pokemon.BoxSlot}";
            var detail = $"Lv. {pokemon.Level} / {position}";
            CardText(CardPartnerName(pokemon), name, size.X - 8, pokemon.Shiny ? PokemonYellow : Vector4.One, true);
            CardText(ImGui.CalcTextSize(detail).X <= size.X - 8 ? detail : position, name + new Vector2(0, line), size.X - 8, CompanionMuted, true);
        }
    }

    private void DrawTitleGallery(TrainerCardPreferences preferences, TrainerCardView card)
    {
        var width = ImGui.GetContentRegionAvail().X;
        var columns = Math.Clamp((int)(width / (175 * CompanionScale)), 1, 3);
        var pageSize = columns * 4;
        var titles = cardEditorCache!.Titles(titleSearch, unlockedTitlesOnly);
        CardGalleryHeader("Trainer titles", titles.Count, pageSize, ref titlePage);
        var checkWidth = ImGui.CalcTextSize("Unlocked only").X + ImGui.GetFrameHeight() + ImGui.GetStyle().ItemInnerSpacing.X + 4 * CompanionScale;
        ImGui.SetNextItemWidth(Math.Max(1, width - checkWidth - ImGui.GetStyle().ItemSpacing.X));
        if (ImGui.InputTextWithHint("##TitleSearch", "Search titles...", ref titleSearch, 80)) titlePage = 0;
        ImGui.SameLine();
        if (ImGui.Checkbox("Unlocked only", ref unlockedTitlesOnly)) titlePage = 0;
        if (titles.Count == 0) ImGui.TextDisabled("No matching titles.");
        var size = CardTileSize(columns, 4);
        for (var i = 0; i < pageSize && titlePage * pageSize + i < titles.Count; i++)
        {
            var title = titles[titlePage * pageSize + i];
            var selected = card.Title.Id == title.Id;
            if (CardTile(i, columns, size, selected, out var min, !title.Unlocked) && !selected)
            {
                preferences.TitleId = title.Id;
                SaveTrainerCard();
            }
            if (ImGui.IsItemHovered()) ImGui.SetTooltip($"{title.Name}\n{title.Requirement}");
            var x = title.Unlocked ? 8 : 26;
            var pos = min + new Vector2(x * CompanionScale, (size.Y - ImGui.GetTextLineHeight()) / 2);
            var space = size.X - (x + 6) * CompanionScale;
            if (title.Unlocked) DrawTrainerTitleAt(title.Name, title.Id, pos, space, selected ? CompanionAccent : Vector4.One);
            else
            {
                CardIcon(FontAwesomeIcon.Lock, min + new Vector2(13 * CompanionScale, size.Y / 2), CompanionMuted);
                CardText(title.Name, pos, space, CompanionMuted);
            }
        }
    }
}
