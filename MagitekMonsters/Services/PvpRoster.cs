using System;
using System.Collections.Generic;
using System.Linq;
using MagitekMonsters.Models;

namespace MagitekMonsters.Services;

public static class PvpRoster
{
    public static List<PokemonDto> Owned(IEnumerable<PokemonDto> party, IEnumerable<PokemonDto> storage) => party.Concat(storage)
        .Where(pokemon => pokemon.FusionHostId.Length == 0 && pokemon.TradeLockId is null).DistinctBy(pokemon => pokemon.Id)
        .OrderBy(pokemon => pokemon.PartySlot is null ? 1 : 0).ThenBy(pokemon => pokemon.PartySlot)
        .ThenBy(pokemon => pokemon.BoxNumber).ThenBy(pokemon => pokemon.BoxSlot).ThenBy(pokemon => pokemon.Id, StringComparer.Ordinal).ToList();

    public static List<PokemonDto> Selected(IEnumerable<PokemonDto> owned, ISet<string> ids, string[]? presetOrder = null)
    {
        var selected = owned.Where(pokemon => ids.Contains(pokemon.Id));
        if (presetOrder is null) return selected.ToList();
        return selected.OrderBy(pokemon =>
        {
            var index = Array.IndexOf(presetOrder, pokemon.Id);
            return index < 0 ? int.MaxValue : index;
        }).ToList();
    }

    public static void Synchronize(HashSet<string> ids, IReadOnlyList<PokemonDto> owned, int maximum, string[]? presetOrder = null)
    {
        var available = owned.Select(pokemon => pokemon.Id).ToHashSet();
        ids.RemoveWhere(id => !available.Contains(id));
        foreach (var pokemon in Selected(owned, ids, presetOrder).Skip(Math.Clamp(maximum, 0, 6))) ids.Remove(pokemon.Id);
    }

    public static List<PokemonDto> Filter(IEnumerable<PokemonDto> owned, int source, int box, string search)
    {
        var query = StorageBrowser.SearchKey(search);
        return owned.Where(pokemon => (source != 1 || pokemon.PartySlot is not null) && (source != 2 || pokemon.PartySlot is null)
            && (box <= 0 || pokemon.PartySlot is null && pokemon.BoxNumber == box)
            && StorageBrowser.Matches(pokemon, query, online: true)).ToList();
    }

    public static string Location(PokemonDto pokemon) => pokemon.PartySlot is int slot ? $"Party {slot}" : $"PC Box {pokemon.BoxNumber}";
}
