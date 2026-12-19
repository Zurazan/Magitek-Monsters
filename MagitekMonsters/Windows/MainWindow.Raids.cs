using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Threading.Tasks;
using Dalamud.Bindings.ImGui;
using MagitekMonsters.Models;
using MagitekMonsters.Services;
using MagitekMonsters.Contracts;

namespace MagitekMonsters.Windows;

public sealed partial class MainWindow
{
    private static readonly (string Kind, string Label, string Description)[] RaidCheers =
    [
        ("heal", "Heal + cure", "Restore up to 25% max HP and cure status conditions for all allied Pokémon."),
        ("attack", "Attack up", "Raise Attack and Special Attack by one stage for all allied Pokémon."),
        ("defense", "Defense up", "Raise Defense and Special Defense by one stage for all allied Pokémon."),
    ];
    private RaidBoardDto? raidBoard;
    private RaidRoomDto? raidRoom;
    private volatile bool raidRefreshRequested;
    private DateTimeOffset nextRaidPollAt;
    private DateTimeOffset raidObservedAt;
    private bool raidCaptureVisible;
    private string raidPokemonId = "";
    private string raidJoinCode = "";
    private string selectedDenKey = "";
    private bool raidShowCode;
    private string? raidJoinError;
    private DateTimeOffset raidBoardObservedAt;
    private bool raidPrivate;
    private StoragePicker? raidPicker;
    private string raidModifier = "";
    private RaidMoveDto? raidTargetMove;
    private int? raidCheer;
    private RaidChooseRequest? pendingRaidChoice;
    private string pendingRaidRound = "";
    private IClientRequest? raidCaptureRequest;
    private RaidSnapshotDto? raidHudSnapshot;
    private RaidRoomDto? raidActorSource;
    private string raidBattleLogId = "";
    private Func<BattleCombatantDto?[]>? readRaidActors;
    private string? raidCheerSummary;
    private string? raidCheerTooltip;
    private (string? First, string? Full, int Stage)[]? raidStatText;

    private void ApplyRaid(RaidRoomDto next) => UpdateRaid(next, fromPush: false);
    private void UpdateRaid(RaidRoomDto next, bool fromPush)
    {
        var previous = raidRoom?.Id == next.Id ? raidRoom : null;
        if (previous is not null && next.Revision < previous.Revision) return;
        var observedAt = DateTimeOffset.UtcNow;
        // Personal rewards can settle or expire without a new room revision.
        if (previous is { Status: "won" } && next.Revision == previous.Revision
            && ((!previous.RewardsPending && next.RewardsPending)
                || (previous.Receipt is not null && next.Receipt is null)
                || (previous.CaptureState is "expired" or "caught" or "skipped" && next.CaptureState != previous.CaptureState))) return;
        if (previous is not null && previous.Revision == next.Revision
            && previous.ServerTime != default && next.ServerTime != default)
        {
            var progressed = previous.RewardsPending && !next.RewardsPending
                || previous.Receipt is null && next.Receipt is not null
                || previous.CaptureState == "pending" && next.CaptureState is "expired" or "caught" or "skipped";
            if (next.ServerTime < previous.ServerTime && !progressed) return;
            var expected = raidObservedAt + (next.ServerTime - previous.ServerTime);
            if (expected < observedAt) observedAt = expected;
        }
        if (raidRoom?.RoundId != next.RoundId || raidRoom?.Id != next.Id)
        {
            pendingRaidChoice = null; raidTargetMove = null; raidCheer = null; raidModifier = "";
        }
        if (raidRoom?.Id != next.Id) ResetRaidHud();
        if (raidRoom?.Id != next.Id || next.CaptureState != "pending") raidCaptureRequest = null;
        var terminal = previous?.Status is "lobby" or "active" && next.Status is not ("lobby" or "active");
        var awarded = previous?.Receipt is null && next.Receipt is not null;
        var captured = next.CaptureState == "caught" && previous?.CaptureState != "caught";
        if (next.Status == "lobby")
        {
            raidShowCode = false;
            raidJoinCode = "";
            raidJoinError = null;
            selectedDenKey = next.Den.Key;
            raidPokemonId = next.SelectedPokemon.Id;
        }
        raidRoom = next; raidObservedAt = observedAt;
        // Only a room read or our own lobby action renews the seat.
        if (!fromPush || next.Status != "lobby")
            nextRaidPollAt = DateTimeOffset.UtcNow.AddSeconds(fromPush ? 10 : 2);
        if (trainer is not null)
        {
            trainer.RaidLocked = next.Status is "lobby" or "active";
            trainer.ActiveRaidId = trainer.RaidLocked || next.RewardsPending || next.CaptureState == "pending" ? next.Id : null;
        }
        if (terminal || awarded || captured) refreshState.Trainer();
    }
    private void ClearRaidView()
    {
        raidRoom = null;
        raidActorSource = null;
        readRaidActors = null;
        raidBattleLogId = "";
        raidCaptureVisible = false;
        pendingRaidChoice = null; raidTargetMove = null; raidCheer = null; raidModifier = "";
        ResetRaidHud();
        raidCaptureRequest = null;
    }
    private void ClearUnavailableRaid(string id)
    {
        if (raidRoom?.Id == id) ClearRaidView();
        if (raidBoard?.ActiveRoomId == id) raidBoard = null;
        if (trainer is { } current && current.ActiveRaidId == id)
        {
            current.ActiveRaidId = null;
            current.RaidLocked = false;
        }
        refreshState.Trainer();
        nextRaidPollAt = DateTimeOffset.UtcNow.AddSeconds(5);
    }
    private async Task ResumeRaid(string id)
    {
        try { ApplyRaid(await InSession(plugin.Api.GetRaid(id, disposeCancellation.Token))); }
        catch (ApiException exception) when (ConnectionRecovery.IsMissingRaid(exception))
        {
            ClearUnavailableRaid(id);
            SetStatus("That raid is no longer available.");
        }
    }
    private double? CaptureSecondsLeft(RaidRoomDto room, DateTimeOffset now) =>
        GameNotificationFeed.CaptureDeadline(room, raidObservedAt) is { } deadline
            ? Math.Max(0, Math.Ceiling((deadline - now).TotalSeconds)) : null;

    private bool ShouldRefreshRaids(DateTimeOffset now)
    {
        if (now < raidRetryAfter) return false;
        if (raidRefreshRequested) return true;
        if (raidRoom is { Status: "won", RewardsPending: false, CaptureState: "pending" } room
            && raidCaptureRequest is null && trainer?.ActiveRaidId == room.Id && CaptureSecondsLeft(room, now) is { } left)
        {
            var visible = IsOpen && mainSection == 12;
            var reopened = visible && !raidCaptureVisible;
            raidCaptureVisible = visible;
            var age = now - raidObservedAt;
            if (left <= 0) return age.TotalSeconds >= 1;
            return age.TotalMinutes >= 2 || reopened && age.TotalSeconds >= 10;
        }
        raidCaptureVisible = false;
        return now >= nextRaidPollAt && (trainer?.ActiveRaidId is not null || (raidRoom is null
            ? IsOpen && mainSection == 12
            : raidRoom.Status is "lobby" or "active" || raidRoom.RewardsPending || raidRoom.CaptureState == "pending"));
    }
    private void BackgroundRaids()
    {
        var previous = raidRoom;
        var id = trainer?.ActiveRaidId ?? previous?.Id;
        RunBackground(async token =>
        {
            var board = id is null ? await InSession(plugin.Api.GetRaids(token)) : null;
            var roomId = id ?? board?.ActiveRoomId;
            RaidRoomDto? room;
            try { room = roomId is null ? null : await InSession(plugin.Api.PollRaid(roomId, previous, token)); }
            catch (ApiException exception) when (roomId is not null && ConnectionRecovery.IsMissingRaid(exception))
            {
                return () => ClearUnavailableRaid(roomId);
            }
            return () =>
            {
                if (board is not null && !plugin.Api.Catalogs.TryApply([board], () =>
                {
                    raidBoard = board;
                    raidBoardObservedAt = DateTimeOffset.UtcNow;
                })) RetryCatalogs();
                if (room is not null && !ReferenceEquals(room, previous)) ApplyRaid(room);
                nextRaidPollAt = DateTimeOffset.UtcNow.AddSeconds(plugin.Connection.CanInvoke ? 10 : raidRoom?.Status is "lobby" or "active" || raidRoom?.RewardsPending == true ? 2 : 10);
            };
        }, () => raidRefreshRequested = true, until => raidRetryAfter = until);
    }
    private async Task RaidAction(string action, IClientRequest body, bool lobby = false)
    {
        RaidRoomDto result;
        try { result = await InSession(plugin.Api.RaidAction(lobby ? null : raidRoom!.Id, action, body, disposeCancellation.Token)); }
        catch (ApiException error) when (action == "choose" && error.StatusCode is >= 400 and < 500 and not (408 or 429))
        {
            if (ReferenceEquals(pendingRaidChoice, body))
            {
                pendingRaidChoice = null;
                raidRefreshRequested = true;
            }
            throw;
        }
        if (action == "leave")
        {
            ClearRaidView(); raidBoard = null; raidRefreshRequested = true;
            if (trainer is not null) { trainer.ActiveRaidId = null; trainer.RaidLocked = false; }
            refreshState.Trainer();
        }
        else ApplyRaid(result);
        if (action == "join") friendsRefreshRequested = true;
        SetStatus(action switch { "join" => "Joined the den lobby.", "choose" => "Raid action saved.", "catch" => "Caught! Your Pokémon is saved.", "skip" => "Capture skipped.", "leave" => "You left the raid.", _ => "Raid updated." });
    }
    private void SubmitCaptureDecision(IClientRequest decision)
    {
        raidCaptureRequest = decision;
        var catching = decision is RaidCatchRequest;
        Run(async () =>
        {
            try { await InSession(RaidAction(catching ? "catch" : "skip", decision)); }
            catch (ApiException error) when (error.StatusCode is >= 400 and < 500 and not 408)
            {
                if (ReferenceEquals(raidCaptureRequest, decision))
                {
                    raidCaptureRequest = null;
                    raidRefreshRequested = true;
                }
                throw;
            }
        }, catching ? "Catching raid Pokémon..." : "Skipping catch...");
    }
    private void DrawRaids()
    {
        if (trainer is null) return;
        if (raidRoom is { } room)
        {
            if (room.Status == "lobby") DrawRaidLobby(room);
            else { DrawRaidWithLog(room); DrawRaidPicker(); return; }
        }
        else if (raidBoard is null) ImGui.TextUnformatted("Loading the den board...");
        else if (raidBoard.ActiveRoomId is { } saved)
        {
            if (DrawAccentButton("Resume saved raid", new Vector2(-1, 34 * CompanionScale), PokemonBlue))
                Run(() => ResumeRaid(saved), "Resuming raid...");
            raidPicker = null;
        }
        else DrawDenBoard(raidBoard);
        DrawRaidPicker(); DrawRaidPopups();
    }

    private void DrawRaidWithLog(RaidRoomDto room)
    {
        var available = ImGui.GetContentRegionAvail(); var origin = ImGui.GetCursorPos();
        if (raidActorSource != room)
        {
            if (raidActorSource?.Id != room.Id) raidBattleLogId = "raid:" + room.Id;
            raidActorSource = room;
            readRaidActors = () => RaidCombatants(room.Snapshot);
        }
        var showingEffects = UpdateMoveEffects(raidBattleLogId, room.Revision, room.Snapshot?.Log ?? [], readRaidActors,
            raidOpening: room.Status == "active" && room.Snapshot?.Turn == 1);
        var active = room.Status == "active" || showingEffects;
        var layout = BattleLayout.Console(available.X, available.Y, CompanionScale, false, showLog: battleLogOpen || !active);
        ImGui.PushStyleVar(ImGuiStyleVar.WindowPadding, Vector2.Zero);
        ImGui.BeginChild("RaidBattleMain", new Vector2(layout.MainWidth, available.Y), false, active ? FixedBattlePanel : ImGuiWindowFlags.None);
        if (active) DrawRaidBattle(room); else DrawRaidResult(room);
        DrawRaidPopups();
        ImGui.EndChild();
        if (layout.LogWidth > 0)
        {
            ImGui.SetCursorPos(origin + new Vector2(layout.MainWidth + layout.Gap, 0));
            ImGui.BeginChild("RaidHistoryRail", new Vector2(layout.LogWidth, available.Y), false, FixedBattlePanel);
            DrawPermanentBattleLog(raidBattleLogId, room.Snapshot?.Log ?? [], available.Y, room.Status);
            ImGui.EndChild();
        }
        ImGui.PopStyleVar();
    }

    private static BattleCombatantDto?[] RaidCombatants(RaidSnapshotDto? snapshot)
    {
        var actors = new BattleCombatantDto?[8];
        if (snapshot is null) return actors;
        actors[4] = VisualActor(snapshot.Boss, "p2a");
        foreach (var ally in snapshot.Allies) actors[ally.Slot] = VisualActor(ally, $"p1{(char)('a' + ally.Slot)}");
        return actors;

        static BattleCombatantDto VisualActor(RaidActorDto actor, string slot) => new()
        {
            Ident = $"{slot}: {actor.Name}", Name = actor.Name, Species = actor.Species, Level = actor.Level, Gender = actor.Gender, Shiny = actor.Shiny,
            Condition = actor.Status.Length == 0 ? $"{actor.Hp}/{actor.MaxHp}" : $"{actor.Hp}/{actor.MaxHp} {actor.Status}", Fainted = actor.Hp == 0,
        };
    }

    private PokemonDto? SelectedRaidPokemon()
    {
        var id = raidRoom is { Status: "lobby" } room ? room.SelectedPokemon.Id : raidPokemonId;
        return id.Length > 0 && ObserveStorageOwner()?.Find(id) is { FusionHostId.Length: 0 } pokemon ? pokemon : null;
    }

    private void OpenRaidPicker() =>
        raidPicker = CreateStoragePicker(StoragePickerMode.Raid, raidRoom?.Id, SelectedRaidPokemon(), minimumLevel: raidRoom?.Den.MinimumLevel ?? 0);

    private void DrawRaidPicker()
    {
        if (raidRoom is { Status: not "lobby" }) raidPicker = null;
        DrawStoragePicker(ref raidPicker, "Raid Pokémon");
    }

    private string? RaidPokemonRestriction(PokemonDto? pokemon, int minimumLevel)
    {
        if (busy) return "Wait for the current action to finish.";
        if (pokemon is null) return "Choose a Pokémon from your party or PC Storage.";
        if (pokemon.TradeLockId is not null) return "This Pokémon is reserved for trading.";
        return pokemon.FusionHostId.Length > 0 ? "Unfuse this Pokémon's host before bringing it to a den." : RaidLevelRestriction(pokemon, minimumLevel);
    }

    private static string? RaidLevelRestriction(PokemonDto pokemon, int minimumLevel) => pokemon.Level < minimumLevel
        ? $"Requires Lv. {minimumLevel}. Selected Pokémon is Lv. {pokemon.Level}." : null;

    private void ChooseRaidPokemon(PokemonDto pokemon)
    {
        raidJoinError = null;
        if (raidRoom is { Status: "lobby" })
            Run(() => RaidAction("ready", new RaidReadyRequest(false, pokemon.Id)), "Changing raid Pokémon...");
        else
        {
            raidPokemonId = pokemon.Id;
            SetStatus($"{pokemon.Nickname} selected for raids.");
        }
    }
    private void PrepareRaidHud(RaidSnapshotDto snapshot)
    {
        if (ReferenceEquals(raidHudSnapshot, snapshot)) return;
        raidHudSnapshot = snapshot;
        raidStatText ??= new (string?, string?, int)[5];
        raidStatText[4] = DescribeRaidStats(snapshot.Boss);
        foreach (var ally in snapshot.Allies) raidStatText[ally.Slot] = DescribeRaidStats(ally);
        raidCheerSummary = null;
        raidCheerTooltip = null;
        if (snapshot.LastRoundCheers.Count > 0)
        {
            var results = snapshot.LastRoundCheers.Select(DescribeRaidCheer).ToArray();
            raidCheerSummary = $"Last round / {string.Join("   /   ", results)}";
            raidCheerTooltip = string.Join("\n", snapshot.LastRoundCheers.Select((cheer, index) =>
            {
                var ally = snapshot.Allies.FirstOrDefault(actor => actor.Slot == cheer.Slot);
                return $"{ally?.Name ?? "Ally"} / {results[index]}";
            }));
        }
    }

    private static (string? First, string? Full, int Stage) DescribeRaidStats(RaidActorDto actor)
    {
        if (actor.StatStages.Count == 0) return default;
        var stages = BattleStatLabels.Select(stat => (stat.Label, Value: actor.StatStages.GetValueOrDefault(stat.Id)))
            .Where(stat => stat.Value != 0).Select(stat => (Text: $"{stat.Label} {stat.Value:+0;-0}", stat.Value)).ToArray();
        return stages.Length == 0 ? default : (stages[0].Text, string.Join(" / ", stages.Select(s => s.Text)), stages[0].Value);
    }

    private static string DescribeRaidCheer(RaidCheerResultDto cheer)
    {
        if (cheer.Kind == "heal")
            return cheer.RestoredHp == 0 && cheer.Cured == 0 ? "Heal cheer · No HP or status changes"
                : $"Heal cheer · +{cheer.RestoredHp:N0} HP, {cheer.Cured} cured";
        var label = cheer.Kind == "attack" ? "Attack up" : "Defense up";
        if (cheer.Raised == 0 && cheer.Lowered == 0) return $"{label} · No stat changes";
        if (cheer.Raised == 0) return $"{label} · {cheer.Lowered} lowered";
        return cheer.Lowered == 0 ? $"{label} · {cheer.Raised} boosted" : $"{label} · {cheer.Raised} boosted, {cheer.Lowered} lowered";
    }

    private void DrawRaidModifier(RaidActorDto own)
    {
        var width = RaidMoveColumn(ImGui.GetContentRegionAvail().X);
        if (own.DynamaxTurns > 0)
        {
            raidModifier = "dynamax";
            DrawClippedText($"{(own.Species.EndsWith("-Gmax", StringComparison.Ordinal) ? "Gigantamax" : "Dynamax")} / {own.DynamaxTurns} rounds", width, PokemonYellow);
            return;
        }
        var options = new List<(string Id, string Label)>(3);
        if (own.CanMega) options.Add(("mega", "Mega Evolve"));
        if (own.CanUltra) options.Add(("ultra", "Ultra Burst"));
        if (own.CanTera) options.Add(("terastallize", "Terastallize"));
        if (own.CanDynamax) options.Add(("dynamax", own.MaxMoves?.Gigantamax is { Length: > 0 } ? "Gigantamax" : "Dynamax"));
        if (own.ZMoves?.Any(move => move is not null) == true) options.Add(("zmove", "Use Z-Move"));
        raidModifier = DrawModifierButtons(options, raidModifier, width, own.Species.Length > 0 ? $"{own.Species}’s moves" : "");
    }
    private static string RaidTransformationLabel(string value) => value switch {
        "mega" => "Mega", "ultra" => "Ultra Burst", "terastallize" => "Tera", "dynamax" => "Dynamax", _ => value
    };
    private void SubmitRaidMove(RaidMoveDto move, int target)
    {
        SubmitRaidChoice(new RaidTurnChoice(Move: move.Index, Target: target, Modifier: raidModifier.Length > 0 ? raidModifier : null));
    }
    private void SubmitRaidChoice(RaidTurnChoice choice)
    {
        if (busy || raidRoom is not { Status: "active", CanAct: true, Submitted: false, Paused: false }) return;
        raidTargetMove = null;
        raidCheer = null;
        battleMoveEffects?.Skip();
        pendingRaidRound = raidRoom.RoundId;
        pendingRaidChoice = new RaidChooseRequest(pendingRaidRound, Guid.NewGuid().ToString(), choice);
        Run(() => RaidAction("choose", pendingRaidChoice), "Sending raid action...");
    }
    private void DrawRaidResult(RaidRoomDto room)
    {
        DrawSectionHeader(room.Status == "won" ? "DEN CLEARED" : room.Status == "lost" ? "DEN DEFEAT" : "RAID ENDED", $"{room.Den.Species} / {room.Den.Stars} stars");
        DrawPokemonImage(room.Den.Species, room.CapturePokemon?.Shiny == true, new Vector2(110 * CompanionScale), room.CapturePokemon?.Gender);
        if (room.EndReason is not null) ImGui.TextWrapped(room.EndReason);
        if (room.RewardsPending) { ImGui.TextWrapped("Saving individual rewards..."); return; }
        if (room.Receipt is { } receipt)
        {
            ImGui.TextColored(PokemonGreen, $"¥ {receipt.Currency:N0} / {receipt.Experience:N0} EXP for your participating Pokémon");
            foreach (var item in receipt.Items) ImGui.TextUnformatted($"{CatalogItem(item.ItemId)?.Name ?? item.ItemId} x{item.Quantity}");
        }
        else ImGui.TextWrapped(room.RepeatReward ? "You already claimed this den's rewards this rotation. Thanks for helping!" : "No ¥ was lost. Train your team or try a different strategy.");
        if (room.CaptureState == "pending")
        {
            ImGui.TextColored(PokemonYellow, $"{(room.CapturePokemon?.Shiny == true ? "SHINY / " : "")}Guaranteed catch / Spend one owned ball");
            var seconds = CaptureSecondsLeft(room, DateTimeOffset.UtcNow);
            if (seconds is { } left)
                ImGui.TextColored(left <= 60 ? PokemonOrange : CompanionMuted, left <= 0
                    ? "Checking capture expiry..." : $"Time left to catch: {(int)left / 60}:{(int)left % 60:00}");
            ImGui.TextWrapped("You can open PC Storage to free space. The Pokémon and shiny roll are already saved.");
            ImGui.BeginDisabled(busy || seconds is <= 0 && raidCaptureRequest is null);
            if (raidCaptureRequest is not null)
            {
                if (DrawAccentButton("Retry capture decision", new Vector2(-1, 32), PokemonGreen)) SubmitCaptureDecision(raidCaptureRequest);
            }
            else
            {
                foreach (var ball in GetBattleBalls())
                    if (DrawAccentButton($"Catch with {ball.Name} ({InventoryCount(ball.Id)})##RaidBall{ball.Id}", new Vector2(-1, 28), PokemonGreen))
                        SubmitCaptureDecision(new RaidCatchRequest(Guid.NewGuid().ToString(), ball.Id));
                if (DrawAccentSmallButton("Skip catch", PokemonOrange)) ImGui.OpenPopup("Skip raid catch?");
            }
            ImGui.EndDisabled();
        }
        else
        {
            ImGui.TextColored(room.CaptureState == "caught" ? PokemonGreen : CompanionMuted, room.CaptureState switch { "caught" => "Caught! Saved to your collection.", "skipped" => "Catch skipped.", "expired" => "Catch opportunity expired.", _ => "" });
            if (DrawAccentButton("Back to dens", new Vector2(-1, 32), PokemonBlue)) { ClearRaidView(); raidBoard = null; raidRefreshRequested = true; }
        }
    }
    private (string Id, string Status) raidLeavePrompt;

    private void ConfirmRaidLeave(RaidRoomDto room)
    {
        raidLeavePrompt = (room.Id, room.Status);
        ImGui.OpenPopup("Leave raid?");
    }

    private void DrawRaidPopups()
    {
        if (BeginConfirmationModal("Leave raid?"))
        {
            if (raidRoom is null || raidLeavePrompt != (raidRoom.Id, raidRoom.Status))
            {
                ImGui.CloseCurrentPopup();
                EndConfirmationModal();
                return;
            }
            ImGui.TextWrapped(raidRoom.Status == "lobby" ? "Leave this den lobby and free your slot?"
                : "Leaving an active raid hands your slot to an NPC and forfeits your rewards. Disconnecting alone keeps your slot and eligibility.");
            if (DrawConfirmationActions("Leave", PokemonOrange, busy, "Stay"))
            {
                ImGui.CloseCurrentPopup();
                var request = new RaidLeaveRequest(true, raidLeavePrompt.Status);
                Run(() => RaidAction("leave", request), "Leaving raid...");
            }
            EndConfirmationModal();
        }
        if (BeginConfirmationModal("Skip raid catch?"))
        {
            ImGui.TextWrapped("Give up this den's catch? You keep your other rewards.");
            if (raidRoom is not { CaptureState: "pending" } room || CaptureSecondsLeft(room, DateTimeOffset.UtcNow) is <= 0)
                ImGui.CloseCurrentPopup();
            else if (DrawConfirmationActions("Skip catch", PokemonOrange, busy))
            {
                ImGui.CloseCurrentPopup();
                SubmitCaptureDecision(new RequestReceipt(Guid.NewGuid().ToString()));
            }
            EndConfirmationModal();
        }
    }
}
