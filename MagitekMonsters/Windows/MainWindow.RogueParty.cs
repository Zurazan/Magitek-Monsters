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
    private string? rogueBagTargetId, rogueChoosingHeldItemFor, rogueHeldItemId;
    private int rogueBagPocket, rogueBagPage;
    private string rogueBagSearch = "";

    private void ResetRoguePartyMenu()
    {
        rogueMemberId = roguePartyItem = null;
        rogueBagTargetId = rogueChoosingHeldItemFor = rogueHeldItemId = null;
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

        DrawConfirmationActions(null, CompanionAccent, cancelLabel: "Close", onCancel: () =>
        {
            rogueLessonMember = "";
            rogueBagTargetId = rogueChoosingHeldItemFor = null;
        });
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
            {
                rogueMemberId = pokemon!.Id;
                rogueChoosingHeldItemFor = null;
            }
        });
    }

    private void DrawRoguePartyDetails(RogueRunDto run)
    {
        if (SelectedRogueMember(run) is not { } member) return;
        var pokemon = member.Pokemon;
        if (rogueChoosingHeldItemFor == pokemon.Id)
        {
            DrawRogueHeldItemPicker(run, pokemon);
            return;
        }
        var scale = CompanionScale;
        DrawCompanionPanel("RoguePokemon", new Vector2(11, 8) * scale, () =>
        {
            ImGui.TextColored(CompanionAccent, PartyPokemonName(pokemon));
            ImGui.TextWrapped($"Lv. {pokemon.Level} · HP {member.Vitals.Hp}/{member.Vitals.MaxHp}{HealthStatus(member.Vitals)}");
            ImGui.BeginDisabled(member.Vitals.Hp <= 0 || run.Party[0] == member);
            if (DrawAccentButton("Make lead", new Vector2(-1, 32 * scale), CompanionAccent)) RunRogue("lead", target: pokemon.Id);
            ImGui.EndDisabled();
            var holding = pokemon.HeldItem.Length > 0;
            ImGui.TextWrapped(holding ? "Held item · " + pokemon.HeldItem : "No held item");
            if (DrawAccentButton(holding ? "Change held item" : "Give held item", new Vector2(-1, 32 * scale), CompanionAccent))
            {
                rogueChoosingHeldItemFor = pokemon.Id;
                rogueHeldItemId = null;
            }
            if (holding)
            {
                if (DrawAccentButton("Remove held item", new Vector2(-1, 32 * scale), CompanionMuted))
                    RunRogue("equip", target: pokemon.Id);
            }
            ImGui.Separator();
            ImGui.TextColored(CompanionAccent, "Moves");
            foreach (var move in member.Vitals.Moves) ImGui.TextWrapped($"{move.Name} · PP {move.Pp}/{move.MaxPp}");
            foreach (var choice in member.BuildOptions)
            {
                ImGui.PushID(choice.Value);
                var clicked = DrawCompanionCard(choice.Label, choice.Detail, null, false, -1);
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

    private void DrawRogueHeldItemPicker(RogueRunDto run, PokemonDto pokemon)
    {
        var scale = CompanionScale;
        DrawCompanionPanel("RogueHeldItems", new Vector2(11, 8) * scale, () =>
        {
            if (DrawAccentButton("Back to Pokémon", new Vector2(-1, 30 * scale), CompanionMuted))
                rogueChoosingHeldItemFor = null;
            ImGui.TextWrapped($"Held item for {PartyPokemonName(pokemon)}");
            if (pokemon.HeldItem.Length > 0) ImGui.TextWrapped($"Currently holding {pokemon.HeldItem}");
            var entries = GetRogueBag(run).Where(entry => CanEquipBagItem(entry.Item)).ToList();
            if (entries.Count == 0)
            {
                ImGui.TextWrapped("No held items in your Rogue Bag.");
                return;
            }
            var selected = entries.Find(entry => entry.Item.Id == rogueHeldItemId);
            if (selected is not null)
            {
                ImGui.TextWrapped(selected.Item.Name);
                ImGui.TextWrapped(selected.Item.Description);
                ImGui.BeginDisabled(busy);
                if (DrawAccentButton("Equip " + selected.Item.Name, new Vector2(-1, 34 * scale), CompanionAccent))
                {
                    RunRogue("equip", selected.Item.Id, pokemon.Id);
                    rogueChoosingHeldItemFor = null;
                }
                ImGui.EndDisabled();
                ImGui.Separator();
            }
            foreach (var entry in entries)
            {
                ImGui.PushID(entry.Item.Id);
                if (DrawCompanionCard(entry.Item.Name, $"x{entry.Quantity:N0}", null, entry.Item.Id == rogueHeldItemId, -1, itemId: entry.Item.Id))
                    rogueHeldItemId = entry.Item.Id;
                ImGui.PopID();
            }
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
        var item = entry.Item;
        DrawBagItemInfo(entry);
        if (item.Category == "ball")
        {
            ImGui.TextWrapped("Use from Catch in a wild battle.");
            return;
        }
        var equip = CanEquipBagItem(item);
        var use = item.Category == "healing" || item.Id is "lumberry" or "gimmighoulcoin"
            || item.Id.EndsWith("berry", StringComparison.Ordinal) && run.Perks.Contains("Herbalist/1");
        var evolve = item.Category == "evolution";
        if ((!equip && !use && !evolve) || run.Party.Count == 0) return;

        ImGui.Separator();
        var scale = CompanionScale;
        rogueBagTargetId = DrawBagPartyTargets(run.Party.Count, index =>
        {
            var option = run.Party[index];
            return (option.Pokemon, option.Vitals);
        }, rogueBagTargetId, equip);
        var member = run.Party.Find(option => option.Pokemon.Id == rogueBagTargetId);
        var name = member is null ? "Pokémon" : PartyPokemonName(member.Pokemon);
        var size = new Vector2(-1, 34 * scale);
        var useHint = use && member is not null ? RogueBagUseHint(item.Id, member.Vitals) : null;
        if (useHint is not null) ImGui.TextWrapped(useHint);
        ImGui.BeginDisabled(member is null || busy);
        if (equip && DrawAccentButton($"Equip on {name}", size, CompanionAccent) && member is not null)
            RunRogue("equip", item.Id, member.Pokemon.Id);
        ImGui.BeginDisabled(useHint is not null);
        if (use && DrawAccentButton($"Use on {name}", size, PokemonGreen) && member is not null)
            RunRogue("item", item.Id, member.Pokemon.Id);
        ImGui.EndDisabled();
        if (evolve && DrawAccentButton("Review evolution", size, CompanionAccent) && member is not null)
        {
            rogueMemberId = member.Pokemon.Id;
            rogueChoosingHeldItemFor = null;
            rogueBagOpen = false;
        }
        ImGui.EndDisabled();
        if (equip && member?.Pokemon.HeldItem is { Length: > 0 } previous)
            ImGui.TextWrapped($"{previous} returns to the Bag when replaced.");
    }

    private static string? RogueBagUseHint(string itemId, LeagueVitalDto vitals) => itemId switch
    {
        "revive" when vitals.Hp > 0 => "Choose a fainted Pokémon to use Revive.",
        _ when RogueItems.PotionRecovery(itemId) > 0 && vitals.Hp == 0 => "Use Revive to bring back a fainted Pokémon.",
        _ when RogueItems.PotionRecovery(itemId) > 0 && vitals.Hp >= vitals.MaxHp => "This Pokémon is already at full HP.",
        "ether" or "maxether" when vitals.Moves.All(move => move.Pp >= move.MaxPp) => "This Pokémon's moves are already at full PP.",
        _ => null
    };
}
