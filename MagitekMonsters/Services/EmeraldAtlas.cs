using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Text.Json;
using SixLabors.ImageSharp;
using SixLabors.ImageSharp.PixelFormats;

namespace MagitekMonsters.Services;

internal static class EmeraldAtlas
{
    internal const string TextureName = "MagitekMonsters.EmeraldUi.png";
    private static readonly Dictionary<string, int[]> Frames = ReadFrames();
    private static readonly Dictionary<string, SpriteRegion> TypeBadges = ReadTypeBadges("type/");
    private static readonly Dictionary<string, SpriteRegion> TeraBadges = ReadTypeBadges("tera/");
    private static readonly ConcurrentDictionary<string, (int[]? Standard, int[]? Female)> Miniatures = new(StringComparer.Ordinal);

    private static Dictionary<string, int[]> ReadFrames()
    {
        using var index = typeof(EmeraldAtlas).Assembly.GetManifestResourceStream("MagitekMonsters.EmeraldUi.json")!;
        return new(JsonSerializer.Deserialize<Dictionary<string, int[]>>(index)!, StringComparer.OrdinalIgnoreCase);
    }

    internal static Image<Rgba32> Load()
    {
        using var image = typeof(EmeraldAtlas).Assembly.GetManifestResourceStream(TextureName)!;
        return Image.Load<Rgba32>(image);
    }

    internal static bool Region(string key, float progress, out SpriteRegion region)
    {
        region = default;
        if (!Frames.TryGetValue(key, out var f)) return false;
        var frame = Math.Clamp((int)(progress * f[4]), 0, f[4] - 1);
        region = Frame(f, frame);
        return true;
    }

    internal static bool TypeRegion(string type, bool tera, out SpriteRegion region) =>
        (tera ? TeraBadges : TypeBadges).TryGetValue(type, out region);

    private static Dictionary<string, SpriteRegion> ReadTypeBadges(string prefix)
    {
        var badges = new Dictionary<string, SpriteRegion>(StringComparer.OrdinalIgnoreCase);
        foreach (var (key, frames) in Frames)
            if (key.StartsWith(prefix, StringComparison.Ordinal)) badges.Add(key[prefix.Length..], Frame(frames, 0));
        return badges;
    }

    internal static bool MiniatureRegion(string species, bool female, bool secondPose, out SpriteRegion region)
    {
        if (!Miniatures.TryGetValue(species, out var poses))
        {
            var id = SpriteNames.Normalize(species);
            poses = (Frames.GetValueOrDefault("mini/" + id), Frames.GetValueOrDefault("mini-f/" + id));
            if (Miniatures.Count < 4096) Miniatures.TryAdd(species, poses);
        }
        var frames = (female ? poses.Female : null) ?? poses.Standard;
        region = frames is null ? default : Frame(frames, secondPose ? frames[4] - 1 : 0);
        return frames is not null;
    }

    private static SpriteRegion Frame(int[] frames, int index) =>
        new(frames[0] + index * (frames[2] + 2), frames[1], frames[2], frames[3]);
}
