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
    private (IReadOnlyList<string>? Log, int Count) compactMessageSource;
    private (string Text, Vector4 Color)? compactLatestMessage;

    private void DrawCompactBattle(BattleSnapshotDto current)
    {
        if (battleRecoveryId == current.Id)
        {
            ImGui.TextDisabled("Restoring battle status...");
            return;
        }
        if (current.Status != "active")
        {
            DrawCompactBattleResult(current);
            return;
        }

        ObserveBattleMenu(current);
        DrawCompactBattleCard(ConsoleCombatant(current, false, 0), wild: true);
        DrawCompactBattleCard(ConsoleCombatant(current, true, 0), wild: false);
        var (prompt, color) = ConsolePrompt(current, compact: true);
        DrawClippedText(prompt, ImGui.GetContentRegionAvail().X, color);
        DrawConsoleActionContent(current, pvp: false, compact: true);
    }

    private (string Text, Vector4 Color)? CompactBattleMessage(BattleSnapshotDto current)
    {
        var source = (current.Log, current.Log.Count);
        if (compactMessageSource == source) return compactLatestMessage;
        compactMessageSource = source;
        compactLatestMessage = null;
        for (var index = source.Count - 1; index >= 0; index--)
        {
            var line = current.Log[index];
            if (string.IsNullOrWhiteSpace(line) || line.StartsWith("|turn|", StringComparison.Ordinal)) continue;
            var row = FormatBattleLine(line, index > 0 ? current.Log[index - 1] : null);
            if (row.Text.Length == 0) continue;
            compactLatestMessage = row;
            break;
        }
        return compactLatestMessage;
    }

    private void DrawCompactBattleCard(BattleCombatantDto? pokemon, bool wild)
    {
        var scale = CompanionScale;
        var pad = 7 * scale;
        var line = ImGui.GetTextLineHeight();
        var art = Math.Max(40 * scale, 2 * line + 4 * scale);
        var pos = ImGui.GetCursorScreenPos();
        var width = ImGui.GetContentRegionAvail().X;
        var size = new Vector2(width, art + 2 * pad);
        var accent = wild ? PokemonOrange : CompanionAccent;
        var draw = ImGui.GetWindowDrawList();
        draw.AddRectFilled(pos, pos + size, ImGui.GetColorU32(Vector4.Lerp(CompanionPanelSurface, accent, .07f)), 5 * scale);
        draw.AddRect(pos, pos + size, ImGui.GetColorU32(CompanionPanelBorder), 5 * scale);
        if (pokemon is not null)
        {
            var hp = BattleBag.Health(pokemon.Condition);
            DrawPokemonIconAt(pokemon.Species, pokemon.Shiny, pos + new Vector2(pad), new Vector2(art), pokemon.Gender, hp.Fainted);
            var textLeft = pos.X + art + 2 * pad;
            var textTop = pos.Y + (size.Y - line * 2 - 4 * scale) / 2;
            var textWidth = pos.X + width - textLeft - pad;
            if (wild)
            {
                var (caught, newForm) = BattleRegistration(pokemon.Species, captured: false);
                if (DrawBattleBall(new(textLeft + textWidth - line, textTop), new(line), caught, newForm))
                    textWidth -= line + 4 * scale;
            }
            ImGui.SetCursorScreenPos(new(textLeft, textTop));
            var name = (wild ? "Wild " : "") + (pokemon.Shiny ? "★ " : "") + pokemon.Name;
            var level = $"Lv. {pokemon.Level}";
            var levelWidth = ImGui.CalcTextSize(level).X;
            DrawClippedGenderedPokemonText(name, pokemon.Gender, textWidth - levelWidth - 5 * scale, accent);
            ImGui.SetCursorScreenPos(new(textLeft + textWidth - levelWidth, textTop));
            DrawClippedText(level, levelWidth, CompanionMuted);

            var healthTop = textTop + line + 4 * scale;
            var right = pos.X + width - pad;
            var hpLabel = hp.Label;
            if (!hp.Fainted && hp.Status.Length > 0
                && DrawAilment(hp.Status, new(right - 29 * scale, healthTop), 29 * scale))
            {
                hpLabel = (hp with { Status = "" }).Label;
                right -= 33 * scale;
            }
            var labelX = right - ImGui.CalcTextSize(hpLabel).X;
            var fill = hp.Ratio > .5f ? PokemonGreen : hp.Ratio > .2f ? PokemonYellow : PokemonRed;
            ImGui.SetCursorScreenPos(new(textLeft, healthTop + Math.Max(0, (line - 6 * scale) / 2)));
            DrawProgressBar(hp.Ratio, new Vector2(Math.Max(1, labelX - textLeft - 6 * scale), 6 * scale), "", fill);
            ImGui.SetCursorScreenPos(new(labelX, healthTop));
            DrawClippedText(hpLabel, right - labelX, hp.Fainted ? PokemonRed : CompanionMuted);
        }
        else
        {
            ImGui.SetCursorScreenPos(pos + new Vector2(pad, (size.Y - line) / 2));
            DrawClippedText(wild ? "Waiting for wild Pokémon…" : "Waiting for your Pokémon…", width - 2 * pad, CompanionMuted);
        }
        ImGui.SetCursorScreenPos(pos);
        ImGui.Dummy(size);
    }

    private void DrawCompactBattleCommands(bool canSwitch, bool canUseBag)
    {
        var width = ImGui.GetContentRegionAvail().X;
        var gap = ImGui.GetStyle().ItemSpacing.X;
        var height = Math.Max(32 * CompanionScale, ImGui.GetFrameHeight());
        var half = new Vector2(Math.Max(1, (width - gap) / 2), height);
        var third = new Vector2(Math.Max(1, (width - 2 * gap) / 3), height);
        if (CommandButton("Fight", half, new(1, .56f, .53f, 1))) battleMenu = BattleMenu.Fight;
        ImGui.SameLine();
        ImGui.BeginDisabled(!canUseBag);
        if (CommandButton("Catch", half, CommandGold)) battleMenu = BattleMenu.Catch;
        ImGui.EndDisabled();
        ImGui.BeginDisabled(!canSwitch);
        if (CommandButton("Pokémon", third, new(.54f, .86f, .7f, 1))) battleMenu = BattleMenu.Switch;
        ImGui.EndDisabled();
        ImGui.SameLine();
        ImGui.BeginDisabled(!canUseBag);
        if (CommandButton("Bag", third, new(.63f, .78f, .98f, 1))) battleMenu = BattleMenu.Bag;
        ImGui.EndDisabled();
        ImGui.SameLine();
        if (CommandButton("Run", third, new(.77f, .7f, .99f, 1)))
            Run(() => ChooseBattle("run"), "Trying to escape...");
    }

    private void DrawCompactBattleResult(BattleSnapshotDto current)
    {
        var capture = current.Result?.Capture;
        var won = current.Status is "won" or "caught";
        var outcome = capture is null ? BattleResultPresentation.Outcome(current.Status)
            : $"{(capture.Shiny ? "★ " : "")}{capture.Name} was caught!";
        var scale = CompanionScale;
        if (capture is not null)
        {
            DrawPokemonIcon(capture.Species, capture.Shiny, new Vector2(40 * scale), capture.Gender);
            ImGui.SameLine();
        }
        ImGui.BeginGroup();
        DrawClippedText(outcome, ImGui.GetContentRegionAvail().X, won ? PokemonGreen : PokemonOrange);
        if (capture is not null) ImGui.TextDisabled(capture.InParty ? "Added to your party" : "Sent to PC Storage");
        ImGui.EndGroup();
        var experience = current.Result?.Party.Select(BattleResultPresentation.ExperienceGained).DefaultIfEmpty(0).Max()
            ?? (won ? current.RewardExperience * (InventoryCount("expshare") > 0 ? 2 : 1) : 0);
        if (experience > 0) ImGui.TextColored(ExpBarBlue, $"Up to +{experience:N0} EXP");
        if (current.Result?.CollectionPoints is > 0 and var cp) ImGui.TextColored(PokemonYellow, $"+{cp:N0} CP");
        if (current.CurrencyLost > 0) ImGui.TextColored(PokemonOrange, $"Defeat fee · ¥{current.CurrencyLost:N0}");
        if (current.Result?.Party.Any(pokemon => pokemon.LearnedMoves.Count > 0) == true)
            ImGui.TextDisabled("Open Full view to see newly learned moves.");
        if (!string.IsNullOrWhiteSpace(current.Error)) ImGui.TextWrapped(current.Error);
        ImGui.BeginDisabled(busy);
        if (DrawAccentButton("Continue", new Vector2(-1, 32 * scale), CompanionAccent))
            Run(ReturnFromBattle, "Closing battle results...");
        ImGui.EndDisabled();
    }
}
