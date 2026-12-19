using System;

namespace MagitekMonsters.Services;

public readonly record struct AdventureGrid(int Columns, float CardHeight, float GridHeight, float ActionHeight, bool StackedActions);

public static class AdventureLayout
{
    public static float ShortcutHeight(float scale, float lineHeight) => Math.Max(54 * scale, 2 * lineHeight + 20 * scale);

    public static AdventureGrid FieldGuide(float width, float height, float scale, float lineHeight, int speciesCount)
    {
        width = float.IsFinite(width) ? Math.Max(1, width) : 1;
        height = float.IsFinite(height) ? Math.Max(1, height) : 1;
        scale = float.IsFinite(scale) ? Math.Clamp(scale, 0.5f, 4f) : 1;
        lineHeight = float.IsFinite(lineHeight) ? Math.Max(1, lineHeight) : 17 * scale;
        var columns = (int)Math.Clamp(width / (176 * scale), 1, 4);
        var card = Math.Max(70 * scale, 30 * scale + 2 * lineHeight);
        var stacked = width < 600 * scale;
        var actions = ShortcutHeight(scale, lineHeight) * (stacked ? 2 : 1) + (stacked ? 16 : 8) * scale;
        var rows = Math.Max(1, (Math.Max(0, speciesCount) + (long)columns - 1) / columns);
        var natural = rows * (card + 6 * scale) + 4 * scale;
        var grid = Math.Max(80 * scale, Math.Min(natural, height - actions - 8 * scale));
        return new AdventureGrid(columns, card, (float)grid, actions, stacked);
    }

    public static double Probability(int weight, int total, bool targeting, bool selected, bool guaranteed, bool visitor)
    {
        if (guaranteed) return selected ? 1 : 0;
        var chance = (double)weight / Math.Max(1, total);
        if (targeting) chance = (selected ? .65 : 0) + .35 * chance;
        return visitor ? .8 * chance : chance;
    }
}

