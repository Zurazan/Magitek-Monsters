namespace MagitekMonsters.Models;

public sealed record FieldReportDto(bool Rare, int TerritoryId, string TerritoryName, string? Species, string Type, DateTimeOffset EndsAt);

public sealed record FieldReportsDto(DateTimeOffset ServerTime, FieldReportDto[] Reports, int RefreshAfterSeconds = 60);
