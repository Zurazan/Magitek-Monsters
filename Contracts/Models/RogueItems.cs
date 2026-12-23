namespace MagitekMonsters.Contracts;

public static class RogueItems
{
    public const int GimmighoulCoinValue = 333;

    public static int PotionRecovery(string id) => id switch
    {
        "potion" => 20,
        "superpotion" => 60,
        "hyperpotion" => 120,
        _ => 0
    };

    public static (string Name, string Description, string Category)? RunExclusive(string id) => id switch
    {
        "superpotion" => ("Super Potion", $"Restores {PotionRecovery(id)} HP to a conscious Pokémon between battles.", "healing"),
        "hyperpotion" => ("Hyper Potion", $"Restores {PotionRecovery(id)} HP to a conscious Pokémon between battles.", "healing"),
        "shellbell" => ("Shell Bell", "The holder recovers HP equal to 1/8 of the damage it deals with an attack.", "held"),
        _ => null
    };
}
