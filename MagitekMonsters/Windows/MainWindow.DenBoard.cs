using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Numerics;
using System.Threading.Tasks;
using Dalamud.Bindings.ImGui;
using MagitekMonsters.Contracts;
using MagitekMonsters.Models;
using MagitekMonsters.Services;

namespace MagitekMonsters.Windows;

public sealed partial class MainWindow
{
    private static string DenStars(int stars) => new('★', Math.Clamp(stars, 1, 5));

    private static void DenText(string text, Vector4 color)
    {
        ImGui.PushStyleColor(ImGuiCol.Text, color);
        ImGui.TextWrapped(text);
        ImGui.PopStyleColor();
    }

    private void DrawDenHeader(string title, string subtitle, bool board)
    {
        var scale = CompanionScale;
        var width = ImGui.GetContentRegionAvail().X;
        var codeLabel = raidShowCode ? "Back to board" : "Join by code";
        var buttons = ImGui.CalcTextSize("Raid rules").X + ImGui.GetStyle().FramePadding.X * 2;
        if (board) buttons += ImGui.CalcTextSize(codeLabel).X + ImGui.GetStyle().FramePadding.X * 2 + ImGui.GetStyle().ItemSpacing.X;
        var start = ImGui.GetCursorPosX();
        var space = width - buttons - 15 * scale;
        var sameLine = ImGui.CalcTextSize(title).X <= space;
        ImGui.AlignTextToFramePadding();
        ImGui.TextUnformatted(title);
        if (ImGui.CalcTextSize(title).X + ImGui.CalcTextSize(subtitle).X + 16 * scale <= (sameLine ? space : width)) ImGui.SameLine();
        else sameLine = false;
        ImGui.TextColored(CompanionMuted, subtitle);
        if (sameLine) ImGui.SameLine(start + width - buttons);
        if (DrawAccentButton("Raid rules", Vector2.Zero, CompanionMuted)) ImGui.OpenPopup("Raid rules");
        if (board)
        {
            SameLineIfFits(codeLabel, ImGui.GetWindowPos().X + start + width);
            if (DrawAccentButton(codeLabel, Vector2.Zero, CompanionAccent))
            {
                raidShowCode = !raidShowCode;
                raidJoinError = null;
            }
        }
        if (BeginConfirmationModal("Raid rules"))
        {
            ImGui.TextColored(CompanionAccent, "UNLOCKING DENS");
            ImGui.TextWrapped("Win 10 raids at one star tier to unlock the next. Repeat wins count. Dens rotate every six hours.");
            ImGui.Spacing();
            ImGui.TextColored(CompanionAccent, "IN BATTLE");
            ImGui.TextWrapped("Bring one Pokémon from your party or PC. Its level syncs to the den. NPC allies fill empty slots at the start.");
            ImGui.TextWrapped("Each trainer has three cheers, one transformation and one Z-Move with the right equipment. You cannot switch or use your Bag.");
            ImGui.Spacing();
            ImGui.TextColored(CompanionAccent, "REWARDS");
            ImGui.TextWrapped("Your first win in each den per rotation gives loot and a guaranteed catch. Catching uses one of your own balls.");
            if (DrawAccentButton("Close", new(-1, 30 * scale), CompanionAccent)) ImGui.CloseCurrentPopup();
            EndConfirmationModal();
        }
        ImGui.Spacing();
    }

    private static bool OpenListing(RaidListingDto listing, DateTimeOffset now) =>
        listing.Players is > 0 and < 4 && (listing.ExpiresAt == default || listing.ExpiresAt > now);

    private RaidBoardDto? indexedDenBoard;
    private DateTimeOffset nextLobbyExpiry;
    private Dictionary<string, List<RaidListingDto>> openDenRooms = new(StringComparer.Ordinal);

    private RaidDenDto? SelectDen(RaidBoardDto board, DateTimeOffset now)
    {
        if (indexedDenBoard != board || now >= nextLobbyExpiry)
        {
            indexedDenBoard = board;
            nextLobbyExpiry = DateTimeOffset.MaxValue;
            openDenRooms = new(StringComparer.Ordinal);
            foreach (var room in board.Rooms)
            {
                if (!OpenListing(room, now)) continue;
                if (!openDenRooms.TryGetValue(room.DenKey, out var rooms)) openDenRooms[room.DenKey] = rooms = [];
                rooms.Add(room);
                if (room.ExpiresAt != default && room.ExpiresAt < nextLobbyExpiry) nextLobbyExpiry = room.ExpiresAt;
            }
        }
        var den = board.Dens.Find(d => d.Key == selectedDenKey)
            ?? board.Dens.Find(d => d.LockReason.Length == 0 && openDenRooms.ContainsKey(d.Key))
            ?? board.Dens.Find(d => d.LockReason.Length == 0 && !d.RewardClaimed)
            ?? board.Dens.FirstOrDefault();
        selectedDenKey = den?.Key ?? "";
        return den;
    }

    private void DrawDenBoard(RaidBoardDto board)
    {
        var scale = CompanionScale;
        var now = DateTimeOffset.UtcNow;
        if (board.ServerTime != default && raidBoardObservedAt != default) now = board.ServerTime + (now - raidBoardObservedAt);
        var den = SelectDen(board, now);
        var remaining = den is null || den.RotationEndsAt == default ? (TimeSpan?)null : den.RotationEndsAt - now;
        var expired = remaining <= TimeSpan.Zero;
        var clock = remaining is not { } left ? "Rotates every 6 hours" : expired ? "Refreshing rotation..."
            : left.TotalMinutes < 1 ? "Rotates in under a minute" : $"Rotates in {(int)left.TotalHours}h {left.Minutes:00}m";
        DrawDenHeader("Cooperative Dens", clock, true);
        var pokemon = SelectedRaidPokemon();
        if (raidShowCode) { DrawJoinDenByCode(pokemon); return; }
        if (den is null) { ImGui.TextWrapped("No dens available right now."); return; }

        DrawDenProgress(board);
        ImGui.Spacing();
        var split = ImGui.GetContentRegionAvail().X >= 660 * scale;
        if (split)
        {
            if (!ImGui.BeginTable("DenBoard", 2, ImGuiTableFlags.SizingStretchProp | ImGuiTableFlags.NoPadOuterX)) return;
            ImGui.TableSetupColumn("Rotation", ImGuiTableColumnFlags.WidthStretch, .39f);
            ImGui.TableSetupColumn("Selected den", ImGuiTableColumnFlags.WidthStretch, .61f);
            ImGui.TableNextColumn();
        }
        ImGui.TextColored(CompanionAccent, $"CURRENT ROTATION    /    {board.Dens.Count} dens");
        var columns = !split && ImGui.GetContentRegionAvail().X >= 400 * scale ? 2 : 1;
        ImGui.PushStyleVar(ImGuiStyleVar.CellPadding, new Vector2(3, 2.5f) * scale);
        if (ImGui.BeginTable("DenList", columns, ImGuiTableFlags.SizingStretchSame | ImGuiTableFlags.NoPadOuterX))
        {
            foreach (var candidate in board.Dens)
            {
                ImGui.TableNextColumn();
                var count = openDenRooms.GetValueOrDefault(candidate.Key)?.Count ?? 0;
                if (DrawDenRow(candidate, count, candidate.Key == selectedDenKey))
                {
                    selectedDenKey = candidate.Key;
                    den = candidate;
                }
            }
            ImGui.EndTable();
        }
        ImGui.PopStyleVar();
        if (split) ImGui.TableNextColumn();
        else ImGui.Spacing();
        DrawDenBanner(den);
        DrawDenRewards(den, den.RewardClaimed);
        DrawDenPartner(pokemon);
        if (expired) DenText("The rotation has ended. Waiting for the new dens.", PokemonOrange);
        else if (den.LockReason.Length > 0)
        {
            DrawCompanionPanel("LockedDen", new Vector2(10, 8) * scale, () =>
            {
                DenText($"{den.Stars}★ dens are locked", PokemonOrange);
                ImGui.TextWrapped(den.LockReason);
                if (den.MinimumLevel > 0) ImGui.TextWrapped($"Bring a Pokémon at Lv. {den.MinimumLevel} or higher.");
            });
            var prior = board.Dens.LastOrDefault(d => d.Stars < den.Stars && d.LockReason.Length == 0);
            if (prior is not null && DrawAccentButton($"View a {prior.Stars}★ den", new(-1, 30 * scale), CompanionAccent))
                selectedDenKey = prior.Key;
        }
        else DrawDenRooms(den, pokemon);
        if (split) ImGui.EndTable();
    }

    private static void DrawDenProgress(RaidBoardDto board)
    {
        var scale = CompanionScale;
        var line = ImGui.GetTextLineHeight();
        var progress = board.Progress;
        var locked = board.Dens.Find(d => d.LockReason.Length != 0);
        var next = locked?.Stars ?? 0;
        var tier = next - 1;
        var wins = Math.Clamp(progress.WinsByStars.GetValueOrDefault(tier.ToString(CultureInfo.InvariantCulture)), 0, 10);
        var width = ImGui.GetContentRegionAvail().X;
        var size = new Vector2(width, Math.Max(58 * scale, 2 * line + 19 * scale));
        var min = ImGui.GetCursorScreenPos();
        ImGui.Dummy(size);
        var draw = ImGui.GetWindowDrawList();
        var max = min + size;
        draw.AddRectFilled(min, max, ImGui.GetColorU32(new Vector4(.13f,.15f,.20f,1)), 4 * scale);
        draw.AddRect(min, max, ImGui.GetColorU32(CompanionPanelBorder), 4 * scale);
        var pad = 12 * scale;
        var x = min.X + pad;
        var y = min.Y + size.Y / 2;
        var end = max.X - pad;
        if (width > 520 * scale)
        {
            var side = 32 * scale;
            EmeraldUi.Draw("item/terashard", new(x, y - side / 2), new(side));
            x += 44 * scale;
        }
        var stats = $"{progress.Wins:N0} victories";
        var best = progress.BestStars > 0 ? $"Best clear {progress.BestStars}★" : "No clears yet";
        if (next > 1 && width >= 480 * scale)
        {
            var statWidth = Math.Max(ImGui.CalcTextSize(stats).X, ImGui.CalcTextSize(best).X);
            end -= statWidth + 2 * pad;
            draw.AddLine(new(end + pad, min.Y + 9 * scale), new(end + pad, max.Y - 9 * scale), ImGui.GetColorU32(CompanionPanelBorder));
            RaidText(new(end + 2 * pad, y - line - scale), statWidth, stats, Vector4.One);
            RaidText(new(end + 2 * pad, y + scale), statWidth, best, CompanionMuted);
        }
        if (next <= 1)
        {
            RaidText(new(x, y - line - scale), end - x, locked?.LockReason ?? "All den tiers unlocked", locked is null ? PokemonGreen : PokemonOrange);
            RaidText(new(x, y + scale), end - x, $"{stats}    /    {best}", CompanionMuted);
            return;
        }
        var label = $"{wins} / 10 wins at {tier}★";
        var labelWidth = ImGui.CalcTextSize(label).X;
        var topY = y - line - 4 * scale;
        RaidText(new(x, topY), end - x - labelWidth - 5 * scale, $"Unlock {next}★ dens", CommandGold);
        RaidText(new(end - labelWidth, topY), labelWidth, label, CompanionMuted);
        var step = (end - x + 3 * scale) / 10;
        for (var i = 0; i < 10; i++)
            draw.AddRectFilled(new(x + step * i, y + 6 * scale), new(x + step * (i + 1) - 3 * scale, y + 12 * scale),
                ImGui.GetColorU32(i < wins ? CompanionAccent : new Vector4(.225f,.25f,.33f,1)), scale);
    }

    private void DrawJoinDenByCode(PokemonDto? pokemon)
    {
        var scale = CompanionScale;
        var restriction = CollectionEditRestriction ?? RaidPokemonRestriction(pokemon, 0);
        DrawDenPartner(pokemon);
        ImGui.TextColored(CompanionAccent, "LOBBY CODE");
        ImGui.SetNextItemWidth(Math.Min(240 * scale, ImGui.GetContentRegionAvail().X - 100 * scale));
        if (ImGui.InputTextWithHint("##RaidCode", "8 characters", ref raidJoinCode, 8, ImGuiInputTextFlags.CharsUppercase))
            raidJoinError = null;
        ImGui.SameLine();
        var code = raidJoinCode.Trim().ToUpperInvariant();
        ImGui.BeginDisabled(busy || restriction is not null || code.Length != 8 || !code.All(char.IsAsciiLetterOrDigit));
        if (DrawAccentButton("Join lobby", new(95 * scale, 0), PokemonBlue))
            Run(() => JoinDenByCode(code), "Joining raid...");
        ImGui.EndDisabled();
        if (raidJoinError is not null) DenText(raidJoinError, PokemonOrange);
        else if (restriction is not null && !busy && pokemon is not null) DenText(restriction, PokemonOrange);
    }

    private async Task JoinDenByCode(string code)
    {
        raidJoinError = null;
        try { await RaidAction("join", new RaidJoinRequest(raidPokemonId, Code: code), true); }
        catch (ApiException exception) when (exception.StatusCode is 400 or 404 or 409 or 429 && exception.Code != "mutation_committed")
        {
            raidJoinError = exception.Message;
            throw;
        }
    }

    private bool DrawDenRow(RaidDenDto den, int openRooms, bool selected)
    {
        var scale = CompanionScale;
        var line = ImGui.GetTextLineHeight();
        var height = Math.Max(49 * scale, 2 * line + 12 * scale);
        var clicked = DrawPveCardSurface("den##" + den.Key, height, selected, out var min, out var max, out _);
        if (!ImGui.IsItemVisible()) return clicked;
        var species = SpeciesDisplayCatalog.Name(den.Species);
        var status = den.LockReason.Length > 0 ? "Locked" : openRooms > 0 ? openRooms == 1 ? "1 lobby" : $"{openRooms} lobbies"
            : den.RewardClaimed ? "Claimed" : "";
        var hasRoom = openRooms > 0 && den.LockReason.Length == 0;
        var width = max.X - min.X;
        var image = Math.Min(41 * scale, width * .19f);
        DrawPokemonIconAt(den.Species, false, min + new Vector2(8 * scale, (height - image) / 2), new(image));
        var x = min.X + image + 15 * scale;
        var mid = (min.Y + max.Y) / 2;
        var right = max.X - 9 * scale;
        var statusWidth = ImGui.CalcTextSize(status).X;
        var compact = width < 254 * scale;
        var statusX = right - statusWidth;
        var type = den.Stars >= 3 ? den.TeraType : SpeciesDisplayCatalog.Get(den.Species)?.Types.FirstOrDefault() ?? "";
        var stars = DenStars(den.Stars);
        var nameWidth = (compact ? right : statusX - 5 * scale) - x;
        RaidText(new(x, mid - line - scale), nameWidth, species, selected ? CompanionAccent : Vector4.One);
        RaidText(new(x, mid + scale), statusX - x, stars, CommandGold);
        var typeX = x + ImGui.CalcTextSize(stars).X + 7 * scale;
        var typeRoom = statusX - typeX - 4 * scale;
        DrawInlineType(type, new(typeX, mid + scale), typeRoom, CompanionMuted, den.Stars >= 3);
        RaidText(new(statusX, compact ? mid + scale : mid - line / 2), statusWidth, status, hasRoom ? PokemonGreen : CompanionMuted);
        if (ImGui.IsItemHovered())
        {
            var detail = den.LockReason.Length > 0 ? den.LockReason : den.RewardClaimed ? "Rewards already claimed this rotation." : "Rewards available.";
            ImGui.SetTooltip($"{species}    {stars}\n{detail}");
        }
        return clicked;
    }

    private void DrawDenBanner(RaidDenDto den)
    {
        var scale = CompanionScale;
        var line = ImGui.GetTextLineHeight();
        var size = new Vector2(ImGui.GetContentRegionAvail().X, Math.Max(166 * scale, 6 * line + 36 * scale));
        var top = ImGui.GetCursorScreenPos();
        ImGui.Dummy(size);
        var after = ImGui.GetCursorScreenPos();
        var draw = ImGui.GetWindowDrawList();
        var end = top + size;
        var art = top + new Vector2(size.X * .4f, 0);
        draw.PushClipRect(top, end, true);
        DrawDenCavern(den.Theme, art, end - art);
        var shade = ImGui.GetColorU32(new Vector4(.075f, .07f, .145f, 1));
        draw.AddRectFilled(top, new(art.X + 1, end.Y), shade, 4 * scale);
        draw.AddRectFilledMultiColor(art, new(top.X + .69f * size.X, end.Y), shade, 0, 0, shade);
        var center = top + size * new Vector2(.70f, .695f);
        if (GetFrontSprite(den.Species, false) is { } boss)
        {
            var fitted = boss.Region.Fit(new(Math.Min(size.Y * .61f, size.X * .38f)));
            DrawSpriteRegion(boss.Texture, boss.Region, center - new Vector2(fitted.X / 2, fitted.Y), fitted, uint.MaxValue, false);
        }
        var x = top.X + 14 * scale;
        var y = top.Y + (size.Y - 5.4f * line - 24 * scale) / 2;
        var width = Math.Max(1, size.X * .5f - 18 * scale);
        RaidText(new(x, y), width, DenStars(den.Stars), CommandGold);
        y += line + 3 * scale;
        var name = SpeciesDisplayCatalog.Name(den.Species);
        var font = Math.Min(1.42f, width / Math.Max(1, ImGui.CalcTextSize(name).X)) * ImGui.GetFontSize();
        draw.AddText(ImGui.GetFont(), font, new(x, y), ImGui.GetColorU32(Vector4.One), name);
        y += 1.42f * line + 3 * scale;
        RaidText(new(x, y), width, den.Theme + " den", CompanionMuted);
        y += line + 5 * scale;
        var tera = den.Stars >= 3 && den.TeraType.Length > 0;
        var typeX = x;
        if (tera)
        {
            RaidText(new(x, y), width, "Tera", CompanionAccent);
            typeX += ImGui.CalcTextSize("Tera").X + 6 * scale;
        }
        IReadOnlyList<string> types = tera ? [den.TeraType] : SpeciesDisplayCatalog.Get(den.Species)?.Types ?? [];
        ImGui.SetCursorScreenPos(new(typeX, y));
        DrawTypeBadges(types, width - (typeX - x), tera);
        y += Math.Max(line, 16 * scale) + 8 * scale;
        RaidText(new(x, y), width, den.MinimumLevel > 0 ? $"Min. Lv. {den.MinimumLevel}" : $"Battle Lv. {den.Level}", Vector4.One);
        draw.PopClipRect();
        draw.AddRect(top, end, ImGui.GetColorU32(CompanionPanelBorder), 4 * scale);
        ImGui.SetCursorScreenPos(after);
    }

    private void DrawDenRewards(RaidDenDto den, bool claimed)
    {
        DrawCompanionPanel("DenRewards", new Vector2(10, 8) * CompanionScale, () =>
        {
            if (claimed)
            {
                DenText("Rewards claimed this rotation", PokemonGreen);
                DenText("Replay for tier progress or to help friends. No extra loot or catch.", CompanionMuted);
                return;
            }
            ImGui.TextColored(CompanionAccent, "FIRST CLEAR THIS ROTATION");
            SameLineIfFits("Guaranteed catch", ImGui.GetCursorScreenPos().X + ImGui.GetContentRegionAvail().X);
            ImGui.TextColored(PokemonGreen, "Guaranteed catch");
            string Item(string id, string fallback) => CatalogItem(id)?.Name ?? fallback;
            ImGui.TextWrapped($"¥ {den.Currency:N0}    +{den.Experience:N0} base EXP    2× {Item(den.Medicine, "Medicine")}    {Item(den.Ball, "Ball")}");
            DenText("Catching the boss uses one of your own balls.", CompanionMuted);
        });
    }

    private void DrawDenPartner(PokemonDto? pokemon)
    {
        var scale = CompanionScale;
        DrawCompanionPanel("DenPartner", new Vector2(10, 8) * scale, () =>
        {
            if (pokemon is null)
            {
                if (DrawAccentButton("Choose Pokémon from party or PC", new(-1, 34 * scale), CommandGold)) OpenRaidPicker();
                return;
            }
            if (!ImGui.BeginTable("Partner", 3, ImGuiTableFlags.NoPadOuterX)) return;
            ImGui.TableSetupColumn("Icon", ImGuiTableColumnFlags.WidthFixed, 44 * scale);
            ImGui.TableSetupColumn("Member", ImGuiTableColumnFlags.WidthStretch);
            ImGui.TableSetupColumn("Select", ImGuiTableColumnFlags.WidthFixed, 75 * scale);
            ImGui.TableNextColumn();
            DrawPokemonIcon(pokemon.Appearance, pokemon.Shiny, new(44 * scale), pokemon.Gender);
            ImGui.TableNextColumn();
            ImGui.TextColored(CompanionAccent, "YOUR POKÉMON");
            ImGui.TextWrapped($"{(pokemon.Nickname.Length > 0 ? pokemon.Nickname : pokemon.DisplaySpecies)}  Lv. {pokemon.Level}");
            var held = pokemon.HeldItem.Length == 0 ? "No held item" : TradingItemName(pokemon.HeldItem);
            DenText(string.Join(" / ", pokemon.Types) + " · " + held, CompanionMuted);
            ImGui.TableNextColumn();
            ImGui.Dummy(new(1, 5 * scale));
            if (DrawAccentButton("Change", new(-1, 30 * scale), CompanionAccent)) OpenRaidPicker();
            ImGui.EndTable();
        });
    }

    private void DrawDenRooms(RaidDenDto den, PokemonDto? pokemon)
    {
        var scale = CompanionScale;
        var restriction = CollectionEditRestriction ?? RaidPokemonRestriction(pokemon, den.MinimumLevel);
        if (!busy && restriction is not null && pokemon is not null) DenText(restriction, PokemonOrange);
        var rooms = openDenRooms.GetValueOrDefault(den.Key);
        if (rooms is null) DenText("No public lobbies yet. Host one to get started.", CompanionMuted);
        else ImGui.TextColored(CompanionAccent, "PUBLIC LOBBIES");
        for (var index = 0; rooms is not null && index < rooms.Count; index++)
        {
            var listing = rooms[index];
            ImGui.PushID(listing.Id);
            DrawCompanionPanel("DenRoom", new Vector2(8, 5) * scale, () =>
            {
                var min = ImGui.GetCursorScreenPos();
                var width = ImGui.GetContentRegionAvail().X;
                var button = 64 * scale;
                var joinX = min.X + width - button;
                var y = min.Y + 14 * scale;
                var right = joinX - 43 * scale;
                RaidText(new(right, y - ImGui.GetTextLineHeight() / 2), 39 * scale, $"{listing.Players}/4", CompanionMuted);
                if (width > 270 * scale)
                {
                    var side = 16 * scale;
                    right -= 4 * side + 6 * scale;
                    for (var i = 0; i < 4; i++)
                        EmeraldUi.Draw(i < listing.Players ? "caught" : "emptyball", new(right + i * side, y - side / 2), new(side));
                }
                RaidText(new(min.X, y - ImGui.GetTextLineHeight() / 2), right - min.X - 6 * scale, listing.HostName, Vector4.One);
                ImGui.SetCursorScreenPos(new(joinX, min.Y));
                ImGui.BeginDisabled(restriction is not null);
                if (DrawAccentButton("Join", new(button, 28 * scale), PokemonGreen))
                    Run(() => RaidAction("join", new RaidJoinRequest(raidPokemonId, RoomId: listing.Id), true), "Joining raid...");
                ImGui.EndDisabled();
            });
            ImGui.PopID();
        }
        ImGui.Separator();
        var widthLeft = ImGui.GetContentRegionAvail().X;
        ImGui.Checkbox("Private lobby", ref raidPrivate);
        if (widthLeft - ImGui.GetItemRectSize().X > 155 * scale) ImGui.SameLine();
        ImGui.BeginDisabled(restriction is not null);
        if (DrawAccentButton(raidPrivate ? "Host private raid" : "Host raid", new(-1, 32 * scale), CompanionAccent))
            Run(() => RaidAction("create", new RaidCreateRequest(den.Key, raidPokemonId, raidPrivate), true), "Opening raid lobby...");
        ImGui.EndDisabled();
        DenText("NPCs fill empty slots when the host starts the raid.", CompanionMuted);
    }
}
