using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Utility;
using MagitekMonsters.Models;
using MagitekMonsters.Services;

namespace MagitekMonsters.Windows;

public sealed partial class MainWindow
{
    private static readonly Vector4 CompanionAccent = new(0.65f, 0.76f, 1f, 1f);
    private static readonly Vector4 CompanionMuted = new(0.70f, 0.70f, 0.74f, 1f);
    private static readonly Vector4 CompanionSurface = new(0.13f, 0.13f, 0.14f, 1f);
    private static float CompanionScale => Math.Max(ImGuiHelpers.GlobalScale, ImGui.GetTextLineHeight() / 17f);
    private static readonly Vector4 CompanionPanelSurface = new(0.133f, 0.141f, 0.169f, 1f);
    private static readonly Vector4 CompanionPanelBorder = new(0.212f, 0.235f, 0.282f, 1f);

    private static void DrawCompanionPanel(string id, Vector2 padding, Action content)
    {
        ImGui.PushStyleVar(ImGuiStyleVar.CellPadding, padding);
        ImGui.PushStyleColor(ImGuiCol.TableBorderStrong, CompanionPanelBorder);
        if (ImGui.BeginTable(id, 1, ImGuiTableFlags.SizingStretchSame | ImGuiTableFlags.BordersOuter))
        {
            ImGui.TableNextColumn();
            ImGui.TableSetBgColor(ImGuiTableBgTarget.RowBg0, ImGui.GetColorU32(CompanionPanelSurface));
            content();
            ImGui.EndTable();
        }
        ImGui.PopStyleColor();
        ImGui.PopStyleVar();
    }

    internal static void SameLineIfFits(string label, float right)
    {
        if (ImGui.GetItemRectMax().X + ImGui.GetStyle().ItemSpacing.X + ImGui.CalcTextSize(label).X + 2 * ImGui.GetStyle().FramePadding.X <= right) ImGui.SameLine();
    }
    private string? selectedPartyPokemon;
    private string? releasePokemonId;
    private bool requestRelease;
    private ShopItemDto? pendingPurchase;
    private int pendingPurchaseQuantity;
    private bool requestPurchase;

    private static void DrawClippedText(string text, float width, Vector4 color)
    {
        var min = ImGui.GetCursorScreenPos();
        var size = new Vector2(Math.Max(1, width), ImGui.GetTextLineHeight());
        ImGui.Dummy(size);
        var draw = ImGui.GetWindowDrawList();
        draw.PushClipRect(min, min + size, true);
        draw.AddText(min, ImGui.GetColorU32(color), text);
        draw.PopClipRect();
        if (ImGui.IsItemHovered() && ImGui.CalcTextSize(text).X > width) ImGui.SetTooltip(text);
    }

    private static void DrawCenteredCompanionText(string text, Vector4 color)
    {
        ImGui.SetCursorPosX(ImGui.GetCursorPosX() + Math.Max(0, (ImGui.GetContentRegionAvail().X - ImGui.CalcTextSize(text).X) / 2));
        ImGui.TextColored(color, text);
    }

    private static bool DrawCompanionSegment(string label, bool selected, float width)
    {
        ImGui.PushStyleColor(ImGuiCol.Button, selected ? new Vector4(0.20f, 0.25f, 0.33f, 1) : new Vector4(0.16f, 0.16f, 0.18f, 1));
        ImGui.PushStyleColor(ImGuiCol.Text, selected ? CompanionAccent : CompanionMuted);
        var clicked = ImGui.Button(label, new Vector2(width, 30 * CompanionScale));
        ImGui.PopStyleColor(2);
        return clicked;
    }

    private LeagueVitalDto? CompanionVital(PokemonDto pokemon)
    {
        if (battle is { Status: "active", FrontierId: null } && battle.PartyVitals.FirstOrDefault(entry => entry.PokemonId == pokemon.Id) is { } live) return live;
        if (LeagueBusy && trainer?.LeagueRun?.Vitals.FirstOrDefault(entry => entry.PokemonId == pokemon.Id) is { } league) return league;
        return pokemon.Vitals;
    }

    private static bool NeedsRest(PokemonDto pokemon) => pokemon.Vitals is { } vital
        && (vital.Hp < vital.MaxHp || vital.Status.Length > 0 || vital.Moves.Any(move => move.Pp < move.MaxPp));

    private static string HealthStatus(LeagueVitalDto vital) => vital.Hp == 0 ? " / Fainted" : vital.Status.Length > 0 ? $" / {vital.Status.ToUpperInvariant()}" : "";

    private void DrawReleaseConfirmation()
    {
        if (requestRelease) { ImGui.OpenPopup("Release Pokémon?"); requestRelease = false; }
        if (!BeginConfirmationModal("Release Pokémon?")) return;
        var pokemon = ObserveStorageOwner()?.Find(releasePokemonId);
        if (pokemon is null || pokemon.PartySlot is not null) { ImGui.CloseCurrentPopup(); EndConfirmationModal(); return; }
        ImGui.TextWrapped($"Release {pokemon.Nickname} permanently?");
        ImGui.TextWrapped("This cannot be undone. Its held item returns to your bag.");
        if (DrawConfirmationActions("Confirm release", PokemonRed,
            BoxedReleaseLocked || StorageBrowser.ReleaseProtected(pokemon), "Keep Pokémon"))
        {
            ImGui.CloseCurrentPopup();
            Run(() => ReleasePokemon(pokemon.Id, pokemon.Nickname), $"Releasing {pokemon.Nickname}...");
        }
        EndConfirmationModal();
    }
}
