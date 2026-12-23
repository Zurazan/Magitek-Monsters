using System;
using System.Numerics;

namespace MagitekMonsters.Services;

public static class BattleSpriteMotion
{
    public static float FieldScale(string species)
    {
        var height = SpeciesDisplayCatalog.Get(species)?.HeightMeters ?? 0;
        // Keep tiny Pokémon readable and cap large forms at the available space.
        return height > 0 ? Math.Clamp(MathF.Pow(height / 2f, .4f), .38f, 1f) : 1f;
    }

    public static (bool SecondPose, float Lift) Miniature(double time, string species, bool hovered)
    {
        var offset = (string.GetHashCode(species, StringComparison.Ordinal) & 31) / 20d;
        var phase = (time + offset) % (hovered ? .72 : 1.6);
        if (phase >= .52) return default;
        if (phase < .14 || phase >= .40) return (true, 0);
        var t = (float)((phase - .14) / .26);
        return (false, 4 * t * (1 - t));
    }

    // The importer leaves two transparent rows between aligned poses.
    public static SpriteRegion Pose(SpriteRegion portrait, int width, int height, bool entry)
    {
        var rows = height / 2 - 1;
        if (height % 2 != 0 || rows < portrait.Y + portrait.Height) return portrait;
        return new(0, entry ? rows + 2 : 0, width, rows);
    }

    public static (Vector2 Position, Vector2 Size) Idle(Vector2 fitted, int slot, double time, bool hover)
    {
        var phase = time * (2.65 + slot * .067) + slot * 2.4;
        var wave = (float)(.5 - .5 * Math.Cos(phase));
        if (hover)
        {
            var size = fitted * .94f;
            return ((fitted - size) * new Vector2(.5f, wave), size);
        }
        var breath = fitted.Y * .027f * wave;
        return (new(0, breath), new(fitted.X, fitted.Y - breath));
    }

    // Follow the artwork, regardless of type changes and grounding effects.
    public static bool Hovers(string species)
    {
        if (SpeciesDisplayCatalog.Get(species) is not { } entry) return false;
        if (entry.Name is "Giratina-Origin" or "Metagross-Mega" or "Salamence-Mega" or "Charizard-Mega-Y") return true;
        if (entry.Name is "Zapdos-Galar" or "Landorus-Therian" or "Charizard-Gmax") return false;
        return entry.BaseSpecies.Normalize() switch
        {
            "Pidgey" or "Spearow" or "Farfetch’d" or "Doduo" or "Dodrio" or "Scyther" or "Gyarados" or
            "Charizard" or "Dragonite" or "Hoothoot" or "Noctowl" or "Natu" or "Xatu" or "Murkrow" or
            "Delibird" or "Taillow" or "Tropius" or "Salamence" or "Starly" or "Staravia" or "Staraptor" or
            "Honchkrow" or "Chatot" or "Arceus" or "Pidove" or "Tranquill" or "Unfezant" or "Archen" or
            "Ducklett" or "Rufflet" or "Vullaby" or "Fletchling" or "Hawlucha" or "Rowlet" or "Dartrix" or
            "Pikipek" or "Trumbeak" or "Toucannon" or "Oricorio" or "Silvally" or "Rookidee" or "Corvisquire" or
            "Cramorant" or "Squawkabilly" or "Wattrel" or "Flamigo" => false,
            "Beedrill" or "Venomoth" or "Magnemite" or "Magneton" or "Magnezone" or "Gastly" or "Haunter" or
            "Koffing" or "Weezing" or "Mew" or "Misdreavus" or "Mismagius" or "Unown" or "Celebi" or
            "Shedinja" or "Lunatone" or "Solrock" or "Baltoy" or "Claydol" or "Castform" or "Duskull" or
            "Chimecho" or "Beldum" or "Metang" or "Latias" or "Latios" or "Jirachi" or "Chingling" or
            "Bronzor" or "Bronzong" or "Dusknoir" or "Froslass" or "Rotom" or "Uxie" or "Mesprit" or
            "Azelf" or "Cresselia" or "Darkrai" or "Victini" or "Yamask" or "Solosis" or "Duosion" or
            "Reuniclus" or "Klink" or "Klang" or "Klinklang" or "Tynamo" or "Eelektrik" or "Eelektross" or
            "Lampent" or "Chandelure" or "Cryogonal" or "Hydreigon" or "Volcarona" or "Flabébé" or "Floette" or
            "Honedge" or "Doublade" or "Aegislash" or "Spritzee" or "Carbink" or "Klefki" or "Phantump" or
            "Pumpkaboo" or "Gourgeist" or "Hoopa" or "Cutiefly" or "Ribombee" or "Comfey" or "Dhelmise" or
            "Tapu Koko" or "Tapu Lele" or "Tapu Bulu" or "Tapu Fini" or "Cosmog" or "Cosmoem" or "Lunala" or
            "Nihilego" or "Poipole" or "Naganadel" or "Dreepy" or "Drakloak" or "Dragapult" or "Sinistea" or
            "Polteageist" or "Regieleki" or "Regidrago" or "Flutter Mane" or "Iron Moth" or "Glimmora" => true,
            _ => Array.IndexOf(entry.Types, "Flying") >= 0
        };
    }
}
