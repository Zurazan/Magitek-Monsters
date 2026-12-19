using System;
using System.Collections.Concurrent;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Text.Json;
using System.Threading.Tasks;
using MagitekMonsters.Models;
using MagitekMonsters.Services;

namespace MagitekMonsters.Windows;

public sealed partial class MainWindow
{
    private static readonly (string Id, string Label, string Description)[] BuildStats =
    [
        ("hp", "HP", "How much damage this Pokémon can take before fainting."),
        ("atk", "Attack", "Strength of physical attacks."),
        ("def", "Defense", "Resistance to physical attacks."),
        ("spa", "Sp. Atk", "Strength of special attacks."),
        ("spd", "Sp. Def", "Resistance to special attacks."),
        ("spe", "Speed", "Usually determines who moves first within the same priority bracket.")
    ];
    private readonly ConcurrentDictionary<string, (string Stamp, PokemonBuildDto Build)> pokemonBuilds = new();
    private readonly ConcurrentDictionary<string, DateTimeOffset> buildRetryAt = new();
    private ConditionalWeakTable<PokemonDto, PokemonBuildStamp>? pokemonBuildStamps;
    private sealed record PokemonBuildStamp(string Value);
    private void ResetPokemonBuildCache()
    {
        pokemonBuilds?.Clear(); buildRetryAt?.Clear(); pokemonBuildStamps = null;
    }
    private PokemonBuildDto? GetPokemonBuild(PokemonDto pokemon)
    {
        if (pokemon.TradeLockId is not null) return null;
        var stamps = pokemonBuildStamps ??= new();
        if (!stamps.TryGetValue(pokemon, out var saved)) saved = stamps.GetValue(pokemon, static value => new(JsonSerializer.Serialize(value)));
        var stamp = saved.Value;
        if (pokemonBuilds.TryGetValue(pokemon.Id, out var cached) && cached.Stamp == stamp)
            return cached.Build;
        if (!busy && !backgroundRefreshing && (!buildRetryAt.TryGetValue(pokemon.Id, out var retryAt) || DateTimeOffset.UtcNow >= retryAt))
            LoadPokemonBuild(pokemon.Id, stamp);
        return null;
    }
    private void LoadPokemonBuild(string pokemonId, string stamp) => RunBackground(async token =>
    {
        var build = await plugin.Api.GetPokemonBuild(pokemonId, token);
        return () =>
        {
            pokemonBuilds[pokemonId] = (stamp, build);
            if (pokemonBuilds.Count > 64)
                foreach (var id in pokemonBuilds.Keys.Where(id => id != pokemonId).Take(pokemonBuilds.Count - 64)) pokemonBuilds.TryRemove(id, out _);
            buildRetryAt.TryRemove(pokemonId, out _);
        };
    }, () => { }, until =>
    {
        var minimum = DateTimeOffset.UtcNow.AddSeconds(15);
        if (until < minimum) until = minimum;
        if (!buildRetryAt.TryGetValue(pokemonId, out var previous) || until > previous) buildRetryAt[pokemonId] = until;
    }, deferLiveUpdates: false);

    private async Task TeachMove(string pokemonId, string itemId, string? forgetMove)
    {
        trainer = await InSession(plugin.Api.TeachMove(pokemonId, itemId, forgetMove, disposeCancellation.Token));
        SetStatus($"Learned {CatalogItem(itemId)?.Move ?? "the selected move"}. The license remains available.");
    }
}
