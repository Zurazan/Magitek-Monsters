using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using MagitekMonsters.Contracts;
using MagitekMonsters.Models;
using MagitekMonsters.Services;

namespace MagitekMonsters.Windows;

public sealed partial class MainWindow
{
    private enum PartyMenu { Browse, Actions, Swap }

    private static readonly Vector4 PartyFrame = new(.16f, .23f, .32f, 1);
    private static readonly Vector4 PartyBoard = new(.53f, .64f, .70f, 1);
    private static readonly Vector4 PartyRim = new(.30f, .40f, .49f, 1);
    private static readonly Vector4 PartyPaper = new(.98f, .96f, .87f, 1);
    private static readonly Vector4 PartySlotFill = new(.89f, .93f, .95f, 1);
    private static readonly Vector4 PartyGold = new(1f, .86f, .55f, 1);
    private static readonly Vector4 PartyMutedInk = new(.29f, .38f, .46f, 1);
    private static readonly Vector4 PartyStatusInk = new(.50f, .19f, .24f, 1);
    private PartyMenu partyMenu;

    private void DrawCompanionParty()
    {
        if (trainer is not { } current) return;
        var slots = new PokemonDto?[StorageLimits.PartyCapacity];
        foreach (var pokemon in current.Party)
            if (pokemon.PartySlot is >= 1 and <= StorageLimits.PartyCapacity)
                slots[pokemon.PartySlot.Value - 1] = pokemon;

        var lead = Math.Max(0, Array.FindIndex(slots, pokemon => pokemon is not null));
        var selected = current.Party.Find(pokemon => pokemon.Id == selectedPartyPokemon);
        if (selected is null)
        {
            selected = slots[lead];
            selectedPartyPokemon = selected?.Id;
            if (partyMenu is PartyMenu.Actions or PartyMenu.Swap) partyMenu = PartyMenu.Browse;
        }

        DrawPartyHeader("Pokémon Party", current.Party.Count);
        DrawPartyRoster(slots, lead, selected);

        selected = current.Party.Find(pokemon => pokemon.Id == selectedPartyPokemon);
        DrawPartyFooter(selected);
        DrawCollectionEditNotice();

        ImGui.Spacing();
        DrawPokemonCenter();
        var savedTeams = GetSavedTeams();
        DrawPartyShortcuts(savedTeams, current.Party.Count);
        DrawSavedTeamLibrary(savedTeams);
        DrawTeamAnalysis();
    }

    private static void DrawPartyHeader(string title, int partyCount)
    {
        var width = Math.Max(1, ImGui.GetContentRegionAvail().X);
        var scale = CompanionScale;
        var heading = ImGui.GetCursorScreenPos();
        var headerHeight = ImGui.GetTextLineHeight() + 18 * scale;
        ImGui.Dummy(new Vector2(width, headerHeight));
        var draw = ImGui.GetWindowDrawList();
        var end = heading + new Vector2(width, headerHeight);
        draw.AddRectFilled(heading, end, ImGui.GetColorU32(PartyFrame), 5 * scale, ImDrawFlags.RoundCornersTop);
        draw.AddLine(new Vector2(heading.X, end.Y - 1), end - new Vector2(0, 1), ImGui.GetColorU32(PartyGold));
        var count = $"{partyCount}/{StorageLimits.PartyCapacity}";
        var headingText = heading + new Vector2(12, 9) * scale;
        var countX = end.X - 12 * scale - ImGui.CalcTextSize(count).X;
        DrawPartyText(headingText, countX - headingText.X - 8 * scale, title, Vector4.One);
        draw.AddText(new Vector2(countX, headingText.Y), ImGui.GetColorU32(PartySlotFill), count);
    }

    private void DrawPartyRoster(PokemonDto?[] slots, int lead, PokemonDto? selected)
    {
        DrawPartyRosterBoard(slots.Length, lead, (index, min, size, isLead) =>
            DrawPartySlot(slots[index], index, min, size, isLead, selected),
            partyMenu == PartyMenu.Actions && selected is not null
                ? (top, width, height, buttonHeight) => DrawPartyActions(selected, top, width, height, buttonHeight, slots)
                : null, reserveActions: true);
    }

    private static void DrawPartyRosterBoard(int slotCount, int lead, Action<int, Vector2, Vector2, bool> drawSlot,
        Action<Vector2, float, float, float>? drawActions = null, bool reserveActions = false)
    {
        var scale = CompanionScale;
        var width = Math.Max(1, ImGui.GetContentRegionAvail().X);
        var board = ImGui.GetCursorScreenPos() - new Vector2(0, ImGui.GetStyle().ItemSpacing.Y);
        var narrow = width < 315 * scale;
        var padding = (width < 490 * scale ? 11 : 18) * scale;
        var gap = (width < 490 * scale ? 12 : 22) * scale;
        var inner = Math.Max(1, width - 2 * padding);
        var leadWidth = narrow ? inner : Math.Min(inner * .39f, 300 * scale);
        var lineupWidth = narrow ? inner : inner - leadWidth - gap;
        var rowGap = 6 * scale;
        var line = ImGui.GetTextLineHeight();
        var rowHeight = Math.Max(49 * scale, 3 * line + 8 * scale);
        var lineupHeight = (slotCount - 1) * rowHeight + (slotCount - 2) * rowGap;
        var leadHeight = (narrow ? 62 : 76) * scale + 4 * line + 21 * scale;
        var buttonHeight = Math.Max(24 * scale, ImGui.GetFrameHeight());
        var menuHeight = 4 * buttonHeight + 13 * scale;
        var menuOpen = drawActions is not null;
        var boardHeight = 2 * padding + (narrow
            ? leadHeight + rowGap + lineupHeight + (menuOpen ? rowGap + menuHeight : 0)
            : Math.Max(lineupHeight, leadHeight + (reserveActions ? rowGap + menuHeight : 0)));

        ImGui.SetCursorScreenPos(board);
        ImGui.Dummy(new Vector2(width, boardHeight));
        var after = ImGui.GetCursorScreenPos();
        DrawPartyBoard(board, new Vector2(width, boardHeight));
        var left = board + new Vector2(padding);
        var right = narrow ? left + new Vector2(0, leadHeight + rowGap) : left + new Vector2(leadWidth + gap, 0);
        drawSlot(lead, left, new Vector2(leadWidth, leadHeight), true);
        var row = 0;
        for (var index = 0; index < slotCount; index++)
        {
            if (index == lead) continue;
            drawSlot(index, right + new Vector2(0, row * (rowHeight + rowGap)), new Vector2(lineupWidth, rowHeight), false);
            row++;
        }

        if (drawActions is not null)
        {
            var menuTop = narrow ? right + new Vector2(0, lineupHeight + rowGap) : left + new Vector2(0, leadHeight + rowGap);
            drawActions(menuTop, leadWidth, menuHeight, buttonHeight);
        }
        ImGui.SetCursorScreenPos(after);
    }

    private static void DrawPartyBoard(Vector2 min, Vector2 size)
    {
        var draw = ImGui.GetWindowDrawList();
        var max = min + size;
        draw.AddRectFilled(min, max, ImGui.GetColorU32(PartyBoard));
        draw.AddQuadFilled(min, min + new Vector2(size.X * .55f, 0), min + new Vector2(size.X * .25f, size.Y),
            new Vector2(min.X, max.Y), ImGui.GetColorU32(new Vector4(.67f, .75f, .78f, 1)));
        draw.AddQuadFilled(min + new Vector2(size.X * .84f, 0), new Vector2(max.X, min.Y), max,
            min + new Vector2(size.X * .57f, size.Y), ImGui.GetColorU32(new Vector4(.45f, .59f, .67f, 1)));
        var step = Math.Max(1, 7 * CompanionScale);
        var stripe = ImGui.GetColorU32(new Vector4(.93f, .97f, 1, .10f));
        for (var y = min.Y + step; y < max.Y; y += step)
            draw.AddLine(new Vector2(min.X, y), new Vector2(max.X, y), stripe);
    }

    private void DrawPartySlot(PokemonDto? pokemon, int index, Vector2 min, Vector2 size, bool lead, PokemonDto? selected)
    {
        var highlighted = pokemon is not null && pokemon.Id == selectedPartyPokemon;
        var swapping = partyMenu == PartyMenu.Swap;
        var canTarget = !swapping || pokemon is not null && selected is not null && !highlighted
            && !PartyMovementLocked(selected) && !PartyMovementLocked(pokemon);
        var (moves, evolutions) = pokemon is null ? default : GetPokemonAlerts(pokemon.Id);
        var notice = moves > 0 ? "Move ready" : evolutions > 0 ? "Evolution ready" : "";
        if (!DrawPartySlotCard(pokemon, pokemon is null ? null : CompanionVital(pokemon), index, min, size, lead, highlighted, notice, canTarget)
            || pokemon is null) return;

        if (swapping && selected?.PartySlot is int from && pokemon.PartySlot is int to)
        {
            PlaceStoragePokemon(selected.Id, new StorageSlotPlacement(StorageLimits.PartyLocation, from, StorageLimits.PartyLocation, to, pokemon.Id));
            partyMenu = PartyMenu.Browse;
        }
        else
        {
            selectedPartyPokemon = pokemon.Id;
            partyMenu = PartyMenu.Actions;
        }
    }

    private bool DrawPartySlotCard(PokemonDto? pokemon, LeagueVitalDto? vital, int index, Vector2 min, Vector2 size,
        bool lead, bool highlighted, string notice, bool canTarget = true)
    {
        var scale = CompanionScale;
        var draw = ImGui.GetWindowDrawList();
        var max = min + size;
        var line = ImGui.GetTextLineHeight();
        if (pokemon is null)
        {
            draw.AddRectFilled(min, max, ImGui.GetColorU32(PartyBoard), 4 * scale);
            draw.AddRect(min, max, ImGui.GetColorU32(PartyRim), 4 * scale);
            DrawPartyText(min + new Vector2(8 * scale, (size.Y - line) / 2), size.X - 16 * scale,
                $"Empty slot {index + 1}", CommandInk);
            return false;
        }

        ImGui.SetCursorScreenPos(min);
        ImGui.BeginDisabled(!canTarget);
        var clicked = ImGui.Button($"##PartySlot{index + 1}", size);
        ImGui.EndDisabled();
        var hovered = ImGui.IsItemHovered();
        var focused = ImGui.IsItemFocused();
        var fainted = vital?.Hp == 0;
        var fill = highlighted ? new Vector4(1, .95f, .82f, 1) : lead ? PartyPaper : PartySlotFill;
        if (fainted && !highlighted) fill = Vector4.Lerp(fill, PartyBoard, .28f);
        if (hovered) fill = Vector4.Lerp(fill, Vector4.One, .32f);
        draw.AddRectFilled(min + new Vector2(0, 2 * scale), max + new Vector2(0, 2 * scale), ImGui.GetColorU32(PartyRim), 4 * scale);
        draw.AddRectFilled(min, max, ImGui.GetColorU32(fill), 4 * scale);
        draw.AddRect(min, max, ImGui.GetColorU32(highlighted ? PartyGold : PartyRim), 4 * scale, ImDrawFlags.None, (highlighted ? 2 : 1) * scale);
        if (focused && !highlighted)
            draw.AddRect(min + new Vector2(2 * scale), max - new Vector2(2 * scale), ImGui.GetColorU32(CommandInk), 3 * scale);
        if (highlighted)
        {
            var tip = new Vector2(min.X - 2 * scale, (min.Y + max.Y) / 2);
            draw.AddTriangleFilled(tip + new Vector2(-6, -5) * scale, tip, tip + new Vector2(-6, 5) * scale, ImGui.GetColorU32(PartyFrame));
        }

        DrawPartySlotContent(pokemon, vital, min, size, lead, hovered, notice);
        return clicked;
    }

    private void DrawPartySlotContent(PokemonDto pokemon, LeagueVitalDto? vital, Vector2 min, Vector2 size, bool lead, bool hovered,
        string notice)
    {
        var scale = CompanionScale;
        var line = ImGui.GetTextLineHeight();
        var padding = (lead ? 9 : 6) * scale;
        var art = lead ? new Vector2(size.X - 2 * padding, size.Y - 4 * line - 21 * scale)
            : new Vector2(Math.Min(size.X * .25f, 42 * scale), Math.Min(size.Y - 2 * padding, 39 * scale));
        var artMin = min + new Vector2(padding, lead ? padding + line + 3 * scale : (size.Y - art.Y) / 2);
        var draw = ImGui.GetWindowDrawList();
        if (lead) DrawPartyText(min + new Vector2(padding), size.X - 2 * padding, "Lead Pokémon", PartyMutedInk);
        draw.AddRectFilled(artMin, artMin + art, ImGui.GetColorU32(new Vector4(.76f, .83f, .87f, 1)), 3 * scale);
        var sprite = lead ? new Vector2(Math.Min(88 * scale, art.X), art.Y - 8 * scale) : art;
        var spriteMin = artMin + (art - sprite) / 2;
        if (vital?.Hp == 0)
        {
            if (GetFrontSprite(pokemon.Appearance, pokemon.Shiny, pokemon.Gender) is { } fainted)
                DrawFittedSpriteAt(fainted.Texture, fainted.Region, spriteMin, sprite, ImGui.GetColorU32(Vector4.One with { W = .56f }));
        }
        else DrawPokemonImageAt(pokemon.Appearance, pokemon.Shiny, spriteMin, sprite, pokemon.Gender);

        var itemSize = (lead ? 20 : 15) * scale;
        if (pokemon.HeldItem.Length > 0 && !DrawItemImageAt(pokemon.HeldItem, artMin + art - new Vector2(itemSize), new Vector2(itemSize)))
            DrawHeldMark(pokemon.HeldItem, artMin, art);

        var content = lead ? new Vector2(artMin.X, artMin.Y + art.Y + 3 * scale)
            : min + new Vector2(art.X + 2 * padding, (size.Y - 3 * line) / 2);
        var textWidth = Math.Max(1, min.X + size.X - padding - content.X);
        var level = $"Lv. {pokemon.Level}";
        var levelWidth = ImGui.CalcTextSize(level).X;
        var levelX = content.X + textWidth - levelWidth;
        var gender = PokemonGenderMark(pokemon.Gender);
        var genderSize = Math.Min(line, 14 * scale);
        var name = PartyPokemonName(pokemon);
        var nameWidth = Math.Max(1, levelX - content.X - 5 * scale - (gender is null ? 0 : genderSize + 2 * scale));
        DrawPartyText(content, nameWidth, name, CommandInk);
        if (gender is { } mark)
            DrawPokemonGenderMark(mark, content + new Vector2(Math.Min(nameWidth, ImGui.CalcTextSize(name).X) + 2 * scale, (line - genderSize) / 2), genderSize);
        DrawPartyText(new Vector2(levelX, content.Y), levelWidth, level, PartyMutedInk);

        DrawPartyHealth(content + new Vector2(0, line), textWidth, vital);
        var condition = vital is null ? "" : PartyHealthStatus(vital);
        var detail = condition.Length > 0 && notice.Length > 0 ? $"{condition} / {notice}" : condition + notice;
        if (detail.Length > 0)
            DrawPartyText(content + new Vector2(0, 2 * line), textWidth, detail, condition.Length > 0 ? PartyStatusInk : new Vector4(.42f, .30f, .10f, 1));
        if (hovered)
        {
            if (pokemon.HeldItem.Length > 0 && ImGui.IsMouseHoveringRect(artMin + art - new Vector2(itemSize), artMin + art))
                ImGui.SetTooltip(CatalogItem(pokemon.HeldItem)?.Name ?? pokemon.HeldItem);
            else if (ImGui.CalcTextSize(name).X > nameWidth) ImGui.SetTooltip(name);
            else if (detail.Length > 0 && ImGui.CalcTextSize(detail).X > textWidth) ImGui.SetTooltip(detail);
        }
    }

    private static void DrawPartyHealth(Vector2 origin, float width, LeagueVitalDto? vital)
    {
        if (vital is null)
        {
            DrawPartyText(origin, width, "HP unavailable", PartyMutedInk);
            return;
        }

        var scale = CompanionScale;
        const string label = "HP";
        var value = $"{vital.Hp}/{vital.MaxHp}";
        var start = ImGui.CalcTextSize(label).X + 5 * scale;
        var valueWidth = ImGui.CalcTextSize(value).X;
        if (width < start + valueWidth + 18 * scale)
        {
            DrawPartyText(origin, width, $"HP {value}", CommandInk);
            return;
        }

        var draw = ImGui.GetWindowDrawList();
        DrawPartyText(origin, start, label, PartyMutedInk);
        DrawPartyText(origin + new Vector2(width - valueWidth, 0), valueWidth, value, CommandInk);
        var barWidth = width - start - valueWidth - 5 * scale;
        var height = 5 * scale;
        var min = origin + new Vector2(start, (ImGui.GetTextLineHeight() - height) / 2);
        var ratio = Math.Clamp(vital.Hp / (float)Math.Max(1, vital.MaxHp), 0, 1);
        var color = ratio > .5f ? new Vector4(.20f, .52f, .38f, 1)
            : ratio > .2f ? new Vector4(.74f, .46f, .14f, 1) : new Vector4(.69f, .25f, .28f, 1);
        draw.AddRectFilled(min, min + new Vector2(barWidth, height), ImGui.GetColorU32(PartyRim with { W = .34f }), 2 * scale);
        if (ratio > 0)
            draw.AddRectFilled(min, min + new Vector2(barWidth * ratio, height), ImGui.GetColorU32(color), 2 * scale);
    }

    private void DrawPartyActions(PokemonDto pokemon, Vector2 origin, float width, float height, float buttonHeight, PokemonDto?[] slots)
    {
        var scale = CompanionScale;
        var draw = ImGui.GetWindowDrawList();
        draw.AddRectFilled(origin, origin + new Vector2(width, height), ImGui.GetColorU32(PartyPaper), 4 * scale);
        draw.AddRect(origin, origin + new Vector2(width, height), ImGui.GetColorU32(PartyFrame), 4 * scale);
        ImGui.PushStyleVar(ImGuiStyleVar.ButtonTextAlign, new Vector2(0, .5f));
        var size = new Vector2(Math.Max(1, width - 10 * scale), buttonHeight);
        if (Action("Summary", 0))
            OpenPokemonSummary(pokemon.Id);
        if (Action("Moves", 1))
            OpenPokemonSummary(pokemon.Id, PokemonSummaryPanel.Moves);

        var locked = PartyMovementLocked(pokemon);
        ImGui.BeginDisabled(locked || !slots.Any(other => other is not null && other.Id != pokemon.Id && !PartyMovementLocked(other)));
        if (Action("Swap", 2)) partyMenu = PartyMenu.Swap;
        ImGui.EndDisabled();

        ImGui.BeginDisabled(locked || trainer!.Party.Count <= 1);
        if (Action("Send to PC", 3))
        {
            partyMenu = PartyMenu.Browse;
            Run(() => MovePokemon(pokemon.Id, "storage"), $"Storing {PartyPokemonName(pokemon)}...");
        }
        ImGui.EndDisabled();
        ImGui.PopStyleVar();

        bool Action(string label, int row)
        {
            ImGui.SetCursorScreenPos(origin + new Vector2(5 * scale, 5 * scale + row * (buttonHeight + scale)));
            return CommandButton(label, size, row == 1 && GetPokemonAlerts(pokemon.Id).Moves > 0 ? PartyGold : PartyPaper);
        }
    }

    private bool PartyMovementLocked(PokemonDto pokemon) =>
        CollectionLocked || pendingStorageBatch is not null || pokemon.TradeLockId is not null || pokemon.FusionHostId.Length > 0;

    private void DrawPartyShortcuts(IReadOnlyList<SavedTeamView> savedTeams, int count)
    {
        var right = ImGui.GetCursorScreenPos().X + ImGui.GetContentRegionAvail().X;
        if (DrawAccentButton("PC Storage", Vector2.Zero, CompanionAccent)) mainSection = 2;
        SameLineIfFits($"Saved teams ({savedTeams.Count})", right);
        DrawSavedTeamButton(savedTeams);
        SameLineIfFits("Team analysis", right);
        ImGui.BeginDisabled(count == 0);
        if (DrawAccentButton("Team analysis", Vector2.Zero, CompanionAccent)) OpenTeamAnalysis();
        ImGui.EndDisabled();
        if (InventoryCount("expshare") > 0) ImGui.TextDisabled("EXP Share: double battle EXP");
    }

    private void DrawPartyFooter(PokemonDto? selected)
    {
        var prompt = partyMenu switch
        {
            PartyMenu.Actions when selected is not null => $"What will you do with {PartyPokemonName(selected)}?",
            PartyMenu.Swap when selected is not null => $"Swap {PartyPokemonName(selected)} with whom?",
            _ => selected is null ? "Add Pokémon from PC Storage." : "Choose a Pokémon."
        };
        var back = partyMenu is PartyMenu.Actions or PartyMenu.Swap ? "Cancel" : "Back";
        var scale = CompanionScale;
        var width = Math.Max(1, ImGui.GetContentRegionAvail().X);
        var origin = ImGui.GetCursorScreenPos() - new Vector2(0, ImGui.GetStyle().ItemSpacing.Y);
        var pad = 7 * scale;
        var buttonHeight = Math.Max(34 * scale, ImGui.GetFrameHeight());
        var backWidth = PartyButtonWidth(back) + 10 * scale;
        var stacked = width - backWidth - 3 * pad < 140 * scale;
        var panelWidth = Math.Max(1, width - 2 * pad - (stacked ? 0 : backWidth + pad));
        var textWidth = Math.Max(1, panelWidth - 2 * pad);
        var textHeight = ImGui.CalcTextSize(prompt, false, textWidth).Y;
        var panelHeight = Math.Max(buttonHeight, textHeight + 2 * pad);
        var bottom = origin + new Vector2(width, panelHeight + 2 * pad + (stacked ? buttonHeight + pad : 0));
        ImGui.SetCursorScreenPos(origin);
        ImGui.Dummy(bottom - origin);
        var after = ImGui.GetCursorScreenPos();

        var draw = ImGui.GetWindowDrawList();
        draw.AddRectFilled(origin, bottom, ImGui.GetColorU32(PartyFrame), 5 * scale, ImDrawFlags.RoundCornersBottom);
        draw.AddLine(origin, new Vector2(bottom.X, origin.Y), ImGui.GetColorU32(PartyGold));
        var panel = origin + new Vector2(pad);
        draw.AddRectFilled(panel, panel + new Vector2(panelWidth, panelHeight), ImGui.GetColorU32(PartyPaper), 4 * scale);
        draw.AddText(ImGui.GetFont(), ImGui.GetFontSize(), panel + new Vector2(pad, (panelHeight - textHeight) / 2),
            ImGui.GetColorU32(CommandInk), prompt, textWidth);

        var x = Math.Max(panel.X, bottom.X - pad - backWidth);
        var y = stacked ? panel.Y + panelHeight + pad : panel.Y + (panelHeight - buttonHeight) / 2;
        ImGui.SetCursorScreenPos(new Vector2(x, y));
        if (CommandButton(back, new Vector2(backWidth, buttonHeight), PartySlotFill))
        {
            if (partyMenu == PartyMenu.Browse) mainSection = 0;
            partyMenu = PartyMenu.Browse;
        }
        ImGui.SetCursorScreenPos(after);
    }

    private static void DrawPartyText(Vector2 origin, float width, string text, Vector4 color)
    {
        if (width <= 0) return;
        var draw = ImGui.GetWindowDrawList();
        draw.PushClipRect(origin, origin + new Vector2(width, ImGui.GetTextLineHeight()), true);
        draw.AddText(origin, ImGui.GetColorU32(color), text);
        draw.PopClipRect();
    }

    private static string PartyHealthStatus(LeagueVitalDto vital) => vital.Hp == 0 ? "Fainted" : vital.Status.ToLowerInvariant() switch
    {
        "psn" or "tox" => "Poisoned",
        "brn" => "Burned",
        "par" => "Paralyzed",
        "slp" => "Asleep",
        "frz" => "Frozen",
        _ => vital.Status
    };

    private static string PartyPokemonName(PokemonDto pokemon) =>
        $"{(pokemon.Shiny ? "★ " : "")}{(pokemon.Nickname.Length == 0 ? pokemon.DisplaySpecies : pokemon.Nickname)}{(pokemon.Favorite ? " [FAV]" : "")}";

    private static float PartyButtonWidth(string label) => ImGui.CalcTextSize(label, true).X + 2 * ImGui.GetStyle().FramePadding.X;
}
