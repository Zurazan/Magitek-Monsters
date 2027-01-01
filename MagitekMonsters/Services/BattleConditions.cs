using System;
using System.Collections.Generic;
using System.Linq;

namespace MagitekMonsters.Services;

[Flags]
internal enum BattleScreens
{
    None = 0, Reflect = 1, LightScreen = 2, AuroraVeil = 4,
}

// Track only information revealed in the player's battle log.
public sealed class BattleConditions
{
    private readonly Dictionary<(int Side, string Name), (int Start, int Turns)> effects = [];
    private int turn;
    public string? Terrain { get; private set; }
    public static string? WeatherName(string id) => id switch
    {
        "SunnyDay" => "Sun", "RainDance" => "Rain", "Hail" => "Hail", "Snow" => "Snow", "Sandstorm" => "Sandstorm",
        "DesolateLand" => "Harsh sun", "PrimordialSea" => "Heavy rain", "DeltaStream" => "Strong winds", "Fog" => "Fog",
        _ => null
    };

    public static string EffectName(string effect) => effect.StartsWith("move: ", StringComparison.Ordinal) ? effect[6..] : effect;

    public (string Id, string Label)? Weather { get; private set; }
    public string Summary { get; private set; } = "";
    public string[] Field { get; private set; } = [];
    public string[] Player { get; private set; } = [];
    public string[] Opponent { get; private set; } = [];
    public int Count => Field.Length + Player.Length + Opponent.Length;

    internal BattleScreens Screens(bool ours)
    {
        var side = ours ? 1 : 2;
        var screens = BattleScreens.None;
        if (effects.ContainsKey((side, "Reflect"))) screens |= BattleScreens.Reflect;
        if (effects.ContainsKey((side, "Light Screen"))) screens |= BattleScreens.LightScreen;
        if (effects.ContainsKey((side, "Aurora Veil"))) screens |= BattleScreens.AuroraVeil;
        return screens;
    }

    public void Read(IReadOnlyList<string> log, int start = 0)
    {
        if (start == 0)
        {
            effects.Clear();
            Terrain = null;
            Weather = null;
            turn = 0;
        }
        for (var i = start; i < log.Count; i++)
        {
            var line = log[i];
            if (line.StartsWith("|start", StringComparison.Ordinal)) turn = 1;
            if (line.StartsWith("|turn|", StringComparison.Ordinal)) int.TryParse(line.AsSpan(6), out turn);
            if (line.StartsWith("|-swapsideconditions", StringComparison.Ordinal))
            {
                var swapped = effects.Where(e => e.Key.Side != 0).ToArray();
                foreach (var e in swapped) effects.Remove(e.Key);
                foreach (var e in swapped) effects[(3 - e.Key.Side, e.Key.Name)] = e.Value;
                continue;
            }
            if (!line.StartsWith("|-field", StringComparison.Ordinal) && !line.StartsWith("|-side", StringComparison.Ordinal)
                && !line.StartsWith("|-weather|", StringComparison.Ordinal)) continue;
            var parts = line.Split('|');
            if (parts.Length < 3) continue;
            var persistent = parts.Contains("[persistent]") ? 2 : 0;
            if (parts[1] == "-weather")
            {
                if (Weather?.Id == parts[2] && parts.Contains("[upkeep]")) continue;
                if (Weather is { } old) effects.Remove((0, old.Label));
                var label = WeatherName(parts[2]);
                Weather = label is null ? null : (parts[2], label);
                if (label is not null) effects[(0, label)] = (parts.Contains("[upkeep]") ? 0 : turn,
                    parts[2] is "DesolateLand" or "PrimordialSea" or "DeltaStream" or "Fog" ? 0 : 8);
                continue;
            }
            var side = 0;
            if (parts[1] is "-sidestart" or "-sideend")
            {
                if (parts.Length < 4 || parts[2].Length < 2 || parts[2][1] is not ('1' or '2')) continue;
                side = parts[2][1] - '0';
            }
            var name = EffectName(parts[side == 0 ? 2 : 3]);
            if (parts[1] is "-fieldend" or "-sideend")
            {
                if (Terrain == name) Terrain = null;
                effects.Remove((side, name));
                continue;
            }
            if (name is "Grassy Terrain" or "Electric Terrain" or "Misty Terrain" or "Psychic Terrain")
            {
                if (Terrain is not null) effects.Remove((0, Terrain));
                Terrain = name;
            }
            else if (name is not ("Trick Room" or "Magic Room" or "Wonder Room" or "Gravity"
                or "Reflect" or "Light Screen" or "Aurora Veil" or "Tailwind")) continue;
            effects[(side, name)] = (turn, name switch
            {
                "Tailwind" => 4 + persistent, "Trick Room" or "Magic Room" or "Wonder Room" or "Gravity" => 5 + persistent,
                _ => 8
            });
        }
        Field = Labels(0);
        Player = Labels(1);
        Opponent = Labels(2);
        Summary = string.Join(" · ", effects.Keys.Where(k => k.Side == 0 && k.Name != Weather?.Label).Select(k => k.Name));
    }

    private string[] Labels(int side)
    {
        var labels = new List<string>();
        foreach (var ((owner, name), (first, duration)) in effects)
        {
            if (owner != side) continue;
            var left = first + duration - turn;
            // Screens, terrain and ordinary weather may have a hidden extender.
            var range = duration == 8 && left > 3 ? $"{left - 3} to " : "";
            labels.Add(first == 0 || turn == 0 || duration == 0 || left <= 0 ? name :
                $"{name} ({range}{left} {(left == 1 ? "turn" : "turns")})");
        }
        return labels.ToArray();
    }
}
