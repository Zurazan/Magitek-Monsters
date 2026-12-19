using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Threading.Tasks;
using Dalamud.Bindings.ImGui;
using MagitekMonsters.Models;
using MagitekMonsters.Services;

namespace MagitekMonsters.Windows;

public sealed partial class MainWindow
{
    private int onlineView = 1;
    private string? onlineInvitationId;
    private bool onlineTeamInitialized;
    private bool friendlyTeamInitialized;

    private DirectChallengeDto? OnlineInvitation
    {
        get
        {
            if (onlineInvitationId is null) return null;
            var now = ServerNow;
            return pvpStatus?.Challenges.FirstOrDefault(invitation => invitation.Id == onlineInvitationId && PvpPresentation.PendingInvitation(invitation, now));
        }
    }

    private DirectChallengeDto? PendingOnlineInvitation(bool outgoing)
    {
        var now = ServerNow;
        var user = trainer?.User.Id;
        return pvpStatus?.Challenges.FirstOrDefault(invitation => (outgoing ? invitation.FromUserId : invitation.ToUserId) == user
            && PvpPresentation.PendingInvitation(invitation, now));
    }

    private bool onlineSavedTeams;

    private void DrawOnlineLobby(PvpProfileDto profile)
    {
        var scale = CompanionScale;
        var width = ImGui.GetContentRegionAvail().X;
        var season = profile.Season;
        var incoming = PendingOnlineInvitation(outgoing: false);
        onlineView = Math.Clamp(onlineView, 0, 2);
        ImGui.PushStyleVar(ImGuiStyleVar.ItemSpacing, new Vector2(7, 7) * scale);
        DrawMatchTabs(width, incoming);
        if (incoming is not null && (onlineView != 2 || OnlineInvitation is null))
        {
            if (DrawAccentButton("Review invitation", Vector2.Zero, PokemonGreen))
            {
                onlineView = 2;
                onlineInvitationId = incoming.Id;
                onlineSavedTeams = false;
                pvpTeamError = "";
            }
            ImGui.SameLine();
            ImGui.AlignTextToFramePadding();
            OnlineText($"From {incoming.FromName}", PokemonGreen);
        }
        if (onlineView < 2) pvpModeIndex = onlineView;
        DrawStadiumBanner(profile, onlineView);
        ImGui.Spacing();

        var ids = onlineView == 2 ? friendlyTeamIds : pvpTeamIds;
        var split = width >= 660 * scale;
        var gap = 14 * scale;
        var rightWidth = (width - gap) / 2.42f;
        ImGui.PushStyleVar(ImGuiStyleVar.CellPadding, new Vector2(gap / 2, 0));
        var columns = split && ImGui.BeginTable("OnlineBattleSetup", 2, ImGuiTableFlags.SizingStretchProp | ImGuiTableFlags.NoPadOuterX);
        if (columns)
        {
            ImGui.TableSetupColumn("Lineup", ImGuiTableColumnFlags.WidthStretch, 1.42f);
            ImGui.TableSetupColumn("Match", ImGuiTableColumnFlags.WidthStretch, 1);
            ImGui.TableNextRow();
            ImGui.TableSetColumnIndex(1);
            rightWidth = ImGui.GetContentRegionAvail().X;
        }
        ImGui.PopStyleVar();
        var top = ImGui.GetCursorScreenPos().Y;
        var format = onlineView == 2 ? DrawOnlineFriendlySetup() : DrawPvpFormats(season);
        var target = Math.Clamp(ImGui.GetContentRegionAvail().Y + ImGui.GetCursorScreenPos().Y - top - 75 * scale, 343 * scale, 375 * scale);
        if (columns)
        {
            DrawHallSpotlight(profile, Math.Max(135 * scale, target - (ImGui.GetCursorScreenPos().Y - top)));
            target = ImGui.GetCursorScreenPos().Y - top - ImGui.GetStyle().ItemSpacing.Y;
            ImGui.TableSetColumnIndex(0);
        }
        if (format is not null)
        {
            var owned = OnlineOwnedPokemon();
            SynchronizeOnlineRoster(ids, owned, format.MaxTeamSize);
            if (!(onlineView == 2 ? friendlyTeamInitialized : onlineTeamInitialized) && owned.Count > 0)
            {
                AddOnlineParty(owned, ids, format.MaxTeamSize);
                if (onlineView == 2) friendlyTeamInitialized = true; else onlineTeamInitialized = true;
            }
            DrawOnlineLineup(format, ids, columns ? target : 327 * scale);
        }
        else ImGui.TextWrapped("Choose an available format first.");
        if (columns) ImGui.EndTable();
        else DrawHallSpotlight(profile, 145 * scale);
        ImGui.Spacing();
        ImGui.Separator();
        DrawOnlineLobbyFooter(format, ids, season, columns ? rightWidth : width);
        ImGui.PopStyleVar();
        DrawOnlineRosterPicker();
    }

    private void DrawMatchTabs(float width, DirectChallengeDto? incoming)
    {
        var scale = CompanionScale;
        var gap = ImGui.GetStyle().ItemSpacing.X;
        var height = Math.Max(34 * scale, ImGui.GetFrameHeight());
        var tab = Math.Min((width - 2 * gap) / 3, Math.Max(99 * scale, ImGui.CalcTextSize("Friendly").X + 42 * scale));
        var title = "Online Battles";
        var line = ImGui.GetTextLineHeight();
        var right = ImGui.GetCursorScreenPos().X + width;
        var start = ImGui.GetCursorScreenPos();
        var sameLine = width >= 3 * tab + 3 * gap + ImGui.CalcTextSize(title).X * 1.32f;
        var titleHeight = sameLine ? height : line * 1.4f;
        ImGui.Dummy(new Vector2(ImGui.CalcTextSize(title).X * 1.32f, titleHeight));
        LobbyLabel(start + new Vector2(0, (titleHeight - line * 1.32f) / 2), width, title, Vector4.One, 1.32f);
        if (sameLine) ImGui.SameLine();
        ImGui.SetCursorScreenPos(new(right - 3 * tab - 2 * gap, ImGui.GetCursorScreenPos().Y));
        for (var index = 0; index < 3; index++)
        {
            if (index > 0) ImGui.SameLine();
            var (label, ball) = index switch { 0 => ("Casual", "pokeball"), 1 => ("Ranked", "masterball"), _ => ("Friendly", "friendball") };
            var min = ImGui.GetCursorScreenPos();
            if (ImGui.InvisibleButton(label, new(tab, height)))
            {
                onlineView = index;
                if (index == 2 && incoming is not null && OnlineInvitation is null) onlineInvitationId = incoming.Id;
                onlineSavedTeams = false;
                pvpTeamError = "";
            }
            var active = onlineView == index;
            var hover = ImGui.IsItemHovered();
            if (hover) ImGui.SetMouseCursor(ImGuiMouseCursor.Hand);
            var draw = ImGui.GetWindowDrawList();
            var max = min + new Vector2(tab, height);
            draw.AddRectFilled(min, max, ImGui.GetColorU32(Vector4.Lerp(CompanionSurface, CompanionAccent, active ? .16f : hover ? .09f : 0)), 4 * scale);
            draw.AddRect(min, max, ImGui.GetColorU32(active ? CompanionAccent : CompanionPanelBorder), 4 * scale);
            var textWidth = ImGui.CalcTextSize(label).X;
            var icon = tab > textWidth + 30 * scale ? 19 * scale : 0;
            var room = icon > 0 ? icon + 5 * scale : 0;
            var x = min.X + Math.Max(0, (tab - textWidth - room) / 2);
            if (icon > 0) EmeraldUi.Draw("item/" + ball, new(x, min.Y + (height - icon) / 2), new(icon));
            LobbyLabel(new(x + room, min.Y + (height - line) / 2), tab - room, label, active ? Vector4.One : CompanionMuted);
        }
    }

    private void DrawOnlineLineup(PvpFormatDto format, HashSet<string> ids, float height)
    {
        var scale = CompanionScale;
        var width = ImGui.GetContentRegionAvail().X;
        var gap = ImGui.GetStyle().ItemSpacing;
        var top = ImGui.GetCursorScreenPos();
        var right = top.X + width;
        var party = SelectedOnlinePokemon(ids);
        var title = onlineSavedTeams ? "Choose a team" : OnlineTeamLabel(party);
        var count = onlineSavedTeams ? "" : $"   {ids.Count} / {format.MaxTeamSize}";
        var back = onlineSavedTeams ? "< Back to lineup" : "Saved teams";
        var actions = ImGui.CalcTextSize(back).X + ImGui.CalcTextSize("Edit team").X + 4 * ImGui.GetStyle().FramePadding.X + gap.X + 24 * scale;
        var sameLine = width >= actions + gap.X + ImGui.CalcTextSize("My team" + count).X;
        var textWidth = sameLine ? width - actions - gap.X : width;
        var row = Math.Max(ImGui.GetFrameHeight(), 31 * scale);
        ImGui.Dummy(new(textWidth, row));
        LobbyLabel(top + new Vector2(0, (row - ImGui.GetTextLineHeight()) / 2), textWidth - ImGui.CalcTextSize(count).X, title, Vector4.One);
        if (ImGui.IsItemHovered()) ImGui.SetTooltip(title + count);
        ImGui.GetWindowDrawList().AddText(new(top.X + Math.Min(ImGui.CalcTextSize(title).X, textWidth - ImGui.CalcTextSize(count).X), top.Y + (row - ImGui.GetTextLineHeight()) / 2), ImGui.GetColorU32(CompanionMuted), count);
        if (sameLine) ImGui.SameLine();
        ImGui.SetCursorScreenPos(new(right - Math.Min(actions, width), ImGui.GetCursorScreenPos().Y));
        ImGui.BeginDisabled(CollectionLocked);
        if (DrawAccentButton(back, new(ImGui.CalcTextSize(back).X + 2 * ImGui.GetStyle().FramePadding.X + 12 * scale, row), CompanionAccent))
            onlineSavedTeams = !onlineSavedTeams;
        ImGui.SameLine();
        if (DrawAccentButton("Edit team", new(-1, row), CompanionAccent)) OpenOnlineRosterPicker(format);
        var remaining = height - (ImGui.GetCursorScreenPos().Y - top.Y);
        if (onlineSavedTeams) DrawOnlineSavedTeams(format, ids, remaining);
        else
        {
            var columns = width >= 340 * scale ? 2 : 1;
            var rows = Math.Max(1, (format.MaxTeamSize + columns - 1) / columns);
            var cardHeight = Math.Clamp((remaining - (rows - 1) * gap.Y) / rows, 85 * scale, 124 * scale);
            ImGui.PushStyleVar(ImGuiStyleVar.CellPadding, new Vector2(gap.X / 2, gap.Y / 2));
            if (ImGui.BeginTable("OnlinePartyGrid", columns, ImGuiTableFlags.SizingStretchSame | ImGuiTableFlags.NoPadOuterX))
            {
                for (var index = 0; index < format.MaxTeamSize; index++)
                {
                    ImGui.TableNextColumn();
                    if (index < party.Count)
                    {
                        var pokemon = party[index];
                        if (DrawOnlineCard(pokemon, format, true, true, cardHeight))
                            OpenOnlineRosterPicker(format, pokemon.Id);
                    }
                    else if (DrawAccentButton($"+ Add Pokémon##Slot{index}", new(-1, cardHeight), CompanionMuted))
                        OpenOnlineRosterPicker(format);
                }
                ImGui.EndTable();
            }
            ImGui.PopStyleVar();
        }
        ImGui.EndDisabled();
    }

    private static void AddOnlineParty(List<PokemonDto> owned, HashSet<string> ids, int maximum)
    {
        for (var slot = 0; slot < Math.Min(owned.Count, maximum) && owned[slot].PartySlot is not null; slot++)
            ids.Add(owned[slot].Id);
    }

    private bool DrawOnlineCard(PokemonDto pokemon, PvpFormatDto format, bool selected, bool canPick, float lineupHeight)
    {
        var lineup = lineupHeight > 0;
        var scale = CompanionScale;
        ImGui.PushID(pokemon.Id);
        var min = ImGui.GetCursorScreenPos();
        var width = Math.Max(1, ImGui.GetContentRegionAvail().X);
        var padding = 9 * scale;
        var gap = 4 * scale;
        var spriteSize = lineup ? Math.Min(Math.Min(72 * scale, lineupHeight - padding), width * .30f) : Math.Min(54 * scale, width * .26f);
        var textWidth = Math.Max(1, width - spriteSize - padding * 3);
        var name = pokemon.Nickname.Length > 0 ? pokemon.Nickname : SpeciesDisplayCatalog.Name(pokemon.Appearance);
        var location = PvpRoster.Location(pokemon);
        var held = CatalogItem(pokemon.HeldItem)?.Name ?? (pokemon.HeldItem.Length > 0 ? pokemon.HeldItem : "No held item");
        var nameHeight = lineup ? ImGui.GetTextLineHeight() : ImGui.CalcTextSize(name, false, textWidth).Y;
        var typeHeight = Math.Max(16 * scale, ImGui.GetTextLineHeight());
        var itemHeight = lineup ? ImGui.GetTextLineHeight() : ImGui.CalcTextSize(held, false, textWidth).Y;
        var content = nameHeight + typeHeight + itemHeight + 2 * gap;
        var height = Math.Max(lineupHeight, 2 * padding + Math.Max(spriteSize, content));
        var clicked = ImGui.InvisibleButton("PickOnlinePokemon", new Vector2(width, height));
        var hover = ImGui.IsItemHovered();
        if (hover)
        {
            if (canPick) ImGui.SetMouseCursor(ImGuiMouseCursor.Hand);
            var hint = lineup ? "Click to replace." : onlineReplacementId is not null ? (selected ? "Already registered." : "Click to replace the selected Pokémon.")
                : selected ? "Click to remove from registration." : canPick ? "Click to register." : "Team is full. Remove another Pokémon first.";
            ImGui.SetTooltip($"{name}\n{pokemon.DisplaySpecies} / {location}\nHeld item: {held}\n{PvpPresentation.LevelRule(format)} (owned Lv. {pokemon.Level})\n{hint}");
        }
        var after = ImGui.GetCursorScreenPos(); var draw = ImGui.GetWindowDrawList();
        var end = min + new Vector2(width, height);
        var accent = hover && canPick && !lineup ? selected ? PokemonOrange : PokemonGreen : CompanionAccent;
        draw.AddRectFilled(min, end, ImGui.GetColorU32(Vector4.Lerp(CompanionSurface, accent, hover ? .13f : selected && !lineup ? .10f : 0)), 4 * scale);
        draw.AddRect(min, end, ImGui.GetColorU32(accent with { W = hover ? .85f : selected && !lineup ? .68f : .18f }), 4 * scale);
        var portrait = min + new Vector2(padding, (height - spriteSize) / 2);
        var text = min + new Vector2(2 * padding + spriteSize, (height - content) / 2);
        if (lineup)
        {
            DrawStoragePortraitAt(pokemon, portrait, new(spriteSize));
            LobbyLabel(text, textWidth, name, Vector4.One);
            text.Y += nameHeight + gap;
            ImGui.SetCursorScreenPos(text);
            DrawTypeBadges(pokemon.Types, textWidth);
            text.Y += typeHeight + gap;
            var item = 18 * scale;
            var hasIcon = pokemon.HeldItem.Length > 0 && EmeraldUi.Draw("item/" + pokemon.HeldItem, text + new Vector2(0, (itemHeight - item) / 2), new(item));
            var offset = hasIcon ? item + 4 * scale : 0;
            LobbyLabel(text + new Vector2(offset, 0), textWidth - offset, held, CompanionMuted);
            ImGui.SetCursorScreenPos(after);
            ImGui.PopID();
            return clicked;
        }
        ImGui.SetCursorScreenPos(portrait);
        DrawPokemonIcon(pokemon.Appearance, pokemon.Shiny, new Vector2(spriteSize), pokemon.Gender);
        DrawHeldMark(pokemon.HeldItem, ImGui.GetItemRectMin(), new(spriteSize));
        ImGui.SetCursorScreenPos(text);
        ImGui.PushTextWrapPos(ImGui.GetCursorPosX() + textWidth);
        OnlineText(name, selected ? Vector4.One : CompanionAccent);
        text.Y += nameHeight + gap;
        ImGui.SetCursorScreenPos(text);
        var badges = DrawTypeBadges(pokemon.Types, textWidth);
        var locationWidth = ImGui.CalcTextSize(location).X;
        if (locationWidth + badges + 5 * scale <= textWidth)
            draw.AddText(new(end.X - padding - locationWidth, text.Y), ImGui.GetColorU32(CompanionMuted), location);
        ImGui.SetCursorScreenPos(text + new Vector2(0, typeHeight + gap));
        OnlineText(held, CompanionMuted);
        ImGui.PopTextWrapPos();
        ImGui.SetCursorScreenPos(after); ImGui.PopID();
        return clicked && canPick;
    }

    private PvpFormatDto? DrawOnlineFriendlySetup()
    {
        var invitations = pvpStatus!.Challenges;
        var selected = OnlineInvitation ?? PendingOnlineInvitation(outgoing: true);
        onlineInvitationId = selected?.Id;
        var now = ServerNow;
        var hasInvitations = invitations.Any(invitation => PvpPresentation.PendingInvitation(invitation, now));
        var scale = CompanionScale;
        if (hasInvitations) ImGui.SetNextItemWidth(-1);
        if (hasInvitations && ImGui.BeginCombo("##FriendlyInvitation", selected is null ? "New invitation" : selected.FromUserId == trainer!.User.Id ? $"Sent to {selected.ToName}" : $"From {selected.FromName}"))
        {
            if (ImGui.Selectable("New invitation", selected is null)) onlineInvitationId = null;
            foreach (var invitation in invitations)
                if (PvpPresentation.PendingInvitation(invitation, now) && ImGui.Selectable($"{(invitation.FromUserId == trainer!.User.Id ? "To " + invitation.ToName : "From " + invitation.FromName)}##{invitation.Id}", invitation.Id == onlineInvitationId)) onlineInvitationId = invitation.Id;
            ImGui.EndCombo();
        }
        selected = OnlineInvitation;
        if (friendlyFormats.Count == 0)
        {
            if (DrawAccentButton("Reload formats", Vector2.Zero, CompanionAccent)) Run(RefreshFriendlyFormats, "Loading friendly formats...");
            return null;
        }
        PvpFormatDto? format;
        if (selected is not null)
        {
            var outgoing = selected.FromUserId == trainer!.User.Id;
            ImGui.TextWrapped(outgoing ? $"Waiting for {selected.ToName}" : $"{selected.FromName} challenges you");
            DrawCopyableTrainerId(outgoing ? selected.ToTrainerId : selected.FromTrainerId);
            ImGui.BeginDisabled(busy);
            if (DrawAccentSmallButton("Open trainer card", CompanionAccent)) OpenTrainerProfile(outgoing ? selected.ToTrainerId : selected.FromTrainerId);
            ImGui.EndDisabled();
            var seconds = DateTimeOffset.TryParse(selected.ExpiresAt, out var expiry) ? Math.Max(0, (int)(expiry - ServerNow).TotalSeconds) : 0;
            ImGui.TextColored(PokemonYellow, $"Expires in {seconds / 60}:{seconds % 60:00}");
            format = friendlyFormats.FirstOrDefault(option => option.Id == selected.FormatId);
            if (format is null && selected.FormatId is null) format = new PvpFormatDto { Id = "classic", Name = selected.FormatName, MinTeamSize = 3, MaxTeamSize = 3, AdjustLevel = 50, MaxLevel = 100 };
            if (format is not null) DrawOnlineFormatInfo(format, true);
            else OnlineText("This invitation's format is unavailable.", PokemonRed);
        }
        else
        {
            var friendWidth = ImGui.CalcTextSize("Friends").X + 22 * scale;
            ImGui.SetNextItemWidth(Math.Max(1, ImGui.GetContentRegionAvail().X - friendWidth - ImGui.GetStyle().ItemSpacing.X));
            ImGui.InputTextWithHint("##ChallengeTrainer", "UID or vanity UID", ref challengeTrainerId, 40);
            ImGui.SameLine();
            if (DrawAccentButton("Friends##Battle", new(friendWidth, 0), CompanionAccent)) OpenFriendPicker("battle");
            format = DrawFormatChoices(friendlyFormats, ref friendlyFormatId);
        }
        return format;
    }

    private static readonly string[] LobbyFormats = ["gen9nationaldex", "gen9ou", "gen9bssregi", "gen9vgc2025regi"];

    private PvpFormatDto? DrawFormatChoices(List<PvpFormatDto> formats, ref string selected)
    {
        if (formats.Count == 0) return null;
        var id = selected;
        var current = formats.FirstOrDefault(f => f.Id == id) ?? formats[0];
        var scale = CompanionScale;
        var compact = formats.Count > 2 || onlineView == 2;
        DrawFormatHeading(current);
        var choices = formats;
        if (formats.Count > 4)
        {
            choices = [];
            foreach (var key in LobbyFormats)
                if (formats.FirstOrDefault(f => f.Id == key) is { } choice) choices.Add(choice);
            if (!choices.Contains(current))
            {
                if (choices.Count == 4) choices.RemoveAt(3);
                choices.Add(current);
            }
            foreach (var choice in formats)
            {
                if (choices.Count == 4) break;
                if (!choices.Contains(choice)) choices.Add(choice);
            }
        }
        var cols = compact && ImGui.GetContentRegionAvail().X >= 245 * scale ? 2 : 1;
        ImGui.PushStyleVar(ImGuiStyleVar.CellPadding, new Vector2(3.5f, 3.5f) * scale);
        if (ImGui.BeginTable("LobbyFormats", cols, ImGuiTableFlags.SizingStretchSame | ImGuiTableFlags.NoPadOuterX))
        {
            foreach (var option in choices)
            {
                ImGui.TableNextColumn();
                var active = option == current;
                var height = Math.Max((compact ? 42 : 62) * scale, ImGui.GetTextLineHeight() * (compact ? 1 : 2) + 16 * scale);
                var clicked = DrawPveCardSurface("Choose##" + option.Id, height, active, out var min, out var max, out _);
                var dot = min + new Vector2(16 * scale, height / 2);
                var draw = ImGui.GetWindowDrawList();
                var color = ImGui.GetColorU32(active ? CompanionAccent : CompanionMuted);
                draw.AddCircle(dot, 6 * scale, color, 18, scale);
                if (active) draw.AddCircleFilled(dot, 3.5f * scale, color);
                var x = dot.X + 13 * scale;
                var width = max.X - x - 6 * scale;
                var line = ImGui.GetTextLineHeight();
                var name = PvpPresentation.FormatName(option);
                var hint = PvpPresentation.FormatHint(option);
                LobbyLabel(new(x, dot.Y - (compact ? line / 2 : line + 2 * scale)), width, name, Vector4.One);
                if (!compact) LobbyLabel(new(x, dot.Y + 2 * scale), width, hint, CompanionMuted);
                if (ImGui.IsItemHovered()) ImGui.SetTooltip($"{option.Name}\n{hint}\n{PvpPresentation.TeamRule(option)}");
                if (clicked) current = option;
            }
            ImGui.EndTable();
        }
        ImGui.PopStyleVar();
        if (formats.Count > 4)
        {
            const string popup = "All battle formats";
            if (DrawAccentButton($"All formats ({formats.Count})", new(-1, 25 * scale), CompanionAccent)) ImGui.OpenPopup(popup);
            var work = ImGui.GetMainViewport().WorkSize;
            ImGui.SetNextWindowSize(new(Math.Min(490 * scale, work.X * .9f), Math.Min(480 * scale, work.Y * .8f)), ImGuiCond.Appearing);
            if (ImGui.BeginPopup(popup))
            {
                foreach (var option in formats)
                {
                    if (ImGui.Selectable($"{option.Name}##{option.Id}", current == option)) current = option;
                    if (ImGui.IsItemHovered()) ImGui.SetTooltip(PvpPresentation.TeamRule(option));
                    OnlineText(PvpPresentation.ShortTeamRule(option), CompanionMuted);
                    ImGui.Separator();
                }
                ImGui.EndPopup();
            }
        }
        if (selected != current.Id) pvpTeamError = "";
        selected = current.Id;
        DrawOnlineFormatInfo(current, false);
        return current;
    }

    private void DrawOnlineFormatInfo(PvpFormatDto format, bool locked)
    {
        if (locked)
        {
            DrawFormatHeading(format);
            ImGui.TextWrapped(format.Name);
        }
        OnlineText(PvpPresentation.ShortTeamRule(format), CompanionAccent);
    }

    private void DrawFormatHeading(PvpFormatDto format)
    {
        var scale = CompanionScale;
        var caption = onlineView == 1 ? "Rules & scoring" : "Rules";
        var width = ImGui.GetContentRegionAvail().X;
        var button = ImGui.CalcTextSize(caption).X + ImGui.GetStyle().FramePadding.X * 2 + 8 * scale;
        var top = ImGui.GetCursorScreenPos();
        var height = Math.Max(30 * scale, ImGui.GetFrameHeight());
        ImGui.Dummy(new(width - button - 7 * scale, height));
        LobbyLabel(top + new Vector2(0, (height - ImGui.GetTextLineHeight()) / 2), width - button - 7 * scale, "Battle format", Vector4.One);
        ImGui.SameLine();
        if (DrawAccentButton(caption, new(-1, height), CompanionAccent)) ImGui.OpenPopup("Battle rules");
        var work = ImGui.GetMainViewport().WorkSize;
        ImGui.SetNextWindowSize(new(Math.Min(620 * scale, work.X * .9f), Math.Min(525 * scale, work.Y * .85f)), ImGuiCond.Appearing);
        if (!ImGui.BeginPopup("Battle rules")) return;
        if (DrawAccentButton("< Back to lobby", Vector2.Zero, CompanionAccent)) ImGui.CloseCurrentPopup();
        ImGui.TextWrapped(format.Name);
        OnlineText(PvpPresentation.TeamRule(format), CompanionAccent);
        ImGui.TextWrapped($"{PvpPresentation.LevelRule(format)} for this match only. Held items work, but you cannot use your Bag.");
        if (format.TeamPreview) ImGui.TextWrapped(format.GameType == "doubles" ? "Choose your two leads after seeing the other team." : "Choose your lead after seeing the other team.");
        if (onlineView == 1)
        {
            var season = pvpStatus!.Profile.Season;
            ImGui.Separator();
            OnlineText($"Season points     Win +{season.WinPoints}     Draw +{season.DrawPoints}     Loss +{season.LossPoints}", PokemonYellow);
            ImGui.TextWrapped(RankedForfeitRules.Notice);
        }
        ImGui.Separator();
        OnlineText("Team restrictions", CompanionAccent);
        foreach (var rule in PvpRuleGuide.TeamRules(format))
        {
            ImGui.Bullet();
            ImGui.SameLine();
            ImGui.TextWrapped(rule);
        }
        if (ImGui.TreeNode("What's banned in this format?"))
        {
            foreach (var (label, text) in PvpRuleGuide.Bans(format))
            {
                OnlineText(label, CompanionAccent);
                ImGui.TextWrapped(text);
            }
            ImGui.TreePop();
        }
        OnlineText("The server checks your team when you enter. Each format has the same rules in Casual, Ranked and Friendly.", CompanionMuted);
        ImGui.EndPopup();
    }

    private void DrawOnlineLobbyFooter(PvpFormatDto? format, HashSet<string> ids, PvpSeasonDto season, float actionWidth)
    {
        var scale = CompanionScale;
        if (!string.IsNullOrWhiteSpace(pvpTeamError))
        {
            if (DrawAccentButton("Team rejected / View details", new Vector2(-1, 26 * scale), PokemonRed)) ImGui.OpenPopup("Online team validation");
        }
        var work = ImGui.GetMainViewport().WorkSize;
        ImGui.SetNextWindowSize(new Vector2(Math.Min(560 * scale, work.X * .9f), Math.Min(380 * scale, work.Y * .85f)), ImGuiCond.Appearing);
        if (ImGui.BeginPopup("Online team validation"))
        {
            ImGui.TextColored(PokemonRed, "TEAM VALIDATION"); ImGui.TextWrapped(pvpTeamError);
            ImGui.Spacing(); ImGui.TextWrapped("Change the team or choose another format. The same restrictions apply in Casual, Ranked and Friendly battles.");
            if (ImGui.Button("Close")) ImGui.CloseCurrentPopup();
            ImGui.EndPopup();
        }
        var valid = format is not null && ids.Count >= format.MinTeamSize && ids.Count <= format.MaxTeamSize;
        var needTrainer = onlineView == 2 && OnlineInvitation is null && string.IsNullOrWhiteSpace(challengeTrainerId);
        var available = ImGui.GetContentRegionAvail().X;
        var status = format is null || onlineView != 2 && !season.FormatsAvailable ? "Format unavailable"
            : !valid ? $"Choose at least {format.MinTeamSize} Pokémon to continue."
            : needTrainer ? "Choose a trainer" : $"{PvpPresentation.FormatName(format)} · {ids.Count} registered";
        var ready = valid && !needTrainer && (onlineView == 2 || season.FormatsAvailable) && string.IsNullOrWhiteSpace(pvpTeamError);
        var side = available - actionWidth - ImGui.GetStyle().ItemSpacing.X;
        var inline = side > ImGui.CalcTextSize(status).X + 25 * scale && !(onlineView == 2 && OnlineInvitation is not null);
        var height = 41 * scale;
        var top = ImGui.GetCursorScreenPos();
        if (inline)
        {
            ImGui.Dummy(new(side, height));
            LobbyLabel(new(top.X, top.Y + (height - ImGui.GetTextLineHeight()) / 2), side, status, ready ? PokemonGreen : PokemonYellow);
            ImGui.SameLine();
        }
        else OnlineText(status, ready ? PokemonGreen : PokemonYellow);
        if (onlineView < 2)
        {
            var remaining = pvpStatus?.Profile.RankedCooldownUntil is { } until ? Math.Max(0, (int)Math.Ceiling((until - ServerNow).TotalSeconds)) : 0;
            var paused = onlineView == 1 && remaining > 0;
            ImGui.BeginDisabled(CollectionLocked || !valid || !season.FormatsAvailable || paused);
            if (DrawMatchButton(paused ? $"Queue paused / {remaining / 60}:{remaining % 60:D2}" : onlineView == 1 ? "Find ranked battle" : "Find casual battle", height))
                Run(JoinPvpQueue, "Joining matchmaking...");
            ImGui.EndDisabled();
        }
        else
        {
            var invitation = OnlineInvitation;
            if (invitation is not null)
            {
                var outgoing = invitation.FromUserId == trainer!.User.Id;
                var sideBySide = ImGui.GetContentRegionAvail().X >= ImGui.CalcTextSize("Accept with this team").X * 2 + 4 * ImGui.GetStyle().FramePadding.X + 8 * scale;
                var width = Math.Max(1, (ImGui.GetContentRegionAvail().X - 8 * scale) / 2);
                ImGui.BeginDisabled(busy);
                if (DrawAccentButton(outgoing ? "Cancel invitation" : "Decline", new Vector2(outgoing || !sideBySide ? -1 : width, 34 * scale), PokemonOrange))
                    RunOnlineAction(() => plugin.Api.ResolveChallenge(invitation.Id, outgoing ? "cancelled" : "declined"), "Updating invitation...");
                ImGui.EndDisabled();
                if (!outgoing)
                {
                    if (sideBySide) ImGui.SameLine(0, 8 * scale);
                    ImGui.BeginDisabled(CollectionLocked || !valid);
                    if (DrawAccentButton("Accept with this team", new Vector2(sideBySide ? width : -1, 34 * scale), PokemonGreen))
                    {
                        var team = FriendlyTeam();
                        RunOnlineAction(() => plugin.Api.AcceptChallenge(invitation.Id, team), "Starting friendly battle...");
                    }
                    ImGui.EndDisabled();
                }
            }
            else
            {
                ImGui.BeginDisabled(CollectionLocked || !valid || string.IsNullOrWhiteSpace(challengeTrainerId));
                if (DrawMatchButton("Send challenge", height) && format is not null)
                {
                    var id = challengeTrainerId.Trim(); var team = FriendlyTeam(); var formatId = format.Id;
                    RunOnlineAction(() => plugin.Api.ChallengeTrainer(id, team, formatId), "Sending invitation...");
                }
                ImGui.EndDisabled();
            }
        }
    }

    private static bool DrawMatchButton(string label, float height)
    {
        var gold = new Vector4(.98f, .8f, .44f, 1);
        ImGui.PushStyleColor(ImGuiCol.Button, gold);
        ImGui.PushStyleColor(ImGuiCol.ButtonHovered, Vector4.Lerp(gold, Vector4.One, .18f));
        ImGui.PushStyleColor(ImGuiCol.ButtonActive, Vector4.Lerp(gold, PokemonOrange, .25f));
        ImGui.PushStyleColor(ImGuiCol.Text, new Vector4(.09f, .07f, .035f, 1));
        var clicked = ImGui.Button(label, new(-1, height));
        ImGui.PopStyleColor(4);
        return clicked;
    }

    private static void OnlineText(string text, Vector4 color)
    { ImGui.PushStyleColor(ImGuiCol.Text, color); ImGui.TextWrapped(text); ImGui.PopStyleColor(); }

    private static void DrawOnlineForfeitNotice()
        => ImGui.TextWrapped(RankedForfeitRules.Notice);

    private void RunOnlineAction(Func<Task<PvpStatusDto>> action, string message) => Run(async () =>
    {
        pvpTeamError = string.Empty;
        try { ApplyPvpStatus(await InSession(action())); SetStatus("Friendly invitation updated."); }
        catch (Services.ApiException exception) when (exception.StatusCode == 400) { pvpTeamError = exception.Message; SetStatus("Team rejected. Open validation details.", true); }
    }, message);
}
