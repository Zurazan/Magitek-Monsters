using Dalamud.Configuration;
using System;
using System.Collections.Generic;
using MagitekMonsters.Services;

namespace MagitekMonsters;

[Serializable]
public sealed class Configuration : IPluginConfiguration
{
    public const string OfficialServerUrl = "https://magitekmonsters.lightless.media";

    public int Version { get; set; } = 1;
    public bool NotificationsEnabled { get; set; } = true;
    public bool MoveTypeHintsEnabled { get; set; } = true;
    public int FieldReportHighlights { get; set; }
    public bool ManualAdventure { get; set; }
    public Dictionary<string, HashSet<string>> SeenWildPokemon { get; set; } = new();
    public bool BattleMoveAnimationsEnabled { get; set; } = true;
    public int BattleLogRetentionDays { get; set; } = BattleLogArchive.DefaultRetentionDays;

    // Stored with Windows DPAPI.
    public string ProtectedAccessToken { get; set; } = string.Empty;

    public Dictionary<string, TrainerCardPreferences> TrainerCards { get; set; } = new();
    public Dictionary<string, CollectionWishlistPreferences> CollectionWishlists { get; set; } = new();
    public Dictionary<string, StorageSearchPreferences> StorageSearches { get; set; } = new();
    public Dictionary<string, Dictionary<string, string>> FriendNotes { get; set; } = new();
    public Dictionary<string, Dictionary<string, bool>> FriendGroups { get; set; } = new();

    public void Save() => Plugin.PluginInterface.SavePluginConfig(this);
}
