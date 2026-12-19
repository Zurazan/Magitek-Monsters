using System;
using System.Collections.Generic;
using System.Linq;
using MagitekMonsters.Models;

namespace MagitekMonsters.Services;

public readonly record struct OnlineLobbyLayout(bool SideBySide, float SetupWidth, float TeamWidth, float SetupHeight, float TeamHeight, float Gap);

public static class PvpPresentation
{
    public static bool PendingInvitation(DirectChallengeDto invitation, DateTimeOffset now) =>
        invitation.Status == "pending" && DateTimeOffset.TryParse(invitation.ExpiresAt, out var expires) && expires > now;

    public static int BattleLevel(PvpFormatDto format) => Math.Clamp(format.AdjustLevel ?? format.AdjustLevelDown ?? format.MaxLevel, 1, 100);
    public static string FormatName(PvpFormatDto format) => format.Id switch
    {
        "gen9nationaldex" => "National Dex",
        "gen9ou" => "Gen 9 OU",
        _ => format.Name.StartsWith("[Gen 9] ", StringComparison.Ordinal) ? format.Name[8..] : format.Name
    };

    public static string FormatHint(PvpFormatDto format) => format.Id switch
    {
        "gen9nationaldex" => "Includes older Pokémon and moves.",
        "gen9ou" => "Scarlet & Violet with a stricter ban list.",
        _ when format.Rules.Contains("sametypeclause") => "All Pokémon share one type.",
        _ when format.Rules.Contains("littlecup") => "First-stage Pokémon that can evolve.",
        _ when format.PickedTeamSize is int picks => $"Bring up to {format.MaxTeamSize} and pick {picks}.",
        _ => ShortTeamRule(format)
    };

    public static string ShortTeamRule(PvpFormatDto format)
    {
        var mode = format.GameType == "doubles" ? "Doubles" : "Singles";
        var size = format.MinTeamSize == format.MaxTeamSize ? format.MaxTeamSize.ToString() : $"{format.MinTeamSize} to {format.MaxTeamSize}";
        var pick = format.PickedTeamSize is int n ? $", pick {n}" : " Pokémon";
        return $"{mode} · Lv. {BattleLevel(format)} · Bring {size}{pick}";
    }
    public static string TeamRule(PvpFormatDto format)
    {
        var size = format.MinTeamSize == format.MaxTeamSize ? format.MaxTeamSize.ToString() : $"{format.MinTeamSize}-{format.MaxTeamSize}";
        var selection = format.PickedTeamSize is int picked ? $"Pick {picked} to battle." : "All registered Pokémon can battle.";
        return $"Bring {size} Pokémon. {selection}";
    }
    public static string LevelRule(PvpFormatDto format) => $"All battle Pokémon sync to Lv. {BattleLevel(format)}";

    public static OnlineLobbyLayout Lobby(float width, float height, float scale)
    {
        width = float.IsFinite(width) ? Math.Max(1, width) : 1;
        height = float.IsFinite(height) ? Math.Max(1, height) : 1;
        scale = float.IsFinite(scale) ? Math.Clamp(scale, 0.5f, 4f) : 1;
        var gap = Math.Min(10 * scale, Math.Min(width, height) / 4);
        var stadium = width >= 620 * scale && height >= 455 * scale;
        var wide = !stadium && width >= 540 * scale;
        var setupWidth = wide ? Math.Min(260 * scale, width * 0.38f) : width;
        var setupHeight = stadium ? Math.Min(295 * scale, height * .43f) : wide ? height : Math.Min(210 * scale, height * 0.4f);
        return new(wide, setupWidth, wide ? Math.Max(1, width - setupWidth - gap) : width,
            setupHeight, wide ? height : Math.Max(1, height - setupHeight - gap), gap);
    }

    public static void PrepareOrder(List<int> order, int rosterCount, int chosenCount, bool newBattle)
    {
        rosterCount = Math.Clamp(rosterCount, 0, 6);
        chosenCount = Math.Clamp(chosenCount, 0, rosterCount);
        if (newBattle) { order.Clear(); if (chosenCount == rosterCount) order.AddRange(Enumerable.Range(1, rosterCount)); }
        var seen = new HashSet<int>();
        order.RemoveAll(slot => slot < 1 || slot > rosterCount || !seen.Add(slot));
        if (order.Count > chosenCount) order.RemoveRange(chosenCount, order.Count - chosenCount);
    }

    public static void Pick(List<int> order, int slot, int rosterCount, int chosenCount)
    {
        if (slot < 1 || slot > rosterCount || chosenCount < 1 || chosenCount > rosterCount) return;
        var index = order.IndexOf(slot);
        if (chosenCount == rosterCount) { if (index >= 0) order.RemoveAt(index); order.Insert(0, slot); }
        else if (index >= 0) order.RemoveAt(index);
        else if (order.Count < chosenCount) order.Add(slot);
    }

    public static void Move(List<int> order, int index, int direction)
    {
        var target = index + direction;
        if (index < 0 || index >= order.Count || target < 0 || target >= order.Count || Math.Abs(direction) != 1) return;
        (order[index], order[target]) = (order[target], order[index]);
    }
}
