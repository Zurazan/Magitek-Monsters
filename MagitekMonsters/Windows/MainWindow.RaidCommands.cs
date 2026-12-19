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
    private static float RaidMoveColumn(float width) => (width - 10 * CompanionScale) * .66f;

    private void DrawRaidCommands(RaidRoomDto room, RaidActorDto own, Vector2 origin, Vector2 size)
    {
        var draw = ImGui.GetWindowDrawList();
        var scale = CompanionScale;
        var gap = 6 * scale;
        var pad = new Vector2(8, 7) * scale;
        draw.AddRectFilled(origin, origin + size, ImGui.GetColorU32(new Vector4(.125f, .14f, .20f, 1)), 5 * scale);
        draw.AddLine(origin, origin + new Vector2(size.X, 0), ImGui.GetColorU32(CommandNavy), 2 * scale);
        var start = origin + pad;
        var inner = size - 2 * pad;
        var row = ImGui.GetFrameHeight() + gap;
        var height = inner.Y - row;
        var moves = RaidMoveColumn(inner.X);
        var column = new Vector2(moves + 10 * scale, 0);
        var cheers = inner.X - column.X;
        var line = ImGui.GetTextLineHeight();
        var canChoose = !room.Paused && !room.Submitted && room.CanAct;
        ImGui.SetCursorScreenPos(start);

        if (!canChoose)
        {
            var title = room.Paused ? "Raid paused" : own.Commanding ? "Commander active · Passing automatically"
                : room.Submitted ? "Action saved" : "Waiting for the next round";
            var waiting = room.Snapshot!.Allies.Where(actor => actor.Slot != room.OwnSlot && !actor.Npc && !actor.Submitted)
                .Select(actor => actor.Species).ToArray();
            var subtitle = room.Paused ? "Your raid is saved." : waiting.Length == 0 ? "Resolving the round..." : "Waiting for " + string.Join(", ", waiting);
            ImGui.SetCursorScreenPos(start + new Vector2(0, inner.Y * .5f - line - gap / 2));
            DrawCenteredCompanionText(title, CompanionAccent);
            if (ImGui.CalcTextSize(subtitle).X <= inner.X) DrawCenteredCompanionText(subtitle, CompanionMuted);
            else DrawClippedText(subtitle, inner.X, CompanionMuted);
            return;
        }

        ImGui.BeginDisabled(busy);
        if (raidTargetMove is { } move)
            DrawRaidTargets(room, move, start, inner);
        else if (raidCheer is { } index && own.CanCheer && own.Cheers > 0)
        {
            var cheer = RaidCheers[index];
            var button = new Vector2((inner.X - gap) / 2, Math.Min(39 * scale, height * .42f));
            DrawClippedText($"{cheer.Label} / Uses your action and 1 of {own.Cheers} remaining cheers", inner.X, CommandGold);
            ImGui.PushTextWrapPos(ImGui.GetCursorPosX() + inner.X);
            ImGui.TextWrapped(cheer.Description);
            ImGui.PopTextWrapPos();
            ImGui.SetCursorScreenPos(start + new Vector2(0, inner.Y - button.Y));
            if (CommandButton("Back", button, CommandCream)) raidCheer = null;
            ImGui.SetCursorScreenPos(start + new Vector2(button.X + gap, inner.Y - button.Y));
            if (CommandButton("Use cheer", button, new(.57f, .88f, .74f, 1))) SubmitRaidChoice(new RaidTurnChoice(Cheer: cheer.Kind));
        }
        else
        {
            if (pendingRaidChoice is not null && pendingRaidRound == room.RoundId && !busy)
            {
                if (DrawAccentSmallButton("Retry action", PokemonBlue))
                    Run(() => RaidAction("choose", pendingRaidChoice), "Retrying raid action...");
            }
            else DrawRaidModifier(own);
            var buttons = start + new Vector2(0, row);
            DrawRaidMoves(own, buttons, new((moves - gap) / 2, (height - gap) / 2));
            var label = cheers < 132 * scale ? $"Cheers {own.Cheers}/3" : "Cheers";
            RaidText(start + column + new Vector2(0, 2 * scale), cheers, label, Vector4.One);
            if (cheers >= 132 * scale)
            {
                var count = $"{own.Cheers} / 3 left";
                var width = ImGui.CalcTextSize(count).X;
                RaidText(start + new Vector2(inner.X - width, 2 * scale), width, count, CompanionMuted);
            }
            ImGui.BeginDisabled(!own.CanCheer || own.Cheers <= 0);
            var h = (height - 2 * gap) / 3;
            for (var i = 0; i < RaidCheers.Length; i++)
            {
                var (id, name, description) = RaidCheers[i];
                var pos = buttons + column + new Vector2(0, i * (h + gap));
                ImGui.SetCursorScreenPos(pos);
                var color = id switch { "heal" => new Vector4(.57f, .88f, .74f, 1), "attack" => new(1, .60f, .56f, 1), _ => new(.62f, .79f, .99f, 1) };
                if (CommandButton("##DenCheer" + id, new(cheers, h), color)) raidCheer = i;
                var text = pos + new Vector2(Math.Min(11 * scale, cheers * .05f), (h - line) / 2);
                RaidText(text, cheers * .9f, name, CommandInk);
                var effect = id == "heal" ? "25% HP" : "+1 stage";
                var effectWidth = ImGui.CalcTextSize(effect).X;
                if (ImGui.CalcTextSize(name).X + effectWidth + 32 * scale <= cheers)
                    RaidText(new(pos.X + cheers - effectWidth - 10 * scale, text.Y), effectWidth, effect, CommandInk);
                if (ImGui.IsItemHovered(ImGuiHoveredFlags.AllowWhenDisabled))
                    ImGui.SetTooltip(own.Cheers <= 0 ? "All three cheers have been used." : description);
            }
            ImGui.EndDisabled();
        }
        ImGui.EndDisabled();
    }

    private void DrawRaidMoves(RaidActorDto own, Vector2 start, Vector2 button)
    {
        var gap = 6 * CompanionScale;
        var index = 0;
        foreach (var move in own.Moves)
        {
            var powered = raidModifier == "zmove" ? own.ZMoves?.ElementAtOrDefault(move.Index - 1)
                : raidModifier == "dynamax" ? own.MaxMoves?.MaxMoves.ElementAtOrDefault(move.Index - 1) : null;
            var shown = powered is null ? move : new RaidMoveDto { Index = move.Index, Move = powered.Move, TypeHints = powered.TypeHints,
                LegalTargets = powered.LegalTargets, Pp = move.Pp, Maxpp = move.Maxpp, Disabled = powered.Disabled };
            var disabled = shown.Disabled || move.Pp == 0 || shown.LegalTargets.Count == 0 || (raidModifier is "zmove" or "dynamax") && powered is null;
            var info = new BattleMoveDto { Id = BattleLayout.MoveLabel(move.Move).Name, Move = move.Move, Pp = move.Pp, Maxpp = move.Maxpp, Disabled = move.Disabled };
            ImGui.SetCursorScreenPos(start + new Vector2(index % 2 * (button.X + gap), index / 2 * (button.Y + gap)));
            ImGui.BeginDisabled(disabled);
            if (DrawMoveTile($"RaidMove{move.Index}", shown.Move, info, button, false, shown.TypeHints,
                powered is null ? raidModifier : "", shown.LegalTargets.Count == 1 ? shown.LegalTargets[0] : 0, move.Type))
            {
                if (shown.LegalTargets.Count == 1) SubmitRaidMove(shown, shown.LegalTargets[0]);
                else raidTargetMove = shown;
            }
            ImGui.EndDisabled();
            index++;
        }
    }

    private void DrawRaidTargets(RaidRoomDto room, RaidMoveDto move, Vector2 start, Vector2 size)
    {
        var state = room.Snapshot!;
        var scale = CompanionScale;
        var gap = 5 * scale;
        var top = ImGui.GetFrameHeight() + gap;
        var cols = move.LegalTargets.Count > 4 ? 3 : 2;
        var button = new Vector2((size.X - (cols - 1) * gap) / cols, (size.Y - top - gap) * .5f);
        if (DrawAccentSmallButton("Back", CompanionMuted)) raidTargetMove = null;
        ImGui.SameLine();
        DrawClippedText(move.Move, ImGui.GetContentRegionAvail().X - gap, CompanionAccent);
        for (var i = 0; i < move.LegalTargets.Count; i++)
        {
            var target = move.LegalTargets[i];
            var ally = target < 0 ? state.Allies.FirstOrDefault(a => a.Slot == -target - 1) : null;
            var label = target == 1 ? state.Boss.Species : ally is null ? "Field" : $"{ally.Slot + 1} · {ally.Species}";
            var hint = plugin.Configuration.MoveTypeHintsEnabled ? BattleTypeHints.Preview(move.TypeHints, raidModifier, target) : null;
            if (hint is not null) label += " / " + hint.Badge;
            var pos = start + new Vector2(i % cols * (button.X + gap), top + i / cols * (button.Y + gap));
            ImGui.SetCursorScreenPos(pos);
            if (CommandButton($"##RaidTarget{target}", button, target > 0 ? new(1, .68f, .62f, 1) : new(.72f, .85f, 1, 1)))
                SubmitRaidMove(move, target);
            RaidText(pos + new Vector2(gap, (button.Y - ImGui.GetTextLineHeight()) / 2), button.X - 2 * gap, label, CommandInk);
            if (ImGui.IsItemHovered()) ImGui.SetTooltip(hint is null ? label : $"{label}\n{hint.Description}");
        }
    }
}
