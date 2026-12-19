using System;
using System.Collections.Generic;
using System.Linq;
using MagitekMonsters.Contracts;
using MagitekMonsters.Models;

namespace MagitekMonsters.Services;

public sealed record StorageFilter(string Search, int Box, string? Type, int Generation, bool Favorites, bool Shiny, bool Duplicates);

internal enum StorageSort { Species, Type, LevelHigh, LevelLow, Generation, Newest, IvTotal, PerfectIvs, NationalDex }

public static class StorageBrowser
{
    public const int BoxCount = StorageLimits.BoxCount;
    public const int BoxCapacity = StorageLimits.BoxCapacity;
    private static readonly string[] Stats = ["hp", "atk", "def", "spa", "spd", "spe"];
    public static string Variant(PokemonDto pokemon) => pokemon.Appearance + (pokemon.Shiny ? ":shiny" : ":normal");
    public static Dictionary<string, int> Duplicates(IEnumerable<PokemonDto> owned) => owned.DistinctBy(pokemon => pokemon.Id)
        .GroupBy(Variant, StringComparer.OrdinalIgnoreCase).ToDictionary(group => group.Key, group => group.Count(), StringComparer.OrdinalIgnoreCase);
    public static int IvTotal(PokemonDto pokemon) => Stats.Sum(stat => pokemon.Ivs.GetValueOrDefault(stat));
    public static int PerfectIvs(PokemonDto pokemon) => Stats.Count(stat => pokemon.Ivs.GetValueOrDefault(stat) == 31);
    public static bool ReleaseProtected(PokemonDto pokemon) => pokemon.Favorite || pokemon.FusionHostId.Length > 0 || pokemon.Fusion is not null || pokemon.TradeLockId is not null;

    public static PokemonDto?[] BoxSlots(IEnumerable<PokemonDto> pokemon)
    {
        var slots = new PokemonDto?[BoxCapacity];
        foreach (var entry in pokemon.Where(entry => entry.PartySlot is null))
        {
            var slot = entry.BoxSlot - 1;
            if (slot >= 0 && slot < slots.Length) slots[slot] = entry;
        }
        return slots;
    }

    private static bool SearchCharacter(char c) => char.IsAsciiLetterOrDigit(c)
        || (c is not ('-' or '_' or '.' or '\'' or '’' or ':') && !char.IsWhiteSpace(c));

    internal static string SearchKey(string value)
    {
        var key = new string(value.Where(SearchCharacter).ToArray());
        return key.Length == 0 ? value.Trim() : key;
    }

    internal static bool Matches(PokemonDto pokemon, string query, bool online)
    {
        if (query.Length == 0 || Contains(pokemon.Nickname, query) || Contains(pokemon.DisplaySpecies, query)
            || Contains(pokemon.Ability, query) || Contains(pokemon.HeldItem, query)) return true;
        if (online)
        {
            foreach (var type in pokemon.Types)
                if (Contains(type, query)) return true;
        }
        else if (Contains(pokemon.Nature, query) || Contains(pokemon.MintNature, query)) return true;
        foreach (var move in pokemon.Moves)
            if (Contains(move, query)) return true;
        return false;

        static bool Contains(string value, string key)
        {
            if (value.Length < key.Length) return false;
            if (value.Contains(key, StringComparison.OrdinalIgnoreCase)) return true;
            if (value.Length == key.Length) return false;
            var index = 0;
            while (index < value.Length && SearchCharacter(value[index])) index++;
            if (index == value.Length) return false;
            Span<char> compact = value.Length <= 128 ? stackalloc char[value.Length] : new char[value.Length];
            value.AsSpan(0, index).CopyTo(compact);
            var length = index;
            for (; index < value.Length; index++)
                if (SearchCharacter(value[index])) compact[length++] = value[index];
            return compact[..length].Contains(key, StringComparison.OrdinalIgnoreCase);
        }
    }

    public static List<PokemonDto> Filter(IEnumerable<PokemonDto> storage, IReadOnlyDictionary<string, int> duplicates, StorageFilter filter)
    {
        var search = SearchKey(filter.Search);
        var query = storage.Where(pokemon => pokemon.PartySlot is null && (!filter.Favorites || pokemon.Favorite) && (!filter.Shiny || pokemon.Shiny)
            && (filter.Box == 0 || pokemon.BoxNumber == filter.Box) && (filter.Type is null || pokemon.Types.Contains(filter.Type))
            && (filter.Generation == 0 || pokemon.Generation == filter.Generation) && (!filter.Duplicates || duplicates.GetValueOrDefault(Variant(pokemon)) > 1)
            && Matches(pokemon, search, online: false));
        var matches = query.ToList();
        for (var index = 1; index < matches.Count; index++)
        {
            var before = matches[index - 1];
            var after = matches[index];
            if (before.BoxNumber > after.BoxNumber || before.BoxNumber == after.BoxNumber
                && (before.BoxSlot > after.BoxSlot || before.BoxSlot == after.BoxSlot && string.CompareOrdinal(before.Id, after.Id) > 0))
                return matches.OrderBy(pokemon => pokemon.BoxNumber).ThenBy(pokemon => pokemon.BoxSlot)
                    .ThenBy(pokemon => pokemon.Id, StringComparer.Ordinal).ToList();
        }
        return matches;
    }

    internal static IEnumerable<PokemonDto> Sort(IEnumerable<PokemonDto> pokemon, StorageSort order)
    {
        var sorted = order switch
        {
            StorageSort.Species => pokemon.OrderBy(entry => entry.DisplaySpecies, StringComparer.OrdinalIgnoreCase).ThenBy(entry => entry.Nickname, StringComparer.OrdinalIgnoreCase),
            StorageSort.NationalDex => pokemon.OrderBy(entry => SpeciesDisplayCatalog.Get(entry.Species)?.DexNumber ?? int.MaxValue)
                .ThenBy(entry => entry.DisplaySpecies, StringComparer.OrdinalIgnoreCase),
            StorageSort.LevelHigh => pokemon.OrderByDescending(entry => entry.Level).ThenBy(entry => entry.DisplaySpecies, StringComparer.OrdinalIgnoreCase),
            StorageSort.Newest => pokemon.OrderByDescending(entry => entry.CreatedAt, StringComparer.Ordinal),
            StorageSort.IvTotal => pokemon.OrderByDescending(IvTotal),
            StorageSort.PerfectIvs => pokemon.OrderByDescending(PerfectIvs).ThenByDescending(IvTotal),
            StorageSort.Type => pokemon.OrderBy(entry => entry.Types.Count == 0)
                .ThenBy(entry => entry.Types.FirstOrDefault(), StringComparer.OrdinalIgnoreCase)
                .ThenBy(entry => entry.Types.ElementAtOrDefault(1), StringComparer.OrdinalIgnoreCase)
                .ThenBy(entry => entry.DisplaySpecies, StringComparer.OrdinalIgnoreCase),
            StorageSort.LevelLow => pokemon.OrderBy(entry => entry.Level).ThenBy(entry => entry.DisplaySpecies, StringComparer.OrdinalIgnoreCase),
            StorageSort.Generation => pokemon.OrderBy(entry => entry.Generation <= 0).ThenBy(entry => entry.Generation)
                .ThenBy(entry => entry.DisplaySpecies, StringComparer.OrdinalIgnoreCase),
            _ => throw new ArgumentOutOfRangeException(nameof(order))
        };
        return sorted.ThenBy(entry => entry.BoxNumber).ThenBy(entry => entry.BoxSlot);
    }

    public static List<PokemonDto> Selected(ISet<string> ids, Func<string, PokemonDto?> find) => ids.Select(find).OfType<PokemonDto>()
        .Where(pokemon => pokemon.PartySlot is null).OrderBy(pokemon => pokemon.BoxNumber).ThenBy(pokemon => pokemon.BoxSlot)
        .ThenBy(pokemon => pokemon.Id, StringComparer.Ordinal).ToList();

    public static void Synchronize(HashSet<string> selected, IEnumerable<PokemonDto> storage)
    {
        var eligible = storage.Where(pokemon => pokemon.PartySlot is null && pokemon.FusionHostId.Length == 0 && pokemon.TradeLockId is null).Select(pokemon => pokemon.Id).ToHashSet();
        selected.IntersectWith(eligible);
    }

    public static void Select(HashSet<string> selected, IEnumerable<PokemonDto> candidates, int maximum = StorageLimits.MaximumBatch)
    {
        foreach (var pokemon in candidates.Where(pokemon => pokemon.PartySlot is null && pokemon.FusionHostId.Length == 0 && pokemon.TradeLockId is null))
        {
            if (selected.Count >= maximum) break;
            selected.Add(pokemon.Id);
        }
    }
}
