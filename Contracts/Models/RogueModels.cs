using System;
using System.Collections.Generic;

namespace MagitekMonsters.Models;

public static class RogueEconomy
{
    public static int PermitPrice(int rankPrice) => checked(rankPrice * 4);
}

public sealed record RogueClassDto(string Name, string Theme, string[] Base, string[] Recruits, string? Unlock,
    Dictionary<int, string> Perks)
{
    public Dictionary<int, string> PerkNames { get; set; } = [];
}
public sealed record RogueBonusDto(string Name, string Detail, string Unlock);
public sealed record RogueCatalogDto(RogueClassDto[] Classes, RogueBonusDto[] Bonuses);
public sealed record RogueProgressDto(string Name, int Level, long Experience, long NextLevel, bool Unlocked, string[] Recruited);
public sealed record RogueFeatDto(string Name, string Detail, int Value, int Target, bool Pinned);
public sealed record RogueClearDto(Guid Id, string ClassName, string Outcome, int Bosses, long Experience, int Points,
    DateTimeOffset EndedAt);
public sealed record RogueScoreDto(int Place, string TrainerCode, int Bosses, bool IsOwn);
public sealed record RogueStandingsDto(List<RogueScoreDto> Entries, RogueScoreDto? Own);
public sealed record RogueDraftDto(string ClassName, string[] Offers);
public sealed record RogueMemberDto(PokemonDto Pokemon, LeagueVitalDto Vitals)
{
    public List<RogueChoiceDto> BuildOptions { get; set; } = [];
    public List<string> NewMoves { get; set; } = [];
}
public sealed record RogueTileDto(int Id, string Kind, string Name, string Biome, string Detail, string? Species = null);
public sealed record RoguePathDto(RogueTileDto Tile, RogueTileDto[] Ahead, RogueTileDto[] Extended);
public sealed record RogueChoiceDto(string Action, string Label, string Detail = "", string? Value = null);
public sealed class RogueRunDto
{
    public Guid Id { get; set; }
    public string ClassName { get; set; } = "";
    public string Bonus { get; set; } = "";
    public string[] Perks { get; set; } = [];
    public int Leg { get; set; }
    public int StandardStages { get; set; } = 3;
    public int Bosses { get; set; }
    public int Coins { get; set; }
    public string Phase { get; set; } = "";
    public RogueTileDto? Tile { get; set; }
    public RogueTileDto? Boss { get; set; }
    public string[][] BossTypes { get; set; } = [];
    public List<RoguePathDto> Paths { get; set; } = [];
    public List<RogueMemberDto> Party { get; set; } = [];
    public RogueMemberDto? Pending { get; set; }
    public Dictionary<string, int> Bag { get; set; } = [];
    public List<RogueChoiceDto> Choices { get; set; } = [];
    public BattleSnapshotDto? Battle { get; set; }
    public string Message { get; set; } = "";
    public string CombatPerk { get; set; } = "";
}
public sealed class RogueStateDto
{
    public int Revision { get; set; }
    public int Points { get; set; }
    public int StandardStages { get; set; } = 3;
    public List<RogueProgressDto> Progress { get; set; } = [];
    public List<RogueFeatDto> Feats { get; set; } = [];
    public List<RogueDraftDto> Drafts { get; set; } = [];
    public List<RogueClearDto> History { get; set; } = [];
    public RogueRunDto? Run { get; set; }
}
