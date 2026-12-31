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
    private BattleMenu battleMenu;
    private bool battleLogOpen;
    private (string Id, int Turn, string? Active) battleMenuStamp;
    private BattleSnapshotDto? consoleActorSource;
    private Func<BattleCombatantDto?[]>? readConsoleActors;
    private string battleMedicineId = string.Empty;
    private string battleBallId = string.Empty;
    private int battleMedicineTarget;
    private int battleMedicineMove;
    private const ImGuiWindowFlags FixedBattlePanel = ImGuiWindowFlags.NoScrollbar | ImGuiWindowFlags.NoScrollWithMouse;

    private void DrawBattleConsole(BattleSnapshotDto current, bool pvp = false)
    {
        if (!pvp && battleRecoveryId == current.Id)
        {
            ImGui.TextWrapped("Restoring battle status...");
            return;
        }

        ObserveBattleMenu(current);
        var forced = current.Request?.ForceSwitch?.Any(value => value) == true;
        var scale = CompanionScale;
        var available = ImGui.GetContentRegionAvail();
        var doubles = current.GameType == "doubles";
        var preview = pvp && current.Status == "active" && (current.Request?.TeamPreview == true || current.Turn == 0 && current.PlayerActive is null);
        var planning = doubles && current.Status == "active" && !preview;
        if (planning && current.Request is { Wait: not true }) ObserveDoublesRequest(current);
        var tray = !pvp && current.Status == "active" && (doubles
            ? planning && !forced && current.Request is { Wait: not true } && doublesMenu == BattleMenu.Bag
            : battleMenu is BattleMenu.Bag or BattleMenu.Catch);
        var layout = BattleLayout.Stage(available.X, available.Y, scale, doubles, tray, preview || current.Status != "active" || battleLogOpen);
        var wild = current.Kind == "wild";
        BattleBallCue? capture = wild && current.CaptureShakes is >= 0 and <= 4
            ? new(4, BattleBallCue.Ball(current.CaptureBallId), CaptureShakes: current.CaptureShakes) : null;
        var playerEffect = pvp ? current.PlayerSendOutEffectId : EquippedSendOutEffect();
        var balls = new BattleBallPlayback(wild, !preview && current.Status == "active" && current.Turn == 1, capture,
            playerEffect, current.OpponentSendOutEffectId);
        if (consoleActorSource != current)
        {
            consoleActorSource = current;
            readConsoleActors = () => ConsoleCombatants(current);
        }
        var showingEffects = UpdateMoveEffects(current.Id, current.Revision ?? 0, current.Log, readConsoleActors, balls, opponentTeam: current.OpponentTeamCount);
        if (!pvp && !showingEffects && current.Result?.LeagueVictory is not null && (resultObservedBattle != current.Id || showVictory))
        {
            DrawBattleResults(current);
            return;
        }
        var origin = ImGui.GetCursorPos();
        ImGui.PushStyleVar(ImGuiStyleVar.WindowPadding, Vector2.Zero);
        ImGui.BeginChild("BattleConsoleMain", new Vector2(layout.MainWidth, available.Y), false, FixedBattlePanel);
        if (current.Status != "active" && (showingEffects || !pvp))
        {
            if (showingEffects)
            {
                if ((MoveEffectMessage ?? BallEffectMessage) is { } message) DrawClippedText(message, layout.MainWidth, CompanionAccent);
                ImGui.SetCursorPosY(layout.HeaderHeight + layout.Gap);
                DrawConsoleField(current, layout.FieldHeight);
            }
            else if (IsRogueBattle(current)) DrawRogueBattleResult(current);
            else DrawBattleResults(current);
        }
        else if (preview) DrawOnlinePreview(current);
        else DrawBattleConsoleMain(current, pvp, layout, available.Y);
        ImGui.EndChild();
        if (layout.LogWidth > 0)
        {
            ImGui.SetCursorPos(origin + new Vector2(layout.MainWidth + layout.Gap, 0));
            ImGui.BeginChild("BattleHistoryRail", new Vector2(layout.LogWidth, available.Y), false, FixedBattlePanel);
            DrawCompanionBattleLog(current, available.Y);
            ImGui.EndChild();
        }
        ImGui.PopStyleVar();
    }

    private void DrawBattleConsoleMain(BattleSnapshotDto current, bool pvp, BattleConsoleLayout layout, float height)
    {
        var scale = CompanionScale;
        ImGui.BeginChild("BattleConsoleHeader", new Vector2(0, layout.HeaderHeight), false, FixedBattlePanel);
        DrawBattleConsoleHeader(current, pvp);
        DrawBattleConsolePopups(current);
        ImGui.EndChild();
        ImGui.SetCursorPosY(layout.HeaderHeight + layout.Gap);
        DrawConsoleField(current, layout.FieldHeight);
        ImGui.SetCursorPosY(layout.HeaderHeight + layout.Gap + layout.FieldHeight + layout.Gap);
        ImGui.BeginChild("BattleLatest", new Vector2(0, layout.LatestHeight), false, FixedBattlePanel);
        var (prompt, color) = ConsolePrompt(current);
        DrawClippedText(prompt, ImGui.GetContentRegionAvail().X, color);
        ImGui.EndChild();
        ImGui.SetCursorPosY(Math.Min(height - layout.ActionHeight,
            layout.HeaderHeight + layout.FieldHeight + layout.LatestHeight + 3 * layout.Gap));
        ImGui.PushStyleVar(ImGuiStyleVar.WindowPadding, new Vector2(8, 6) * scale);
        ImGui.PushStyleVar(ImGuiStyleVar.ItemSpacing, new Vector2(6, 3) * scale);
        ImGui.PushStyleVar(ImGuiStyleVar.CellPadding, new Vector2(3, 1) * scale);
        ImGui.PushStyleVar(ImGuiStyleVar.FramePadding, new Vector2(5, 2) * scale);
        ImGui.PushStyleColor(ImGuiCol.ChildBg, CommandNavy);
        ImGui.BeginChild("BattleCommandDeck", new Vector2(0, layout.ActionHeight), true, FixedBattlePanel);
        var edge = ImGui.GetWindowPos();
        ImGui.GetWindowDrawList().AddLine(edge, edge + new Vector2(layout.MainWidth, 0), ImGui.GetColorU32(CommandGold), 3 * scale);
        if (current.Status == "active") DrawConsoleCommands(current, pvp);
        else DrawPvpResult();
        ImGui.EndChild();
        ImGui.PopStyleColor();
        ImGui.PopStyleVar(4);
    }

    private void ObserveBattleMenu(BattleSnapshotDto current)
    {
        var forced = current.Request?.ForceSwitch?.Any(value => value) == true;
        var stamp = (current.Id, current.Turn, current.PlayerActive?.Ident);
        battleMenu = BattleLayout.NextMenu(battleMenu, battleMenuStamp.Id != current.Id, battleMenuStamp != stamp, forced, current.Kind == "wild");
        battleMenuStamp = stamp;
    }

    private (string Text, Vector4 Color) ConsolePrompt(BattleSnapshotDto current, bool compact = false)
    {
        if (BattleActionRetryNotice(current) is { } retry) return (retry, PokemonYellow);
        if (!string.IsNullOrWhiteSpace(current.Error)) return (current.Error, PokemonRed);
        if (current.Status != "active")
            return (BattleResultPresentation.Outcome(current.Status), current.Status == "won" ? PokemonGreen : PokemonOrange);
        if (busy) return ("Resolving your action...", CompanionMuted);
        if (!compact && (MoveEffectMessage ?? BallEffectMessage) is { } animated) return (animated, CompanionMuted);
        if (current.CanUndoChoice) return ("Choice submitted.", CompanionMuted);
        if (current.Request is null || current.Request.Wait == true) return ("Waiting for the next turn...", CompanionMuted);
        if (current.GameType == "doubles" && current.Request.ForceSwitch?.Any(value => value) == true) return ("Choose who to send in.", CompanionMuted);
        return (compact ? CompactBattleMessage(current) : null) ?? ("Choose your next action.", CompanionMuted);
    }

    private void DrawBattleConsoleHeader(BattleSnapshotDto current, bool pvp, bool teamPreview = false)
    {
        var width = ImGui.GetContentRegionAvail().X;
        var fieldCount = teamPreview ? 0 : battleMoveEffects?.Conditions.Count ?? 0;
        var fieldLabel = fieldCount > 0 ? $"Field ({fieldCount})" : "Field";
        var showSheet = current.OpponentTeamSheet.Count > 0;
        var toggleLog = current.Status == "active" && !teamPreview;
        var showCompact = !pvp && toggleLog && mainSection == 0 && CanUseCompactBattle(current);
        const string logLabel = "Log";
        const string compactLabel = "Compact";
        const string sheetLabel = "Team sheet";
        const string perkLabel = "Class";
        var rogueRun = toggleLog && IsRogueBattle(current) ? rogueState?.Run : null;
        var perks = rogueRun?.Choices;
        var style = ImGui.GetStyle();
        var gap = style.ItemSpacing.X;
        var padding = style.FramePadding.X * 2 + gap;
        var toolsWidth = ImGui.CalcTextSize(fieldLabel).X + padding;
        if (showSheet) toolsWidth += ImGui.CalcTextSize(sheetLabel).X + padding;
        if (toggleLog) toolsWidth += ImGui.CalcTextSize(logLabel).X + padding;
        if (showCompact) toolsWidth += ImGui.CalcTextSize(compactLabel).X + padding;
        if (perks is { Count: > 0 }) toolsWidth += ImGui.CalcTextSize(perkLabel).X + padding;
        var state = teamPreview ? "Team preview" : current.Turn == 0 && current.Status != "active" ? "Match ended" : $"Turn {current.Turn}";
        var urgent = false;
        if (pvp && current.Status == "active" && DateTimeOffset.TryParse(current.ChoiceDeadline, out var deadline))
        {
            var seconds = Math.Max(0, (int)Math.Ceiling((deadline - ServerNow).TotalSeconds));
            urgent = seconds <= 20;
            state += $" / {seconds / 60}:{seconds % 60:00}";
        }
        var label = IsRogueBattle(current) ? "ROGUE" : current.Kind == "wild" ? "WILD ENCOUNTER" : pvp ? current.Friendly ? "FRIENDLY BATTLE" : "ONLINE BATTLE" : "TRAINER BATTLE";
        DrawClippedText($"{label} / {current.OpponentName}", Math.Max(1, width - toolsWidth), CompanionAccent);
        ImGui.SameLine();
        if (DrawAccentSmallButton(fieldLabel, fieldCount == 0 ? CompanionMuted : CommandGold)) ImGui.OpenPopup("Battle field");
        if (showSheet)
        {
            ImGui.SameLine(); if (DrawAccentSmallButton(sheetLabel, PokemonOrange)) ImGui.OpenPopup("Battle team sheet");
        }
        if (toggleLog)
        {
            ImGui.SameLine();
            if (DrawAccentSmallButton(logLabel, battleLogOpen ? CompanionAccent : CompanionMuted)) battleLogOpen = !battleLogOpen;
        }
        if (showCompact)
        {
            ImGui.SameLine();
            if (DrawAccentSmallButton(compactLabel, CompanionAccent)) OpenCompactAdventure();
        }
        if (perks is { Count: > 0 })
        {
            ImGui.SameLine();
            if (DrawAccentSmallButton(perkLabel, rogueRun!.CombatPerk.Length > 0 ? CommandGold : CompanionAccent))
                ImGui.OpenPopup("Rogue class action");
            if (ImGui.BeginPopup("Rogue class action"))
            {
                foreach (var perk in perks)
                {
                    if (ImGui.Selectable(perk.Label, perk.Value == rogueRun.CombatPerk))
                        RunRogue("combat-perk", perk.Value);
                    if (perk.Detail.Length > 0 && ImGui.IsItemHovered()) ImGui.SetTooltip(perk.Detail);
                }
                ImGui.EndPopup();
            }
        }
        var rules = pvp ? current.FormatName ?? (current.GameType == "doubles" ? "Doubles" : "Singles")
            : current.Rules is { } policy ? $"{policy.Label} / Bag {(policy.BagLimit is int limit ? $"{Math.Max(0, limit - current.BagActionsUsed)}/{limit}" : "unrestricted")}" : "PvE / Bag allowed";
        if (!pvp && current.GameType == "doubles") rules = "Double Battle / " + rules;
        if (current.Raid is { } raid)
            rules = $"Phase {raid.Phase} / {Math.Max(0, raid.TurnLimit - raid.CompletedTurns)} turns left / {(raid.CompletedTurns >= raid.EnrageTurn ? "ENRAGED" : $"Enrage in {raid.EnrageTurn - raid.CompletedTurns}")}";
        var conditions = battleMoveEffects?.Conditions;
        var field = toggleLog ? conditions?.Summary ?? "" : "";
        if (toggleLog && conditions?.Weather is { } weather && width > 125 * CompanionScale)
        {
            var size = new Vector2(22 * CompanionScale, ImGui.GetTextLineHeight());
            if (EmeraldUi.Draw("weather/" + weather.Id, ImGui.GetCursorScreenPos(), size))
            {
                ImGui.Dummy(size);
                if (ImGui.IsItemHovered()) ImGui.SetTooltip(conditions.Field.FirstOrDefault(e => e.StartsWith(weather.Label, StringComparison.Ordinal)) ?? weather.Label);
                ImGui.SameLine();
                width = ImGui.GetContentRegionAvail().X;
            }
        }
        var fieldWidth = field.Length == 0 ? 0 : Math.Min(ImGui.CalcTextSize(field).X, width * .62f);
        DrawClippedText($"{state} / {rules}", Math.Max(1, width - (fieldWidth > 0 ? fieldWidth + gap : 0)), urgent || current.Status is "lost" or "error" ? PokemonRed : CompanionMuted);
        if (current.Raid is { } boss && ImGui.IsItemHovered())
            ImGui.SetTooltip($"{boss.HpMultiplier}x boss HP / Bonus actions: {boss.BonusActions}");
        if (fieldWidth > 0)
        {
            ImGui.SameLine();
            DrawClippedText(field, fieldWidth, PokemonOrange);
            if (ImGui.IsItemHovered())
                ImGui.SetTooltip(string.Join("\n", conditions!.Field.Select(ConditionHint)));
        }
    }

    private static string ConditionHint(string label)
    {
        var index = label.IndexOf(" (", StringComparison.Ordinal);
        var hint = FieldHint(index < 0 ? label : label[..index]);
        return hint.Length == 0 ? label : $"{label} · {hint}";
    }

    private static BattleCombatantDto? ConsoleCombatant(BattleSnapshotDto current, bool ours, int slot) => ours
        ? current.GameType == "doubles" ? current.PlayerActives.ElementAtOrDefault(slot) : current.PlayerActive
        : current.GameType == "doubles" ? current.OpponentActives.ElementAtOrDefault(slot) : current.OpponentActive;

    private static BattleCombatantDto?[] ConsoleCombatants(BattleSnapshotDto current)
    {
        var actors = new BattleCombatantDto?[8];
        actors[0] = ConsoleCombatant(current, true, 0);
        actors[4] = ConsoleCombatant(current, false, 0);
        if (current.GameType == "doubles")
        {
            actors[1] = ConsoleCombatant(current, true, 1);
            actors[5] = ConsoleCombatant(current, false, 1);
        }
        return actors;
    }

    private void DrawConsoleCommands(BattleSnapshotDto current, bool pvp)
    {
        var home = current.GameType == "doubles" ? doublesMenu == BattleMenu.Command : battleMenu == BattleMenu.Command;
        var exit = current.Kind != "wild" && !current.OpponentRetired
            && (!home || current.Request is null or { Wait: true } || current.Request.ForceSwitch is not null);
        ImGui.BeginChild("ConsoleActionContent", new Vector2(0, exit ? -ImGui.GetFrameHeight() - 6 * CompanionScale : 0), false, FixedBattlePanel);
        DrawConsoleActionContent(current, pvp);
        ImGui.EndChild();
        if (exit) DrawConsoleExit(current, pvp);
    }

    private void DrawConsoleActionContent(BattleSnapshotDto current, bool pvp, bool compact = false)
    {
        var blocked = busy || BattleActionRetryNotice(current) is not null;
        if (!pvp && (current.EngineIncompatible || current.OpponentRetired))
        {
            ImGui.TextWrapped(current.Error ?? "This battle can no longer be resumed.");
            ImGui.BeginDisabled(blocked);
            if (DrawAccentButton("Leave battle", new Vector2(0, 27 * CompanionScale), PokemonRed))
                Run(() => ChooseBattle(current.Kind == "wild" ? "run" : "forfeit"), "Leaving the battle...");
            ImGui.EndDisabled();
            return;
        }
        var request = current.Request;
        var available = request is not null && request.Wait != true;
        var ready = !blocked && available;
        var forced = request?.ForceSwitch?.Any(value => value) == true;
        if (pvp && !available)
        {
            DrawClippedText("Waiting for the other Trainer...", ImGui.GetContentRegionAvail().X, PokemonYellow);
            if (CanEditPvpChoice(current))
            {
                ImGui.BeginDisabled(blocked);
                if (DrawAccentButton("Change action", new Vector2(0, 30 * CompanionScale), CompanionAccent))
                    Run(() => ChoosePvpBattle("undo"), "Reopening your action...");
                ImGui.EndDisabled();
            }
            return;
        }
        if (current.GameType == "doubles")
        {
            if (available)
            {
                ImGui.BeginDisabled(!ready);
                DrawDoublesChoices(current, pvp);
                ImGui.EndDisabled();
            }
            else DrawClippedText(busy ? "Resolving your choice..." : "Waiting for the battle server...", ImGui.GetContentRegionAvail().X, PokemonYellow);
            return;
        }
        ImGui.BeginDisabled(!ready);
        var party = request?.Side?.Pokemon ?? [];
        if (!available)
            DrawClippedText(busy ? "Resolving your choice..." : "Waiting for the battle server...", ImGui.GetContentRegionAvail().X, PokemonYellow);
        else if (battleMenu == BattleMenu.Command)
        {
            var active = request?.Active?.FirstOrDefault();
            var canSwitch = party.Any(p => BattleLayout.CanSwitch(p, false, active?.Trapped == true, false));
            var canUseBag = current.Rules?.BagLimit is not int limit || current.BagActionsUsed < limit;
            if (compact) DrawCompactBattleCommands(canSwitch, canUseBag);
            else battleMenu = DrawCommandHome(current, pvp, 0, party, canSwitch, canUseBag, ImGui.GetContentRegionAvail().Y);
        }
        else
        {
            if (!forced && DrawCommandNavigation(current, pvp))
            {
                ImGui.EndDisabled();
                return;
            }
            if (battleMenu == BattleMenu.Switch) DrawConsoleSwitches(current, pvp, party, forced);
            else if (battleMenu is BattleMenu.Bag or BattleMenu.Catch)
            {
                if (compact)
                {
                    var height = Math.Max(232 * CompanionScale, 8 * ImGui.GetFrameHeightWithSpacing() + 55 * CompanionScale);
                    ImGui.BeginChild("CompactBattleItems", new Vector2(0, height), false, FixedBattlePanel);
                }
                if (battleMenu == BattleMenu.Bag) DrawConsoleMedicine(current, party);
                else DrawConsoleCatch(current);
                if (compact) ImGui.EndChild();
            }
            else DrawConsoleMoves(current, pvp, compact);
        }
        ImGui.EndDisabled();
    }

    private bool DrawCommandNavigation(BattleSnapshotDto current, bool pvp)
    {
        if (DrawAccentButton("< Back", new Vector2(0, 0), CompanionAccent)) { battleMenu = BattleMenu.Command; return true; }
        ImGui.SameLine();
        if (battleMenu == BattleMenu.Fight)
        {
            DrawBattleModifier(current, current.Request?.Active?.FirstOrDefault(), pvp);
        }
        else
        {
            if (current.Kind == "wild" && battleMenu is BattleMenu.Catch or BattleMenu.Bag)
            {
                var width = (ImGui.GetContentRegionAvail().X - ImGui.GetStyle().ItemSpacing.X) / 2;
                var size = new Vector2(Math.Max(1, width), ImGui.GetFrameHeight());
                if (DrawAccentButton("Catch", size, battleMenu == BattleMenu.Catch ? CommandGold : CompanionMuted))
                    battleMenu = BattleMenu.Catch;
                ImGui.SameLine();
                if (DrawAccentButton("Medicine", size, battleMenu == BattleMenu.Bag ? CompanionAccent : CompanionMuted))
                    battleMenu = BattleMenu.Bag;
            }
            else DrawClippedText(battleMenu == BattleMenu.Switch ? "Pokémon" : "Bag", ImGui.GetContentRegionAvail().X, Vector4.One);
        }
        return false;
    }

    private void DrawConsoleMoves(BattleSnapshotDto current, bool pvp, bool compact)
    {
        var active = current.Request?.Active?.FirstOrDefault();
        var cardHeight = compact ? Math.Max(43 * CompanionScale, 2 * ImGui.GetTextLineHeight() + 10 * CompanionScale)
            : Math.Clamp((ImGui.GetContentRegionAvail().Y - 8 * CompanionScale) / 2, 35 * CompanionScale, 78 * CompanionScale);
        if (active is null || !ImGui.BeginTable("ConsoleMoves", 2, ImGuiTableFlags.SizingStretchSame)) return;
        for (var index = 0; index < active.Moves.Count; index++)
        {
            ImGui.TableNextColumn();
            var move = active.Moves[index];
            var zSelected = battleModifier == "zmove";
            var zMove = zSelected ? active.CanZMove?.ElementAtOrDefault(index) : null;
            var maxMove = !pvp && battleModifier == "dynamax" ? active.MaxMoves?.MaxMoves.ElementAtOrDefault(index) : null;
            ImGui.BeginDisabled(maxMove is not null ? !BattleLayout.HasUsablePp(move) || maxMove.Disabled : battleModifier == "dynamax" || !BattleLayout.CanMove(move, zSelected, zMove));
            if (DrawTypedMoveButton($"SingleMove{index}", maxMove?.Move ?? zMove?.Move ?? move.Move, move, cardHeight, false,
                maxMove?.TypeHints ?? (zSelected ? zMove?.TypeHints : move.TypeHints), zSelected || maxMove is not null ? "" : battleModifier, 1))
            {
                var suffix = BattleModifierSuffix(active, index);
                var command = $"move {index + 1}{suffix}";
                Run(() => pvp ? ChoosePvpBattle(command) : ChooseBattle(command), $"Using {BattleLayout.MoveLabel(maxMove?.Move ?? zMove?.Move ?? move.Move).Name}...");
            }
            ImGui.EndDisabled();
        }
        ImGui.EndTable();
    }

    private bool DrawTypedMoveButton(string id, string name, BattleMoveDto move, float height, bool selected, MoveTypeHintsDto? hints, string modifier = "", int target = 0)
        => DrawMoveTile(id, name, move, new(-1, height), selected, hints, modifier, target);

    private bool DrawMoveTile(string id, string name, BattleMoveDto move, Vector2 size, bool selected, MoveTypeHintsDto? hints, string modifier, int target, string? raidType = null)
    {
        var height = size.Y;
        var raid = raidType is not null;
        var preview = plugin.Configuration.MoveTypeHintsEnabled ? BattleTypeHints.Preview(hints, modifier, target, includeDescription: false) : null;
        var label = BattleLayout.MoveLabel(name);
        battleMoveHelp.TryGetValue(label.Name, out var details);
        var hint = BattleTypeHints.Select(hints, modifier);
        var type = hint is { Type.Length: > 0 } ? hint.Type : details?.Type ?? raidType;
        var accent = type is null ? CompanionAccent : TypeColor(type);
        bool clicked;
        if (raid) clicked = CommandButton($"##{id}", size, Vector4.Lerp(accent, CommandCream, .42f));
        else
        {
            PushAccentButtonStyle(selected ? PokemonGreen : accent);
            clicked = ImGui.Button($"##{id}", size);
            ImGui.PopStyleVar(); ImGui.PopStyleColor(5);
        }
        var min = ImGui.GetItemRectMin(); var max = ImGui.GetItemRectMax();
        var draw = ImGui.GetWindowDrawList();
        if (!raid) draw.AddRectFilled(min, new(min.X + 4 * CompanionScale, max.Y), ImGui.GetColorU32(accent), 2 * CompanionScale);
        draw.PushClipRect(min + new Vector2(6, 0), max - new Vector2(6, 0), true);
        var disabled = !BattleLayout.HasUsablePp(move) || move.Disabled && name == move.Move;
        var twoRows = height >= 2 * ImGui.GetTextLineHeight() + 8 * CompanionScale;
        var badgeSize = preview is null ? Vector2.Zero : ImGui.CalcTextSize(preview.Badge) + new Vector2(10, 2) * CompanionScale;
        var showBadge = preview is not null && badgeSize.X + 16 * CompanionScale < max.X - min.X;
        if (!twoRows && ImGui.CalcTextSize(label.ButtonText).X + badgeSize.X + 27 * CompanionScale > max.X - min.X) showBadge = false;
        var pp = twoRows ? BattleLayout.MovePpLabel(move) : "";
        var badgeBelow = twoRows && (max.X - min.X < 170 * CompanionScale
            || raid && ImGui.CalcTextSize(label.ButtonText).X + badgeSize.X + 26 * CompanionScale > size.X);
        if (raid && badgeBelow && badgeSize.X + ImGui.CalcTextSize(pp).X + 24 * CompanionScale > size.X)
        {
            if (pp.StartsWith("PP ", StringComparison.Ordinal)) pp = pp[3..];
            if (badgeSize.X + ImGui.CalcTextSize(pp).X + 24 * CompanionScale > size.X) showBadge = false;
        }
        var badgeMin = new Vector2(max.X - badgeSize.X - 7 * CompanionScale, badgeBelow ? max.Y - ImGui.GetTextLineHeight() - 5 * CompanionScale : min.Y + 4 * CompanionScale);
        draw.PushClipRect(min + new Vector2(6, 0), new Vector2(showBadge && !badgeBelow ? badgeMin.X - 5 * CompanionScale : max.X - 6 * CompanionScale, max.Y), true);
        var ink = raid ? CommandInk : disabled ? CompanionMuted : selected ? PokemonGreen : Vector4.One;
        var textPos = min + new Vector2(9, 4) * CompanionScale;
        if (raid) RaidText(textPos, draw.GetClipRectMax().X - textPos.X, label.ButtonText, ink);
        else draw.AddText(textPos, ImGui.GetColorU32(ink), label.ButtonText);
        draw.PopClipRect();
        if (twoRows)
        {
            draw.PushClipRect(min + new Vector2(6, 0), new Vector2(showBadge && badgeBelow ? badgeMin.X - 5 * CompanionScale : max.X - 6 * CompanionScale, max.Y), true);
            var start = min + new Vector2(9 * CompanionScale, height - ImGui.GetTextLineHeight() - 5 * CompanionScale);
            var ppWidth = ImGui.CalcTextSize(pp).X;
            var right = draw.GetClipRectMax().X - 2 * CompanionScale;
            var badgeWidth = Math.Min(61 * CompanionScale, right - start.X - ppWidth - 5 * CompanionScale);
            if (type is not null) DrawInlineType(type, start, badgeWidth, raid ? CommandNavy : disabled ? CompanionMuted : accent);
            if (badgeWidth >= 54 * CompanionScale)
                DrawCategory(hint?.Category is { Length: > 0 } category ? category : details?.Category, start + new Vector2(36 * CompanionScale, 0));
            draw.AddText(new(Math.Max(start.X, right - ppWidth), start.Y), ImGui.GetColorU32(raid ? CommandInk : disabled ? CompanionMuted : Vector4.One), pp);
            draw.PopClipRect();
        }
        if (showBadge && preview is not null)
        {
            var color = preview.Kind switch { BattleTypeHintKind.SuperEffective => PokemonGreen, BattleTypeHintKind.Resisted => PokemonOrange,
                BattleTypeHintKind.Immune => PokemonRed, _ => CompanionMuted };
            if (disabled) color = CompanionMuted;
            draw.AddRectFilled(badgeMin, badgeMin + badgeSize, ImGui.GetColorU32(CompanionSurface), 3 * CompanionScale);
            draw.AddText(badgeMin + new Vector2(5, 0) * CompanionScale, ImGui.GetColorU32(color), preview.Badge);
        }
        draw.PopClipRect();
        if (ImGui.IsItemHovered(ImGuiHoveredFlags.AllowWhenDisabled))
        {
            DrawBattleMoveTooltip(name, preview is null ? null : BattleTypeHints.Preview(hints, modifier, target), move, hint);
            if (preview is null && move.Pp is null && move.Maxpp is null) ImGui.SetTooltip($"{label.ButtonText}\n{BattleLayout.MovePpLabel(move)}. This action does not spend additional PP.");
            else if (preview is null && details is null) ImGui.SetTooltip($"{label.ButtonText}\n{BattleLayout.MovePpLabel(move)}");
        }
        return clicked;
    }

    private void DrawConsoleSwitches(BattleSnapshotDto current, bool pvp, List<BattleSidePokemonDto> party, bool forced)
    {
        var active = current.Request?.Active?.FirstOrDefault();
        var reviving = forced && party.Any(pokemon => pokemon.Reviving);
        DrawClippedText(reviving ? "Choose a fainted Pokémon to revive" : forced ? "Choose your replacement" : active?.Trapped == true ? "Your active Pokémon is trapped" : "Switching uses your turn", ImGui.GetContentRegionAvail().X, CompanionMuted);
        if (!ImGui.BeginTable("ConsoleSwitches", 3, ImGuiTableFlags.SizingStretchSame)) return;
        for (var index = 0; index < party.Count; index++)
        {
            ImGui.TableNextColumn();
            var pokemon = party[index];
            var eligible = BattleLayout.CanSwitch(pokemon, forced, active?.Trapped == true, reviving);
            var hp = BattleBag.Health(pokemon.Condition);
            var reason = eligible ? "" : pokemon.Active ? "In battle" : hp.Fainted ? "Fainted" : reviving ? "Already healthy" : "Trapped";
            var name = CleanIdent(pokemon.Ident);
            if (DrawBattleTrayCard($"ConsoleSwitch{index}", name, reason.Length > 0 ? reason : hp.Label,
                ImGui.GetContentRegionAvail().X, 47 * CompanionScale, false, reason, out var hovered, pokemon.Details.Split(',')[0],
                true, hp.Ratio, pokemon.Details.Contains(", shiny", StringComparison.OrdinalIgnoreCase), gender: GenderFromDetails(pokemon.Details)))
            {
                var command = $"switch {index + 1}";
                Run(() => pvp ? ChoosePvpBattle(command) : ChooseBattle(command), $"Switching to {CleanIdent(pokemon.Ident)}...");
            }
            if (hovered) ImGui.SetTooltip($"{name}\n{hp.Label}");
        }
        ImGui.EndTable();
    }

    private static string BallModifier(BallEffectDto effect) => effect.Guaranteed ? "Guaranteed"
        : effect.CatchRateAdjustment != 0 ? $"{effect.CatchRateAdjustment:+0;-0} catch rate{(effect.Multiplier != 1 ? $" / {effect.Multiplier:0.##}x" : "")}"
        : $"{effect.Multiplier:0.##}x catch modifier";

    private void DrawConsoleExit(BattleSnapshotDto current, bool pvp)
    {
        if (current.Kind == "wild") return;
        ImGui.SetCursorPosY(ImGui.GetWindowHeight() - ImGui.GetFrameHeight() - 7 * CompanionScale);
        ImGui.BeginDisabled(busy || BattleActionRetryNotice(current) is not null);
        var label = pvp ? "Forfeit match" : current.FrontierId is not null ? "Forfeit Frontier run" : current.LeagueId is null ? "Forfeit battle" : "Forfeit League run";
        DrawForfeitConfirmation(pvp, DrawAccentSmallButton(label, PokemonRed));
        ImGui.EndDisabled();
    }

    private void DrawForfeitConfirmation(bool pvp, bool open)
    {
        if (!pvp) DrawTrainerForfeit(open);
        else
        {
            if (open) ImGui.OpenPopup("Forfeit online battle?");
            if (BeginConfirmationModal("Forfeit online battle?"))
            {
                ImGui.TextWrapped("This ends the match as a loss. Are you sure?");
                DrawOnlineForfeitNotice();
                var blocked = busy || (pvpStatus?.Battle is { } current && BattleActionRetryNotice(current) is not null);
                if (DrawConfirmationActions("Forfeit", PokemonRed, blocked)) { ImGui.CloseCurrentPopup(); Run(ForfeitPvpBattle, "Forfeiting the match..."); }
                EndConfirmationModal();
            }
        }
    }

    private void DrawPvpResult()
    {
        ImGui.BeginDisabled(busy);
        if (DrawAccentButton("Return to matchmaking", new Vector2(-1, 34 * CompanionScale), CompanionAccent))
            Run(DismissPvpBattle, "Closing the finished match...");
        ImGui.EndDisabled();
    }

    private void DrawFieldOverview(BattleSnapshotDto current)
    {
        var limit = ImGui.GetIO().DisplaySize * .9f;
        ImGui.SetNextWindowSize(Vector2.Min(new Vector2(420, 358) * CompanionScale, limit), ImGuiCond.Appearing);
        if (!ImGui.BeginPopup("Battle field")) return;
        var conditions = battleMoveEffects?.Conditions;
        if (conditions is not null)
            foreach (var effect in conditions.Field) ImGui.TextWrapped(ConditionHint(effect));
        foreach (var ours in new[] { false, true })
        {
            var side = ours ? "Your side" : "Opponent's side";
            var hazards = ours ? current.Hazards?.Player : current.Hazards?.Opponent;
            ImGui.Separator();
            ImGui.TextColored(ours ? CompanionAccent : PokemonOrange, side);
            if (conditions is not null)
                foreach (var effect in ours ? conditions.Player : conditions.Opponent) ImGui.TextWrapped(ConditionHint(effect));
            for (var slot = 0; slot < (current.GameType == "doubles" ? 2 : 1); slot++)
            {
                if (ConsoleCombatant(current, ours, slot) is not { } member) continue;
                var name = member.Name == member.Species ? member.Name : $"{member.Name} ({member.Species})";
                var details = $"{name} / Lv. {member.Level} / {BattleBag.Health(member.Condition).Label}";
                if (SpeciesDisplayCatalog.Get(member.Species)?.Types is { Length: > 0 } types)
                    details += " / " + string.Join(" / ", types);
                if (!string.IsNullOrEmpty(member.TeraType)) details += $" / Tera {member.TeraType}";
                ImGui.TextWrapped(details);
                if (!member.Fainted && member.StatStages is { Count: > 0 } stages)
                    DrawBattleStatStages(stages, ImGui.GetContentRegionAvail().X);
            }
            if (hazards is { Count: > 0 }) ImGui.TextWrapped(BattleHazardDetails(side, hazards));
            else ImGui.TextDisabled("No entry hazards");
        }
        ImGui.Separator();
        DrawBattleGuide();
        ImGui.EndPopup();
    }

    private void DrawBattleConsolePopups(BattleSnapshotDto current)
    {
        DrawFieldOverview(current);
        ImGui.SetNextWindowSize(new Vector2(520, 480) * CompanionScale, ImGuiCond.Appearing);
        if (ImGui.BeginPopup("Battle team sheet"))
        {
            foreach (var pokemon in current.OpponentTeamSheet)
            {
                ImGui.TextColored(CompanionAccent, pokemon.Species);
                ImGui.TextWrapped($"{pokemon.Ability} / {pokemon.Item} / Tera {pokemon.TeraType}");
                ImGui.TextWrapped(string.Join(" / ", pokemon.Moves)); ImGui.Separator();
            }
            ImGui.EndPopup();
        }
    }

    private void DrawConsoleOpponentPreview(BattleSnapshotDto current, float height)
    {
        var species = OpponentPreview(current);
        ImGui.BeginChild("ConsoleOpponentPreview", new Vector2(0, height), true, FixedBattlePanel);
        DrawClippedText("OPPONENT'S TEAM / Choose your leads below", ImGui.GetContentRegionAvail().X, PokemonOrange);
        if (species.Length > 0 && ImGui.BeginTable("ConsolePreviewSprites", species.Length, ImGuiTableFlags.SizingStretchSame))
        {
            foreach (var details in species)
            {
                ImGui.TableNextColumn();
                var name = details.Name;
                var side = Math.Min(ImGui.GetContentRegionAvail().X, Math.Max(20, height - 2 * ImGui.GetTextLineHeight() - 14 * CompanionScale));
                DrawPokemonImage(name, details.Shiny, new Vector2(side), details.Gender);
                DrawClippedText(name, ImGui.GetContentRegionAvail().X, CompanionMuted);
            }
            ImGui.EndTable();
        }
        ImGui.EndChild();
    }
}
