using System;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using MagitekMonsters.Models;

namespace MagitekMonsters.Windows;

public sealed partial class MainWindow
{
    private static string SweetDecoration(string appearance)
    {
        if (!appearance.StartsWith("Alcremie-", StringComparison.Ordinal)) return string.Empty;
        var decoration = appearance[(appearance.LastIndexOf('-') + 1)..];
        return decoration is "Strawberry" or "Love" or "Berry" or "Clover" or "Flower" or "Star" or "Ribbon" ? decoration : string.Empty;
    }

    private void DrawAlcremieBadgeAt(string appearance, Vector2 size, Vector2 max)
    {
        var decoration = SweetDecoration(appearance);
        if (decoration.Length == 0) return;
        var edge = Math.Clamp(Math.Min(size.X, size.Y) * 0.4f, 14f, 32f);
        var min = max - new Vector2(edge, edge);
        var draw = ImGui.GetWindowDrawList();
        draw.AddRectFilled(min, max, ImGui.GetColorU32(new Vector4(0.08f, 0.1f, 0.15f, 0.92f)), 4f);
        DrawItemImageAt(decoration.ToLowerInvariant() + "sweet", min, new Vector2(edge));
        if (ImGui.IsMouseHoveringRect(min, max)) ImGui.SetTooltip(decoration + " Sweet decoration");
    }

    private void DrawAlcremieDetails(PokemonDto pokemon)
    {
        if (pokemon.Species != "Alcremie" || !ImGui.TreeNode($"Cream & decoration##Alcremie{pokemon.Id}")) return;
        DrawPokemonImage(pokemon.Appearance, pokemon.Shiny, new Vector2(64, 64), pokemon.Gender);
        ImGui.SameLine(); ImGui.BeginGroup();
        ImGui.TextColored(PokemonBlue, pokemon.Form.Length == 0 ? "Vanilla Cream" : pokemon.Form.Replace('-', ' '));
        ImGui.TextColored(PokemonYellow, pokemon.AlcremieDecoration + " Sweet");
        ImGui.TextWrapped("Chosen when Milcery evolved. Cream and decoration are permanent; held items do not change them.");
        ImGui.EndGroup();
        ImGui.TreePop();
    }
}
