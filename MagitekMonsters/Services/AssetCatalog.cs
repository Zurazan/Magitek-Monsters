using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;

namespace MagitekMonsters.Services;

public sealed class AssetCatalog
{
    private readonly string graphicsRoot;
    private readonly string pokemonRoot;
    private readonly bool useBinarySnapshot;
    private readonly Dictionary<string, string> itemPaths = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, string> aliases = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<(string Species, bool Shiny, bool Female), string> pokemonPaths = [];
    private readonly Dictionary<string, string> typePaths = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, string> teraTypePaths = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, (SpriteRegion Region, int Width, int Height)> spriteRegions = new(StringComparer.OrdinalIgnoreCase);
    private readonly ConcurrentDictionary<(string Species, bool Shiny, bool Female), PokemonAsset> pokemonLookups = new();
    private readonly ConcurrentDictionary<(string Front, bool Shiny), string> pokemonBacks = new();
    private readonly ConcurrentDictionary<string, string> itemLookups = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, string> achievementPaths = new(StringComparer.Ordinal);
    private readonly ConcurrentDictionary<string, string> achievementLookups = new(StringComparer.Ordinal);
    private sealed record PokemonAsset(string Path, bool Exact);

    public AssetCatalog(string assemblyDirectory) : this(assemblyDirectory, useBinarySnapshot: true) { }

    internal AssetCatalog(string assemblyDirectory, bool useBinarySnapshot)
    {
        this.useBinarySnapshot = useBinarySnapshot;
        graphicsRoot = Path.GetFullPath(Path.Combine(assemblyDirectory, "Graphics"));
        pokemonRoot = Path.Combine(graphicsRoot, "pokemon") + Path.DirectorySeparatorChar;
        IsAvailable = Directory.Exists(graphicsRoot);
        foreach (var folder in new[] { "badges", "ribbons" })
        {
            var directory = Path.Combine(graphicsRoot, folder);
            if (Directory.Exists(directory))
                foreach (var file in Directory.EnumerateFiles(directory, "*.png")) achievementPaths[folder + "/" + Path.GetFileName(file)] = file;
        }
        var types = Path.Combine(graphicsRoot, "types", "emerald");
        IndexBadges(types, typePaths);
        IndexBadges(Path.Combine(types, "tera"), teraTypePaths);
        var items = Path.Combine(graphicsRoot, "items");
        if (Directory.Exists(items))
            foreach (var file in Directory.EnumerateFiles(items, "*-z--bag.png"))
                itemPaths.TryAdd(SpriteNames.Normalize(Path.GetFileNameWithoutExtension(file)), file);
        var manifest = Path.Combine(graphicsRoot, "asset-manifest.json");
        if (!File.Exists(manifest)) return;
        var metadata = LoadMetadata(manifest);
        HasBattleBacks = metadata.Pokemon.Values.Any(path => path.StartsWith("pokemon/front/", StringComparison.Ordinal));
        aliases = metadata.Aliases;
        var folders = new Dictionary<string, HashSet<string>?>(StringComparer.OrdinalIgnoreCase);
        foreach (var entry in metadata.Pokemon)
        {
            var file = AssetPath(entry.Value);
            var folder = Path.GetDirectoryName(file)!;
            if (!folders.TryGetValue(folder, out var files))
            {
                try { files = new(Directory.EnumerateFiles(folder, "*.png"), StringComparer.OrdinalIgnoreCase); }
                catch (Exception error) when (error is IOException or UnauthorizedAccessException) { files = null; }
                folders.Add(folder, files);
            }
            if (files?.Contains(file) ?? File.Exists(file)) pokemonPaths[entry.Key] = file;
        }
        foreach (var entry in metadata.Regions)
        {
            var file = AssetPath(entry.Key);
            spriteRegions[file] = (entry.Value.Region, entry.Value.Width, entry.Value.Height);
        }
    }
    public bool IsAvailable { get; }
    public bool HasBattleBacks { get; }
    public bool UsesBinarySnapshot { get; private set; }
    private AssetCatalogSnapshot LoadMetadata(string manifest)
    {
        var snapshot = Path.Combine(graphicsRoot, AssetCatalogSnapshot.FileName);
        if (useBinarySnapshot && File.Exists(snapshot))
        {
            try
            {
                using var source = new FileStream(manifest, FileMode.Open, FileAccess.Read, FileShare.Read, 64 * 1024, FileOptions.SequentialScan);
                var metadata = AssetCatalogSnapshot.Read(snapshot, SHA256.HashData(source));
                UsesBinarySnapshot = true; return metadata;
            }
            catch (InvalidDataException) { }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }
        return AssetCatalogSnapshot.FromManifest(manifest);
    }
    public bool HasItem(string itemId) => ResolveItem(itemId) is not null;
    public string Item(string itemId) => ResolveItem(itemId) ?? string.Empty;
    private static void IndexBadges(string directory, Dictionary<string, string> badges)
    {
        if (!Directory.Exists(directory)) return;
        foreach (var file in Directory.EnumerateFiles(directory, "*.png"))
            badges[Path.GetFileNameWithoutExtension(file)] = file;
    }

    public string TypeBadge(string type, bool tera = false) =>
        (tera ? teraTypePaths : typePaths).GetValueOrDefault(type, string.Empty);
    public string Achievement(string id)
    {
        if (achievementLookups.TryGetValue(id, out var cached)) return cached;
        var relative = AchievementArtwork.RelativePath(id);
        var path = relative.StartsWith("items/", StringComparison.Ordinal) ? Item(Path.GetFileNameWithoutExtension(relative))
            : achievementPaths.GetValueOrDefault(relative, string.Empty);
        if (achievementLookups.Count < 512) achievementLookups.TryAdd(id, path);
        return path;
    }
    public string PokemonFront(string species, bool shiny, string? gender = null) => Pokemon(species, shiny, gender == "F").Path;
    public string? PokemonBack(string species, bool shiny, string? gender = null)
    {
        if (!HasBattleBacks) return null;
        var front = Pokemon(species, shiny, gender == "F").Path;
        if (front.Length == 0) return null;
        var key = (front, shiny);
        if (!pokemonBacks.TryGetValue(key, out var back))
        {
            var candidate = Path.Combine(pokemonRoot, "back", shiny ? "shiny" : "", Path.GetFileName(front));
            back = File.Exists(candidate) ? candidate : string.Empty;
            if (pokemonBacks.Count < 4096) pokemonBacks.TryAdd(key, back);
        }
        return back.Length == 0 ? null : back;
    }

    private PokemonAsset Pokemon(string species, bool shiny, bool female = false)
    {
        if (pokemonLookups.TryGetValue((species, shiny, female), out var cached)) return cached;
        var key = SpriteNames.Normalize(species);
        var file = Lookup(key);
        var exact = file is not null;
        if (!exact)
        {
            var separator = species.IndexOf('-');
            if (separator > 0) file = Lookup(SpriteNames.Normalize(species[..separator]));
            file ??= Lookup("UNKNOWN") ?? string.Empty;
        }

        string? Lookup(string id) => female && pokemonPaths.TryGetValue((id, shiny, true), out var variant)
            ? variant : pokemonPaths.GetValueOrDefault((id, shiny, false));

        var result = new PokemonAsset(file!, exact);
        if (pokemonLookups.Count < 4096) pokemonLookups.TryAdd((species, shiny, female), result);
        return result;
    }
    public bool HasExactPokemon(string species, bool shiny) => Pokemon(species, shiny).Exact;
    public int PokemonPortraitRows(string path) => HasBattleBacks && spriteRegions.TryGetValue(path, out var saved)
        ? saved.Region.Y + saved.Region.Height : int.MaxValue;
    public SpriteRegion PokemonRegion(string path, int width, int height) => spriteRegions.TryGetValue(path, out var saved)
        && saved.Width == width && saved.Height == height ? saved.Region : new(0, 0, width, height);
    private string? ResolveItem(string id)
    {
        if (itemLookups.TryGetValue(id, out var cached)) return cached.Length > 0 ? cached : null;
        var key = SpriteNames.Normalize(id);
        var path = itemPaths.GetValueOrDefault(key);
        if (path is null && aliases.TryGetValue(key, out var alias)) path = itemPaths.GetValueOrDefault(alias);
        if (itemLookups.Count < 2048) itemLookups.TryAdd(id, path ?? string.Empty);
        return path;
    }
    private string AssetPath(string relative)
    {
        var file = Path.GetFullPath(Path.Combine(graphicsRoot, relative));
        if (!file.StartsWith(pokemonRoot, StringComparison.OrdinalIgnoreCase)
            || !relative.StartsWith("pokemon/", StringComparison.Ordinal) || !file.EndsWith(".png", StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("Invalid sprite path.");
        return file;
    }
}
