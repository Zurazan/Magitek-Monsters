using System;
using System.Collections.Generic;
using System.Linq;
using MagitekMonsters.Models;
using MagitekMonsters.Services;

namespace MagitekMonsters.Windows;

public sealed partial class MainWindow
{
    private List<string>? discoveredFormSource;
    private HashSet<string>? discoveredForms;
    private List<string>? defeatedOpponentSource;
    private HashSet<string>? defeatedOpponents;
    private int defeatedOpponentCount;
    private (HashSet<string> Defeated, List<string> Legacy, int Count) leagueClearSource;
    private HashSet<string>? leagueClears;
    private List<OpponentDto>? circuitOpponentSource;
    private OpponentDto[]? circuitOpponents;
    private int cachedCircuit;
    private PokemonBuildDto? teachingBuild;
    private TrainerSnapshotDto? teachingTrainer;
    private List<ShopItemDto>? teachingCatalog;
    private string? teachingSearch;
    private List<ShopItemDto>? teachingItems;
    private sealed record CardPartnerChoice(PokemonDto Pokemon, string Label, string Location);
    private List<PokemonDto>? cardPartnerParty, cardPartnerStorage;
    private List<CardPartnerChoice> allCardPartners = [];
    private string? cardPartnerSearch;
    private List<CardPartnerChoice>? cardPartners;
    private List<PokemonDto>? orderedPartySource;
    private PokemonDto[] orderedParty = [];

    private PokemonDto[] GetOrderedParty()
    {
        var source = trainer!.Party;
        if (ReferenceEquals(orderedPartySource, source)) return orderedParty;
        orderedPartySource = source;
        return orderedParty = source.OrderBy(member => member.PartySlot).ToArray();
    }

    private HashSet<string> GetDiscoveredForms()
    {
        var source = trainer!.Pokedex.CaughtForms;
        if (discoveredForms is not null && ReferenceEquals(discoveredFormSource, source)) return discoveredForms;
        discoveredFormSource = source;
        return discoveredForms = source.ToHashSet(StringComparer.OrdinalIgnoreCase);
    }

    private HashSet<string> GetDefeatedOpponents()
    {
        var source = trainer!.PveProgress.DefeatedOpponentIds;
        if (defeatedOpponents is not null && ReferenceEquals(defeatedOpponentSource, source) && defeatedOpponentCount == source.Count)
            return defeatedOpponents;
        defeatedOpponentSource = source;
        defeatedOpponentCount = source.Count;
        return defeatedOpponents = source.ToHashSet(StringComparer.Ordinal);
    }

    private HashSet<string> GetLeagueClears()
    {
        var defeated = GetDefeatedOpponents();
        var legacy = trainer!.PveProgress.LegacyLeagueCredits;
        var source = (defeated, legacy, legacy.Count);
        if (leagueClears is not null && leagueClearSource == source) return leagueClears;
        leagueClearSource = source;
        return leagueClears = legacy.Count == 0 ? defeated : RegionalLeaguePresentation.Clears(trainer!);
    }

    private OpponentDto[] GetCircuitOpponents()
    {
        if (circuitOpponents is not null && ReferenceEquals(circuitOpponentSource, opponents) && cachedCircuit == pveTierIndex) return circuitOpponents;
        return BuildCircuitOpponents();
    }

    private OpponentDto[] BuildCircuitOpponents()
    {
        circuitOpponentSource = opponents; cachedCircuit = pveTierIndex;
        var circuit = PvePresentation.Circuits[pveTierIndex].Id;
        return circuitOpponents = opponents.Where(entry => entry.RegionId is null && !entry.Legacy && entry.RematchOf is null
            && (circuit == "all" || entry.Tier == circuit)).ToArray();
    }

    private List<ShopItemDto> GetTeachingItems(PokemonBuildDto build, string search)
    {
        if (teachingItems is not null && ReferenceEquals(teachingBuild, build) && ReferenceEquals(teachingTrainer, trainer)
            && ReferenceEquals(teachingCatalog, itemCatalog) && teachingSearch == search) return teachingItems;
        return BuildTeachingItems(build, search);
    }

    private List<ShopItemDto> BuildTeachingItems(PokemonBuildDto build, string search)
    {
        var compatible = build.TeachableItemIds.ToHashSet();
        teachingBuild = build; teachingTrainer = trainer; teachingCatalog = itemCatalog; teachingSearch = search;
        return teachingItems = itemCatalog.Where(item => compatible.Contains(item.Id)
                && (string.IsNullOrWhiteSpace(search) || item.Name.Contains(search, StringComparison.OrdinalIgnoreCase)))
            .OrderByDescending(item => InventoryCount(item.Id) > 0).ThenBy(item => item.Name).ToList();
    }

    private List<CardPartnerChoice> GetCardPartners()
    {
        if (!ReferenceEquals(cardPartnerParty, trainer!.Party) || !ReferenceEquals(cardPartnerStorage, trainer.Storage))
        {
            cardPartnerParty = trainer.Party;
            cardPartnerStorage = trainer.Storage;
            allCardPartners = trainer.Party.Concat(trainer.Storage).OrderBy(entry => entry.PartySlot is null)
                .ThenBy(entry => entry.PartySlot).ThenBy(entry => entry.BoxNumber).ThenBy(entry => entry.BoxSlot)
                .Select(pokemon =>
                {
                    var label = TrainerCard.PartnerLabel(pokemon);
                    var location = pokemon.PartySlot is int slot ? $"Party {slot}" : $"Box {pokemon.BoxNumber}, slot {pokemon.BoxSlot}";
                    return new CardPartnerChoice(pokemon, label, location);
                }).ToList();
            cardPartners = null;
        }
        if (cardPartners is not null && cardPartnerSearch == trainerCardSearch) return cardPartners;
        cardPartnerSearch = trainerCardSearch;
        return cardPartners = FilterCardPartners(trainerCardSearch.Trim());
    }

    private List<CardPartnerChoice> FilterCardPartners(string search) => search.Length == 0 ? allCardPartners
        : allCardPartners.FindAll(entry => entry.Label.Contains(search, StringComparison.OrdinalIgnoreCase)
            || entry.Location.Contains(search, StringComparison.OrdinalIgnoreCase));

    private void ResetDetailCaches()
    {
        ResetBattleItemCaches();
        leagueTargetId = leagueMoveId = string.Empty;
        leagueItemId = "potion"; leaguePocket = "Healing"; leagueItemPage = 0;
        ResetEvolutionReadiness();
        evolutionOptionIndex = null; formOptionIndex = null; fusionOptionIndex = null;
        discoveredFormSource = defeatedOpponentSource = null; discoveredForms = defeatedOpponents = null;
        leagueClearSource = default; leagueClears = null; leagueBoardCache = null;
        circuitOpponentSource = null; circuitOpponents = null;
        teachingBuild = null; teachingTrainer = null;
        cardPartnerParty = cardPartnerStorage = null; allCardPartners = [];
        orderedPartySource = null; orderedParty = [];
        teachingCatalog = teachingItems = null; cardPartners = null;
    }
}
