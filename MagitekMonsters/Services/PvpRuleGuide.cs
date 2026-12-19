using System;
using System.Collections.Generic;
using System.Linq;
using MagitekMonsters.Models;

namespace MagitekMonsters.Services;

public static class PvpRuleGuide
{
    private static readonly Dictionary<string, string> Names = new[]
    {
        "Sand Veil", "Snow Cloak", "Arena Trap", "Moody", "Power Construct", "Shadow Tag", "Drizzle",
        "Drought", "Grassy Surge", "Commander", "Bright Powder", "Lax Incense", "King's Rock", "Quick Claw",
        "Razor Fang", "Light Clay", "Booster Energy", "Damp Rock", "Focus Band", "Icy Rock", "Leppa Berry",
        "Smooth Rock", "Terrain Extender", "Heat Rock", "Eevium Z", "Acupressure", "Minimize", "Double Team",
        "Assist", "Baton Pass", "Last Respects", "Shed Tail", "Yawn", "Tera Blast", "Sticky Web", "Coaching",
        "Dark Void", "Swagger"
    }.ToDictionary(SpriteNames.Normalize, StringComparer.OrdinalIgnoreCase);

    public static IEnumerable<string> TeamRules(PvpFormatDto format)
    {
        var rules = format.Rules;
        if (rules.Contains("natdexmod")) yield return "National Dex lets you use Pokémon and moves from past generations, with some exceptions.";
        if (format.Id is "gen9ou" or "gen9doublesou") yield return "OU stands for OverUsed. You can also use Pokémon from lower tiers.";
        if (rules.Contains("paldeapokedex")) yield return "Only Pokémon from the Paldea Pokédex can enter.";
        if (rules.Contains("sametypeclause")) yield return "All Pokémon must share at least one type.";
        if (rules.Contains("littlecup")) yield return "Only first-stage Pokémon that can evolve may enter.";
        if (rules.Contains("speciesclause")) yield return "Use each species only once, even if its forms differ.";
        if (rules.Contains("itemclause")) yield return "No two Pokémon can hold the same item.";
        if (rules.Contains("-tag:mythical")) yield return "Mythical Pokémon cannot enter.";
        if (rules.Contains("-tag:restrictedlegendary")) yield return "Restricted Legendary Pokémon cannot enter.";
        if (rules.Contains("limitonerestricted")) yield return "You can bring one restricted Legendary Pokémon.";
        if (rules.Contains("limittworestricted")) yield return "You can bring up to two restricted Legendary Pokémon.";
        if (rules.Contains("terastalclause")) yield return "Terastallization is disabled.";
        if (rules.Contains("megarayquazaclause")) yield return "Rayquaza cannot Mega Evolve.";
        if (rules.Contains("sleepmovesclause")) yield return "Moves that put opponents to sleep are banned.";
        else if (rules.Contains("sleepclausemod")) yield return "You can only put one opposing Pokémon to sleep at a time.";
        if (rules.Contains("ohkoclause")) yield return "One-hit knockout moves like Fissure are banned.";
        if (format.OpenTeamSheets) yield return "Both players can see each other's moves, abilities, held items and Tera types.";
    }

    public static IEnumerable<(string Label, string Text)> Bans(PvpFormatDto format)
    {
        var tiers = new List<string>();
        var species = new List<string>();
        var moves = new List<string>();
        var abilities = new List<string>();
        var items = new List<string>();
        foreach (var rule in format.Rules)
        {
            var separator = rule.IndexOf(':');
            if (separator <= 1 || !rule.StartsWith('-')) continue;
            var id = rule[(separator + 1)..];
            switch (rule[1..separator])
            {
                case "tag":
                    var tier = id switch
                    {
                        "nduber" => "National Dex Ubers", "ndag" => "National Dex Anything Goes",
                        "ndou" => "National Dex OU", "nduubl" => "National Dex UU ban list",
                        "uber" => "Ubers", "ag" => "Anything Goes", "duber" => "Doubles Ubers",
                        "dou" => "Doubles OU", "dbl" => "Doubles ban list",
                        "ou" or "uu" or "ru" or "nu" => id.ToUpperInvariant(),
                        "uubl" or "rubl" or "nubl" or "publ" => id[..2].ToUpperInvariant() + " ban list",
                        _ => null
                    };
                    if (tier is not null) tiers.Add(tier);
                    break;
                case "basepokemon":
                case "pokemon":
                    if (SpeciesDisplayCatalog.Get(id) is { } entry)
                        species.Add(rule.StartsWith("-basepokemon:", StringComparison.Ordinal) ? entry.BaseSpecies + " (all forms)" : SpeciesDisplayCatalog.Name(id));
                    break;
                case "move" when Names.TryGetValue(id, out var move): moves.Add(move); break;
                case "ability" when Names.TryGetValue(id, out var ability): abilities.Add(ability); break;
                case "item" when Names.TryGetValue(id, out var item): items.Add(item); break;
            }
        }
        if (tiers.Count > 0) yield return ("Pokémon in these groups", string.Join(", ", tiers));
        if (species.Count > 0) yield return ("Individual Pokémon", string.Join(", ", species));
        if (moves.Count > 0) yield return ("Moves", string.Join(", ", moves));
        if (abilities.Count > 0) yield return ("Abilities", string.Join(", ", abilities));
        if (items.Count > 0) yield return ("Held items", string.Join(", ", items));
    }
}
