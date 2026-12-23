using System;
using System.Linq;
using System.Numerics;
using System.Threading.Tasks;
using Dalamud.Bindings.ImGui;
using Dalamud.Game.ClientState.Conditions;
using Lumina.Excel.Sheets;
using MagitekMonsters.Contracts;
using MagitekMonsters.Models;
using MagitekMonsters.Services;

namespace MagitekMonsters.Windows;

public sealed partial class MainWindow
{
    private bool tracking;
    private FieldReportDto? joinedOutbreak;
    private EncounterDto? adventureOffer;
    private EncounterDto? walkedPastOffer;
    private EncounterDto? respondingToOffer;
    private string? adventureBattleRequested;
    private DateTimeOffset walkAwayRetryAt;
    private DateTimeOffset walkSearchRetryAt;
    private AdventureWalk walk;
    private uint adventureTerritory;
    private int adventureGeneration;
    private int lastWalkFrame;
    private int inspectedSpecies;
    private bool inHousingInterior;
    private bool ManualSearch => inHousingInterior || plugin.Configuration.ManualAdventure;
    private bool PartyReady => trainer!.Party.Any(p => p.Vitals is null || p.Vitals.Hp > 0);
    private string? AdventureTarget => joinedOutbreak?.Species ??
        (tracking && targetIndex > 0 ? habitat?.Species.ElementAtOrDefault(targetIndex - 1) : null);

    private void ResetAdventure()
    {
        adventureGeneration++;
        tracking = adventureNotCaughtOnly = adventureWishlistOnly = showHabitatJournal = false;
        targetIndex = inspectedSpecies = 0;
        adventureOffer = walkedPastOffer = respondingToOffer = null;
        walkAwayRetryAt = default;
        joinedOutbreak = null;
        adventureConditions = null;
        walk = default;
    }

    private void ObserveAdventure()
    {
        var territory = Plugin.ClientState?.IsLoggedIn == true ? (uint)Plugin.ClientState.TerritoryType : 0;
        if (territory != adventureTerritory)
        {
            ResetAdventure();
            adventureTerritory = territory;
            inHousingInterior = territory != 0 && AdventureWalk.IsHousingInterior(territory,
                Plugin.DataManager.GetExcelSheet<TerritoryType>().GetRowOrDefault(territory)?.TerritoryIntendedUse.RowId);
        }
        if (trainer is null || territory == 0) { walk.Pause(); return; }
        if (trainer.ActiveEncounter is not null) adventureOffer = null;
        if (!ManualSearch && adventureOffer is { } offer && !ReferenceEquals(offer, respondingToOffer) && !WalkingBlocked()
            && Plugin.ObjectTable?.LocalPlayer is { } player)
            ObserveWalkAway(player.Position, Environment.TickCount64);
        else if (adventureOffer is not null || !AdventureOpen) walk.Pause();
        if (!AdventureOpen) return;
        if (joinedOutbreak is not null && joinedOutbreak != LocalFieldReport(territory)) joinedOutbreak = null;
    }

    private static bool MountedTravel => Plugin.Condition is { } flags &&
        (flags[ConditionFlag.Mounted] || flags[ConditionFlag.InFlight]);

    private static bool WalkingBlocked()
    {
        var flags = Plugin.Condition;
        return flags is not null && (flags[ConditionFlag.BetweenAreas] || flags[ConditionFlag.BetweenAreas51]
            || flags[ConditionFlag.OccupiedInCutSceneEvent] || flags[ConditionFlag.WatchingCutscene] || flags[ConditionFlag.WatchingCutscene78]
            || flags[ConditionFlag.InCombat] || flags[ConditionFlag.RidingPillion] || flags[ConditionFlag.Unconscious]);
    }

    private bool CanWalk(uint territory) =>
        AdventureOpen && territory != 0 && !ManualSearch && !CollectionLocked && !RogueRunActive && DateTimeOffset.UtcNow >= walkSearchRetryAt &&
        PartyReady && habitat is { Species.Count: > 0 } && (!tracking || AdventureTarget is not null) &&
        plugin.Connection.State == ServerConnectionState.Connected && !WalkingBlocked() &&
        !ImGui.IsPopupOpen("", ImGuiPopupFlags.AnyPopup);

    private void CheckWalking(uint territory, TerritoryContextInfo context)
    {
        if (adventureOffer is not null) return;
        var frame = ImGui.GetFrameCount();
        if (frame == lastWalkFrame) return;
        if (frame != lastWalkFrame + 1) walk.Pause();
        lastWalkFrame = frame;
        if (!CanWalk(territory) || Plugin.ObjectTable.LocalPlayer is not { } player)
        {
            walk.Pause();
            return;
        }
        if (walk.Advance(player.Position, Environment.TickCount64, mounted: MountedTravel))
            Run(() => Search(territory, context, true), "Something is moving nearby...");
    }

    private void ObserveWalkAway(Vector3 position, long now)
    {
        if (adventureOffer is not { } offer || !walk.Advance(position, now, hasOffer: true, mounted: MountedTravel)) return;
        walkedPastOffer = offer;
        walkAwayRetryAt = default;
        adventureOffer = null;
        if (AdventureOpen && !busy) SetStatus("You moved on.", quiet: true);
    }

    private bool ShouldDismissWalkedPastOffer(DateTimeOffset now) => walkedPastOffer is not null
        && now >= walkAwayRetryAt && plugin.Connection.State == ServerConnectionState.Connected;

    private void DismissWalkedPastOffer()
    {
        var offer = walkedPastOffer!;
        RunBackground(async token =>
        {
            try { await plugin.Api.RespondToEncounter(new(Guid.Parse(offer.Id), offer.TerritoryId, true), token); }
            catch (ApiException ex) when (ex.Code == "offer_expired") { }
            return () => { if (ReferenceEquals(walkedPastOffer, offer)) walkedPastOffer = null; };
        }, () => { }, until => { if (ReferenceEquals(walkedPastOffer, offer)) walkAwayRetryAt = until; },
            deferLiveUpdates: false);
    }

    private DateTimeOffset? seenSaveAt;
    private void FlushSeen()
    {
        if (seenSaveAt is null) return;
        try
        {
            plugin.Configuration.Save();
            seenSaveAt = null;
        }
        catch (Exception error)
        {
            seenSaveAt = DateTimeOffset.UtcNow.AddSeconds(30);
            Plugin.Log.Warning(error, "Could not save seen Pokémon. Retrying later.");
        }
    }

    private void RememberSeen(PokemonDto pokemon)
    {
        var key = trainer!.User.Id;
        var seen = plugin.Configuration.SeenWildPokemon;
        if (!seen.TryGetValue(key, out var names)) seen[key] = names = [];
        var changed = names.Add(pokemon.Appearance);
        if (names.Add(pokemon.Species) || changed) seenSaveAt ??= DateTimeOffset.UtcNow.AddSeconds(3);
    }

    private bool Seen(string species) => plugin.Configuration.SeenWildPokemon.TryGetValue(trainer!.User.Id, out var seen) && seen.Contains(species);

    private async Task Search(uint territory, TerritoryContextInfo context, bool walking)
    {
        if (walking && DateTimeOffset.UtcNow < walkSearchRetryAt) return;
        var generation = adventureGeneration;
        var weather = adventureConditions is { WeatherBoost.Length: > 0 } conditions ? conditions.Weather : null;
        var request = new WildSearchRequest(territory, context.LocalizedName, context.EnglishName, context.RegionName,
            context.ZoneName, AdventureTarget, weather);
        EncounterDto found;
        try { found = await InSession(plugin.Api.PreviewWildEncounter(request, disposeCancellation.Token)); }
        catch (ApiException error) when (walking && (error.StatusCode == 429 || error is { StatusCode: 503, Code: "server_busy" }))
        {
            ExtendRetry(ref walkSearchRetryAt, ApiRetry.BackgroundRetryAt(DateTimeOffset.UtcNow, error));
            SetStatus(error.Message, quiet: true);
            return;
        }
        catch (UnconfirmedActionException error) when (walking && error.InnerException is ApiException { RetryAfterSeconds: > 0 } response)
        {
            ExtendRetry(ref walkSearchRetryAt, ApiRetry.BackgroundRetryAt(DateTimeOffset.UtcNow, response));
            throw;
        }
        catch (ApiException error) when (!walking && error.StatusCode == 429)
        {
            SetStatus(error.Message, isError: true);
            return;
        }
        if (found.Status != "offered") throw new InvalidOperationException("The server did not return a wild encounter preview.");
        backgroundResults.Enqueue(() =>
        {
            if (generation != adventureGeneration || trainer is null || trainer.ActiveEncounter is not null) return;
            adventureOffer = found;
            walkedPastOffer = null;
            RememberSeen(found.Pokemon);
            SetStatus($"A wild {found.Pokemon.DisplaySpecies} appeared!", quiet: true);
        });
    }

    private async Task RespondToOffer(EncounterDto offer, bool ignore)
    {
        var request = new WildOfferRequest(Guid.Parse(offer.Id), offer.TerritoryId, ignore);
        respondingToOffer = offer;
        try
        {
            var result = await InSession(plugin.Api.RespondToEncounter(request, disposeCancellation.Token));
            if (ReferenceEquals(adventureOffer, offer)) adventureOffer = null;
            if (ignore) SetStatus("You left the Pokémon alone.", quiet: true);
            else await InSession(EnterWildBattle(result));
        }
        catch (ApiException ex) when (ex.Code == "offer_expired")
        {
            if (ReferenceEquals(adventureOffer, offer)) adventureOffer = null;
            SetStatus(ex.Message);
        }
        finally
        {
            if (ReferenceEquals(respondingToOffer, offer)) respondingToOffer = null;
        }
    }

    private async Task EnterWildBattle(EncounterDto encounter)
    {
        adventureBattleRequested = encounter.Id;
        trainer!.ActiveEncounter = encounter;
        var generation = sessionResponses.Generation;
        backgroundResults.Enqueue(() =>
        {
            if (sessionResponses.IsCurrent(generation) && trainer is not null) RememberSeen(encounter.Pokemon);
        });
        refreshState.Trainer();
        await InSession(OpenEncounter(encounter));
        SetStatus(encounter.Pokemon.Shiny ? $"A shiny {encounter.Pokemon.DisplaySpecies} appeared!" : $"A wild {encounter.Pokemon.DisplaySpecies} appeared!");
    }
}
