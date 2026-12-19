using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using MagitekMonsters.Models;
using MagitekMonsters.Services;

namespace MagitekMonsters.Windows;

public sealed partial class MainWindow
{
    private static int DefeatCap(IEnumerable<PokemonDto> team) =>
        PveLossRules.Cap(team.Select(pokemon => pokemon.Level).DefaultIfEmpty(1).Max());

    private void DrawPveDefeatNotice(IEnumerable<PokemonDto> team) => DrawPveDefeatNotice(DefeatCap(team));

    private void DrawPveDefeatNotice(int cap)
    {
        if (trainer is null || cap <= 0) return;
        ImGui.PushStyleColor(ImGuiCol.Text, PokemonOrange);
        ImGui.TextWrapped($"Defeat or forfeit: ¥ {PveLossRules.Loss(trainer.Currency, cap):N0} at your current balance (5%, capped at ¥ {cap:N0}).");
        if (ImGui.IsItemHovered()) ImGui.SetTooltip("Rounded down, minimum ¥1 when you have money. Successfully escaping a wild battle costs nothing.");
        ImGui.PopStyleColor();
    }

    private Vector2 DrawWildDefeatCost(Vector2 corner)
    {
        var scale = CompanionScale;
        var cap = DefeatCap(trainer!.Party);
        var label = $"¥ {PveLossRules.Loss(trainer.Currency, cap):N0} on defeat";
        var padding = new Vector2(9, 5) * scale;
        var size = ImGui.CalcTextSize(label) + padding * 2;
        var start = corner + new Vector2(-size.X - 10 * scale, 10 * scale);
        var draw = ImGui.GetWindowDrawList();
        draw.AddRectFilled(start, start + size, ImGui.GetColorU32(CommandNavy with { W = .90f }), 4 * scale);
        draw.AddText(start + padding, ImGui.GetColorU32(new Vector4(1f, .86f, .57f, 1)), label);
        if (ImGui.IsMouseHoveringRect(start, start + size))
            ImGui.SetTooltip($"Losing costs {PveLossRules.Percent}% of your balance, capped at ¥ {cap:N0}.\nRounded down, minimum ¥1 if you have money. Escaping is free.");
        return new(start.X, start.Y + size.Y);
    }
}
