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
    private static readonly Vector4 CommandNavy = new(.13f, .19f, .29f, 1);
    private static readonly Vector4 CommandCream = new(.99f, .98f, .91f, 1);
    private static readonly Vector4 CommandGold = new(1, .79f, .36f, 1);
    private static readonly Vector4 CommandInk = new(.08f, .13f, .22f, 1);
    private static float OpponentTeamRowHeight => 14 * CompanionScale;

    private void DrawConsoleField(BattleSnapshotDto current, float height)
    {
        if (current.Request?.TeamPreview == true) { DrawConsoleOpponentPreview(current, height); return; }
        var scale = CompanionScale;
        var doubles = current.GameType == "doubles";
        var slots = doubles ? 2 : 1;
        var origin = ImGui.GetCursorScreenPos();
        var size = new Vector2(ImGui.GetContentRegionAvail().X, height);
        var draw = ImGui.GetWindowDrawList();
        var opponentTeam = current is { Turn: > 0, Kind: not "wild", Raid: null,
            OpponentTeamCount: { Total: >= 1 and <= 6, Remaining: >= 0 } count } && count.Remaining <= count.Total
            ? moveEffectFrame?.OpponentTeam ?? count : null;
        var opponentTeamRow = opponentTeam is null ? 0 : OpponentTeamRowHeight;
        var compact = height < (doubles ? 185 : 135) * scale;
        var horizontal = doubles && (height < 270 * scale || size.X < 540 * scale);
        var backdrop = BattleScene(current);
        var pad = Math.Min(18 * scale, height * .04f);
        var halfWidth = (size.X - 2 * pad - 5 * scale) / 2;
        var plateWidth = horizontal && plugin.Assets.HasBattleBacks ? halfWidth : Math.Min((doubles ? 286 : 324) * scale, halfWidth);
        var plateHeight = (horizontal ? 61 : doubles ? 71 : 87) * scale;
        var stack = doubles && !horizontal ? 2 * plateHeight + 5 * scale : plateHeight;
        var foeStack = stack + opponentTeamRow;
        var playerEdge = origin.Y + height - (horizontal ? pad + stack : 0);
        var room = height - stack - pad - 3 * scale;
        var middle = room - foeStack - pad;
        var foeEdge = origin.Y + (horizontal ? room - middle * .25f : Math.Min(height * .575f, room));
        draw.PushClipRect(origin, origin + size, true);
        if (!compact && Plugin.TextureProvider?.GetFromManifestResource(typeof(MainWindow).Assembly, backdrop.Resource)?.GetWrapOrDefault() is { } texture)
        {
            const int width = 512, scene = 210, platform = 32, row = scene + 2;
            var depth = Math.Min(height, size.X * .60f) * platform / scene;
            if (horizontal) depth = Math.Min(depth, (middle + 3 * scale) * .34f);
            if (backdrop.Sanctuary >= 0)
                DrawSanctuaryBackground(texture, backdrop.Sanctuary, origin, size);
            else
            {
                DrawSpriteRegion(texture, new(0, 0, width, scene), origin, size, uint.MaxValue, false);
                if (backdrop.Split)
                {
                    // The two halves of the footer are independently positioned platforms.
                    var half = size.X * .25f * (doubles ? 1.34f : 1);
                    var far = origin.X + size.X * .75f;
                    var near = origin.X + size.X * .25f;
                    var top = foeEdge - depth * 14 / platform;
                    var platformSize = new Vector2(half * 2, depth);
                    DrawSpriteRegion(texture, new(width / 2, row, width / 2, platform),
                        new(far - half, top), platformSize, uint.MaxValue, false);
                    DrawSpriteRegion(texture, new(0, row, width / 2, platform),
                        new(near - half, playerEdge - depth), platformSize, uint.MaxValue, false);
                }
                else DrawSpriteRegion(texture, new(0, row, width, platform),
                    new(origin.X, playerEdge - depth), new(size.X, depth), uint.MaxValue, false);
            }
            DrawBattleEnvironment(origin, size);
            var screenTop = origin.Y + (horizontal ? pad + foeStack + 2 * scale : pad);
            DrawBattlePlatformEffects(current.Hazards, origin.X, size, playerEdge, foeEdge, depth, screenTop, doubles);
        }
        else draw.AddRectFilled(origin, origin + size, ImGui.GetColorU32(CommandNavy));
        BeginMoveEffectField();
        var targets = doubles && moveEffectFrame?.Balls is null ? DoublesFieldTargets(current) : [];
        for (var side = 0; side < 2; side++)
        for (var slot = 0; slot < slots; slot++)
        {
            var ours = side == 0;
            var actor = side * 4 + slot;
            var location = (ours ? -1 : 1) * (slot + 1);
            var pokemon = targets.Count == 0 && moveEffectFrame?.Actors is { } actors ? actors[actor] : ConsoleCombatant(current, ours, slot);
            var hazards = slot == 0 ? ours ? current.Hazards?.Player : current.Hazards?.Opponent : null;
            var target = targets.Contains(location);
            var wild = !ours && current.Kind == "wild";
            var captured = current.Status == "caught" && CaptureResultVisible;
            var displayedTeam = !ours && slot == 0 ? opponentTeam : null;
            var plate = origin + new Vector2(ours ? size.X - pad - plateWidth : pad, ours ? height - pad - stack : pad);
            if (horizontal) plate.X += (slot - (ours ? 1 : 0)) * (plateWidth + 5 * scale);
            else if (slot > 0) plate.Y += plateHeight + 5 * scale + (ours ? 0 : opponentTeamRow);
            var bounds = new Vector2(plateWidth, plateHeight + (displayedTeam is null ? 0 : opponentTeamRow));
            var center = plate + bounds * .5f;
            if (compact)
            {
                bounds = new Vector2(size.X / (2 * slots) - 2 * scale, height);
                plate = origin + new Vector2((side * slots + slot) * (bounds.X + 2 * scale), 0);
                center = plate + bounds / 2;
            }
            else if (pokemon is not null)
            {
                var x = (ours ? .25f : .75f) + (doubles ? (slot == 0 ? -.112f : .112f) : 0);
                var foreground = ours && plugin.Assets.HasBattleBacks;
                var bottom = new Vector2(origin.X + size.X * x, !ours ? foeEdge : foreground ? playerEdge : origin.Y + height * .915f);
                var width = Math.Min(size.X * (doubles ? .207f : .36f), height * (doubles ? .355f : ours ? .52f : .41f));
                if (horizontal)
                {
                    if (ours && !foreground) bottom.Y = origin.Y + room;
                    width = Math.Min(width, middle * .72f);
                }
                else if (ours) width = Math.Min(width, bottom.Y - origin.Y - foeStack - pad - 3 * scale);
                else width = Math.Min(width, room - 3 * scale);
                var art = new Vector2(width * BattleSpriteMotion.FieldScale(pokemon.Species));
                center = bottom - new Vector2(0, art.Y * .5f);
                var start = bottom - new Vector2(art.X / 2, art.Y);
                if (!pokemon.Fainted && !foreground)
                {
                    for (var line = -4; line <= 4; line++)
                    {
                        var half = art.X * .38f * MathF.Sqrt(1 - line * line / 21f);
                        var stripe = bottom + new Vector2(0, line * art.X / 100);
                        draw.AddRectFilled(stripe - new Vector2(half, 0), stripe + new Vector2(half, MathF.Ceiling(art.X / 100)), 0x44160d12);
                    }
                }
                if (foreground && horizontal) draw.PushClipRect(origin, new Vector2(origin.X + size.X, bottom.Y), true);
                ImGui.SetCursorScreenPos(start);
                if (pokemon.Fainted && !HasFieldEffects) ImGui.Dummy(art);
                else DrawBattleMoveSprite(actor, pokemon.Species, pokemon.Name, pokemon.Shiny, art, ours, stage: true, gender: pokemon.Gender);
                if (foreground && horizontal) draw.PopClipRect();
                if (target) DrawDoublesTarget(current, location, bottom - new Vector2(width / 2, width), bottom + new Vector2(width / 2, 0));
            }

            ImGui.SetCursorScreenPos(plate);
            ImGui.PushStyleVar(ImGuiStyleVar.WindowPadding, Vector2.Zero);
            ImGui.PushStyleVar(ImGuiStyleVar.ItemSpacing, new Vector2(4, 2) * scale);
            ImGui.BeginChild($"ConsolePokemon-{ours}-{slot}", bounds, false, FixedBattlePanel | ImGuiWindowFlags.NoBackground);
            if (compact)
            {
                ImGui.SetCursorPos(new Vector2(4, 3) * scale);
                var role = ours ? "YOUR TEAM" : "OPPONENT";
                DrawCompactTrayCombatant(pokemon, ours, wild, captured, role, bounds.X - 8 * scale, actor, hazards, ours ? "Your side" : "Opponent's side", displayedTeam);
            }
            else DrawBattlePlate(pokemon, ours, doubles, wild, captured, hazards, actor, displayedTeam);
            if (target) DrawDoublesTarget(current, location, ImGui.GetWindowPos(), ImGui.GetWindowPos() + ImGui.GetWindowSize());
            if (pokemon is not null && (moveEffectFrame?.Captions is not null || moveEffectFrame?.Reactions is not null))
            {
                var layer = ImGui.GetWindowDrawList();
                layer.PushClipRect(draw.GetClipRectMin(), draw.GetClipRectMax(), false);
                DrawBattleStatCaptions(actor, pokemon.Name, center);
                layer.PopClipRect();
            }
            ImGui.EndChild();
            ImGui.PopStyleVar(2);
        }
        DrawMoveEffectField(origin, origin + size, draw.GetClipRectMin(), draw.GetClipRectMax());
        draw.PopClipRect();
        ImGui.SetCursorScreenPos(origin);
        ImGui.Dummy(size);
    }

    private static void DrawOpponentTeamCount(BattleTeamCountDto team, Vector2 origin, float width)
    {
        var scale = CompanionScale;
        var step = Math.Min(14 * scale, width / team.Total);
        if (step <= 0) return;
        var ballSize = Math.Min(12 * scale, step);
        var size = new Vector2(ballSize);
        var draw = ImGui.GetWindowDrawList();
        var texture = EmeraldUi.Texture;
        var liveArt = EmeraldAtlas.Region("team/ready", 0, out var liveBall);
        var faintedArt = EmeraldAtlas.Region("team/fainted", 0, out var faintedBall);
        for (var index = 0; index < team.Total; index++)
        {
            var ready = index < team.Remaining;
            var pos = origin + new Vector2(index * step, (OpponentTeamRowHeight - ballSize) / 2);
            if (texture is not null && (ready ? liveArt : faintedArt))
            {
                EmeraldUi.Draw(texture, ready ? liveBall : faintedBall, pos, size, uint.MaxValue, preferNative: true);
                continue;
            }
            var center = pos + size / 2;
            if (ready) draw.AddCircleFilled(center, ballSize * .31f, ImGui.GetColorU32(PokemonRed));
            else draw.AddCircle(center, ballSize * .31f, ImGui.GetColorU32(CompanionMuted));
        }
        if (ImGui.IsWindowHovered() && ImGui.IsMouseHoveringRect(origin, origin + new Vector2(step * team.Total, OpponentTeamRowHeight)))
            ImGui.SetTooltip($"Opponent team · {team.Remaining} of {team.Total} able to battle");
    }

    private void DrawBattlePlate(BattleCombatantDto? pokemon, bool ours, bool doubles, bool wild, bool captured,
        IReadOnlyList<BattleHazardDto>? hazards, int actor, BattleTeamCountDto? team)
    {
        var scale = CompanionScale;
        var draw = ImGui.GetWindowDrawList();
        var min = ImGui.GetWindowPos();
        var size = ImGui.GetWindowSize();
        var max = min + size;
        var ink = doubles ? Vector4.One : CommandInk;
        var radius = 8 * scale;
        var padding = Math.Min(size.X * .05f, 13 * scale);
        var left = min.X + padding;
        var right = max.X - padding;
        var line = ImGui.GetTextLineHeight();
        var teamRow = team is null ? 0 : OpponentTeamRowHeight;
        var row = (size.Y - line * 3 - teamRow) / 4;
        draw.AddRectFilled(min, max, ImGui.GetColorU32(doubles ? CommandInk with { W = .96f } : CommandCream), radius);
        draw.AddRect(min + Vector2.One, max - Vector2.One, ImGui.GetColorU32(CommandNavy), radius, ImDrawFlags.None, 2 * scale);
        if (doubles) draw.AddRectFilled(min + new Vector2(0, 3) * scale, new Vector2(min.X + 4 * scale, max.Y - 3 * scale),
            ImGui.GetColorU32(ours ? CompanionAccent : PokemonOrange), radius);
        var hpY = min.Y + row * 2 + line;
        if (team is not null)
        {
            DrawOpponentTeamCount(team, new(left, hpY), right - left);
            hpY += teamRow;
        }
        if (pokemon is null)
        {
            ImGui.SetCursorScreenPos(new(left, min.Y + row));
            DrawClippedText("Waiting...", right - left, ink);
            return;
        }
        var form = BattleFormIcon(pokemon.Species);
        var name = (pokemon.Shiny ? "★ " : "") + (form == "form/mega" ? pokemon.Species : pokemon.Name);
        var level = $"Lv. {pokemon.Level}";
        var end = right - ImGui.CalcTextSize(level).X;
        if (hazards is { Count: > 0 })
        {
            var w = HazardStripWidth(hazards);
            if (w > 0 && end - left - w >= 55 * scale)
                DrawHazardStrip(hazards, new(right - w, min.Y + row));
            else
            {
                var warning = $"!{hazards.Count}";
                w = ImGui.CalcTextSize(warning).X + 8 * scale;
                draw.AddRectFilled(new(right - w, min.Y + row), new(right, min.Y + row + line), 0xff244bb4, 3 * scale);
                draw.AddText(new(right - w + 4 * scale, min.Y + row), uint.MaxValue, warning);
            }
            if (ImGui.IsWindowHovered() && ImGui.IsMouseHoveringRect(new(right - w, min.Y + row), new(right, min.Y + row + line)))
                ImGui.SetTooltip(BattleHazardDetails(ours ? "Your side" : "Opponent's side", hazards));
            end -= w + 4 * scale;
        }
        draw.AddText(new(end, min.Y + row), ImGui.GetColorU32(ink), level);
        var nameWidth = Math.Max(1, end - left - 4 * scale);
        var formWidth = DrawBattleFormIcon(form, new(left, min.Y + row), nameWidth);
        ImGui.SetCursorScreenPos(new(left + formWidth, min.Y + row));
        DrawClippedGenderedPokemonText(name, pokemon.Gender, nameWidth - formWidth, ink);

        var hp = AnimatedHealth(actor, BattleBag.Health(pokemon.Condition));
        var hpText = hp.Fainted ? "Fainted" : hp.MaxHp > 0 ? $"{hp.Hp}/{hp.MaxHp}" : pokemon.Condition;
        var hpEnd = right;
        if (!hp.Fainted && hp.Status.Length != 0)
        {
            var statusWidth = Math.Min(36 * scale, right - left - ImGui.CalcTextSize(hpText).X - 33 * scale);
            if (DrawAilment(hp.Status, new(right - statusWidth, hpY), statusWidth))
                hpEnd -= statusWidth + 3 * scale;
            else hpText += " " + hp.Status.ToUpperInvariant();
        }
        var hpX = Math.Max(left + 30 * scale, hpEnd - ImGui.CalcTextSize(hpText).X);
        draw.AddText(new(hpX, hpY), ImGui.GetColorU32(ink), hpText);
        var bar = new Vector2(left, hpY + line / 2 - 5 * scale);
        if (hpX - left > 75 * scale)
        {
            draw.AddText(new(left, hpY), ImGui.GetColorU32(doubles ? CommandGold : CommandNavy), "HP");
            bar.X += ImGui.CalcTextSize("HP").X + 5 * scale;
        }
        var length = Math.Max(1, hpX - bar.X - 6 * scale);
        draw.AddRectFilled(bar, bar + new Vector2(length, 10 * scale), 0xff302318, 5 * scale);
        var color = hp.Ratio > .5f ? 0xffa4d54d : hp.Ratio > .2f ? 0xff53ccff : 0xff6066f6;
        if (hp.Ratio > 0) draw.AddRectFilled(bar + new Vector2(scale), bar + new Vector2(scale + (length - 2 * scale) * hp.Ratio, 9 * scale), color, 4 * scale);

        var types = pokemon.Types is { Length: > 0 } ? pokemon.Types : SpeciesDisplayCatalog.Get(pokemon.Species)?.Types ?? [];
        var tera = !string.IsNullOrEmpty(pokemon.TeraType);
        var stellar = string.Equals(pokemon.TeraType, "Stellar", StringComparison.OrdinalIgnoreCase);
        if (tera && !stellar) types = [pokemon.TeraType];
        var (caught, newForm) = wild ? BattleRegistration(pokemon.Species, captured) : (false, false);
        var cursor = left;
        var y = max.Y - row - line;
        var stats = pokemon.Fainted ? null : pokemon.StatStages;
        var stages = stats is { Count: > 0 };
        var gap = 4 * scale;
        var caughtText = caught ? "Caught" : "Not caught";
        var ball = wild && EmeraldUi.Texture is not null;
        var reserve = (ball ? 20 * scale : wild ? ImGui.CalcTextSize(caughtText).X + 12 * scale : 0) + (stages ? 26 * scale : 0);
        if (stellar)
        {
            ImGui.SetCursorScreenPos(new(cursor, y));
            DrawTeraBadge(pokemon.TeraType, showHint: false);
            cursor += 37 * scale;
        }
        var available = right - cursor - reserve - 5 * scale;
        if (types.Length > 0 && available >= 22 * scale * types.Length)
        {
            ImGui.SetCursorScreenPos(new(cursor, y));
            cursor += DrawTypeBadges(types, available, tera && !stellar, showHint: false) + 5 * scale;
        }
        bool Chip(string text, uint background, int stage = 0, float reserveAfter = 0)
        {
            var w = ImGui.CalcTextSize(text).X + 8 * scale;
            var space = right - cursor - w - reserveAfter;
            if (space < 0) return false;
            var arrow = stage != 0 && space >= StatArrowWidth ? StatArrowWidth : 0;
            w += arrow;
            draw.AddRectFilled(new(cursor, y), new(cursor + w, y + line), background, 3 * scale);
            var offset = DrawStatArrow(new(cursor + gap, y), stage, arrow);
            draw.AddText(new(cursor + gap + offset, y), uint.MaxValue, text);
            cursor += w + gap;
            return true;
        }
        if (ball && DrawBattleBall(new(cursor, y), new(16 * scale, line), caught, newForm)) cursor += 20 * scale;
        else if (wild) Chip(caughtText, caught ? 0xff4a6940 : 0xff214f72);
        if (stages)
        {
            var leftCount = stats!.Count;
            for (var i = 0; i < BattleStatLabels.Length; i++)
            {
                if (!stats.TryGetValue(BattleStatLabels[i].Id, out var value) || value == 0) continue;
                var text = StageLabel(i, value);
                if (!Chip(text, value > 0 ? 0xff50641e : 0xff414590, value, leftCount > 1 ? 32 * scale : 0))
                {
                    Chip($"+{leftCount}", 0xff704736);
                    break;
                }
                leftCount--;
            }
        }
    }

    private static bool DrawBattleBall(Vector2 pos, Vector2 size, bool caught, bool newForm)
    {
        if (!EmeraldUi.Draw(caught ? "caught" : "emptyball", pos, size)) return false;
        if (newForm && ImGui.IsWindowHovered() && ImGui.IsMouseHoveringRect(pos, pos + size))
            ImGui.SetTooltip("Species registered. This form is new.");
        return true;
    }
}
