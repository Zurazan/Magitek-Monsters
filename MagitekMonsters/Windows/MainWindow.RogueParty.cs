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
    private static readonly (string Label, string Id)[] RogueBagPockets = BagInventory.Pockets
        .Where(pocket => pocket.Id is "" or "ball" or "healing" or "evolution" or "held").ToArray();
    private List<BagEntry>? rogueBagItems;
    private Dictionary<string, int>? rogueBagSource;
    private List<ShopItemDto>? rogueBagCatalog;
    private string? rogueMemberId, roguePartyItem;
    private int rogueBagPocket, rogueBagPage;
    private string rogueBagSearch = "";

    private void ResetRoguePartyMenu()
    {
        rogueMemberId = roguePartyItem = null;
        rogueBagPocket = rogueBagPage = 0;
        rogueBagSearch = "";
        rogueBagSource = null;
        rogueBagCatalog = null;
        rogueBagItems = null;
    }

    private RogueMemberDto? SelectedRogueMember(RogueRunDto run)
    {
        var member = run.Party.Find(entry => entry.Pokemon.Id == rogueMemberId) ?? run.Party.FirstOrDefault();
        rogueMemberId = member?.Pokemon.Id;
        return member;
    }

    private void DrawRoguePartyPopup(RogueRunDto run)
    {
        if (!BeginConfirmationModal("Rogue party and Bag", 880)) return;
        var tabWidth = Math.Max(1, (ImGui.GetContentRegionAvail().X - ImGui.GetStyle().ItemSpacing.X) / 2);
        if (DrawCompanionSegment("Pokémon", !rogueBagOpen, tabWidth)) rogueBagOpen = false;
        ImGui.SameLine();
        if (DrawCompanionSegment("Bag", rogueBagOpen, tabWidth)) rogueBagOpen = true;

        var scale = CompanionScale;
        var viewportHeight = ImGui.GetWindowViewport().WorkSize.Y;
        var height = Math.Clamp(viewportHeight * .9f - 136 * scale, 1, 520 * scale);
        if (ImGui.BeginChild(rogueBagOpen ? "RogueBagBody" : "RoguePartyBody", new Vector2(0, height), false))
        {
            if (rogueBagOpen) DrawRoguePack(run);
            else DrawRoguePartyPage(run);
        }
        ImGui.EndChild();

        DrawConfirmationActions(null, CompanionAccent, cancelLabel: "Close", onCancel: () => rogueLessonMember = "");
        EndConfirmationModal();
    }

    private void DrawRoguePartyPage(RogueRunDto run)
    {
        var layout = CompanionLayout.Selection(ImGui.GetContentRegionAvail().X, ImGui.GetContentRegionAvail().Y, CompanionScale);
        if (layout.SideBySide)
        {
            if (ImGui.BeginChild("RoguePartyRoster", new(layout.ListWidth, layout.Height), false))
                DrawRoguePartyRoster(run);
            ImGui.EndChild();
            ImGui.SameLine(0, 12 * CompanionScale);
            if (ImGui.BeginChild("RoguePartyDetails", new(layout.DetailWidth, layout.Height), false))
                DrawRoguePartyDetails(run);
            ImGui.EndChild();
        }
        else
        {
            DrawRoguePartyRoster(run);
            DrawRoguePartyDetails(run);
        }
    }

    private void DrawRoguePartyRoster(RogueRunDto run)
    {
        SelectedRogueMember(run);
        DrawPartyHeader("Pokémon Party", run.Party.Count);
        DrawPartyRosterBoard(StorageLimits.PartyCapacity, 0, (index, min, size, lead) =>
        {
            var member = index < run.Party.Count ? run.Party[index] : null;
            var pokemon = member?.Pokemon;
            var notice = member?.BuildOptions.Exists(choice => choice.Action == "learn") == true ? "Move ready"
                : member?.BuildOptions.Exists(choice => choice.Action == "evolve") == true ? "Evolution ready" : "";
            if (DrawPartySlotCard(pokemon, member?.Vitals, index, min, size, lead, pokemon is not null && pokemon.Id == rogueMemberId, notice))
                rogueMemberId = pokemon!.Id;
        });
    }

    private void DrawRoguePartyDetails(RogueRunDto run)
    {
        if (SelectedRogueMember(run) is not { } member) return;
        var pokemon = member.Pokemon;
        var scale = CompanionScale;
        DrawCompanionPanel("RoguePokemon", new Vector2(11, 8) * scale, () =>
        {
            ImGui.TextColored(CompanionAccent, PartyPokemonName(pokemon));
            ImGui.TextWrapped($"Lv. {pokemon.Level} · HP {member.Vitals.Hp}/{member.Vitals.MaxHp}{HealthStatus(member.Vitals)}");
            ImGui.BeginDisabled(member.Vitals.Hp <= 0 || run.Party[0] == member);
            if (DrawAccentButton("Make lead", new Vector2(-1, 32 * scale), CompanionAccent)) RunRogue("lead", target: pokemon.Id);
            ImGui.EndDisabled();
            if (pokemon.HeldItem.Length > 0)
            {
                ImGui.TextWrapped("Held item · " + pokemon.HeldItem);
                if (DrawAccentButton("Remove held item", new Vector2(-1, 32 * scale), CompanionMuted))
                    RunRogue("equip", target: pokemon.Id);
            }
            else ImGui.TextDisabled("No held item");
            ImGui.Separator();
            ImGui.TextColored(CompanionAccent, "Moves");
            foreach (var move in member.Vitals.Moves) ImGui.TextWrapped($"{move.Name} · PP {move.Pp}/{move.MaxPp}");
            foreach (var choice in member.BuildOptions)
            {
                ImGui.PushID(choice.Value);
                var clicked = DrawRogueCard(choice.Label, choice.Detail, null, false, -1);
                ImGui.PopID();
                if (!clicked) continue;
                if (choice.Action == "learn" && pokemon.Moves.Count == 4)
                {
                    rogueLessonMove = choice.Value ?? "";
                    rogueLessonMember = pokemon.Id;
                }
                else RunRogue(choice.Action, choice.Value, pokemon.Id);
            }
            if (rogueLessonMember != pokemon.Id) return;
            ImGui.TextWrapped($"Replace a move with {rogueLessonMove}.");
            foreach (var move in pokemon.Moves)
            {
                if (!DrawAccentButton(move, new Vector2(-1, 32 * scale), CompanionAccent)) continue;
                RunRogue("learn", rogueLessonMove + "/" + move, pokemon.Id);
                rogueLessonMember = "";
            }
            if (DrawAccentButton("Cancel replacement", Vector2.Zero, CompanionMuted)) rogueLessonMember = "";
        });
    }

    private List<BagEntry> GetRogueBag(RogueRunDto run)
    {
        if (rogueBagItems is not null && ReferenceEquals(rogueBagSource, run.Bag) && ReferenceEquals(rogueBagCatalog, itemCatalog))
            return rogueBagItems;
        rogueBagSource = run.Bag;
        rogueBagCatalog = itemCatalog;
        var items = rogueBagItems ??= [];
        items.Clear();
        foreach (var (id, count) in run.Bag)
        {
            if (count <= 0) continue;
            var catalog = CatalogItem(id);
            var extra = RogueItems.RunExclusive(id);
            var (name, description) = RogueItemText(id);
            items.Add(new(new ShopItemDto
            {
                Id = id, Name = name, Description = description,
                Category = extra?.Category ?? catalog?.Category ?? "other", CanBeHeld = catalog?.CanBeHeld == true
            }, count, catalog is not null || extra is not null));
        }
        items.Sort((left, right) => StringComparer.OrdinalIgnoreCase.Compare(left.Item.Name, right.Item.Name));
        return items;
    }

    private void DrawRoguePack(RogueRunDto run)
    {
        var owned = GetRogueBag(run);
        DrawSectionHeader("Bag", $"{owned.Count:N0} item types / {owned.Sum(entry => (long)entry.Quantity):N0} items owned");
        DrawBagFilters(owned, RogueBagPockets, ref rogueBagPocket, ref rogueBagPage, ref rogueBagSearch);
        var entries = BagInventory.Filter(owned, RogueBagPockets[rogueBagPocket].Id, rogueBagSearch);
        DrawBagPanels(entries, ref roguePartyItem, ref rogueBagPage,
            owned.Count == 0 ? "Your Rogue Bag is empty." : "No owned items match this pocket and search.",
            entry => DrawRogueBagDetails(run, entry));
    }

    private void DrawRogueBagDetails(RogueRunDto run, BagEntry entry)
    {
        DrawBagItemInfo(entry);
        var item = entry.Item;
        if (item.Category == "ball")
        {
            ImGui.TextWrapped("Use from Catch in a wild battle.");
            return;
        }
        var equip = item.CanBeHeld || item.Category == "held";
        var use = item.Category == "healing" || item.Id is "lumberry" or "gimmighoulcoin"
            || item.Id.EndsWith("berry", StringComparison.Ordinal) && run.Perks.Contains("Herbalist/1");
        var evolve = item.Category == "evolution";
        if ((!equip && !use && !evolve) || SelectedRogueMember(run) is not { } member) return;

        ImGui.Separator();
        ImGui.SetNextItemWidth(-1);
        if (ImGui.BeginCombo("##RogueBagTarget", RogueTargetLabel(member)))
        {
            foreach (var option in run.Party)
            {
                ImGui.PushID(option.Pokemon.Id);
                if (ImGui.Selectable(RogueTargetLabel(option), member == option))
                {
                    member = option;
                    rogueMemberId = option.Pokemon.Id;
                }
                ImGui.PopID();
            }
            ImGui.EndCombo();
        }
        var size = new Vector2(-1, 34 * CompanionScale);
        if (equip && DrawAccentButton("Equip to Pokémon", size, CompanionAccent))
            RunRogue("equip", item.Id, member.Pokemon.Id);
        if (use && DrawAccentButton("Use on Pokémon", size, PokemonGreen))
            RunRogue("item", item.Id, member.Pokemon.Id);
        if (evolve && DrawAccentButton("Review evolution", size, CompanionAccent)) rogueBagOpen = false;
    }

    private static string RogueTargetLabel(RogueMemberDto member) =>
        $"{PartyPokemonName(member.Pokemon)} · {member.Vitals.Hp}/{member.Vitals.MaxHp} HP";
}
