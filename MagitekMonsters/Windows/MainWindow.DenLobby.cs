using System;
using System.Linq;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using MagitekMonsters.Contracts;
using MagitekMonsters.Models;
using MagitekMonsters.Services;

namespace MagitekMonsters.Windows;

public sealed partial class MainWindow
{
    private void DrawRaidLobby(RaidRoomDto room)
    {
        var scale = CompanionScale;
        var width = ImGui.GetContentRegionAvail().X;
        var players = room.Players.Count;
        var ready = room.Players.Count(p => p.Ready);
        var count = $"{players} / 4 trainers";
        DrawDenHeader(room.Private ? "Private lobby" : "Public lobby", count, false);
        var split = width >= 600 * scale;
        if (ImGui.BeginTable("LobbyOverview", split ? 2 : 1, ImGuiTableFlags.SizingStretchSame | ImGuiTableFlags.NoPadOuterX))
        {
            ImGui.TableNextColumn();
            DrawDenBanner(room.Den);
            ImGui.TableNextColumn();
            DrawCompanionPanel("LobbyAccess", new Vector2(12, split ? 16 : 9) * scale, () =>
            {
                ImGui.TextColored(CompanionAccent, "LOBBY CODE");
                ImGui.AlignTextToFramePadding();
                ImGui.TextUnformatted(room.Code);
                ImGui.SameLine();
                if (DrawAccentButton("Copy code", Vector2.Zero, CompanionAccent))
                {
                    ImGui.SetClipboardText(room.Code);
                    SetStatus("Lobby code copied.");
                }
                ImGui.Spacing();
                ImGui.BeginDisabled(busy || players >= 4);
                if (DrawAccentButton("Invite friend", new(-1, 32 * scale), CompanionAccent)) OpenFriendPicker("den");
                ImGui.EndDisabled();
                DenText(players >= 4 ? "This lobby is full." : room.Private ? "Invite friends or share your code." : "Anyone can join from the Den board.", CompanionMuted);
            });
            ImGui.EndTable();
        }

        ImGui.Spacing();
        ImGui.TextColored(CompanionAccent, $"RAID PARTY    /    {ready} of {players} ready");
        if (ImGui.BeginTable("RaidSeating", width >= 540 * scale ? 2 : 1, ImGuiTableFlags.SizingStretchSame | ImGuiTableFlags.NoPadOuterX))
        {
            for (var slot = 0; slot < 4; slot++)
            {
                ImGui.TableNextColumn();
                var player = room.Players.Find(p => p.Slot == slot);
                ImGui.PushID(slot);
                DrawDenSeat(player, slot == room.OwnSlot);
                ImGui.PopID();
            }
            ImGui.EndTable();
        }
        ImGui.Spacing();
        DrawDenRewards(room.Den, room.RepeatReward || room.RewardClaimed || room.Den.RewardClaimed);
        var levelReason = RaidLevelRestriction(room.SelectedPokemon, room.Den.MinimumLevel);
        if (levelReason is not null) DenText(levelReason, PokemonOrange);
        else if (players < 4)
            DenText(players == 3 ? "One NPC ally will fill the open slot." : $"{4 - players} NPC allies will fill the open slots.", CompanionMuted);
        else DenText("All four slots are filled.", CompanionMuted);

        var gap = ImGui.GetStyle().ItemSpacing.X;
        var leave = Math.Max(108 * scale, ImGui.CalcTextSize("Leave lobby").X + ImGui.GetStyle().FramePadding.X * 2);
        var height = 34 * scale;
        var stack = width < (room.Host ? 370 : 260) * scale;
        ImGui.BeginDisabled(busy);
        if (DrawAccentButton("Leave lobby", new(stack ? -1 : leave, height), PokemonOrange)) ConfirmRaidLeave(room);
        if (!stack) ImGui.SameLine();
        ImGui.BeginDisabled(!room.Ready && levelReason is not null);
        if (DrawAccentButton(room.Ready ? "Unready" : "Ready up", new(room.Host && !stack ? (width - leave - 2 * gap) / 2 : -1, height),
            room.Ready ? CompanionMuted : PokemonGreen))
            Run(() => RaidAction("ready", new RaidReadyRequest(!room.Ready)), "Updating readiness...");
        ImGui.EndDisabled();
        if (room.Host)
        {
            if (!stack) ImGui.SameLine();
            ImGui.BeginDisabled(!room.Ready || levelReason is not null || players == 0 || ready != players || room.Players.Any(p => p.Level < room.Den.MinimumLevel));
            if (DrawAccentButton("Start raid", new(-1, height), CompanionAccent))
                Run(() => RaidAction("start", EmptyRequest.Instance), "Entering the den...");
            ImGui.EndDisabled();
        }
        ImGui.EndDisabled();
        if (room.Ready && !room.Host) DenText("Waiting for the host to start.", CompanionMuted);
        else if (room.Host && ready < players) DenText("All trainers need to ready up before you can start.", CompanionMuted);
    }

    private void DrawDenSeat(RaidPlayerDto? player, bool own)
    {
        var scale = CompanionScale;
        var line = ImGui.GetTextLineHeight();
        var width = ImGui.GetContentRegionAvail().X;
        var height = Math.Max(96 * scale, 4 * line + 28 * scale);
        var min = ImGui.GetCursorScreenPos();
        ImGui.Dummy(new(width, height));
        var after = ImGui.GetCursorScreenPos();
        var draw = ImGui.GetWindowDrawList();
        var pad = 10 * scale;
        draw.AddRectFilled(min, min + new Vector2(width, height), ImGui.GetColorU32(player is null ? CompanionSurface : CompanionPanelSurface), 4 * scale);
        draw.AddRect(min, min + new Vector2(width, height), ImGui.GetColorU32(own && player is not null ? CompanionAccent : CompanionPanelBorder), 4 * scale);
        if (player is null)
        {
            var center = min + new Vector2(width, height) / 2;
            var text = "NPC support at start";
            draw.AddText(center - new Vector2(ImGui.CalcTextSize("Open slot").X / 2, line + 2 * scale), ImGui.GetColorU32(Vector4.One), "Open slot");
            draw.AddText(center - new Vector2(ImGui.CalcTextSize(text).X / 2, -2 * scale), ImGui.GetColorU32(CompanionMuted), text);
            return;
        }

        var label = (own ? "You" : player.Name) + (player.Host ? " · Host" : "");
        var state = player.Ready ? "Ready" : "Choosing";
        var stateWidth = ImGui.CalcTextSize(state).X;
        var right = min.X + width - pad;
        var titleWidth = width - 3 * pad - stateWidth;
        var pos = min + new Vector2(pad);
        RaidText(pos, titleWidth, label, own ? CompanionAccent : Vector4.One);
        RaidText(new(right - stateWidth, pos.Y), stateWidth, state, player.Ready ? PokemonGreen : PokemonOrange);
        var size = height - 2 * pad - line - 5 * scale;
        var bottom = min.Y + height - pad;
        DrawPokemonIconAt(player.Species, player.Shiny, new(pos.X, bottom - size), new(size), player.Gender);
        var x = pos.X + size + pad;
        var name = SpeciesDisplayCatalog.Name(player.Species);
        var middle = bottom - size / 2;
        RaidText(new(x, middle - line - 4 * scale), right - x, name, Vector4.One);
        RaidText(new(x, middle + 4 * scale), right - x, $"Lv. {player.Level}", player.Level < (raidRoom?.Den.MinimumLevel ?? 0) ? PokemonOrange : CompanionMuted);
        if (ImGui.IsItemHovered() && (ImGui.CalcTextSize(label).X > titleWidth || ImGui.CalcTextSize(name).X > right - x))
            ImGui.SetTooltip($"{label}\n{name}  Lv. {player.Level}");
        if (!own) return;
        ImGui.SetCursorScreenPos(new(right - 73 * scale, bottom - 25 * scale));
        ImGui.BeginDisabled(busy);
        if (DrawAccentButton("Change", new(73 * scale, 25 * scale), CompanionAccent)) OpenRaidPicker();
        ImGui.EndDisabled();
        ImGui.SetCursorScreenPos(after);
    }
}
