using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Text.Json;
using Dalamud.Bindings.ImGui;
using MagitekMonsters.Models;
using MagitekMonsters.Services;

namespace MagitekMonsters.Windows;

public sealed partial class MainWindow
{
    private sealed class DoublesChoice
    {
        public int Move = -1;
        public int Switch;
        public int Target;
        public string Modifier = string.Empty;
        public string? Item;
        public string? ItemLabel;
        public bool Pass;
    }
    private string doublesRequest = string.Empty;
    private BattleRequestDto? doublesRequestSource;
    private string? doublesRequestBattle;
    private int doublesRequestTurn;
    private int doublesEditingSlot;
    private BattleMenu doublesMenu;
    private readonly DoublesChoice[] doublesChoices = [new(), new()];

    private void ObserveDoublesRequest(BattleSnapshotDto current)
    {
        var request = current.Request!;
        var forced = request.ForceSwitch is not null;
        if (!ReferenceEquals(doublesRequestSource, request) || doublesRequestBattle != current.Id || doublesRequestTurn != current.Turn)
        {
            var stamp = $"{current.Id}:{current.Turn}:{JsonSerializer.Serialize(request)}";
            if (doublesRequest != stamp)
            {
                doublesRequest = stamp;
                doublesMenu = BattleMenu.Command;
                for (var slot = 0; slot < 2; slot++)
                {
                    var active = request.Active?.ElementAtOrDefault(slot);
                    doublesChoices[slot] = new DoublesChoice
                    {
                        Pass = forced ? request.ForceSwitch?.ElementAtOrDefault(slot) != true : active is null or { PassRequired: true },
                        Modifier = active is { CanDynamax: false, MaxMoves: not null } ? "dynamax" : string.Empty
                    };
                }
                doublesEditingSlot = doublesChoices[0].Pass && !doublesChoices[1].Pass ? 1 : 0;
            }
            doublesRequestSource = request; doublesRequestBattle = current.Id; doublesRequestTurn = current.Turn;
        }
        for (var slot = 0; slot < doublesChoices.Length; slot++)
        {
            var choice = doublesChoices[slot];
            if (DoublesTargetAvailable(current, choice.Target)) continue;
            var active = request.Active?.ElementAtOrDefault(slot);
            choice.Target = active is { PassRequired: false }
                ? BattleLayout.DefaultDoublesTarget(DoublesTargets(current, active, choice), active.CommandingTargets)
                : 0;
        }
    }
    private void DrawDoublesChoices(BattleSnapshotDto current, bool pvp)
    {
        var request = current.Request!;
        var roster = request.Side?.Pokemon ?? [];
        if (request.ForceSwitch is { } replacements)
        {
            DrawDoublesReplacements(current, roster, replacements);
            ConfirmDoublesChoices(current, pvp, replacements.Count(value => value), roster);
            return;
        }
        var slot = doublesEditingSlot;
        var choice = doublesChoices[slot];
        var active = request.Active?.ElementAtOrDefault(slot);
        if (doublesMenu == BattleMenu.Bag && CanOpenDoublesBag(current, active, slot, pvp))
        {
            if (DrawAccentSmallButton($"< {DoublesSlotName(current, slot)}'s actions", CompanionAccent)) { doublesMenu = BattleMenu.Command; return; }
            DrawConsoleMedicine(current, roster, (command, label) =>
            {
                doublesChoices[slot] = new() { Item = command, ItemLabel = label, Modifier = choice.Modifier };
                doublesMenu = BattleMenu.Command;
            });
            return;
        }
        if (doublesMenu == BattleMenu.Bag) doublesMenu = BattleMenu.Fight;
        DrawDoublesPlan(current, roster);
        slot = doublesEditingSlot;
        choice = doublesChoices[slot];
        active = request.Active?.ElementAtOrDefault(slot);
        if (active is { PassRequired: false })
        {
            if (doublesMenu == BattleMenu.Command)
            {
                var height = ImGui.GetContentRegionAvail().Y - ImGui.GetFrameHeight() - 8 * CompanionScale;
                doublesMenu = DrawCommandHome(current, pvp, slot, roster, CanSwitchDoubles(active, roster, slot),
                    CanOpenDoublesBag(current, active, slot, pvp), Math.Max(1, height));
            }
            else
            {
                DrawDoublesMenu(current, active, roster, slot, pvp);
                if (doublesMenu == BattleMenu.Switch) DrawDoublesBench(roster, slot, false, false);
                else if (doublesMenu == BattleMenu.Fight) DrawDoublesMoves(current, active, choice);
            }
        }
        ConfirmDoublesChoices(current, pvp, 0, roster);
    }

    private void DrawDoublesPlan(BattleSnapshotDto current, List<BattleSidePokemonDto> roster)
    {
        if (!ImGui.BeginTable("DoublesPlan", 2, ImGuiTableFlags.SizingStretchSame)) return;
        var scale = CompanionScale;
        var line = ImGui.GetTextLineHeight();
        for (var slot = 0; slot < 2; slot++)
        {
            ImGui.TableNextColumn();
            ImGui.PushID(slot);
            var choice = doublesChoices[slot];
            var active = current.Request!.Active?.ElementAtOrDefault(slot);
            var summary = DoublesActionLabel(current, active, choice, roster);
            var complete = DoublesCommand(active, choice) is not null;
            var focused = slot == doublesEditingSlot;
            if (DrawPveCardSurface("PlanSlot", 2 * line + 8 * scale, focused, out var min, out var max, out var after, !choice.Pass) && !focused)
            {
                doublesEditingSlot = slot;
                doublesMenu = choice.Switch > 0 ? BattleMenu.Switch : choice.Move >= 0 ? BattleMenu.Fight : BattleMenu.Command;
            }
            var hovered = ImGui.IsItemHovered();
            ImGui.SetCursorScreenPos(min + new Vector2(8, 3) * scale);
            var width = max.X - min.X - 14 * scale;
            DrawClippedText(DoublesSlotName(current, slot), width, focused ? CompanionAccent : Vector4.One);
            ImGui.SetCursorScreenPos(min + new Vector2(8 * scale, line + 5 * scale));
            DrawClippedText(summary, width, complete && !choice.Pass ? PokemonGreen : CompanionMuted);
            if (hovered) ImGui.SetTooltip($"{DoublesSlotName(current, slot)}\n{summary}");
            ImGui.SetCursorScreenPos(after);
            ImGui.PopID();
        }
        ImGui.EndTable();
    }

    private static string DoublesSlotName(BattleSnapshotDto current, int slot) =>
        ConsoleCombatant(current, true, slot)?.Name ?? $"Slot {slot + 1}";

    private static string DoublesActionLabel(BattleSnapshotDto current, BattleActiveDto? active, DoublesChoice choice, List<BattleSidePokemonDto> roster)
    {
        if (choice.Pass) return "Cannot act this turn";
        if (choice.ItemLabel is { } item) return item;
        if (choice.Switch > 0 && roster.ElementAtOrDefault(choice.Switch - 1) is { } replacement)
            return $"Switch to {CleanIdent(replacement.Ident)}";
        if (active?.Moves.ElementAtOrDefault(choice.Move) is not { } move) return "Action needed";
        var name = BattleLayout.MoveLabel(DoublesPoweredMove(active, choice.Modifier, choice.Move)?.Move ?? move.Move).Name;
        if (choice.Modifier == "terastallize" && move.TypeHints?.Terastallize?.SpreadFoes == true) return $"{name} / All foes";
        if (choice.Target != 0) return $"{name} → {DoublesTargetName(current, choice.Target)}";
        return DoublesTargets(current, active, choice).Count > 0 ? $"{name} / Choose target" : name;
    }

    private static string DoublesTargetName(BattleSnapshotDto current, int location) =>
        ConsoleCombatant(current, location < 0, Math.Abs(location) - 1)?.Name ?? $"{(location < 0 ? "Ally" : "Foe")} {Math.Abs(location)}";

    private void ConfirmDoublesChoices(BattleSnapshotDto current, bool pvp, int replacements, List<BattleSidePokemonDto> roster)
    {
        var request = current.Request!;
        var actions = Enumerable.Range(0, 2).Select(slot => DoublesCommand(request.Active?.ElementAtOrDefault(slot), doublesChoices[slot])).ToArray();
        var requiredSwitches = replacements == 0 ? 0 : Math.Min(replacements, roster.Count(candidate => BattleLayout.CanSwitch(candidate, true, false, false)));
        var complete = actions.All(action => action is not null) && (requiredSwitches == 0 || doublesChoices.Count(choice => choice.Switch != 0) >= requiredSwitches);
        var label = replacements switch { 0 => "Confirm turn", 1 => "Confirm replacement", _ => "Confirm replacements" };
        var width = ImGui.GetContentRegionAvail().X;
        var buttonWidth = replacements == 0 ? Math.Min(width * .55f, ImGui.CalcTextSize(label).X + 28 * CompanionScale) : -1;
        if (replacements == 0)
        {
            var active = request.Active?.ElementAtOrDefault(doublesEditingSlot);
            var choice = doublesChoices[doublesEditingSlot];
            var targeting = doublesMenu == BattleMenu.Fight && active is not null && choice.Target == 0 && DoublesTargets(current, active, choice).Count > 0;
            var message = targeting ? "Choose a highlighted target on the field." : $"{actions.Count(action => action is not null)}/2 slots ready";
            DrawClippedText(message, Math.Max(1, width - buttonWidth - ImGui.GetStyle().ItemSpacing.X), targeting ? PokemonOrange : CompanionMuted);
            ImGui.SameLine();
            ImGui.SetCursorPosY(ImGui.GetCursorPosY() - ImGui.GetStyle().FramePadding.Y);
        }
        ImGui.BeginDisabled(!complete);
        if (DrawAccentButton(label, new Vector2(buttonWidth, 0), PokemonGreen))
        {
            var command = string.Join(", ", actions);
            Run(() => pvp ? ChoosePvpBattle(command) : ChooseBattle(command), "Submitting your doubles turn...");
        }
        ImGui.EndDisabled();
    }

    private void DrawDoublesReplacements(BattleSnapshotDto current, List<BattleSidePokemonDto> roster, List<bool> replacements)
    {
        var replacementCount = replacements.Count(value => value);
        if (replacementCount == 0) return;
        var shortage = replacementCount > roster.Count(candidate => BattleLayout.CanSwitch(candidate, true, false, false));
        if (!ImGui.BeginTable("DoublesReplacements", replacementCount, ImGuiTableFlags.SizingStretchSame)) return;
        for (var slot = 0; slot < 2; slot++)
        {
            if (replacements.ElementAtOrDefault(slot) != true) continue;
            ImGui.TableNextColumn();
            ImGui.PushID(slot);
            var reviving = roster.ElementAtOrDefault(slot)?.Reviving == true;
            DrawClippedText(reviving ? "Choose a Pokémon to revive" : $"Replace {DoublesSlotName(current, slot)}", ImGui.GetContentRegionAvail().X, PokemonOrange);
            DrawDoublesBench(roster, slot, reviving, shortage && !reviving);
            ImGui.PopID();
        }
        ImGui.EndTable();
    }

    private void DrawDoublesBench(List<BattleSidePokemonDto> roster, int slot, bool reviving, bool canPass)
    {
        var choice = doublesChoices[slot];
        var columns = ImGui.GetContentRegionAvail().X >= 240 * CompanionScale ? 2 : 1;
        if (!ImGui.BeginTable("Bench", columns, ImGuiTableFlags.SizingStretchSame)) return;
        for (var index = 0; index < roster.Count; index++)
        {
            var candidate = roster[index];
            var eligible = reviving ? candidate.Condition.EndsWith(" fnt", StringComparison.Ordinal)
                : BattleLayout.CanSwitch(candidate, true, false, false);
            if (!eligible) continue;
            ImGui.TableNextColumn();
            var selected = choice.Switch == index + 1;
            var hp = BattleBag.Health(candidate.Condition);
            var name = CleanIdent(candidate.Ident);
            var reserved = doublesChoices[1 - slot].Switch == index + 1;
            var reason = reserved ? "Chosen for the other slot" : "";
            var width = ImGui.GetContentRegionAvail().X;
            var height = columns == 2 ? 46 * CompanionScale : ImGui.GetFrameHeight();
            if (DrawBattleTrayCard($"Replacement{index}", name, reserved ? reason : hp.Label, width, height, selected, reason,
                out var hovered, candidate.Details.Split(',')[0], true, hp.Ratio,
                candidate.Details.Contains(", shiny", StringComparison.OrdinalIgnoreCase), accent: selected ? PokemonGreen : CompanionAccent,
                gender: GenderFromDetails(candidate.Details)))
            {
                doublesChoices[slot] = new() { Switch = index + 1, Modifier = choice.Modifier };
            }
            if (hovered) ImGui.SetTooltip(reserved ? $"{name} / {hp.Label}\n{reason}" : $"{name} / {hp.Label}");
        }
        if (canPass)
        {
            ImGui.TableNextColumn();
            if (DrawAccentButton("Leave slot empty", new Vector2(-1, 0), choice.Pass ? PokemonGreen : PokemonOrange))
                doublesChoices[slot] = new() { Pass = true };
        }
        ImGui.EndTable();
    }

    private bool CanOpenDoublesBag(BattleSnapshotDto current, BattleActiveDto? active, int slot, bool pvp) =>
        !pvp && active is { CanUseBag: true, PassRequired: false } && doublesChoices[1 - slot].Item is null
        && (current.Rules?.BagLimit is not int limit || current.BagActionsUsed < limit);

    private bool CanSwitchDoubles(BattleActiveDto active, List<BattleSidePokemonDto> roster, int slot)
    {
        if (active.Trapped) return false;
        var partnerSwitch = doublesChoices[1 - slot].Switch;
        for (var index = 0; index < roster.Count; index++)
            if (partnerSwitch != index + 1 && BattleLayout.CanSwitch(roster[index], false, false, false)) return true;
        return false;
    }

    private void DrawDoublesMenu(BattleSnapshotDto current, BattleActiveDto active, List<BattleSidePokemonDto> roster, int slot, bool pvp)
    {
        var modifiers = BattleModifiers(active, active.MaxMoves is not null);
        var dynamaxed = active is { CanDynamax: false, MaxMoves: not null };
        var showModifiers = dynamaxed || modifiers.Count > 0;
        var canSwitch = CanSwitchDoubles(active, roster, slot);
        if (!canSwitch && doublesMenu == BattleMenu.Switch) doublesMenu = BattleMenu.Fight;
        var actions = pvp ? 2 : 3;
        if (!ImGui.BeginTable("DoublesMenu", actions + (showModifiers ? 1 : 0), ImGuiTableFlags.SizingStretchSame)) return;
        if (showModifiers)
        {
            for (var i = 0; i < actions; i++) ImGui.TableSetupColumn("", ImGuiTableColumnFlags.WidthStretch, 1);
            ImGui.TableSetupColumn("", ImGuiTableColumnFlags.WidthStretch, Math.Max(1, modifiers.Count));
        }
        DrawMenu(BattleMenu.Command, "< Back", CompanionAccent, true);
        if (doublesMenu == BattleMenu.Switch) DrawMenu(BattleMenu.Fight, "Fight", CompanionAccent, true);
        else DrawMenu(BattleMenu.Switch, "Switch", PokemonOrange, canSwitch,
            active.Trapped ? "This Pokémon is trapped." : "No available Pokémon on the bench.");
        if (!pvp) DrawMenu(BattleMenu.Bag, "Bag", PokemonGreen, CanOpenDoublesBag(current, active, slot, pvp),
            doublesChoices[1 - slot].Item is not null ? "The other slot already chose a Bag item." : "Bag items are unavailable for this action.");
        if (showModifiers)
        {
            ImGui.TableNextColumn();
            ImGui.BeginDisabled(doublesMenu != BattleMenu.Fight);
            if (dynamaxed)
            {
                doublesChoices[slot].Modifier = "dynamax";
                DrawClippedText("Dynamaxed", ImGui.GetContentRegionAvail().X, PokemonYellow);
            }
            else DrawDoublesModifier(slot, modifiers);
            ImGui.EndDisabled();
        }
        ImGui.EndTable();

        void DrawMenu(BattleMenu menu, string label, Vector4 color, bool enabled, string? reason = null)
        {
            ImGui.TableNextColumn();
            ImGui.BeginDisabled(!enabled);
            if (DrawAccentButton(label, new Vector2(-1, 0), doublesMenu == menu ? color : CompanionMuted)) doublesMenu = menu;
            if (!enabled && reason is not null && ImGui.IsItemHovered(ImGuiHoveredFlags.AllowWhenDisabled)) ImGui.SetTooltip(reason);
            ImGui.EndDisabled();
        }
    }

    private void DrawDoublesMoves(BattleSnapshotDto current, BattleActiveDto active, DoublesChoice choice)
    {
        var cardHeight = Math.Clamp((ImGui.GetContentRegionAvail().Y - ImGui.GetFrameHeight() - 10 * CompanionScale) / 2,
            ImGui.GetTextLineHeight() + 5 * CompanionScale, 47 * CompanionScale);
        if (ImGui.BeginTable("DoublesMoves", 2, ImGuiTableFlags.SizingStretchSame))
        {
            for (var index = 0; index < active.Moves.Count; index++)
            {
                ImGui.TableNextColumn();
                var move = active.Moves[index];
                var powered = DoublesPoweredMove(active, choice.Modifier, index);
                var disabled = choice.Modifier == "dynamax" ? powered is null || powered.Disabled || !BattleLayout.HasUsablePp(move)
                    : !BattleLayout.CanMove(move, choice.Modifier == "zmove", powered);
                ImGui.BeginDisabled(disabled);
                if (DrawTypedMoveButton($"DoublesMove{index}", powered?.Move ?? move.Move, move, cardHeight, choice.Move == index,
                    powered?.TypeHints ?? move.TypeHints, powered is null ? choice.Modifier : "", choice.Target))
                {
                    choice.Move = index;
                    choice.Switch = 0;
                    choice.Item = choice.ItemLabel = null;
                    var targets = DoublesTargets(current, active, choice);
                    choice.Target = BattleLayout.DefaultDoublesTarget(targets, active.CommandingTargets);
                }
                ImGui.EndDisabled();
            }
            ImGui.EndTable();
        }
    }

    private IReadOnlyList<int> DoublesFieldTargets(BattleSnapshotDto current)
    {
        if (busy || current.EngineIncompatible || current.OpponentRetired || doublesMenu != BattleMenu.Fight || current.Status != "active"
            || current.Request is not { Wait: not true, TeamPreview: false, ForceSwitch: null } request) return [];
        var active = request.Active?.ElementAtOrDefault(doublesEditingSlot);
        return active is { PassRequired: false } ? DoublesTargets(current, active, doublesChoices[doublesEditingSlot]) : [];
    }

    private void DrawDoublesTarget(BattleSnapshotDto current, int location, Vector2 min, Vector2 max)
    {
        var scale = CompanionScale;
        var choice = doublesChoices[doublesEditingSlot];
        var active = current.Request!.Active![doublesEditingSlot];
        var draw = ImGui.GetWindowDrawList();
        var hitMin = Vector2.Max(min + new Vector2(2 * scale), draw.GetClipRectMin());
        var hitMax = Vector2.Min(max - new Vector2(2 * scale), draw.GetClipRectMax());
        if (hitMax.X <= hitMin.X || hitMax.Y <= hitMin.Y) return;
        var after = ImGui.GetCursorScreenPos();
        ImGui.SetCursorScreenPos(hitMin);
        var hidden = active.CommandingTargets?.Contains(location) == true;
        if (ImGui.InvisibleButton($"DoublesTarget{location}", hitMax - hitMin)) choice.Target = location;
        var hovered = ImGui.IsItemHovered();
        if (hovered)
        {
            ImGui.SetMouseCursor(ImGuiMouseCursor.Hand);
            var powered = DoublesPoweredMove(active, choice.Modifier, choice.Move);
            var move = active.Moves[choice.Move];
            var label = $"Target {DoublesTargetName(current, location)}";
            if (hidden) label += "\nCommander is active. Attacks will miss while Tatsugiri is inside Dondozo.";
            var hints = powered?.TypeHints ?? move.TypeHints;
            var preview = !hidden && plugin.Configuration.MoveTypeHintsEnabled ? BattleTypeHints.Preview(hints, powered is null ? choice.Modifier : "", location) : null;
            ImGui.SetTooltip(preview is null ? label : $"{label}\n{preview.Description}");
        }
        var selected = choice.Target == location;
        var border = selected ? PokemonGreen : hidden ? CompanionMuted : PokemonOrange;
        if (hidden)
        {
            draw.AddRectFilled(min, max, ImGui.GetColorU32(new Vector4(0, 0, 0, .45f)), 4 * scale);
            const string text = "Commander";
            draw.AddText((min + max - ImGui.CalcTextSize(text)) / 2, ImGui.GetColorU32(Vector4.One), text);
        }
        draw.AddRect(min + new Vector2(scale), max - new Vector2(scale), ImGui.GetColorU32(border), 4 * scale, ImDrawFlags.None, (hovered || selected ? 2 : 1) * scale);
        ImGui.SetCursorScreenPos(after);
    }

    private void DrawDoublesModifier(int slot, List<(string Id, string Label)> modifiers)
    {
        var choice = doublesChoices[slot];
        var modifier = DrawModifierButtons(modifiers, choice.Modifier, ImGui.GetContentRegionAvail().X);
        if (choice.Modifier == modifier) return;
        choice.Modifier = modifier; choice.Move = -1; choice.Target = 0;
        if (modifier.Length > 0 && doublesChoices[1 - slot].Modifier == modifier)
        { doublesChoices[1 - slot].Modifier = string.Empty; doublesChoices[1 - slot].Move = -1; doublesChoices[1 - slot].Target = 0; }
    }

    private static BattleZMoveDto? DoublesPoweredMove(BattleActiveDto active, string modifier, int move) => modifier switch
    {
        "zmove" => active.CanZMove?.ElementAtOrDefault(move),
        "dynamax" => active.MaxMoves?.MaxMoves.ElementAtOrDefault(move),
        _ => null
    };

    private static bool DoublesTargetAvailable(BattleSnapshotDto current, int location) =>
        location <= 0 || current.OpponentActives.Count == 0
        || current.OpponentActives.ElementAtOrDefault(location - 1) is { Fainted: false };

    private static IReadOnlyList<int> DoublesTargets(BattleSnapshotDto current, BattleActiveDto active, DoublesChoice choice)
    {
        var move = active.Moves.ElementAtOrDefault(choice.Move);
        if (choice.Modifier == "terastallize" && move?.TypeHints?.Terastallize?.SpreadFoes == true) return [];
        var legal = DoublesPoweredMove(active, choice.Modifier, choice.Move)?.LegalTargets ?? move?.LegalTargets ?? [];
        foreach (var target in legal)
            if (!DoublesTargetAvailable(current, target))
                return legal.Where(location => DoublesTargetAvailable(current, location)).ToArray();
        return legal;
    }

    private static string? DoublesCommand(BattleActiveDto? active, DoublesChoice choice) =>
        choice.Item ?? BattleLayout.DoublesCommand(active, choice.Move, choice.Target, choice.Modifier, choice.Pass, choice.Switch);
}
