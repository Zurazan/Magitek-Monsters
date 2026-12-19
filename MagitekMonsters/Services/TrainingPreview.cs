using System.Collections.Generic;
using MagitekMonsters.Models;

namespace MagitekMonsters.Services;

public static class TrainingPreview
{
    public static string Nature(PokemonDto pokemon) => pokemon.MintNature.Length > 0 ? pokemon.MintNature : pokemon.Nature;

    public static int? Stat(PokemonDto pokemon, string stat, int? iv = null, int? ev = null, int? level = null, string? nature = null)
    {
        var species = SpeciesDisplayCatalog.Get(pokemon.DisplaySpecies);
        if (species is null || !species.BaseStats.TryGetValue(stat, out var value)) return null;
        var lv = level ?? pokemon.Level;
        var raw = (2 * value + (iv ?? pokemon.Ivs.GetValueOrDefault(stat)) + (ev ?? pokemon.Evs.GetValueOrDefault(stat)) / 4) * lv / 100;
        if (stat == "hp") return value == 1 ? 1 : raw + lv + 10;
        var effect = SpeciesDisplayCatalog.Nature(nature ?? Nature(pokemon));
        if (effect is null) return null;
        var modifier = effect.Plus == stat ? 110 : effect.Minus == stat ? 90 : 100;
        return (raw + 5) * modifier / 100;
    }

    public static bool SameEffect(string current, string target)
    {
        var a = SpeciesDisplayCatalog.Nature(current);
        var b = SpeciesDisplayCatalog.Nature(target);
        return a is not null && b is not null && a.Plus == b.Plus && a.Minus == b.Minus;
    }
}
