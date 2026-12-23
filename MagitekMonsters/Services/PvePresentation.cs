using System;
using System.Collections.Generic;
using System.Linq;
using MagitekMonsters.Models;

namespace MagitekMonsters.Services;

public readonly record struct PveBoardGrid(bool Split, int ListColumns, float RowHeight);

public static class PvePresentation
{
    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<IReadOnlyList<OpponentDto>, Dictionary<string, OpponentDto>> Index = new();
    public static OpponentDto? Find(IReadOnlyList<OpponentDto> opponents, string? id)
    {
        if (id is null) return null;
        return Index.GetValue(opponents, static list => list.DistinctBy(o => o.Id).ToDictionary(o => o.Id, StringComparer.Ordinal)).GetValueOrDefault(id);
    }

    public static readonly (string Label, string Id)[] Circuits =
    [
        ("All", "all"), ("Rookie", "rookie"), ("Bronze", "bronze"), ("Silver", "silver"),
        ("Gold", "gold"), ("Ace", "ace"), ("Master", "master")
    ];

    public static bool IndividualUnlocked(OpponentDto opponent, ISet<string> defeated) =>
        defeated.Contains(opponent.Id) || opponent.RematchOf is not null || opponent.Tier is not ("elite" or "champion");

    public static string? LockReason(OpponentDto opponent, ISet<string> defeated, IReadOnlyList<OpponentDto> opponents, bool individual = true)
    {
        List<string>? missing = null;
        foreach (var id in opponent.RequiredOpponentIds)
        {
            if (defeated.Contains(id) || id == "champion-eidolon" && MagitekMonsters.Contracts.RegionalLeagueProgress.HasChampion(defeated))
                continue;
            (missing ??= []).Add(Find(opponents, id)?.Name ?? id);
        }
        if (missing is not null) return "Defeat " + string.Join(", ", missing) + " first.";
        return !individual || IndividualUnlocked(opponent, defeated) ? null : "Earn the first victory in a League run to unlock individual rematches.";
    }

    public static string? TeamError(IReadOnlyList<PokemonDto> team, string challenge, int level) =>
        team.Count == 0 ? "Select at least one Pokémon."
        : challenge == "limited-party" && team.Count > 3 ? "Select at most three Pokémon."
        : challenge == "level-cap" && team.Any(pokemon => pokemon.Level > level) ? $"Your selected team exceeds level {level}."
        : null;

    public static PveBoardGrid Board(float width, float scale, int count)
    {
        scale = float.IsFinite(scale) ? Math.Clamp(scale, .5f, 4f) : 1;
        var available = float.IsFinite(width) ? width / scale : 0;
        var split = available >= 645;
        var columns = split || available < 335 ? 1 : available >= 530 ? 3 : 2;
        return new(split, columns, (split && count <= 5 ? 65 : 46) * scale);
    }

    public static int TeamColumns(float width, float scale, int count) =>
        Math.Clamp((int)(width / (142 * scale)), 1, count == 4 ? 2 : Math.Clamp(count, 1, 3));
}
