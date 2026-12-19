namespace MagitekMonsters.Models;

public sealed record ResearchHabitat(int Id, string Name, string Region, int Size);

public sealed record HabitatEntry(ResearchHabitat Area, int Caught)
{
    public bool Complete => Caught == Area.Size;
}

public sealed record HabitatRegion(string Name, HabitatEntry[] Areas)
{
    public int Completed { get; } = Areas.Count(entry => entry.Complete);
    public int Registered { get; } = Areas.Sum(entry => entry.Caught);
    public int Total { get; } = Areas.Sum(entry => entry.Area.Size);
}

public sealed record HabitatAward(string Id, string Name, string Requirement, int Progress, int Target)
{
    public bool Earned => Target > 0 && Progress >= Target;
}

public sealed class HabitatJournal
{
    public HabitatRegion[] Regions { get; }
    public HabitatAward[] Awards { get; }
    public int Completed { get; }
    public int Total { get; }

    public HabitatJournal(IReadOnlyList<ResearchHabitat> areas, byte[] counts)
    {
        if (counts.Length != areas.Count) areas = [];
        Regions = areas.Select((area, index) => new HabitatEntry(area, counts[index]))
            .GroupBy(entry => entry.Area.Region).Select(region => new HabitatRegion(region.Key,
                region.OrderBy(entry => entry.Area.Name, StringComparer.Ordinal).ToArray())).ToArray();
        Total = areas.Count;
        Completed = Regions.Sum(region => region.Completed);
        Awards = Total == 0 ? [] :
        [
            new("field-researcher", "Field Researcher", "Complete one permanent habitat.", Math.Min(1, Completed), 1),
            new("eorzean-naturalist", "Eorzean Naturalist", "Complete every habitat in three regions.",
                Math.Min(3, Regions.Count(region => region.Completed == region.Areas.Length)), 3),
            new("master-ecologist", "Master Ecologist", "Complete every permanent habitat.", Completed, Total)
        ];
    }
}
