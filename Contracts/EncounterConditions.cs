namespace MagitekMonsters.Contracts;

public readonly record struct EncounterConditions(int Minute, string? Weather)
{
    public static int EorzeaMinute(DateTimeOffset now) => (int)(now.ToUnixTimeMilliseconds() * 60 / 175000 % 1440);

    private readonly (string Name, string[] Types) period = Minute switch
    {
        >= 360 and < 600 => ("Morning", ["Grass", "Flying", "Bug"]),
        >= 600 and < 960 => ("Day", ["Normal", "Fire", "Fighting"]),
        >= 960 and < 1080 => ("Evening", ["Fairy", "Psychic"]),
        _ => ("Night", ["Ghost", "Dark"])
    };

    public string Period => period.Name;
    public string[] TimeTypes => period.Types;
    public string[] WeatherBoost { get; } = WeatherTypes(Weather);

    public static string[] WeatherTypes(string? weather) => weather switch
    {
        "Rain" or "Showers" => ["Water", "Electric"],
        "Thunder" or "Thunderstorms" => ["Electric"],
        "Snow" or "Blizzards" => ["Ice"],
        "Fog" => ["Ghost", "Dark"],
        "Heat Waves" => ["Fire", "Ground"],
        "Wind" or "Gales" or "Strong Winds" => ["Flying"],
        "Clear Skies" => ["Grass", "Bug"],
        _ => []
    };

    public int Weight(IReadOnlyList<string> types)
    {
        var weatherMatch = false;
        var timeMatch = false;
        for (var i = 0; i < types.Count; i++)
        {
            weatherMatch |= Array.IndexOf(WeatherBoost, types[i]) >= 0;
            timeMatch |= Array.IndexOf(TimeTypes, types[i]) >= 0;
        }
        return 1 + (weatherMatch ? 1 : 0) + (timeMatch ? 1 : 0);
    }
}
