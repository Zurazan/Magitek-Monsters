using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Threading.Tasks;
using Dalamud.Bindings.ImGui;
using MagitekMonsters.Models;
using MagitekMonsters.Services;

namespace MagitekMonsters.Windows;

public sealed partial class MainWindow
{
    private bool FrontierBusy => trainer?.FrontierRun?.Status is "active" or "between";
    private List<FrontierRentalDto> frontierRentals = [];
    private Dictionary<string, FrontierPayoutDto> frontierPayouts = [];
    private sealed record FrontierPurchase(string Owner, string RewardId, string Name, int Quantity, string RequestId);
    private FrontierPurchase? pendingFrontierPurchase;
    private int frontierPage;
    private int frontierFocus;
    private bool openFrontierRuns;
    private bool openBpExchange;
    private string? shownFrontierRunId;

    private void OpenFrontier(bool exchange = false)
    {
        openBpExchange = exchange;
        openFrontierRuns = !exchange;
        mainSection = 8;
    }

    private void ResetFrontierDesk()
    {
        openFrontierRuns = true;
        openBpExchange = false;
        shownFrontierRunId = null;
        frontierPage = frontierFocus = 0;
        frontierFactory = false;
        frontierTeamModeChosen = false;
        frontierBracket = frontierMode = frontierRentalIndex = 0;
        frontierTeamIds.Clear();
        frontierTeamOrder.Clear();
        frontierPartySource = null;
        frontierParty = [];
        frontierSavedTeamSource = null;
        frontierSavedTeam = [];
        frontierOwnedLead = null;
        factoryViewKey = string.Empty;
        factoryPicks.Clear();
        factorySwapOut = factorySwapIn = string.Empty;
        ResetFrontierRewards();
    }

    private void DrawFrontier()
    {
        if (trainer is not { } current) return;
        if (battle?.FrontierId is not null) { DrawBattleConsole(battle); return; }
        var saved = FrontierBusy ? current.FrontierRun : null;
        if (shownFrontierRunId != saved?.Id)
        {
            shownFrontierRunId = saved?.Id;
            frontierFocus = 0;
            if (saved is not null)
            {
                frontierFactory = saved.Facility == "factory";
                if (!openBpExchange) openFrontierRuns = true;
            }
        }

        if (openBpExchange || openFrontierRuns)
        {
            frontierPage = openBpExchange ? 1 : 0;
            if (openBpExchange) frontierRewardGroup = FrontierRewardGroup.Exchange;
            openBpExchange = openFrontierRuns = false;
            ImGui.SetScrollY(0);
        }

        DrawFrontierNavigation(current.Frontier, saved is not null);
        ImGui.Separator();
        ImGui.Spacing();
        switch (frontierPage)
        {
            case 1: DrawFrontierRewards(current); break;
            case 2: DrawFrontierAchievements(); break;
            default:
                if (!DrawRogueActivityPause("Battle Frontier paused")) DrawFrontierRuns(current, saved);
                break;
        }
    }

    private void DrawFrontierNavigation(FrontierProgressDto progress, bool saved)
    {
        var scale = CompanionScale;
        var start = ImGui.GetCursorScreenPos();
        var width = ImGui.GetContentRegionAvail().X;
        var right = start.X + width;
        var balance = $"{progress.Balance:N0} BP · {progress.LifetimeWins:N0} wins";
        var title = "Battle Frontier";
        var height = 30 * scale;
        var titleSize = ImGui.CalcTextSize(title) * 1.22f;
        var tabs = saved ? "Runs (saved)" : "Runs";
        var tabWidth = ImGui.CalcTextSize(tabs + "RewardsAchievements").X + 60 * scale + 2 * ImGui.GetStyle().ItemSpacing.X;
        var space = Math.Max(titleSize.X, ImGui.CalcTextSize(balance).X) + 10 * scale;
        var inline = width >= 2 * space + tabWidth;
        ImGui.Dummy(new(titleSize.X, height));
        ImGui.GetWindowDrawList().AddText(ImGui.GetFont(), ImGui.GetFontSize() * 1.22f,
            start + new Vector2(0, (height - titleSize.Y) / 2), ImGui.GetColorU32(ImGuiCol.Text), title);
        if (width >= 2 * space)
            DrawGoalRightText(new(right, start.Y + (height - ImGui.GetTextLineHeight()) / 2), balance, WalletAccent(WalletCurrency.BattlePoints));
        else DrawGoalText(balance, WalletAccent(WalletCurrency.BattlePoints));
        if (inline) ImGui.SameLine(0, (width - tabWidth) / 2 - titleSize.X);
        var previous = frontierPage;
        if (PveSegment(tabs, frontierPage == 0, right, true)) frontierPage = 0;
        if (PveSegment("Rewards", frontierPage == 1, right)) frontierPage = 1;
        if (PveSegment("Achievements", frontierPage == 2, right)) frontierPage = 2;
        if (previous != frontierPage) ImGui.SetScrollY(0);
    }

    private void DrawFrontierAbandonPopup()
    {
        if (!BeginConfirmationModal("End Frontier run?")) return;
        ImGui.TextWrapped("End this streak? Earned BP, achievements, personal bests and Ultra Beast unlocks stay saved. The next run starts at zero.");
        if (DrawConfirmationActions("End run", PokemonOrange, busy, "Keep playing"))
        {
            ImGui.CloseCurrentPopup();
            Run(EndFrontier, "Ending the Frontier run...");
        }
        EndConfirmationModal();
    }

    private async Task EnterFrontier(string bracket, string mode, string rentalId, string[] ids)
    {
        ApplyCheckpointBattle(await InSession(plugin.Api.StartFrontier(bracket, mode, rentalId, ids)));
        SetStatus("Frontier run saved. Choose your action.");
    }
    private async Task ContinueFrontier()
    {
        var run = trainer!.FrontierRun!;
        ApplyCheckpointBattle(await InSession(plugin.Api.NextFrontier(run.Id, run.Revision)));
        SetStatus("Next Frontier fight ready. Your team has been fully healed.");
    }
    private async Task EndFrontier()
    {
        var run = trainer!.FrontierRun!;
        trainer!.FrontierRun = await InSession(plugin.Api.AbandonFrontier(run.Id, run.Revision));
        trainer.ActiveTrainerBattle = battle = null;
        refreshState.Trainer();
        SetStatus("Streak ended. Earned BP and permanent progress retained.");
    }
    private Task BuyFrontierReward(string rewardId, int quantity = 1)
    {
        if (trainer is not { } current) return Task.CompletedTask;
        if (pendingFrontierPurchase is not null)
        {
            SetStatus("Retry the pending purchase in Battle Frontier Rewards first.", true);
            return Task.CompletedTask;
        }
        var name = current.Frontier.Rewards.FirstOrDefault(reward => reward.Id == rewardId)?.Name ?? rewardId;
        return SendFrontierPurchase(new(current.User.Id, rewardId, name, quantity, Guid.NewGuid().ToString()));
    }

    private async Task SendFrontierPurchase(FrontierPurchase attempt)
    {
        if (trainer?.User.Id != attempt.Owner) return;
        TrainerSnapshotDto result;
        try { result = await InSession(plugin.Api.RedeemFrontierReward(attempt.RequestId, attempt.RewardId, attempt.Quantity)); }
        catch (Exception error) when (error is UnconfirmedActionException or ApiException { StatusCode: >= 500 })
        {
            if (trainer?.User.Id == attempt.Owner) pendingFrontierPurchase = attempt;
            throw;
        }
        catch (ApiException error) when (error.StatusCode is 400 or 403 or 404 or 409)
        {
            if (trainer?.User.Id == attempt.Owner) pendingFrontierPurchase = null;
            throw;
        }
        if (trainer?.User.Id != attempt.Owner) return;
        pendingFrontierPurchase = null;
        trainer = result;
        SetStatus("Frontier reward received. BP and purchase history saved.");
    }

    private void DrawPendingFrontierPurchase()
    {
        if (pendingFrontierPurchase is not { } attempt || trainer?.User.Id != attempt.Owner) return;
        ImGui.TextWrapped($"Purchase unconfirmed: {attempt.Quantity:N0} × {attempt.Name}.");
        ImGui.BeginDisabled(busy);
        if (DrawAccentSmallButton("Retry same purchase", CompanionAccent))
            Run(() => SendFrontierPurchase(attempt), "Checking BP purchase...");
        ImGui.EndDisabled();
    }
    private async Task StartParadoxHunt(string permitId)
    {
        var encounter = await InSession(plugin.Api.StartParadoxResearch(permitId));
        trainer!.ActiveEncounter = encounter;
        refreshState.Trainer();
        mainSection = 0;
        await InSession(OpenEncounter(encounter));
        SetStatus(encounter.Pokemon.Shiny ? $"A shiny {encounter.Pokemon.Species} appeared!" : $"Research encounter: {encounter.Pokemon.Species}. Your permit remains permanent.");
    }
}
