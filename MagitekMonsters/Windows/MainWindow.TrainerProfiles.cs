using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Dalamud.Bindings.ImGui;
using MagitekMonsters.Models;
using MagitekMonsters.Services;

namespace MagitekMonsters.Windows;

public sealed partial class MainWindow
{
    private readonly TrainerProfiles trainerProfiles = new();
    private TrainerCardPreferences? trainerCardDraft, trainerCardBaseline;
    private bool trainerCardDirty;
    private bool openTrainerProfileTab;
    private string trainerProfileId = string.Empty;
    private string trainerProfileError = string.Empty;
    private TrainerProfileDto? viewedTrainerProfile;
    private string? viewedTrainerCode;
    private DateTimeOffset trainerProfileFreshUntil, trainerProfileRetry, trainerProfileBackoff;
    private DateTimeOffset nextCardReentryCheck;
    private int lastCardEditorFrame;
    private static readonly TimeSpan PublicCardFreshness = TimeSpan.FromSeconds(30);

    private void ResetTrainerProfiles()
    {
        openCardAppearance = false;
        ResetCardEditor();
        badgeCaseRegionId = "";
        expandedBadgeCaseLineup = null;
        frontierAchievementView = FrontierAchievementView.Next;
        frontierGoalsSource = null;
        frontierGoals = [];
        frontierAchievementPage = 0;
        expandedFrontierAchievementId = null;
        vanityDraft = string.Empty;
        discordLink = null;
        discordRefreshAt = discordCheckedAt = discordBackoff = default;
        lastDiscordFrame = 0;
        discordLinkError = false;
        trainerProfiles.Clear();
        trainerCardOwner = string.Empty;
        trainerCardDraft = trainerCardBaseline = null;
        trainerCardDirty = false;
        trainerProfileId = trainerProfileError = string.Empty;
        viewedTrainerProfile = null;
        viewedTrainerCode = null;
        nextCardReentryCheck = trainerProfileFreshUntil = trainerProfileRetry = trainerProfileBackoff = default;
        lastCardEditorFrame = 0;
        requestedSendOutPreview = activeSendOutPreview = null;
        sendOutPreviewPartner = null;
        openTrainerProfileTab = false;
        openTrainerWallet = false;
        walletCurrency = WalletCurrency.Yen;
    }

    private void PrepareTrainerCard()
    {
        if (trainerCardOwner != trainer!.User.Id)
        {
            trainerCardOwner = trainer.User.Id;
            trainerCardSearch = string.Empty;
            trainerCardDraft = null;
            trainerCardDirty = false;
        }
        plugin.Configuration.TrainerCards ??= new();
        var saved = trainer.Collection.TrainerCard ?? TrainerCard.Preferences(plugin.Configuration.TrainerCards, trainer.User.Id);
        if (trainerCardDraft is null || !trainerCardDirty && !TrainerCard.Same(saved, trainerCardDraft))
        {
            trainerCardDraft = saved.Copy();
            trainerCardBaseline = trainer.Collection.TrainerCard?.Copy() ?? new();
        }
    }

    private async Task PublishTrainerCard()
    {
        var choice = trainerCardDraft!.Copy();
        choice.BackgroundId = TrainerCard.ResolveCosmetic(choice.BackgroundId, TrainerCard.BackgroundCategory, trainer!.TitleIds);
        choice.FoilId = TrainerCard.ResolveCosmetic(choice.FoilId, TrainerCard.FoilCategory, trainer.TitleIds);
        choice.SendOutEffectId = TrainerCard.ResolveCosmetic(choice.SendOutEffectId, TrainerCard.SendOutCategory, trainer.TitleIds);
        if (regionalLeagues.Count > 0)
        {
            var resolved = TrainerCard.Resolve(trainer!, choice, regionalLeagues);
            choice.TitleId = resolved.Title.Id;
            if (choice.BadgeIds is not null) choice.BadgeIds = resolved.Badges.Select(badge => badge.Id).ToList();
        }
        TrainerCardPreferences saved;
        try { saved = await InSession(plugin.Api.SaveTrainerCard(choice, baseline: trainerCardBaseline)); }
        catch (ApiException exception) when (exception.Code == "card_conflict")
        {
            await RefreshTrainer();
            throw;
        }
        if (plugin.Api.SnapshotChangeId(saved) is { } change) refreshState.CoverTrainerChange(change);
        trainerCardBaseline = saved.Copy();
        trainer!.Collection.TrainerCard = saved;
        trainerCardDraft = saved.Copy();
        trainerCardDirty = false;
        trainerProfiles.Clear();
        plugin.Configuration.TrainerCards[trainer.User.Id] = saved.Copy();
        try { plugin.Configuration.Save(); }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            Plugin.Log.Warning(error, "Trainer Card saved on the server. Could not update local settings.");
        }
        SetStatus(saved.Shared ? "Trainer card saved and shared." : "Trainer card saved. Your card is private.");
    }

    private async Task MigrateTrainerCard()
    {
        if (trainer?.Collection.TrainerCard is not null || trainer is null
            || plugin.Configuration.TrainerCards is null || !plugin.Configuration.TrainerCards.TryGetValue(trainer.User.Id, out var local)) return;
        try
        {
            var saved = await InSession(plugin.Api.SaveTrainerCard(local.Copy(), onlyIfMissing: true));
            trainer.Collection.TrainerCard = saved;
            if (plugin.Api.SnapshotChangeId(saved) is { } change) refreshState.CoverTrainerChange(change);
        }
        catch (StaleSessionException) { throw; }
        catch (ApiException exception) when (exception.StatusCode is 401 or 426) { throw; }
        catch (Exception exception) { Plugin.Log.Warning(exception, "Trainer card migration deferred"); }
    }

    private void OpenTrainerProfile(string id)
    {
        trainerProfileId = id;
        openTrainerWallet = false;
        openTrainerProfileTab = true;
        mainSection = 14;
        Run(LoadTrainerProfile, "Loading trainer card...");
    }

    private Task LoadTrainerProfile() => FetchTrainerProfile(trainerProfileId.Trim().ToUpperInvariant());

    private async Task FetchTrainerProfile(string id)
    {
        if (DateTimeOffset.UtcNow < trainerProfileBackoff)
        {
            if (viewedTrainerCode != id) viewedTrainerProfile = null;
            trainerProfileError = "Wait a moment before checking another Trainer Card.";
            SetStatus(trainerProfileError);
            return;
        }
        viewedTrainerProfile = null;
        trainerProfileError = string.Empty;
        try
        {
            var card = await InSession(trainerProfiles.Get(id, () => plugin.Api.GetTrainerProfile(id, disposeCancellation.Token)));
            ApplyTrainerProfile(id, card);
            SetStatus("Trainer card loaded.");
        }
        catch (ApiException exception) when (exception.StatusCode == 404)
        {
            trainerProfileError = "This trainer card is unavailable or private.";
            SetStatus(trainerProfileError);
        }
        catch (ApiException exception) when (exception.StatusCode == 429)
        {
            ExtendRetry(ref trainerProfileBackoff, ApiRetry.BackgroundRetryAt(DateTimeOffset.UtcNow, exception, 15));
            trainerProfileError = exception.Message;
            SetStatus(trainerProfileError);
        }
    }

    private void ApplyTrainerProfile(string id, TrainerProfileDto card)
    {
        viewedTrainerProfile = card;
        viewedTrainerCode = id;
        trainerProfileError = string.Empty;
        trainerProfileFreshUntil = DateTimeOffset.UtcNow + PublicCardFreshness;
    }

    private void RefreshViewedTrainerProfile(string code, TrainerProfileDto previous)
    {
        trainerProfileRetry = DateTimeOffset.UtcNow.AddSeconds(15);
        RunBackground(async token =>
        {
            try
            {
                var response = await plugin.Api.GetTrainerProfile(code, token);
                return () =>
                {
                    if (ReferenceEquals(viewedTrainerProfile, previous)) ApplyTrainerProfile(code, response);
                };
            }
            catch (ApiException ex) when (ex.StatusCode == 404)
            {
                return () =>
                {
                    if (!ReferenceEquals(viewedTrainerProfile, previous)) return;
                    viewedTrainerProfile = null;
                    trainerProfileError = "This trainer card is unavailable or private.";
                };
            }
        }, () => { }, until => ExtendRetry(ref trainerProfileBackoff, until), deferLiveUpdates: false);
    }

    private TrainerProfileDto? VisibleTrainerProfile(DateTimeOffset now) =>
        now < trainerProfileFreshUntil ? viewedTrainerProfile : null;

    private void DrawTrainerProfileLookup()
    {
        var now = DateTimeOffset.UtcNow;
        if (initialized && !busy && !backgroundRefreshing && now >= trainerProfileFreshUntil
            && now >= trainerProfileRetry && now >= trainerProfileBackoff
            && viewedTrainerProfile is { } previous && viewedTrainerCode is { } code)
            RefreshViewedTrainerProfile(code, previous);
        ImGui.TextWrapped("Enter a Trainer UID or vanity code to view a shared card.");
        ImGui.BeginDisabled(busy || now < trainerProfileBackoff);
        ImGui.SetNextItemWidth(-1);
        var enter = ImGui.InputTextWithHint("##TrainerProfileId", "ABCDEFGH23", ref trainerProfileId, 24, ImGuiInputTextFlags.EnterReturnsTrue);
        ImGui.BeginDisabled(string.IsNullOrWhiteSpace(trainerProfileId));
        if (DrawAccentSmallButton("Open card", CompanionAccent) || enter) Run(LoadTrainerProfile, "Loading trainer card...");
        ImGui.SameLine();
        if (DrawAccentSmallButton("Refresh card", CompanionMuted))
        {
            Run(LoadTrainerProfile, "Refreshing trainer card...");
        }
        ImGui.EndDisabled();
        ImGui.EndDisabled();
        ImGui.Spacing();
        if (trainerProfileError.Length > 0) ImGui.TextWrapped(trainerProfileError);
        if (VisibleTrainerProfile(now) is { } visible) DrawTrainerProfilePreview(visible);
        else if (viewedTrainerProfile is not null) ImGui.TextDisabled("Checking Trainer Card visibility...");
    }
}
