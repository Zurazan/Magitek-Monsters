namespace MagitekMonsters.Models;

public sealed class LeaderboardDto
{
    public List<HallSeasonDto> Seasons { get; set; } = [];
    public string SeasonId { get; set; } = "";
    public string Category { get; set; } = "";
    public DateTimeOffset? EndsAt { get; set; }
    public bool? RankedFinalized { get; set; }
    public DateTimeOffset? TrackingSince { get; set; }
    public List<LeaderboardEntryDto> Entries { get; set; } = [];
    public LeaderboardEntryDto? Mine { get; set; }
}

public sealed record LeaderboardEntryDto(int Place, string? Code, int Score, bool IsMe,
    string? Rank, int Wins, int Losses, int Draws);
