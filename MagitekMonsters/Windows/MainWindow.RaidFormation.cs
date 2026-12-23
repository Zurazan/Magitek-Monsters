using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using MagitekMonsters.Models;
using MagitekMonsters.Services;

namespace MagitekMonsters.Windows;

public sealed partial class MainWindow
{
    private double raidShieldBreakAt = double.NegativeInfinity;
    private int raidFieldFrame;

    private void ResetRaidHud()
    {
        raidHudSnapshot = null;
        raidShieldBreakAt = double.NegativeInfinity;
    }

    private void DrawRaidBattle(RaidRoomDto room)
    {
        if (room.Snapshot is not { } state) return;
        var frame = ImGui.GetFrameCount();
        if (!lastMoveAnimationsEnabled || frame != raidFieldFrame + 1 || state.ShieldRounds > 0)
            raidShieldBreakAt = double.NegativeInfinity;
        else if (raidHudSnapshot is { ShieldRounds: > 0 } && state.Boss.Hp > 0)
            raidShieldBreakAt = ImGui.GetTime();
        raidFieldFrame = frame;
        PrepareRaidHud(state);

        var scale = CompanionScale;
        var start = ImGui.GetCursorScreenPos();
        var area = ImGui.GetContentRegionAvail();
        var line = ImGui.GetTextLineHeight();
        var compact = area.Y < 510 * scale;
        var narrow = area.X < 570 * scale;
        var header = line + 12 * scale;
        var party = (narrow ? 3 : 2) * line + (compact ? 28 : 34) * scale;
        var message = line + 10 * scale;
        var deck = Math.Min((compact ? 138 : 172) * scale, area.Y * .37f);
        var field = Math.Max(1, area.Y - header - party - message - deck);
        DrawRaidHeader(room, state, start, area.X);
        var top = start + new Vector2(0, header);
        DrawRaidFormation(room, state, top, new(area.X, field), party, narrow);
        ImGui.SetCursorScreenPos(top + new Vector2(0, field + party + 4 * scale));
        var own = state.Allies.FirstOrDefault(ally => ally.Slot == room.OwnSlot);
        var prompt = room.Paused ? "Raid paused. Waiting to reconnect."
            : MoveEffectMessage ?? (own?.Commanding == true ? "Tatsugiri is inside Dondozo." : room.Submitted ? "Action saved. Waiting for teammates."
                : raidTargetMove is not null ? $"Choose a target for {raidTargetMove.Move}."
                : raidCheerSummary ?? "Choose a move or cheer. An NPC acts if time runs out.");
        DrawClippedText(prompt, area.X, room.Paused ? PokemonOrange : prompt == raidCheerSummary ? CompanionAccent : CompanionMuted);
        if (prompt == raidCheerSummary && ImGui.IsItemHovered()) ImGui.SetTooltip(raidCheerTooltip!);
        if (room.Status != "active") return;
        if (own is null) return;
        var corner = start + new Vector2(0, area.Y - deck);
        ImGui.SetCursorScreenPos(corner);
        ImGui.PushStyleVar(ImGuiStyleVar.FramePadding, new Vector2(5, 2) * scale);
        ImGui.PushStyleVar(ImGuiStyleVar.ItemSpacing, new Vector2(5, 4) * scale);
        DrawRaidCommands(room, own, corner, new(area.X, deck));
        ImGui.PopStyleVar(2);
    }

    private void DrawRaidHeader(RaidRoomDto room, RaidSnapshotDto state, Vector2 start, float width)
    {
        var scale = CompanionScale;
        var gap = 7 * scale;
        var pos = start + new Vector2(0, 5 * scale);
        var right = pos.X + width;
        void Tool(string label, Vector4 color, Action click)
        {
            right -= ImGui.CalcTextSize(label).X + ImGui.GetStyle().FramePadding.X * 2;
            ImGui.SetCursorScreenPos(new(right, pos.Y));
            if (DrawAccentSmallButton(label, color)) click();
            right -= gap;
        }
        if (room.Status == "active") Tool("Leave", PokemonOrange, () => ConfirmRaidLeave(room));
        Tool("Log", battleLogOpen ? CompanionAccent : CompanionMuted, () => battleLogOpen = !battleLogOpen);
        if (battleMoveEffects?.Conditions is { Count: > 0 } conditions)
        {
            Tool("Field", CommandGold, () => ImGui.OpenPopup("Den field"));
            ImGui.SetNextWindowSize(new Vector2(Math.Min(395 * scale, ImGui.GetIO().DisplaySize.X * .9f), 0));
            if (ImGui.BeginPopup("Den field"))
            {
                foreach (var effect in conditions.Field) ImGui.TextWrapped(ConditionHint(effect));
                foreach (var effect in conditions.Player) ImGui.TextWrapped($"Allies · {ConditionHint(effect)}");
                foreach (var effect in conditions.Opponent) ImGui.TextWrapped($"Boss · {ConditionHint(effect)}");
                ImGui.EndPopup();
            }
        }
        var remaining = room.NextActionAt is { } deadline && room.ServerTime != default
            ? (deadline - room.ServerTime).TotalSeconds : room.SecondsRemaining;
        var seconds = Math.Max(0, Math.Ceiling(remaining - (DateTimeOffset.UtcNow - raidObservedAt).TotalSeconds));
        var clock = room.Paused ? "Paused" : $"{seconds:0}s";
        var draw = ImGui.GetWindowDrawList();
        void Label(string text, Vector4 color)
        {
            right -= ImGui.CalcTextSize(text).X;
            draw.AddText(new(right, pos.Y), ImGui.GetColorU32(color), text);
            right -= gap * 1.5f;
        }
        Label(clock, seconds <= 10 || room.Paused ? PokemonRed : CommandGold);
        Label($"Lives {state.LivesRemaining}", state.LivesRemaining <= 1 ? PokemonRed : Vector4.One);
        var round = $"{state.Turn}/{state.RoundLimit}";
        Label(width < 450 * scale ? round : "Round " + round, CompanionMuted);
        if (battleMoveEffects?.Conditions.Weather is { } weather && right - pos.X > 72 * scale)
        {
            var size = new Vector2(22 * scale, ImGui.GetTextLineHeight());
            var icon = new Vector2(right - size.X, pos.Y);
            if (EmeraldUi.Draw("weather/" + weather.Id, icon, size))
            {
                right -= size.X + gap;
                if (ImGui.IsMouseHoveringRect(icon, icon + size)) ImGui.SetTooltip(weather.Label);
            }
        }
        var stars = new string('★', Math.Clamp(room.Den.Stars, 1, 5));
        var title = room.Den.Theme + " Den";
        var titleWidth = ImGui.CalcTextSize(title).X + gap;
        if (titleWidth + ImGui.CalcTextSize(stars).X <= right - pos.X)
        {
            draw.AddText(pos, ImGui.GetColorU32(CompanionAccent), title);
            pos.X += titleWidth;
        }
        if (ImGui.CalcTextSize(stars).X > right - pos.X) stars = $"{room.Den.Stars}★";
        RaidText(pos, right - pos.X, stars, CommandGold);
    }

    private static void RaidText(Vector2 pos, float width, string text, Vector4 color, int stage = 0)
    {
        if (width <= 0 || text.Length == 0) return;
        var draw = ImGui.GetWindowDrawList();
        var textWidth = ImGui.CalcTextSize(text).X;
        var arrow = DrawStatArrow(pos, stage, width - textWidth);
        pos.X += arrow;
        width -= arrow;
        var ratio = Math.Clamp(width / Math.Max(1, textWidth), .82f, 1);
        var line = ImGui.GetTextLineHeight();
        draw.PushClipRect(pos, pos + new Vector2(width, line), true);
        draw.AddText(ImGui.GetFont(), ImGui.GetFontSize() * ratio, pos + new Vector2(0, line * (1 - ratio) / 2), ImGui.GetColorU32(color), text);
        draw.PopClipRect();
    }

    private static int DenCavern(string theme) => theme switch
    {
        "Ember" => 1, "Slumber" => 2, "Glacial" => 3, "Sandstorm" => 4, "Stormwing" => 5,
        "Thunder" => 6, "Sweet" => 7, "Tidal" => 8, "Quicksand" => 9, "Phantom" => 10,
        "Ironclad" => 11, _ => 0
    };

    private static void DrawDenCavern(string theme, Vector2 top, Vector2 size)
    {
        if (Plugin.TextureProvider?.GetFromManifestResource(typeof(MainWindow).Assembly, "MagitekMonsters.Battlefields.DenCaverns.png")?.GetWrapOrDefault() is { } art)
        {
            var tile = DenCavern(theme);
            DrawSpriteRegion(art, new(tile % 3 * 384, tile / 3 * 164, 384, 164), top, size, uint.MaxValue, false);
        }
        else ImGui.GetWindowDrawList().AddRectFilled(top, top + size, ImGui.GetColorU32(CommandNavy));
    }

    private void DrawRaidFormation(RaidRoomDto room, RaidSnapshotDto state, Vector2 top, Vector2 size, float party, bool narrow)
    {
        var scale = CompanionScale;
        var draw = ImGui.GetWindowDrawList();
        var end = top + size;
        var line = ImGui.GetTextLineHeight();
        var stride = size.X / 4;
        var shortField = size.Y < 240 * scale;
        var bossHeight = shortField ? line + 12 * scale : 2 * line + 24 * scale;
        var bossWidth = Math.Min(size.X - 8 * scale, Math.Clamp(size.X * .54f, 410 * scale, 560 * scale));
        var plate = top + new Vector2((size.X - bossWidth) / 2, Math.Min(size.Y * .025f, 10 * scale));
        var center = top + size * new Vector2(.5f, .696f);
        var bossSpecies = moveEffectFrame?.Actors?[4]?.Species ?? state.Boss.Species;
        var bossSize = Math.Max(1, Math.Min(center.Y - plate.Y - bossHeight - 4 * scale, Math.Min(size.X * .31f, size.Y * .42f))
            * BattleSpriteMotion.FieldScale(bossSpecies));
        draw.PushClipRect(top, end, true);
        DrawDenCavern(room.Den.Theme, top, size);
        DrawBattleEnvironment(top, size);
        BeginMoveEffectField();
        var shield = center - new Vector2(0, bossSize * .5f);
        if (state.ShieldRounds > 0 && Plugin.TextureProvider?.GetFromManifestResource(typeof(MainWindow).Assembly, "MagitekMonsters.Battlefields.DenShield.png")?.GetWrapOrDefault() is { } dome)
        {
            var half = new Vector2(.79f, .63f) * bossSize;
            draw.AddImage(dome.Handle, shield - half, shield + half);
        }
        void Actor(RaidActorDto actor, int slot, Vector2 bottom, float side)
        {
            var shown = moveEffectFrame?.Actors?[slot];
            var name = shown?.Name ?? actor.Name;
            var species = shown?.Species ?? actor.Species;
            if (slot != 4) side *= BattleSpriteMotion.FieldScale(species);
            ImGui.SetCursorScreenPos(bottom - new Vector2(side / 2, side));
            if (shown is not null || actor.Hp > 0)
                DrawBattleMoveSprite(slot, species, name, shown?.Shiny ?? actor.Shiny,
                    new(side), back: slot != 4, stage: true, mirror: slot is 2 or 3, gender: shown?.Gender ?? actor.Gender);
            if (moveEffectFrame?.Reactions is not null || moveEffectFrame?.Captions is not null)
            {
                draw.PushClipRect(new(top.X, plate.Y + bossHeight), end, true);
                DrawBattleStatCaptions(slot, name, bottom - new Vector2(0, side / 2));
                draw.PopClipRect();
            }
        }
        Actor(state.Boss, 4, center, bossSize);
        DrawRaidShieldBreak(shield, bossSize);
        foreach (var ally in state.Allies)
        {
            var slot = ally.Slot;
            var inner = slot is 1 or 2;
            var side = Math.Min(stride * .88f, size.Y * (slot == room.OwnSlot ? .38f : .34f));
            if (inner) side = Math.Min(side, Math.Max(1, end.Y - center.Y - 3 * scale));
            var x = (slot + .5f) * stride;
            if (inner) x += (slot == 1 ? -1 : 1) * Math.Max(0, (bossSize + side) / 2 - stride * .53f);
            x = Math.Clamp(x, (slot + .43f) * stride, (slot + .57f) * stride);
            Actor(ally, slot, new(top.X + x, end.Y), side);
        }
        DrawMoveEffectField(top, end, draw.GetClipRectMin(), draw.GetClipRectMax());
        draw.PopClipRect();
        DrawRaidPlate(room, state.Boss, 4, plate, new(bossWidth, bossHeight), shortField, state.Hazards?.Opponent);
        draw.AddRectFilled(new(top.X, end.Y), end + new Vector2(0, party), ImGui.GetColorU32(CommandNavy));
        foreach (var ally in state.Allies)
        {
            var pos = new Vector2(top.X + ally.Slot * stride + 2 * scale, end.Y + 4 * scale);
            DrawRaidPlate(room, ally, ally.Slot, pos, new(stride - 4 * scale, party - 8 * scale), narrow,
                ally.Slot == room.OwnSlot ? state.Hazards?.Player : null);
        }
    }

    private void DrawRaidPlate(RaidRoomDto room, RaidActorDto actor, int slot, Vector2 pos, Vector2 size, bool compact,
        IReadOnlyList<BattleHazardDto>? hazards)
    {
        var boss = slot == 4;
        var own = slot == room.OwnSlot && !boss;
        var scale = CompanionScale;
        var line = ImGui.GetTextLineHeight();
        var pad = Math.Min(9 * scale, size.X * .045f);
        var left = pos.X + pad;
        var right = pos.X + size.X - pad;
        var shown = moveEffectFrame?.Actors?[slot];
        var species = shown?.Species ?? actor.Species;
        var hp = shown is null ? new BattleHealth(actor.Hp, actor.MaxHp, actor.Status, actor.Hp == 0) : BattleBag.Health(shown.Condition);
        hp = AnimatedHealth(slot, hp);
        var stages = raidStatText![slot];
        var rounds = room.Snapshot!.ShieldRounds;
        var target = boss ? 1 : -slot - 1;
        var selectable = !busy && room is { CanAct: true, Paused: false, Submitted: false } && raidTargetMove?.LegalTargets.Contains(target) == true;
        var draw = ImGui.GetWindowDrawList();
        var max = pos + size;
        var radius = 6 * scale;
        draw.AddRectFilled(pos, max, ImGui.GetColorU32(own ? new Vector4(.89f, .95f, 1, 1) : CommandCream), radius);
        draw.AddRect(pos + Vector2.One, max - Vector2.One, ImGui.GetColorU32(selectable ? CommandGold : own ? PokemonBlue : CommandNavy),
            radius, ImDrawFlags.None, (selectable ? 3 : 2) * scale);
        var name = (actor.Shiny ? "★ " : "") + species;
        var hazard = hazards is { Count: > 0 } ? $"!{hazards.Count} " : "";
        var top = pos.Y + (boss ? 6 : 4) * scale;
        var tail = max.Y - line - 4 * scale;
        var shield = rounds > 0 ? $"Shield · {rounds} round{(rounds == 1 ? "" : "s")}" : "";
        var heading = selectable ? "Choose" : boss ? shield : actor.Commanding ? "Passing" : own ? "You" : actor.Npc ? "NPC" : actor.Submitted ? "Ready" : "Choosing";
        var strip = HazardStripWidth(hazards);
        if (strip + ImGui.CalcTextSize(heading).X > (right - left) * (boss ? .28f : .4f)) strip = 0;
        var label = strip > 0 ? heading : hazard + heading;
        var color = selectable || hazard.Length > 0 ? new Vector4(.64f, .27f, .04f, 1)
            : boss ? new(.32f, .19f, .55f, 1) : own ? new(.12f, .31f, .65f, 1) : actor.Npc ? CommandNavy
            : actor.Submitted ? new(.05f, .38f, .24f, 1) : new(.47f, .27f, .06f, 1);
        var condition = hp.Status.ToUpperInvariant();
        var hpText = hp.Fainted ? "Fainted" : $"{hp.Hp}/{(hp.MaxHp > 0 ? hp.MaxHp : actor.MaxHp)}";
        var gimmick = actor.DynamaxTurns > 0 ? $"MAX {actor.DynamaxTurns}" : RaidTransformationLabel(actor.Transformation);
        var detail = condition.Length > 0 ? condition : stages.First ?? gimmick;
        var detailStage = condition.Length > 0 ? 0 : stages.Stage;
        var detailColor = condition.Length == 0 && stages.First is null ? CommandNavy
            : detailStage <= 0 ? new Vector4(.66f, .15f, .24f, 1) : new(.04f, .4f, .22f, 1);
        var gaugeX = left;
        var gaugeRight = right;
        var gaugeY = (top + tail + line) / 2;
        var tagWidth = Math.Min(strip + ImGui.CalcTextSize(label).X, (right - left) * (boss ? .45f : compact ? 1 : .45f));
        var titleRight = right - tagWidth - 4 * scale;
        if (boss)
        {
            var y = compact ? top : tail;
            var statusWidth = DrawAilment(hp.Status, new(right - 33 * scale, y), 33 * scale) ? 36 * scale : 0;
            if (statusWidth == 0 && condition.Length > 0) hpText += " " + condition;
            var numbers = Math.Min(ImGui.CalcTextSize(hpText).X, size.X * .28f);
            gaugeRight = right - statusWidth - numbers - 6 * scale;
            gaugeY = y + line / 2;
            RaidText(new(right - statusWidth - numbers, y), numbers, hpText, CommandInk);
            if (compact)
            {
                gaugeX = Math.Max(left + (right - left) * .52f, gaugeRight - size.X * .27f);
                if (gaugeX - left - tagWidth < 74 * scale && rounds > 0)
                {
                    label = hazard + $"Shield {rounds}";
                    strip = 0;
                    tagWidth = ImGui.CalcTextSize(label).X;
                }
                titleRight = gaugeX - tagWidth - 10 * scale;
            }
            else
            {
                RaidText(new(left, y), 25 * scale, "HP", CommandNavy);
                gaugeX += 26 * scale;
            }
        }
        else if (compact)
        {
            titleRight = right;
            gaugeY = (top + 2 * line + tail) / 2;
        }
        var titleLeft = left + DrawBattleFormIcon(BattleFormIcon(species), new(left, top), titleRight - left);
        if (boss)
        {
            var x = titleLeft + ImGui.CalcTextSize(name).X + line + 10 * scale;
            var level = $"Lv. {actor.Level}";
            var levelWidth = ImGui.CalcTextSize(level).X;
            if (x + levelWidth <= titleRight) RaidText(new(x, top), levelWidth, level, CommandNavy);
            x += levelWidth + 6 * scale;
            var tera = room.Den.Stars >= 3 && room.Den.TeraType.Length > 0;
            IReadOnlyList<string> types = tera ? [room.Den.TeraType] : actor.Types;
            if (x + (37 * types.Count - 5) * scale <= titleRight)
            {
                for (var i = 0; i < types.Count; i++)
                {
                    DrawInlineType(types[i], new(x, top), 32 * scale, CommandNavy, tera);
                    x += 37 * scale;
                }
            }
            if (stages.First is not null && x + ImGui.CalcTextSize(stages.First).X <= titleRight)
                RaidText(new(x, top), titleRight - x, stages.First, CommandNavy, stages.Stage);
        }
        else
        {
            var numericWidth = ImGui.CalcTextSize(hpText).X;
            var detailRoom = right - left - numericWidth - 4 * scale;
            var detailWidth = condition.Length > 0 ? Math.Max(30 * scale, ImGui.CalcTextSize(detail).X) : ImGui.CalcTextSize(detail).X;
            var topRoom = compact ? right - left - tagWidth - 4 * scale : 0;
            if (detailStage != 0 && detailWidth + StatArrowWidth <= (detailWidth <= topRoom ? topRoom : detailRoom))
                detailWidth += StatArrowWidth;
            if (compact && detailWidth <= topRoom)
            {
                if (!DrawAilment(hp.Status, new(right - detailWidth, top + line), detailWidth))
                    RaidText(new(right - detailWidth, top + line), detailWidth, detail, detailColor, detailStage);
                detail = "";
            }
            else if (detailRoom < detailWidth && condition.Length > 0)
            {
                hpText = $"{hp.Hp}";
                detailRoom = right - left - ImGui.CalcTextSize(hpText).X - 4 * scale;
            }
            if (detail.Length > 0 && detailRoom >= detailWidth * .82f)
            {
                var width = Math.Min(detailRoom, detailWidth);
                if (!DrawAilment(hp.Status, new(right - width, tail), width))
                    RaidText(new(right - width, tail), width, detail, detailColor, detailStage);
            }
            else if (numericWidth + 24 * scale <= right - left) hpText += " HP";
            RaidText(new(left, tail), right - left, hpText, CommandInk);
        }
        var tagPos = !boss && compact ? new Vector2(left, top + line) : new Vector2(titleRight + 4 * scale, top);
        if (strip > 0) DrawHazardStrip(hazards!, tagPos);
        RaidText(tagPos + new Vector2(strip, 0), tagWidth - strip, label, color);
        var nameWidth = titleRight - titleLeft;
        if (nameWidth >= ImGui.CalcTextSize(name).X + line + 3 * scale)
        {
            ImGui.SetCursorScreenPos(new(titleLeft, top));
            DrawClippedGenderedPokemonText(name, shown?.Gender ?? actor.Gender, nameWidth, CommandInk);
        }
        else RaidText(new(titleLeft, top), nameWidth, name, CommandInk);
        if (gaugeRight - gaugeX > 4 * scale)
        {
            var half = Math.Min((boss ? 5 : 4) * scale, boss ? line / 2 : (size.Y - (compact ? 3 : 2) * line - 9 * scale) / 2);
            var a = new Vector2(gaugeX, gaugeY - half);
            var b = new Vector2(gaugeRight, gaugeY + half);
            draw.AddRectFilled(a, b, ImGui.GetColorU32(CommandInk), half);
            if (hp.Ratio > 0)
            {
                var fill = hp.Ratio > .5f ? 0xffa4d54d : hp.Ratio > .25f ? 0xff53ccff : 0xff6066f6;
                draw.AddRectFilled(a + new Vector2(scale), new(gaugeX + scale + (gaugeRight - gaugeX - 2 * scale) * hp.Ratio, b.Y - scale), fill, half - scale);
            }
        }

        ImGui.SetCursorScreenPos(pos);
        ImGui.PushID(slot);
        var pressed = ImGui.InvisibleButton("RaidPlate", size);
        if (pressed && selectable) SubmitRaidMove(raidTargetMove!, target);
        else if (pressed) ImGui.OpenPopup("Raid details");
        ImGui.PushStyleVar(ImGuiStyleVar.WindowPadding, new Vector2(10, 8) * scale);
        var open = ImGui.BeginPopup("Raid details");
        ImGui.PopStyleVar();
        if (open)
        {
            var info = $"{(boss ? "Den boss" : actor.TrainerName)} / {species} / Lv. {actor.Level}\n{string.Join(" / ", actor.Types)} / {hp.Label}";
            if (stages.Full is not null) info += "\n" + stages.Full;
            if (gimmick.Length > 0) info += "\n" + gimmick;
            if (actor.ZMoveUsed) info += " / Z-Move used";
            if (boss && rounds > 0) info += $"\n{shield}. Incoming damage is halved.";
            if (hazards is { Count: > 0 }) info += "\n\n" + BattleHazardDetails(boss ? "Boss side" : "Ally side", hazards);
            ImGui.TextUnformatted(info);
            ImGui.EndPopup();
        }
        ImGui.PopID();
    }

    private void DrawRaidShieldBreak(Vector2 center, float size)
    {
        var t = (float)((ImGui.GetTime() - raidShieldBreakAt) / .55);
        if (t is < 0 or >= 1) return;
        var draw = ImGui.GetWindowDrawList();
        for (var i = 0; i < 22; i++)
        {
            var angle = i * MathF.Tau / 22;
            var ray = new Vector2(MathF.Cos(angle), MathF.Sin(angle));
            var p = center + ray * new Vector2(.73f, .57f) * size * (1 + t * (.45f + i % 4 * .15f));
            p.Y += t * t * size * .5f;
            var tip = ray * size * (.05f + .015f * (i % 3)) * (1 - t);
            var edge = new Vector2(-tip.Y, tip.X) * .52f;
            var tint = ImGui.GetColorU32(new Vector4(i % 2 == 0 ? .66f : .95f, .93f, 1, 1 - t));
            draw.AddTriangleFilled(p + tip, p - tip + edge, p - edge, tint);
        }
    }
}
