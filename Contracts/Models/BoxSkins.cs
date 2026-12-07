using MagitekMonsters.Services;

namespace MagitekMonsters.Models;

public static class BoxSkins
{
    public const string Category = "box-skin";

    public static IReadOnlyDictionary<string, string> RequiredTitles { get; } =
        new System.Collections.ObjectModel.ReadOnlyDictionary<string, string>(new Dictionary<string, string>
        {
            ["box-skin-horizon"] = "developer",
            ["box-skin-daybreak"] = "alpha-tester",
            ["box-skin-moonrise"] = "beta-tester"
        });

    public static bool IsCosmeticUnlock(string category) => category == Category || TrainerCard.IsCosmetic(category);
}
