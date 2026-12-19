using System;
using System.Collections.Generic;
using System.Linq;
using MagitekMonsters.Models;
using MagitekMonsters.Services;

namespace MagitekMonsters.Windows;

public sealed partial class MainWindow
{
    private sealed class DexDirectory(List<PokedexEntryDto> source, HashSet<string> caught)
    {
        private readonly List<PokedexEntryDto> all = source.OrderBy(entry => entry.DexNumber).ToList();
        public Dictionary<string, PokedexEntryDto> BySpecies { get; } = source.ToDictionary(entry => entry.Species, StringComparer.OrdinalIgnoreCase);
        public List<PokedexEntryDto> Entries { get; private set; } = [];
        public bool Registered(PokedexEntryDto entry) => entry.Registered && caught.Contains(entry.Species);
        public void Filter(string search, bool caughtOnly)
        {
            var empty = string.IsNullOrWhiteSpace(search);
            Entries = empty && !caughtOnly ? all : all.FindAll(entry => (!caughtOnly || Registered(entry)) && (empty
                || entry.DexNumber > 0 && entry.DexNumber.ToString().Contains(search, StringComparison.OrdinalIgnoreCase)
                || Registered(entry) && entry.Species.Contains(search, StringComparison.OrdinalIgnoreCase)));
        }
    }

    private List<string>? dexRegistrations;
    private List<PokedexEntryDto>? dexDirectoryCatalog;
    private int dexDirectoryCatalogCount;
    private string? dexDirectorySearch;
    private bool dexDirectoryCaughtOnly;
    private DexDirectory? dexDirectory;
    private List<CollectionObjectiveDto>? objectiveSource;
    private int cachedObjectiveCategory;
    private int cachedObjectiveState;
    private List<CollectionObjectiveDto>? cachedObjectives;
    private Dictionary<string, CollectionObjectiveDto[]>? objectiveTracks;
    private TrainerSnapshotDto? comparisonTrainer;
    private List<PokemonDto>? comparisonPokemon;
    private List<PokemonDto>? comparisonMatches;
    private string? comparisonOther, comparisonSearch;
    private TrainerSnapshotDto? onlineOwnedTrainer;
    private List<PokemonDto>? onlineOwned;
    private List<PokemonDto>? onlineCandidateSource;
    private List<PokemonDto>? onlineCandidates;
    private string? onlineCandidateSearch;
    private int onlineCandidateMode;
    private int onlineCandidateBox;
    private TrainerSnapshotDto? savedTeamsTrainer;
    private IReadOnlyList<SavedTeamView>? savedTeamViews;
    private List<ShopItemDto>? martSource;
    private List<ShopItemDto>? martItems;
    private bool martTokens;
    private string? martCategory;
    private string? martSearch;
    private List<BagEntry>? bagFilterSource;
    private List<BagEntry>? filteredBagItems;
    private string? bagFilterSearch;
    private int bagFilterPocket;
    private HashSet<string>? synchronizedIds;
    private HashSet<string>? synchronizedSelection;
    private List<PokemonDto>? synchronizedRoster;
    private int synchronizedMaximum;
    private HashSet<string>? selectedRosterIds;
    private HashSet<string>? selectedRosterKeys;
    private List<PokemonDto>? selectedRosterSource;
    private List<PokemonDto>? selectedRosterPokemon;
    private static readonly string[] ObjectiveCategories = ["", "species", "type", "family", "generation"];

    private DexDirectory GetDexDirectory()
    {
        var registrations = trainer!.Pokedex.CaughtSpecies;
        if (dexDirectory is null || !ReferenceEquals(dexRegistrations, registrations)
            || !ReferenceEquals(dexDirectoryCatalog, pokedexCatalog) || dexDirectoryCatalogCount != pokedexCatalog.Count)
        {
            dexRegistrations = registrations; dexDirectoryCatalog = pokedexCatalog; dexDirectoryCatalogCount = pokedexCatalog.Count;
            dexDirectory = BuildDexDirectory();
        }
        else if (dexDirectorySearch == pokedexSearch && dexDirectoryCaughtOnly == pokedexCaughtOnly) return dexDirectory;
        dexDirectorySearch = pokedexSearch; dexDirectoryCaughtOnly = pokedexCaughtOnly;
        dexDirectory.Filter(pokedexSearch, pokedexCaughtOnly);
        return dexDirectory;
    }

    private DexDirectory BuildDexDirectory()
    {
        var caught = trainer!.Pokedex.CaughtSpecies.ToHashSet(StringComparer.OrdinalIgnoreCase);
        var source = pokedexCatalog.Count > 0 ? pokedexCatalog : trainer.Pokedex.CaughtSpecies.Select(species => new PokedexEntryDto
        {
            DexNumber = SpeciesDisplayCatalog.Get(species)?.DexNumber ?? 0, Species = species, Registered = true, Methods = ["Acquisition data is synchronizing."]
        }).ToList();
        return new(source, caught);
    }

    private List<CollectionObjectiveDto> GetCollectionObjectives()
    {
        var source = trainer!.CollectionPoints.Objectives;
        if (!ReferenceEquals(source, objectiveSource))
        {
            objectiveSource = source;
            objectiveTracks = source.GroupBy(CollectionGoalTrack)
                .ToDictionary(track => track.Key, track => track.OrderBy(goal => goal.Target).ToArray());
            cachedObjectives = null;
        }
        if (cachedObjectives is not null && cachedObjectiveCategory == objectiveCategory && cachedObjectiveState == objectiveState)
            return cachedObjectives;
        cachedObjectiveCategory = objectiveCategory;
        cachedObjectiveState = objectiveState;
        IEnumerable<CollectionObjectiveDto> goals;
        switch (objectiveState)
        {
            case CompletedGoalView:
                goals = source.Where(goal => goal.Completed).OrderByDescending(goal => goal.EarnedAt, StringComparer.Ordinal);
                break;
            case AllGoalView:
                goals = source.OrderBy(goal => Array.IndexOf(ObjectiveCategories, goal.Category))
                    .ThenBy(CollectionGoalTrack, StringComparer.Ordinal).ThenBy(goal => goal.Target);
                break;
            case PinnedGoalView:
                var byId = source.ToDictionary(goal => goal.Id, StringComparer.OrdinalIgnoreCase);
                goals = LocalWishlist().Pins.Where(pin => pin.Kind == "objective" && byId.ContainsKey(pin.Id))
                    .Select(pin => byId[pin.Id]);
                break;
            default:
                goals = objectiveTracks!.Values.Select(track => track.FirstOrDefault(goal => !goal.Completed))
                    .OfType<CollectionObjectiveDto>().OrderBy(goal => Math.Max(0, goal.Target - goal.Progress))
                    .ThenByDescending(goal => goal.Points).ThenBy(goal => goal.Name, StringComparer.OrdinalIgnoreCase);
                break;
        }
        return cachedObjectives = goals.Where(goal => objectiveCategory == 0 || goal.Category == ObjectiveCategories[objectiveCategory]).ToList();
    }

    private static string CollectionGoalTrack(CollectionObjectiveDto goal)
    {
        // Objective IDs end in their milestone target.
        var suffix = goal.Id.LastIndexOf('-');
        return suffix >= 0 && int.TryParse(goal.Id.AsSpan(suffix + 1), out var target) && target == goal.Target
            ? goal.Id[..suffix] : goal.Id;
    }

    private List<PokemonDto> GetComparisonPokemon()
    {
        if (comparisonPokemon is not null && ReferenceEquals(comparisonTrainer, trainer)) return comparisonPokemon;
        comparisonTrainer = trainer;
        comparisonMatches = null;
        return comparisonPokemon = trainer?.Party.Concat(trainer.Storage).OrderBy(pokemon => pokemon.DisplaySpecies, StringComparer.OrdinalIgnoreCase)
            .ThenBy(pokemon => pokemon.Nickname, StringComparer.OrdinalIgnoreCase).ThenBy(pokemon => pokemon.Id, StringComparer.Ordinal).ToList() ?? [];
    }

    private List<PokemonDto> GetComparisonMatches(string? other)
    {
        var all = GetComparisonPokemon();
        if (comparisonMatches is not null && comparisonOther == other && comparisonSearch == storageComparisonSearch)
            return comparisonMatches;
        comparisonOther = other;
        comparisonSearch = storageComparisonSearch;
        return comparisonMatches = all.FindAll(entry => entry.Id != comparisonOther && (comparisonSearch.Length == 0
            || entry.DisplaySpecies.Contains(comparisonSearch, StringComparison.OrdinalIgnoreCase)
            || entry.Nickname.Contains(comparisonSearch, StringComparison.OrdinalIgnoreCase)));
    }

    private void ResetBrowseCaches()
    {
        medalSource = default;
        medalGroups = [];
        ResetDetailCaches();
        ResetStorageSelectionCache();
        dexRegistrations = null; dexDirectoryCatalog = null; dexDirectory = null;
        comparisonTrainer = null; comparisonMatches = null; comparisonOther = comparisonSearch = null;
        objectiveSource = cachedObjectives = null;
        comparisonPokemon = null;
        objectiveTracks = null;
        objectiveCategory = objectiveState = objectivePage = 0;
        expandedObjective = null;
        expandFirstObjective = true;
        storageBrowser = null;
        storageInventory = null;
        onlineOwnedTrainer = savedTeamsTrainer = null;
        onlineOwned = onlineCandidateSource = onlineCandidates = null;
        savedTeamViews = null;
        martSource = martItems = null; bagFilterSource = filteredBagItems = null;
        synchronizedIds = synchronizedSelection = selectedRosterIds = selectedRosterKeys = null;
        synchronizedRoster = selectedRosterSource = selectedRosterPokemon = null;
    }

    private int[]? onlineRosterBoxes;
    private List<PokemonDto> OnlineOwnedPokemon()
    {
        if (onlineOwned is not null && ReferenceEquals(onlineOwnedTrainer, trainer)) return onlineOwned;
        onlineOwnedTrainer = trainer;
        onlineRosterBoxes = null;
        return onlineOwned = trainer is null ? [] : PvpRoster.Owned(trainer.Party, trainer.Storage);
    }

    private List<PokemonDto> GetOnlineCandidates(List<PokemonDto> owned)
    {
        if (onlineCandidates is not null && ReferenceEquals(onlineCandidateSource, owned) && onlineCandidateSearch == onlineRosterSearch
            && onlineCandidateMode == onlineRosterSource && onlineCandidateBox == onlineRosterBox) return onlineCandidates;
        onlineCandidateSource = owned; onlineCandidateSearch = onlineRosterSearch;
        onlineCandidateMode = onlineRosterSource; onlineCandidateBox = onlineRosterBox;
        return onlineCandidates = PvpRoster.Filter(owned, onlineRosterSource, onlineRosterBox, onlineRosterSearch);
    }

    private IReadOnlyList<SavedTeamView> GetSavedTeams()
    {
        if (savedTeamViews is not null && ReferenceEquals(savedTeamsTrainer, trainer)) return savedTeamViews;
        savedTeamsTrainer = trainer;
        return savedTeamViews = SavedTeams.Resolve(trainer!);
    }

    private List<ShopItemDto> GetMartItems(bool tokens, string category, string search)
    {
        if (martItems is not null && ReferenceEquals(martSource, shop) && martTokens == tokens && martCategory == category && martSearch == search) return martItems;
        martSource = shop; martTokens = tokens; martCategory = category; martSearch = search;
        return martItems = MartCatalog.Filter(shop, tokens, category, search);
    }

    private List<BagEntry> GetBagItems(List<BagEntry> owned)
    {
        if (filteredBagItems is not null && ReferenceEquals(bagFilterSource, owned) && bagFilterPocket == bagPocket && bagFilterSearch == bagSearch) return filteredBagItems;
        bagFilterSource = owned; bagFilterPocket = bagPocket; bagFilterSearch = bagSearch;
        return filteredBagItems = BagInventory.Filter(owned, BagInventory.Pockets[bagPocket].Id, bagSearch);
    }

    private void SynchronizeOnlineRoster(HashSet<string> ids, List<PokemonDto> owned, int maximum)
    {
        if (ReferenceEquals(synchronizedIds, ids) && ReferenceEquals(synchronizedRoster, owned)
            && synchronizedMaximum == maximum && synchronizedSelection!.SetEquals(ids)) return;
        PvpRoster.Synchronize(ids, owned, maximum, OnlinePresetOrder(ids));
        synchronizedIds = ids; synchronizedRoster = owned; synchronizedMaximum = maximum;
        synchronizedSelection ??= [];
        synchronizedSelection.Clear(); synchronizedSelection.UnionWith(ids);
    }

    private List<PokemonDto> SelectedOnlinePokemon(HashSet<string> ids)
    {
        var owned = OnlineOwnedPokemon();
        if (selectedRosterPokemon is not null && ReferenceEquals(selectedRosterSource, owned)
            && ReferenceEquals(selectedRosterIds, ids) && selectedRosterKeys!.SetEquals(ids)) return selectedRosterPokemon;
        selectedRosterSource = owned; selectedRosterIds = ids;
        selectedRosterKeys ??= [];
        selectedRosterKeys.Clear(); selectedRosterKeys.UnionWith(ids);
        return selectedRosterPokemon = PvpRoster.Selected(owned, ids, OnlinePresetOrder(ids));
    }
}
