using System;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using MagitekMonsters.Contracts;
using MagitekMonsters.Models;
using MagitekMonsters.Services;

namespace MagitekMonsters.Windows;

public sealed partial class MainWindow
{
    private const string BattleArt = "MagitekMonsters.Battlefields.";
    private static readonly string[] BattleScenes = typeof(MainWindow).Assembly.GetManifestResourceNames();
    private readonly record struct BattleBackdrop(string Resource, bool Split = false, int Sanctuary = -1);
    private string? sceneBattle;
    private BattleBackdrop sceneResource;

    private BattleBackdrop BattleScene(BattleSnapshotDto current)
    {
        if (sceneBattle == current.Id && sceneResource.Resource is not null) return sceneResource;
        var variant = current.GameType == "doubles" ? "Doubles" : "";
        if (IsRogueBattle(current) && rogueState?.Run?.Tile is { } rogueTile)
            return HabitatScene("", rogueTile.Biome, variant, false);
        var wild = current.Kind == "wild";
        var encounter = wild ? trainer?.ActiveEncounter : null;
        if (wild && encounter?.Id != current.Id) return new($"{BattleArt}Meadow{variant}.png");

        var id = encounter?.HabitatId ?? current.OpponentId;
        var tile = Array.IndexOf(SanctuaryTiles, id);
        BattleBackdrop backdrop;
        if (tile >= 0 && current.Kind is "trainer" or "wild")
            backdrop = new(SanctuarySheet, Sanctuary: tile);
        else if (encounter is not null)
        {
            var local = encounter.TerritoryId != 0 && loadedTerritory == encounter.TerritoryId;
            var theme = encounter.Pokemon.Origin?.TerritoryTheme ?? (local ? habitat?.ThemeId : null);
            backdrop = HabitatScene(id, theme, variant, IsNight(encounter.CreatedAt));
        }
        else if (current.Kind == "trainer" && current.FrontierId is null)
        {
            var opponent = opponents?.Find(o => o.Id == id);
            var community = opponent?.RegionId == "community";
            var theme = string.IsNullOrEmpty(opponent?.Arena) ? GymTheme(id, opponent) : opponent.Arena;
            var fallback = current.LeagueId is null && !community ? "Sunset" : "Stadium";
            backdrop = theme is null ? new($"{BattleArt}{fallback}{variant}.png") : HabitatScene("", theme, variant, community ? opponent!.ArenaNight : IsNight());
            if (opponents is not { Count: > 0 } && theme is null) return backdrop;
        }
        else backdrop = new($"{BattleArt}Stadium{variant}.png");
        sceneBattle = current.Id;
        return sceneResource = backdrop;
    }

    private static bool IsNight(DateTimeOffset? at = null) =>
        new EncounterConditions(EncounterConditions.EorzeaMinute(at ?? DateTimeOffset.UtcNow), null).Period == "Night";

    private static string? GymTheme(string id, OpponentDto? opponent)
    {
        if (opponent?.RegionalRole == "gym")
            return opponent.Specialty switch
            {
                "Bug" => "tropical", "Dark" => "cave", "Dragon" => "dragon", "Electric" => "lightning",
                "Fairy" => "fae", "Fighting" => "battlefield", "Fire" => "volcano", "Flying" => "sky",
                "Ghost" => "ruins", "Grass" => "forest", "Ground" => "desert", "Ice" => "snow",
                "Normal" => "plains", "Poison" => "swamp", "Psychic" => "crystal", "Rock" => "mountain",
                "Steel" => "industrial", "Water" => "coast", _ => "urban",
            };

        // The original gyms predate regional specialties.
        return (opponent?.RematchOf ?? id) switch
        {
            "gym-verdant-aster" => "forest", "gym-forge-ignis" => "volcano",
            "gym-tidal-mira" => "coast", "gym-tempest-zeph" => "sky",
            "gym-umbral-nyx" => "cave", "gym-iron-ferric" => "industrial",
            "gym-dragon-rhea" => "dragon", "gym-prismatic-sol" => "crystal",
            _ => null,
        };
    }

    private static BattleBackdrop HabitatScene(string id, string? theme, string variant, bool night)
    {
        var meadow = $"{BattleArt}Meadow{variant}.png";
        var resource = ResolveWildScene(BattleScenes, id, theme, variant, night, meadow);
        return new(resource, Split: resource != meadow && !resource.EndsWith("Doubles.png", StringComparison.Ordinal));
    }

    private static string ResolveWildScene(string[] resources, string habitatId, string? theme, string variant, bool night, string fallback)
    {
        // Prefer a layout-specific sheet, then widen the shared platforms.
        return Find(habitatId, variant) ?? Find(theme, variant)
            ?? (variant.Length == 0 ? null : Find(habitatId, "") ?? Find(theme, "")) ?? fallback;

        string? Find(string? key, string suffix)
        {
            if (string.IsNullOrEmpty(key)) return null;
            var prefix = BattleArt + key;
            if (night && Array.IndexOf(resources, $"{prefix}Night{suffix}.png") >= 0) return $"{prefix}Night{suffix}.png";
            var normal = $"{prefix}{suffix}.png";
            return Array.IndexOf(resources, normal) >= 0 ? normal : null;
        }
    }

    private void DrawBattleEnvironment(Vector2 min, Vector2 size)
    {
        if (battleMoveEffects?.Conditions is not { } field) return;
        var draw = ImGui.GetWindowDrawList();
        var end = min + size;
        var terrain = field.Terrain switch
        {
            "Psychic Terrain" => 0x789550ffu, "Grassy Terrain" => 0x784bd643u,
            "Misty Terrain" => 0x78ed8affu, "Electric Terrain" => 0x782deaffu, _ => 0u
        };
        if (terrain != 0) draw.AddRectFilledMultiColor(min + new Vector2(0, size.Y * .37f), end, 0, 0, terrain, terrain);
        if (field.Weather is not { } weather) return;
        var (art, tint, speed, drift, width) = weather.Id switch
        {
            "RainDance" or "PrimordialSea" => ("battle/rain", 0x44754223u, 1.15f, -.21f, 20f),
            "Snow" => ("battle/snowflakes", 0x36ffe6bdu, .16f, .075f, 17f),
            "Hail" => ("battle/hail", 0x41ffe9cdu, .8f, -.12f, 15f),
            "Sandstorm" => ("battle/mud_sand_0", 0x5341a3e2u, .12f, -.70f, 8f),
            "SunnyDay" or "DesolateLand" => ("", 0x5c52cbffu, 0f, 0f, 0f),
            "DeltaStream" => ("battle/snowflakes", 0x3067c9a8u, .09f, .62f, 10f),
            _ => ("", 0x58ede3dbu, 0f, 0f, 0f)
        };
        draw.AddRectFilledMultiColor(min, end, tint, tint, tint & 0x1fffffff, tint & 0x1fffffff);
        if (art.Length == 0 || !SpriteAnimationsEnabled || EmeraldUi.Texture is not { } sheet) return;
        var time = ImGui.GetTime();
        static float Cycle(double n) => (float)(n - Math.Floor(n));
        var scale = CompanionScale;
        var count = Math.Clamp((int)(size.X * size.Y / (9500 * scale * scale)), 12, 72);
        for (var i = 0; i < count; i++)
        {
            var t = time * (.75 + i % 7 * .064);
            var position = new Vector2(Cycle(.618 * i + t * drift), Cycle(.3573 * i + t * speed));
            var side = width * scale * (.7f + .1f * (i % 5));
            if (EmeraldAtlas.Region(art, Cycle(t * .6 + i * .13), out var region))
                DrawSpriteRegion(sheet, region, min + position * (size + new Vector2(side)) - new Vector2(side), new(side), 0xb0ffffff, false);
        }
    }

    private (bool Caught, bool NewForm) WildRegistration(string appearance, HabitatDto? area)
    {
        if (IsSpeciesRegistered(appearance)) return (true, false);
        if (area is null || area.Species.Contains(appearance) || SpeciesDisplayCatalog.Get(appearance) is not { } form ||
            !area.Species.Contains(form.BaseSpecies) || !IsSpeciesRegistered(form.BaseSpecies)) return (false, false);
        return (true, true);
    }

    private (bool Caught, bool NewForm) BattleRegistration(string appearance, bool captured)
    {
        if (captured) return (true, false);
        var area = trainer?.ActiveEncounter is { TerritoryId: > 0 } encounter && encounter.TerritoryId == loadedTerritory ? habitat : null;
        return WildRegistration(appearance, area);
    }
}
