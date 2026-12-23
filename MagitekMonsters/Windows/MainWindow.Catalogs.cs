using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.ExceptionServices;
using System.Threading;
using System.Threading.Tasks;
using MagitekMonsters.Models;
using MagitekMonsters.Services;

namespace MagitekMonsters.Windows;

public sealed partial class MainWindow
{
    private long loadedCatalogGeneration = -1;
    private string? loadedBaseRevision;
    private long loadedCatalogSession = -1;
    private bool catalogRefreshRequested;
    private bool catalogCheckBusy;
    private DateTimeOffset nextCatalogCheckAt;
    private DateTimeOffset nextLegacyCatalogRefreshAt = DateTimeOffset.UtcNow.AddMinutes(5);
    private DateTimeOffset nextPokedexRefreshAt, pokedexRetryAfter;
    private DateTimeOffset? nextBattleHelpAt;
    private bool pokedexRefreshRequested;
    private long pokedexGeneration;
    private PokedexCatalogDto? pokedexBasis;

    private void RetryCatalogs()
    {
        catalogRefreshRequested = true;
        ExtendRetry(ref nextCatalogRetryAt, DateTimeOffset.UtcNow.AddSeconds(5));
    }

    private void ObserveCatalogVersion()
    {
        if (!CompanionOpen || catalogCheckBusy || DateTimeOffset.UtcNow < nextCatalogCheckAt) return;
        catalogCheckBusy = true;
        nextCatalogCheckAt = DateTimeOffset.UtcNow.AddMinutes(1);
        _ = Check();
        async Task Check()
        {
            DateTimeOffset? retry = null;
            try { await plugin.Api.GetMetadata(disposeCancellation.Token).ConfigureAwait(false); }
            catch (OperationCanceledException) when (disposeCancellation.IsCancellationRequested) { }
            catch (Exception exception)
            {
                retry = ApiRetry.BackgroundRetryAt(DateTimeOffset.UtcNow, exception, 10);
                Plugin.Log.Debug(exception, "Catalog version check failed");
            }
            finally
            {
                backgroundResults.Enqueue(() =>
                {
                    catalogCheckBusy = false;
                    if (retry is { } until) nextCatalogCheckAt = until;
                    else if (plugin.Api.Catalogs.Revision is null && DateTimeOffset.UtcNow >= nextLegacyCatalogRefreshAt)
                    {
                        catalogRefreshRequested = true;
                        nextLegacyCatalogRefreshAt = DateTimeOffset.UtcNow.AddMinutes(5);
                    }
                });
            }
        }
    }

    private void BackgroundCatalogs()
    {
        catalogRefreshRequested = false;
        RunBackground(token => FetchCatalogs(true, true, token), RetryCatalogs, until => nextCatalogRetryAt = until, deferLiveUpdates: false);
    }

    private bool ApplyHabitat(uint territory, MagitekMonsters.Models.HabitatDto next)
    {
        if (Plugin.ClientState.TerritoryType != territory) return false;
        var applied = plugin.Api.Catalogs.TryApply([next], () =>
        {
            if (loadedTerritory != territory || habitat is null) ResetAdventure();
            else if (!habitat.Species.SequenceEqual(next.Species))
            {
                var old = habitat.Species;
                int Remap(int index) => index > 0 && index <= old.Count
                    ? next.Species.FindIndex(name => name.Equals(old[index - 1], StringComparison.OrdinalIgnoreCase)) + 1 : 0;
                targetIndex = Remap(targetIndex);
                inspectedSpecies = Remap(inspectedSpecies);
                if (joinedOutbreak?.Species is { } species && !next.Species.Contains(species)) joinedOutbreak = null;
                if (targetIndex == 0) tracking = false;
            }
            habitat = next;
            loadedTerritory = territory;
        });
        if (!applied) RetryCatalogs();
        return applied;
    }

    private void ApplyPokedex(MagitekMonsters.Models.PokedexCatalogDto next, long requestedGeneration)
    {
        if (requestedGeneration != pokedexGeneration) return;
        if (!plugin.Api.Catalogs.TryApply([next], () =>
        {
            pokedexGeneration++;
            pokedexCatalog = next.Pokemon;
            pokedexBasis = next;
            pokedexRefreshRequested = false;
            pokedexRetryAfter = default;
            nextPokedexRefreshAt = DateTimeOffset.UtcNow.AddMinutes(2);
            if (selectedPokedexSpecies is not null && !next.Pokemon.Any(entry => entry.Registered
                && entry.Species.Equals(selectedPokedexSpecies, StringComparison.OrdinalIgnoreCase))) selectedPokedexSpecies = null;
        })) RetryCatalogs();
    }

    private void RequestPokedexIfChanged(MagitekMonsters.Models.PokedexDto? previous, MagitekMonsters.Models.PokedexDto next)
    {
        if (ConnectionRecovery.PokedexGuideChanged(previous, next)) RequestPokedexRefresh();
    }

    private void RequestPokedexRefresh()
    {
        pokedexGeneration++;
        pokedexRefreshRequested = true;
        nextPokedexRefreshAt = pokedexRetryAfter;
    }

    private bool ShouldRefreshPokedex(DateTimeOffset now) => now >= nextPokedexRefreshAt
        && (pokedexRefreshRequested || IsOpen && mainSection == 6);

    private void BackgroundPokedex()
    {
        var dexGeneration = pokedexGeneration;
        nextPokedexRefreshAt = DateTimeOffset.UtcNow.AddSeconds(10);
        RunBackground(async token =>
        {
            var next = await plugin.Api.GetPokedexCatalog(token, pokedexBasis);
            return () => ApplyPokedex(next, dexGeneration);
        }, () =>
        {
            if (dexGeneration == pokedexGeneration) nextPokedexRefreshAt = DateTimeOffset.UtcNow.AddSeconds(10);
        }, until =>
        {
            pokedexRetryAfter = until;
            ExtendRetry(ref nextPokedexRefreshAt, until);
        }, deferLiveUpdates: false);
    }

    private async Task RefreshFriendlyFormats()
    {
        var catalog = await InSession(plugin.Api.GetFriendlyFormats(disposeCancellation.Token));
        if (!plugin.Api.Catalogs.TryApply([catalog], () => { friendlyFormats.Clear(); friendlyFormats.AddRange(catalog.Formats); })) RetryCatalogs();
    }

    private sealed record CatalogRetry(long Session, long Generation, string? User, Dictionary<string, Task> Completed);
    private CatalogRetry? catalogRetry;

    private void ApplyOpponents(OpponentCatalogDto catalog)
    {
        opponents = catalog.Opponents;
        regionalLeagues = catalog.Regions;
        if (catalog.CommunityLeague is { CurrentSeason: > 0 } next && communityLeague is { } previous)
        {
            if (next.CurrentSeason != previous.CurrentSeason) serverPvpRefreshRequested = true;
            if (next.Circuits.FirstOrDefault()?.Id == $"community-s{next.CurrentSeason}" &&
                previous.Circuits.FirstOrDefault()?.Id != next.Circuits[0].Id &&
                communityCircuitId == previous.Circuits.FirstOrDefault()?.Id)
            {
                communityCircuitId = communityTrainerId = "";
                communityFinals = false;
            }
        }
        communityLeague = catalog.CommunityLeague;
        loadedBaseRevision = catalog.BaseRevision ?? plugin.Api.Catalogs.Revision;
        loadedCatalogSession = sessionResponses.Generation;
    }

    private async Task<Action> FetchCatalogs(bool includePokedex, bool refreshHabitat, CancellationToken token)
    {
        var territory = refreshHabitat && trainer is not null ? (uint?)Plugin.ClientState.TerritoryType : null;
        TerritoryContextInfo? context = territory.HasValue ? CurrentTerritoryContext(territory.Value) : null;
        var session = sessionResponses.Generation;
        var user = trainer?.User.Id;
        var dexGeneration = pokedexGeneration;
        var versions = plugin.Api.Catalogs;
        var retry = Interlocked.Exchange(ref catalogRetry, null);
        var parts = new Dictionary<string, Task>();
        Task<T> Part<T>(string name, Func<Task<T>> fetch) where T : class
        {
            var task = retry is not null && retry.Session == session && retry.User == user
                && retry.Generation == versions.Generation && retry.Completed.GetValueOrDefault(name) is Task<T> cached
                && cached.IsCompletedSuccessfully && versions.TryApply([cached.Result], static () => { })
                ? cached : fetch();
            parts.Add(name, task);
            return task;
        }
        var opponentsTask = Part("opponentsTask", () => plugin.Api.GetOpponents(token));
        if (refreshHabitat && loadedBaseRevision is { Length: 64 } known && session == loadedCatalogSession
            && versions.Generation != loadedCatalogGeneration && versions.Revision is not null && retry is null)
        {
            var next = await opponentsTask.ConfigureAwait(false);
            if (next.BaseRevision == known)
                return () =>
                {
                    if (!versions.TryApply([next], () =>
                    {
                        ApplyOpponents(next);
                        loadedCatalogGeneration = versions.Generation;
                        catalogRefreshRequested = false;
                        catalogError = null;
                        nextCatalogRetryAt = DateTimeOffset.MinValue;
                    })) RetryCatalogs();
                };
        }
        var starterTask = Part("starterTask", () => plugin.Api.GetStarters(token));
        var shopTask = Part("shopTask", () => plugin.Api.GetShop(token));
        var collectionTask = Part("collectionTask", () => plugin.Api.GetCollectionRewards(token));
        var frontierTask = Part("frontierTask", () => plugin.Api.GetFrontierCatalog(token));
        var legendaryTask = Part("legendaryTask", () => plugin.Api.GetLegendaryCatalog(token));
        var trialsTask = Part("trialsTask", () => plugin.Api.GetSpecialTrials(token));
        var prizeTask = Part("prizeTask", () => plugin.Api.GetPrizePokemon(token));
        var formatsTask = Part("formatsTask", () => plugin.Api.GetFriendlyFormats(token));
        var includeDetails = includePokedex && plugin.Api.HasSession;
        var now = DateTimeOffset.UtcNow;
        var pokedexTask = includeDetails && now >= pokedexRetryAfter
            ? Part($"pokedex:{dexGeneration}", () => plugin.Api.GetPokedexCatalog(token, pokedexBasis)) : null;
        var helpTask = includeDetails && !(nextBattleHelpAt > now)
            ? Part("helpTask", () => plugin.Api.GetBattleHelp(token)) : null;
        var habitatTask = context is { } area ? Part("habitat" + territory + area.ToString(), () => plugin.Api.GetHabitat(territory!.Value, area.LocalizedName, area.EnglishName, area.RegionName, area.ZoneName, token)) : null;
        var batch = Task.WhenAll(parts.Values);
        try { await batch.ConfigureAwait(false); }
        catch
        {
            if (!token.IsCancellationRequested && versions.Revision is not null && sessionResponses.IsCurrent(session))
            {
                if (starterTask.IsCompletedSuccessfully && starterTask.Result.Starters.Count == 0) parts.Remove("starterTask");
                var completed = parts.Where(pair => pair.Value.IsCompletedSuccessfully).ToDictionary();
                Interlocked.Exchange(ref catalogRetry, new(session, versions.Generation, user, completed));
            }
            var errors = batch.Exception?.InnerExceptions.OfType<ApiException>();
            var relevant = errors?.FirstOrDefault(error => error.StatusCode is 401 or 426)
                ?? errors?.MaxBy(error => error.RetryAfterSeconds);
            if (relevant is { StatusCode: 401 or 426 } or { RetryAfterSeconds: not null })
                ExceptionDispatchInfo.Throw(relevant);
            throw;
        }
        if (starterTask.Result.Starters.Count == 0) throw new InvalidOperationException("The server returned an empty starter catalog.");
        var responses = new List<object> { starterTask.Result, shopTask.Result, collectionTask.Result, frontierTask.Result,
            legendaryTask.Result, trialsTask.Result, prizeTask.Result, opponentsTask.Result, formatsTask.Result };
        if (pokedexTask is not null) responses.Add(pokedexTask.Result);
        if (helpTask is not null) responses.Add(helpTask.Result);
        if (habitatTask is not null) responses.Add(habitatTask.Result);
        return () =>
        {
            if (!plugin.Api.Catalogs.TryApply(responses, () =>
            {
                starters = starterTask.Result.Starters;
                ApplyShopCatalog(shopTask.Result);
                collectionRewards = collectionTask.Result.Rewards;
                researchHabitats = collectionTask.Result.Habitats;
                trainer?.Pokedex.SetHabitats(researchHabitats);
                frontierRentals = frontierTask.Result.Rentals;
                frontierPayouts = frontierTask.Result.Payouts;
                legendaryBosses = legendaryTask.Result.Bosses;
                restrictedTradeSpecies = legendaryTask.Result.RestrictedTradeSpecies.ToHashSet(StringComparer.OrdinalIgnoreCase);
                legendaryRequiredIds = legendaryTask.Result.RequiredBossIds;
                if (pendingLegendaryPermit is { } permit) pendingLegendaryPermit = legendaryBosses.FirstOrDefault(boss => boss.Id == permit.Id);
                specialTrials = trialsTask.Result.Trials;
                prizePokemon = prizeTask.Result.Pokemon.OrderBy(prize => prize.Price)
                    .ThenBy(prize => prize.Species, StringComparer.OrdinalIgnoreCase).ToList();
                ApplyOpponents(opponentsTask.Result);
                friendlyFormats.Clear(); friendlyFormats.AddRange(formatsTask.Result.Formats);
                if (friendlyFormats.All(format => format.Id != friendlyFormatId)) friendlyFormatId = friendlyFormats.FirstOrDefault()?.Id ?? "gen9nationaldex";
                if (pokedexTask is not null) ApplyPokedex(pokedexTask.Result, dexGeneration);
                if (helpTask is not null) ApplyBattleHelp(helpTask.Result);
                if (habitatTask is not null && Plugin.ClientState.TerritoryType == territory) ApplyHabitat(territory!.Value, habitatTask.Result);
                raidBoard = null; raidRefreshRequested = true;
                nextEventRefresh = eventRetryAfter;
                loadedCatalogGeneration = plugin.Api.Catalogs.Generation;
                catalogRefreshRequested = false; catalogError = null;
                nextCatalogRetryAt = DateTimeOffset.MinValue;
                nextLegacyCatalogRefreshAt = DateTimeOffset.UtcNow.AddMinutes(5);
                SetStatus("Game data updated.", quiet: true);
            })) RetryCatalogs();
        };
    }
}
