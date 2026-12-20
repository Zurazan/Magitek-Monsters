using Dalamud.Game;
using FFXIVClientStructs.FFXIV.Client.Game;
using FFXIVClientStructs.FFXIV.Client.System.Framework;
using Lumina.Excel.Sheets;
using System.Collections.Generic;
using System.Globalization;
using MagitekMonsters.Models;

namespace MagitekMonsters.Services;

public sealed record EvolutionEnvironment(int EorzeaMinute, string Weather, [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)] string? TerritoryTheme, long EorzeaDay)
{
    public string? WeatherName { get; init; }
    public uint TerritoryId { get; init; }
    private bool Day => EorzeaMinute >= 360 && EorzeaMinute < 1080;
    private bool Dusk => EorzeaMinute >= 960 && EorzeaMinute < 1200;
    private bool Rain => Weather is "rain" or "showers";
    private long MoonPhase => EorzeaDay % 8;
    internal (bool Day, bool Dusk, bool Rain, string? Theme, long MoonPhase, uint TerritoryId) ReadinessKey =>
        (Day, Dusk, Rain, TerritoryTheme, MoonPhase, TerritoryId);

    public Contracts.EvolutionConditionsRequest ToRequest(bool includeTerritory = false) =>
        new(EorzeaMinute, Weather, TerritoryTheme, EorzeaDay, includeTerritory && TerritoryId != 0 ? TerritoryId : null);
    public static unsafe (EvolutionEnvironment? Environment, string Label) Read(string? territoryTheme = null)
    {
        if (!Plugin.ClientState.IsLoggedIn) return (null, "Log into FFXIV to read evolution conditions.");
        var framework = Framework.Instance();
        var weatherManager = WeatherManager.Instance();
        if (framework == null || weatherManager == null) return (null, "FFXIV conditions unavailable.");
        var time = framework->ClientTime.EorzeaTime;
        if (time <= 0) return (null, "FFXIV conditions unavailable.");
        var minute = (int)(time % 86400 / 60);
        var weatherId = weatherManager->GetCurrentWeather();
        if (weatherId == 0) return (null, "FFXIV weather unavailable.");
        var name = Plugin.DataManager.GetExcelSheet<Weather>(ClientLanguage.English).GetRow(weatherId).Name.ExtractText();
        var weather = name switch { "Rain" => "rain", "Showers" => "showers", _ => "other" };
        var period = minute >= 360 && minute < 1080 ? "Day" : "Night";
        if (minute >= 960 && minute < 1200) period += " / Dusk";
        return (new EvolutionEnvironment(minute, weather, territoryTheme, time / 86400) { WeatherName = name, TerritoryId = Plugin.ClientState.TerritoryType },
            $"FFXIV: {minute / 60:00}:{minute % 60:00} ET | {period} | {name} | {territoryTheme ?? "Survey area"} | Moon cycle {(time / 86400) % 8 + 1}/8");
    }

    public bool Matches(string? requiredTime, string? requiredWeather, List<EvolutionEnvironmentCheckDto>? checks = null)
    {
        var timeMatches = requiredTime switch
        {
            null => true,
            "day" => Day,
            "night" => !Day,
            "dusk" => Dusk,
            _ => false
        };
        if (!timeMatches || !(requiredWeather is null || requiredWeather == "rain" && Rain)) return false;
        foreach (var check in checks ?? [])
        {
            if (check.Values.Count == 0 || check.Kind == "theme" && string.IsNullOrEmpty(TerritoryTheme)) return false;
            var matches = check.Kind switch
            {
                "theme" => check.Values.Contains(TerritoryTheme!),
                "moon" => check.Values.Contains(MoonPhase.ToString()),
                "territory" => TerritoryId != 0 && check.Values.Contains(TerritoryId.ToString(CultureInfo.InvariantCulture)),
                _ => false
            };
            if (check.Negate ? matches : !matches) return false;
        }
        return true;
    }
}
