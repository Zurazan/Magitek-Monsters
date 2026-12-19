using System;
using System.Collections.Generic;

namespace MagitekMonsters.Models;

public sealed class RankedHallDto
{
    public List<HallSeasonDto> Seasons { get; set; } = [];
    public string SeasonId { get; set; } = "";
    public List<HallEntryDto> Entries { get; set; } = [];
}

public sealed record HallSeasonDto(string Id, string Name, bool Active);
public sealed record HallEntryDto(int Place, string Rank, int Points, int Wins, int Losses, int Draws, TrainerProfileDto? Card);
public sealed record LeagueVictoryDto(string RegionId, string RegionName, string CircuitId, string CircuitName,
    bool Rematch, DateTimeOffset CompletedAt, List<LeagueWinnerDto> Team);
public sealed record LeagueWinnerDto(string Species, string Form, string Name, string Nickname, bool Shiny, int Level, string HeldItem, string Gender = "");
