using System;
using System.Linq;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using MagitekMonsters.Models;
using MagitekMonsters.Services;

namespace MagitekMonsters.Windows;

public sealed partial class MainWindow
{
    private const int LeagueMedicineLimit = 3;
    private string leagueTargetId = string.Empty;
    private string leagueItemId = "potion";
    private string leagueMoveId = string.Empty;
    private string leaguePocket = "Healing";
    private int leagueItemPage;

    private static void DrawLeagueMedicineAllowance(LeagueRunDto run)
    {
        var scale = CompanionScale;
        var line = ImGui.GetTextLineHeight();
        var width = ImGui.GetContentRegionAvail().X;
        var start = ImGui.GetCursorScreenPos();
        var uses = Math.Clamp(LeagueMedicineLimit - run.CheckpointActions, 0, LeagueMedicineLimit);
        var title = uses > 0 ? "Use medicine before the next fight" : "Checkpoint item limit reached";
        const string note = "Item uses from the last fight count here.";
        var allowance = $"{uses} of {LeagueMedicineLimit} uses left";
        var countWidth = ImGui.CalcTextSize(allowance).X;
        var inset = 9 * scale;
        var icon = 26 * scale;
        var left = start.X + inset + icon + 6 * scale;
        var right = start.X + width - inset;
        var inline = right - left >= countWidth + 12 * scale + Math.Max(ImGui.CalcTextSize(title).X, ImGui.CalcTextSize(note).X);
        var height = 2 * inset + 2 * line + 2 * scale + (inline ? 0 : line + 10 * scale);
        var color = uses > 0 ? PokemonYellow : PokemonOrange;
        var draw = ImGui.GetWindowDrawList();
        var end = start + new Vector2(width, height);
        draw.AddRectFilled(start, end, ImGui.GetColorU32(Vector4.Lerp(CompanionSurface, color, .13f)), 4 * scale);
        draw.AddRect(start, end, ImGui.GetColorU32(color with { W = .45f }), 4 * scale);
        draw.AddRectFilled(start, new(start.X + 3 * scale, end.Y), ImGui.GetColorU32(color), 3 * scale);
        EmeraldUi.Draw("item/hyperpotion", start + new Vector2(inset, inset), new(icon));
        var textWidth = right - left - (inline ? countWidth + 12 * scale : 0);
        if (ImGui.CalcTextSize(title).X > textWidth) title = uses > 0 ? "Use medicine here" : "Item limit reached";
        RaidText(new(left, start.Y + inset), textWidth, title, color);
        RaidText(new(left, start.Y + inset + line + 2 * scale), textWidth, note, CompanionMuted);
        var count = new Vector2(inline ? right - countWidth : left, start.Y + inset + (inline ? 0 : 2 * line + 5 * scale));
        RaidText(count, Math.Min(countWidth, right - count.X), allowance, color);
        var pip = Math.Min(18 * scale, (Math.Min(countWidth, right - count.X) - 8 * scale) / LeagueMedicineLimit);
        for (var index = 0; index < LeagueMedicineLimit && pip > 0; index++)
        {
            var pos = count + new Vector2(index * (pip + 4 * scale), line + 4 * scale);
            draw.AddRectFilled(pos, pos + new Vector2(pip, 3 * scale),
                ImGui.GetColorU32(index < uses ? color : CompanionPanelBorder), scale);
        }
        ImGui.Dummy(new(width, height));
    }

    private void DrawLeagueCheckpointBag(LeagueRunDto run)
    {
        var wide = ImGui.GetContentRegionAvail().X >= 510 * CompanionScale;
        var owned = GetBattleMedicine();
        if (GetBattlePocket(leaguePocket).Count == 0 && owned.Count > 0) leaguePocket = BattleBag.Pocket(owned[0]);
        if (wide)
        {
            if (!ImGui.BeginTable("LeagueCheckpointRecovery", 2, ImGuiTableFlags.SizingStretchSame | ImGuiTableFlags.NoPadOuterX)) return;
            ImGui.TableNextColumn();
            DrawLeagueCheckpointParty(run, LeagueMedicineInPocket());
            ImGui.TableNextColumn();
            DrawLeagueCheckpointItems(run, pageSize: 4);
            ImGui.EndTable();
        }
        else
        {
            DrawLeagueCheckpointItems(run, pageSize: 3);
            ImGui.Separator();
            DrawLeagueCheckpointParty(run, LeagueMedicineInPocket());
        }
    }

    private ShopItemDto? LeagueMedicineInPocket()
    {
        var items = GetBattlePocket(leaguePocket);
        var selected = items.FirstOrDefault(item => item.Id == leagueItemId) ?? items.FirstOrDefault();
        if (leagueItemId != selected?.Id)
        {
            leagueItemId = selected?.Id ?? string.Empty;
            leagueMoveId = string.Empty;
            leagueItemPage = 0;
        }
        return selected;
    }

    private void DrawLeagueCheckpointParty(LeagueRunDto run, ShopItemDto? item)
    {
        ImGui.TextColored(CompanionAccent, "Your party");
        SelectLeagueMedicineTarget(run, item);
        var scale = CompanionScale;
        var line = ImGui.GetTextLineHeight();
        var height = Math.Max(40 * scale, 2 * line + 10 * scale);
        foreach (var pokemon in run.Vitals)
        {
            var hp = BattleBag.Health(pokemon);
            var reason = item is null ? "" : BattleBag.Reason(item, pokemon);
            var eligible = !busy && item is not null && reason.Length == 0 && run.CheckpointActions < LeagueMedicineLimit;
            if (DrawPveCardSurface("LeagueTarget##" + pokemon.PokemonId, height, item is not null && leagueTargetId == pokemon.PokemonId,
                out var min, out var max, out _, eligible))
            {
                leagueTargetId = pokemon.PokemonId;
                leagueMoveId = string.Empty;
            }
            if (!ImGui.IsItemVisible()) continue;
            var icon = 29 * scale;
            var gender = trainer?.Party.FirstOrDefault(member => member.Id == pokemon.PokemonId)?.Gender;
            DrawPokemonIconAt(pokemon.Species, pokemon.Shiny, min + new Vector2(6 * scale, (height - icon) / 2), new(icon), gender, hp.Fainted);
            var left = min.X + icon + 12 * scale;
            var right = max.X - 7 * scale;
            var top = min.Y + 4 * scale;
            var numbers = hp.Fainted ? "Fainted" : $"{hp.Hp}/{hp.MaxHp}";
            var numbersWidth = ImGui.CalcTextSize(numbers).X;
            var end = right - numbersWidth - 5 * scale;
            RaidText(new(left, top), end - left, pokemon.Name, Vector4.One);
            RaidText(new(right - numbersWidth, top), numbersWidth, numbers, hp.Fainted ? PokemonOrange : CompanionMuted);
            var bar = new Vector2(left, max.Y - 9 * scale);
            if (!hp.Fainted && hp.Status.Length > 0)
            {
                var badgeWidth = 28 * scale;
                if (!DrawAilment(hp.Status, new(right - badgeWidth, top + line), badgeWidth))
                    RaidText(new(right - badgeWidth, top + line), badgeWidth, hp.Status.ToUpperInvariant(), PokemonYellow);
                end = Math.Min(end, right - badgeWidth - 5 * scale);
            }
            var draw = ImGui.GetWindowDrawList();
            var length = Math.Max(0, end - left);
            draw.AddRectFilled(bar, bar + new Vector2(length, 4 * scale), ImGui.GetColorU32(CompanionPanelBorder), scale);
            if (hp.Ratio > 0) draw.AddRectFilled(bar, bar + new Vector2(length * hp.Ratio, 4 * scale),
                ImGui.GetColorU32(hp.Ratio <= .2f ? PokemonRed : hp.Ratio <= .5f ? PokemonYellow : PokemonGreen), scale);
            if (ImGui.IsItemHovered())
            {
                var status = hp.Status.Equals("tox", StringComparison.OrdinalIgnoreCase) ? "Badly poisoned" : PartyHealthStatus(pokemon);
                var moves = string.Join("\n", pokemon.Moves.Select(move => $"{move.Name} / {move.Pp}/{move.MaxPp} PP"));
                ImGui.SetTooltip($"{pokemon.Name} · {numbers}{(status.Length == 0 || hp.Fainted ? "" : " / " + status)}\n{moves}{(reason.Length == 0 ? "" : "\n" + reason)}");
            }
        }
    }

    private void DrawLeagueCheckpointItems(LeagueRunDto run, int pageSize)
    {
        var scale = CompanionScale;
        ImGui.TextColored(CompanionAccent, "Checkpoint Bag");
        var hasHealing = GetBattlePocket("Healing").Count > 0;
        var hasPp = GetBattlePocket("PP").Count > 0;
        if (!hasHealing && !hasPp)
        {
            ImGui.TextWrapped("No battle medicine in your Bag.");
            return;
        }
        ImGui.BeginDisabled(!hasHealing);
        if (DrawAccentButton("Healing##LeaguePocket", Vector2.Zero, leaguePocket == "Healing" ? CompanionAccent : CompanionMuted))
        { leaguePocket = "Healing"; leagueItemPage = 0; }
        ImGui.EndDisabled();
        ImGui.SameLine();
        ImGui.BeginDisabled(!hasPp);
        if (DrawAccentButton("PP##LeaguePocket", Vector2.Zero, leaguePocket == "PP" ? CompanionAccent : CompanionMuted))
        { leaguePocket = "PP"; leagueItemPage = 0; }
        ImGui.EndDisabled();
        var items = GetBattlePocket(leaguePocket);
        LeagueMedicineInPocket();
        ImGui.PushID("LeagueMedicinePager");
        DrawBattleTrayPager(items.Count, pageSize, ref leagueItemPage);
        ImGui.PopID();
        var itemHeight = Math.Max(42 * scale, 2 * ImGui.GetTextLineHeight() + 10 * scale);
        var start = leagueItemPage * pageSize;
        var width = ImGui.GetContentRegionAvail().X;
        for (var index = start; index < Math.Min(items.Count, start + pageSize); index++)
        {
            var item = items[index];
            var quantity = $"×{InventoryCount(item.Id):N0}";
            var summary = BattleBag.Summary(item);
            if (DrawBattleTrayCard("league-item-" + item.Id, item.Name, $"{quantity} / {summary}", width, itemHeight,
                item.Id == leagueItemId, "", out var hovered, item.Id))
            {
                leagueItemId = item.Id;
                leagueMoveId = string.Empty;
            }
            if (hovered) ImGui.SetTooltip($"{item.Name} {quantity}\n{summary}\n{item.Description}");
        }
        var selected = LeagueMedicineInPocket();
        var target = SelectLeagueMedicineTarget(run, selected);
        if (target is not null && selected?.BattleEffect == "pp-restore") DrawLeagueMedicineMoves(target);
        ImGui.Separator();
        DrawLeagueMedicineAction(run, selected, target);
    }

    private LeagueVitalDto? SelectLeagueMedicineTarget(LeagueRunDto run, ShopItemDto? item)
    {
        var target = run.Vitals.FirstOrDefault(pokemon => pokemon.PokemonId == leagueTargetId);
        if (target is null || item is not null && BattleBag.Reason(item, target).Length > 0)
            target = run.Vitals.FirstOrDefault(pokemon => item is null || BattleBag.Reason(item, pokemon).Length == 0);
        leagueTargetId = target?.PokemonId ?? string.Empty;
        if (item?.BattleEffect == "pp-restore" && target is not null)
        {
            var move = target.Moves.FirstOrDefault(move => move.Id == leagueMoveId && move.Pp < move.MaxPp)
                ?? target.Moves.FirstOrDefault(move => move.Pp < move.MaxPp);
            leagueMoveId = move?.Id ?? string.Empty;
        }
        else leagueMoveId = string.Empty;
        return target;
    }

    private void DrawLeagueMedicineMoves(LeagueVitalDto target)
    {
        ImGui.Spacing();
        ImGui.SetNextItemWidth(-1);
        var selected = target.Moves.FirstOrDefault(move => move.Id == leagueMoveId);
        if (!ImGui.BeginCombo("##LeagueMedicineMove", selected is null ? "No move needs PP" : $"{selected.Name} / PP {selected.Pp}/{selected.MaxPp}")) return;
        foreach (var move in target.Moves)
        {
            ImGui.BeginDisabled(move.Pp >= move.MaxPp);
            if (ImGui.Selectable($"{move.Name} / PP {move.Pp}/{move.MaxPp}##{move.Id}", move.Id == leagueMoveId)) leagueMoveId = move.Id;
            ImGui.EndDisabled();
        }
        ImGui.EndCombo();
    }

    private void DrawLeagueMedicineAction(LeagueRunDto run, ShopItemDto? item, LeagueVitalDto? target)
    {
        var scale = CompanionScale;
        var buttonHeight = Math.Max(30 * scale, ImGui.GetFrameHeight());
        var spent = run.CheckpointActions >= LeagueMedicineLimit;
        var preview = spent ? "No item uses left." : item is null ? "No medicine owned." : target is null ? "No party member needs this item." : BattleBag.Preview(item, target, leagueMoveId);
        var enabled = !busy && !spent && item is not null && target is not null && BattleBag.Reason(item, target).Length == 0
            && (item.BattleEffect != "pp-restore" || target.Moves.Any(move => move.Id == leagueMoveId && move.Pp < move.MaxPp));
        var width = ImGui.GetContentRegionAvail().X;
        if (item is not null)
            DrawClippedText(target is null ? item.Name : $"{item.Name} → {target.Name}", width, Vector4.One);
        DrawClippedText(preview, width, enabled ? PokemonGreen : CompanionMuted);
        ImGui.BeginDisabled(!enabled);
        if (DrawAccentButton((spent ? "No uses left" : $"Use {item?.Name ?? "medicine"}") + "##LeagueUseMedicine", new(-1, buttonHeight), PokemonYellow))
            Run(() => HealLeague(item!.BattleEffect == "pp-restore"), "Using checkpoint medicine...");
        ImGui.EndDisabled();
    }
}
