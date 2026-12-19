namespace MagitekMonsters.Services;

public static class ProtocolInfo
{
    public const string Version = "41";
    public const string ProtocolHeader = "X-MagitekMonsters-Protocol-Version";
    public const string ClientHeader = "X-MagitekMonsters-Client-Version";
    public const string ChangeHeader = "X-MagitekMonsters-Change-Id";
    public const string ShopHeader = "X-MagitekMonsters-Shop";
    public const string CatalogHeader = "X-MagitekMonsters-Catalog-Version";
    public const string StorageVersionHeader = "X-MagitekMonsters-Storage-Version";
    public const string GiftsVersionHeader = "X-MagitekMonsters-Gifts-Version";
    public const string OptionsVersionHeader = "X-MagitekMonsters-Options-Version";
    public const string PartyOptionsVersionHeader = "X-MagitekMonsters-Party-Options-Version";
    public const string BoxedOptionsVersionHeader = "X-MagitekMonsters-Boxed-Options-Version";
    public const string OptionsDeltaHeader = "X-MagitekMonsters-Options-Delta";
    public const string OptionsDeltaVersion = "1";
    public const string StorageDeltaHeader = "X-MagitekMonsters-Storage-Delta";
    public const string StorageDeltaVersion = "1";
    public const string StorageReplacementDeltaVersion = "2";
    public const string StorageTeamDeltaVersion = "3";
    public const string StorageEditDeltaVersion = "4";

    public static string? StorageDeltaFor(string method, string path, bool includesParty = false)
    {
        bool Route(string prefix, string suffix) => path.StartsWith(prefix, System.StringComparison.Ordinal)
            && path.EndsWith(suffix, System.StringComparison.Ordinal);
        if (method == "GET" && path == "/api/me") return StorageTeamDeltaVersion;
        if (method == "DELETE" && Route("/api/pokemon/", "")) return StorageDeltaVersion;
        if (method != "POST") return null;
        if (Route("/api/teams/", "/apply")) return StorageTeamDeltaVersion;
        if (path == "/api/storage/batch") return includesParty ? StorageReplacementDeltaVersion : StorageDeltaVersion;
        if (path is "/api/pokemon/held-item" or "/api/items/train"
            or "/api/items/ev-plan/apply" or "/api/items/rare-candy" or "/api/moves/teach" or "/api/moves/relearn"
            or "/api/pokemon/evolve" or "/api/pokemon/form"
            || Route("/api/pokemon/", "/collection") || Route("/api/moves/", "/resolve")) return StorageEditDeltaVersion;
        return path is "/api/storage/move" or "/api/storage/box" or "/api/prize-exchange/redeem"
            or "/api/collection-exchange/redeem" or "/api/frontier/redeem" || Route("/api/gifts/", "/claim")
            ? StorageDeltaVersion : null;
    }
}
