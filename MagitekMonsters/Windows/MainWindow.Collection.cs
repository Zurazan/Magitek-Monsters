using System;
using System.Collections.Generic;
using System.Collections.Concurrent;
using System.Linq;
using System.Numerics;
using System.Threading;
using System.Threading.Tasks;
using Dalamud.Bindings.ImGui;
using MagitekMonsters.Models;
using MagitekMonsters.Services;

namespace MagitekMonsters.Windows;

public sealed partial class MainWindow
{
    private string boxName = string.Empty;
    private string challengeTrainerId = string.Empty;
    private string? pendingClipboard;
    private BattleHelpDto? battleHelp;
    private readonly ConcurrentDictionary<string, MoveDetailsDto> battleMoveHelp = new(StringComparer.OrdinalIgnoreCase);

    private bool CollectionLocked => busy || CollectionEditRestriction is not null;
    private bool CanReleaseDuringWild => (battle is { Kind: "wild", Status: "active" } || trainer?.ActiveEncounter is { Status: "active" })
        && EditRestriction(allowWildRelease: true) is null;
    private bool BoxedReleaseLocked => busy || EditRestriction(allowWildRelease: true) is not null;
    private string? CollectionEditRestriction => EditRestriction();
    private string? EditRestriction(bool allowWildRelease = false)
    {
        if (battleRecoveryId is not null) return "Checking battle status before you can edit Pokémon.";
        if ((battle?.Status == "active" && (!allowWildRelease || battle.Kind != "wild"))
            || trainer?.ActiveTrainerBattle?.Status == "active" || pvpStatus?.Battle?.Status == "active")
            return "Finish the active battle to evolve Pokémon or change moves.";
        if (!allowWildRelease && trainer?.ActiveEncounter is not null) return "Finish or flee your wild encounter before editing Pokémon.";
        if (LeagueBusy) return "Finish or end your League run before editing Pokémon.";
        if (FrontierBusy) return "Finish or end your Frontier run before editing Pokémon.";
        if (trainer?.RaidLocked == true || raidRoom?.Status is "lobby" or "active") return "Finish the raid or leave its lobby before editing Pokémon.";
        if (pvpRecoveryPending) return "Checking online battle status before you can edit Pokémon.";
        if (pvpStatus?.State == "queued") return "Leave matchmaking before editing Pokémon.";
        if (HasOutgoingInvitation) return "Cancel your outgoing battle invitation before editing Pokémon.";
        return null;
    }

    private void DrawCollectionEditNotice()
    {
        if (CollectionEditRestriction is not { } reason) return;
        ImGui.PushStyleVar(ImGuiStyleVar.CellPadding, new Vector2(8, 6) * CompanionScale);
        if (ImGui.BeginTable("CollectionEditNotice", 1, ImGuiTableFlags.SizingStretchSame))
        {
            ImGui.TableNextColumn();
            ImGui.TableSetBgColor(ImGuiTableBgTarget.RowBg0, ImGui.GetColorU32(new Vector4(0.22f, 0.13f, 0.15f, 1)));
            ImGui.PushStyleColor(ImGuiCol.Text, new Vector4(1f, 0.66f, 0.69f, 1));
            ImGui.TextWrapped("Pokémon editing locked");
            ImGui.TextWrapped(reason);
            ImGui.PopStyleColor();
            ImGui.EndTable();
        }
        ImGui.PopStyleVar();
        ImGui.Spacing();
    }

    private bool HasOutgoingInvitation => PendingOnlineInvitation(outgoing: true) is not null;
    private string BoxLabel(int number) => BoxLabel(trainer, number);

    private static string BoxLabel(TrainerSnapshotDto? owner, int number) => owner?.Collection.BoxNames.TryGetValue(number.ToString(), out var name) == true
        ? $"Box {number}: {name}" : $"Box {number}";

    private async Task UpdateCollection(Task<TrainerSnapshotDto> request, string message)
    {
        var owner = trainer?.User.Id;
        var result = await InSession(request);
        if (owner is null || trainer?.User.Id != owner) return;
        trainer = result;
        SetStatus(message);
    }

    private void QueueTeamExport(IEnumerable<string> ids)
    {
        var selected = ids.ToArray();
        var owner = trainer?.User.Id;
        Run(async () =>
        {
            var exported = await InSession(plugin.Api.ExportTeam(selected));
            if (owner is null || trainer?.User.Id != owner) return;
            Interlocked.Exchange(ref pendingClipboard, exported.Text);
            SetStatus("Team summary copied. Exports do not import or create Pokémon.");
        }, "Preparing team summary...");
    }

    private void TogglePokemonFavourite(PokemonDto pokemon) =>
        Run(() => UpdateCollection(plugin.Api.EditPokemon(pokemon.Id, favorite: !pokemon.Favorite), "Favourite updated."), "Updating favourite...");

    private string[] SelectedOnlineTeam() => SelectedOnlinePokemon(pvpTeamIds).Select(pokemon => pokemon.Id).ToArray();

    private readonly HashSet<string> friendlyTeamIds = [];
    private readonly List<PvpFormatDto> friendlyFormats = [];
    private string friendlyFormatId = "gen9nationaldex";
    private string[] FriendlyTeam() => SelectedOnlinePokemon(friendlyTeamIds).Select(pokemon => pokemon.Id).ToArray();

    private void BackgroundBattleHelp() => RunBackground(async token =>
    {
        var next = await plugin.Api.GetBattleHelp(token);
        return () => ApplyBattleHelp(next);
    }, static () => { }, until => nextBattleHelpAt = until, deferLiveUpdates: false);

    private void ApplyBattleHelp(BattleHelpDto next)
    {
        if (!plugin.Api.Catalogs.TryApply([next], () =>
        {
            battleHelp = next;
            nextBattleHelpAt = null;
            battleMoveHelp.Clear();
            foreach (var move in next.Moves) battleMoveHelp[move.Name] = move;
        }))
        {
            if (nextBattleHelpAt is not null) nextBattleHelpAt = DateTimeOffset.UtcNow.AddSeconds(5);
            RetryCatalogs();
        }
    }

    private void DrawMoveTiles(IReadOnlyList<string> moves, bool stacked)
    {
        var scale = CompanionScale;
        ImGui.PushStyleVar(ImGuiStyleVar.CellPadding, new Vector2(4, 3) * scale);
        if (ImGui.BeginTable("Moves", stacked || ImGui.GetContentRegionAvail().X < 318 * scale ? 1 : 2,
            ImGuiTableFlags.SizingStretchSame | ImGuiTableFlags.NoPadOuterX))
        {
            foreach (var name in moves)
            {
                ImGui.TableNextColumn();
                var pos = ImGui.GetCursorScreenPos();
                var size = new Vector2(Math.Max(1, ImGui.GetContentRegionAvail().X), 30 * scale);
                ImGui.Dummy(size);
                var draw = ImGui.GetWindowDrawList();
                draw.AddRectFilled(pos, pos + size, ImGui.GetColorU32(new Vector4(.16f, .17f, .21f, 1)), 3 * scale);
                draw.AddRect(pos, pos + size, ImGui.GetColorU32(CompanionPanelBorder), 3 * scale);
                var inset = 6 * scale;
                var left = inset;
                if (size.X >= 50 * scale + ImGui.CalcTextSize(name).X * .82f &&
                    battleMoveHelp.TryGetValue(BattleLayout.MoveLabel(name).Name, out var info) &&
                    DrawTypeBadgeAt(info.Type, pos + new Vector2(6, 7) * scale, 32 * scale))
                    left += 38 * scale;
                RaidText(pos + new Vector2(left, (size.Y - ImGui.GetTextLineHeight()) / 2), size.X - left - inset, name, Vector4.One);
                DrawBattleMoveTooltip(name);
            }
            ImGui.EndTable();
        }
        ImGui.PopStyleVar();
    }

    private void DrawBattleMoveTooltip(string name, BattleTypePreview? preview = null, BattleMoveDto? selectedMove = null, MoveTypeHintDto? hint = null)
    {
        if (!ImGui.IsItemHovered(ImGuiHoveredFlags.AllowWhenDisabled)) return;
        var label = BattleLayout.MoveLabel(name);
        battleMoveHelp.TryGetValue(label.Name, out var move);
        if (move is null && preview is null) return;
        ImGui.BeginTooltip();
        ImGui.PushTextWrapPos(ImGui.GetFontSize() * 28);
        if (move is not null) DrawMoveDetails(move, label.Power, showName: true, hint: hint);
        else ImGui.TextUnformatted(label.ButtonText);
        if (preview is not null)
        {
            ImGui.Separator();
            ImGui.TextColored(PokemonBlue, $"Type matchup / {preview.Badge}");
            ImGui.TextWrapped(selectedMove is null ? preview.Description : BattleLayout.MovePpLabel(selectedMove) + "\n" + preview.Description);
        }
        ImGui.PopTextWrapPos();
        ImGui.EndTooltip();
    }

    private void DrawLearningMoveDetails(string name)
    {
        if (battleMoveHelp.TryGetValue(name, out var move)) DrawMoveDetails(move);
        else ImGui.TextDisabled("Move details unavailable.");
    }

    private static void DrawMoveDetails(MoveDetailsDto move, int? currentPower = null, bool showName = false, MoveTypeHintDto? hint = null)
    {
        var type = hint is { Type.Length: > 0 } ? hint.Type : move.Type;
        var category = hint is { Category.Length: > 0 } ? hint.Category : move.Category;
        var heading = $"{type} / {category}";
        var title = showName ? $"{move.Name} / {heading}" : heading;
        if (ImGui.GetContentRegionAvail().X > ImGui.CalcTextSize(title).X + 28 * CompanionScale &&
            DrawCategory(category, ImGui.GetCursorScreenPos()))
        {
            ImGui.Dummy(new(16 * CompanionScale, ImGui.GetTextLineHeight()));
            ImGui.SameLine(0, 4 * CompanionScale);
        }
        ImGui.TextColored(TypeColor(type), title);
        var power = currentPower ?? move.Power;
        var accuracy = move.Accuracy is int percent ? $"{percent}%" : "Always";
        ImGui.TextWrapped($"Power {(power > 0 ? power.ToString() : "N/A")} / Accuracy {accuracy} / PP {move.Pp}");
        if (currentPower is not null)
            ImGui.TextWrapped(move.Name.Equals("Return", StringComparison.OrdinalIgnoreCase)
                ? "Power rises with friendship, up to 102. EV-reset berries also raise friendship."
                : "Power falls as friendship rises, from a maximum of 102.");
        if (!string.IsNullOrWhiteSpace(move.Description)) ImGui.TextWrapped(move.Description);
    }

    private static void DrawBattleGuide()
    {
        if (!ImGui.CollapsingHeader("Battle conditions & field guide")) return;
        ImGui.TextWrapped("Burn: damage each turn and usually halves physical damage. Paralysis: halves Speed and sometimes prevents a move. Poison: damage each turn. Toxic poison: damage increases each turn. Sleep: prevents most actions until waking. Freeze: prevents most actions until thawing.");
        ImGui.TextWrapped("Confusion can cause self-damage. Flinch prevents a move that turn. Stat changes last until switching, usually from -6 to +6 stages. Switching clears most temporary effects, but not major status conditions.");
        ImGui.TextWrapped("Rain boosts Water and weakens Fire; sun does the reverse. Sandstorm damages most non-Rock/Ground/Steel Pokémon. Snow boosts Ice-type Defense. Weather normally lasts five turns; abilities and held items can change this.");
        ImGui.TextWrapped("Reflect reduces physical damage; Light Screen reduces special damage. Hazards trigger on switching. Tailwind doubles your side's Speed. Trick Room makes slower Pokémon act first within each priority bracket. Terrain affects grounded Pokémon and can boost moves or protect against status.");
        ImGui.TextDisabled("Hover moves for Showdown descriptions. Your Pokémon's abilities are explained in their build summary.");
    }

    private void DrawAbilityTooltip(PokemonDto pokemon)
    {
        if (!ImGui.IsItemHovered() || battleHelp is null) return;
        var ability = battleHelp.Abilities.FirstOrDefault(entry => entry.Name.Equals(pokemon.Ability, StringComparison.OrdinalIgnoreCase));
        if (ability is not null) ImGui.SetTooltip($"{ability.Name}: {ability.Description}");
    }

    private void ResetCollectionView()
    {
        pendingClipboard = null;
        nextBattleHelpAt = null;
        battleHelp = null; battleMoveHelp.Clear();
    }
}
