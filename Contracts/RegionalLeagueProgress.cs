using System;
using System.Collections.Generic;

namespace MagitekMonsters.Contracts;

public static class RegionalLeagueProgress
{
    public static bool HasChampion(IEnumerable<string> clears, string? regionId = null)
    {
        const string prefix = "regional-";
        const string champion = "-champion-";
        foreach (var id in clears)
        {
            if (id == "champion-eidolon" && regionId is null or "kanto") return true;
            if (!id.StartsWith(prefix, StringComparison.Ordinal)) continue;
            var entry = id.AsSpan(prefix.Length);
            var end = entry.IndexOf('-');
            if (end < 0 || regionId is not null && !entry[..end].SequenceEqual(regionId)) continue;
            var role = entry[end..];
            if (role.Length > champion.Length && role.StartsWith(champion, StringComparison.Ordinal)) return true;
        }
        return false;
    }
}
