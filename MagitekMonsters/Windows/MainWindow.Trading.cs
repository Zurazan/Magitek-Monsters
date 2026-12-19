using System;
using System.Collections.Generic;
using System.Linq;
using System.Net.Http;
using System.Text.Json;
using System.Threading.Tasks;
using MagitekMonsters.Models;
using MagitekMonsters.Services;

namespace MagitekMonsters.Windows;

public sealed partial class MainWindow
{
    private TradingSnapshotDto? trading;
    private volatile bool tradeRefreshRequested;
    private DateTimeOffset nextTradePollAt, tradeRetryAfter;
    private bool tradeHistoryOpen, requestTradeHistory;
    private string tradeTrainerCode = "";
    private string tradePokemonId = "";
    private string wonderPokemonId = "";
    private int tradeHistoryPage;
    private StoragePicker? tradePicker;
    private bool requestTradeConfirmation;
    private string tradeConfirmationId = "";
    private int tradeConfirmationRevision;
    private bool requestWonderConfirmation;
    private HashSet<string> restrictedTradeSpecies = new(StringComparer.OrdinalIgnoreCase);
    private List<LegendaryBossDto>? tradingBossSource;
    private HashSet<string> tradingRestricted = [];
    private TrainerSnapshotDto? tradeSelectionSource;
    private string? cachedTradeId, cachedWonderId;
    private PokemonDto? cachedTradePokemon, cachedWonderPokemon;

    private void ResetTrading()
    {
        trading = null; tradeRefreshRequested = false; nextTradePollAt = tradeRetryAfter = DateTimeOffset.MinValue;
        refreshState.ResetTrades();
        tradeTrainerCode = tradePokemonId = wonderPokemonId = tradeConfirmationId = "";
        tradeHistoryPage = 0;
        tradeHistoryOpen = requestTradeHistory = false;
        requestTradeConfirmation = requestWonderConfirmation = false;
        requestTradeCancellation = false; tradeCancellationId = "";
        tradePicker = null; tradingBossSource = null; tradingRestricted = [];
        tradeSelectionSource = null; cachedTradeId = cachedWonderId = null;
        cachedTradePokemon = cachedWonderPokemon = null;
    }
    private void ApplyTrading(TradingSnapshotDto next)
    {
        trading = next; tradeRetryAfter = DateTimeOffset.MinValue;
        if (Guid.TryParseExact(next.ChangeId, "D", out var change)) refreshState.CoverTradeChange(change);
        if (next.Active?.YourPokemon?.Id == tradePokemonId) tradePokemonId = "";
        if (next.Wonder?.Pokemon.Id == wonderPokemonId) wonderPokemonId = "";
        nextTradePollAt = DateTimeOffset.UtcNow.AddSeconds(next.Active is not null ? 5 : next.Wonder is not null ? 15 : 60);
    }
    private bool ShouldRefreshTrading(DateTimeOffset now) => now >= tradeRetryAfter
        && (plugin.Connection.State == ServerConnectionState.Connected || IsOpen && mainSection == 16)
        && (tradeRefreshRequested || now >= nextTradePollAt || refreshState.HasTradeChanges);
    internal static bool TradeRosterChanged(TradingSnapshotDto? previous, TradingSnapshotDto next, TrainerSnapshotDto owner)
    {
        if (ReferenceEquals(previous, next)) return false;
        var direct = next.Active?.YourPokemon?.Id;
        var wonder = next.Wonder?.Pokemon.Id;
        if (previous is null || direct != previous.Active?.YourPokemon?.Id || wonder != previous.Wonder?.Pokemon.Id
            || next.Active?.Id != previous.Active?.Id || next.Wonder?.Id != previous.Wonder?.Id)
        {
            var missingDirect = direct is not null;
            var missingWonder = wonder is not null;
            foreach (var pokemon in owner.Storage)
            {
                if (pokemon.Id == direct) missingDirect = false;
                if (pokemon.Id == wonder) missingWonder = false;
                var expected = pokemon.Id == direct ? next.Active?.Id : pokemon.Id == wonder ? next.Wonder?.Id : null;
                if (pokemon.TradeLockId != expected) return true;
            }
            if (missingDirect || missingWonder) return true;
        }
        if (next.Receipts.Count == 0) return false;
        var known = previous?.Receipts.Select(r => r.Id).ToHashSet(StringComparer.Ordinal);
        HashSet<string>? owned = null;
        foreach (var receipt in next.Receipts)
        {
            if (known?.Contains(receipt.Id) == true) continue;
            owned ??= owner.Storage.Concat(owner.Party).Select(p => p.Id).ToHashSet(StringComparer.Ordinal);
            if (owned.Contains(receipt.Given.Id) && !ReturnedAfter(next.Receipts, receipt)) return true;
            if (previous is not null && !owned.Contains(receipt.Received.Id)) return true;
        }
        return false;
    }
    private static bool ReturnedAfter(List<TradeReceiptDto> receipts, TradeReceiptDto outgoing) =>
        DateTimeOffset.TryParse(outgoing.CreatedAt, out var sent) && receipts.Any(receipt =>
            receipt.Received.Id == outgoing.Given.Id && DateTimeOffset.TryParse(receipt.CreatedAt, out var received) && received > sent);

    private void BackgroundTrading()
    {
        tradeRefreshRequested = false;
        refreshState.ConsumeTradeChanges();
        RunBackground(async token =>
        {
            var next = await InSession(plugin.Api.GetTrades(token));
            return () =>
            {
                if (trainer is not null && TradeRosterChanged(trading, next, trainer)) refreshState.Trainer();
                ApplyTrading(next);
            };
        }, () =>
        {
            tradeRefreshRequested = true;
            tradeRetryAfter = DateTimeOffset.UtcNow.AddSeconds(10);
        }, until => ExtendRetry(ref tradeRetryAfter, until), deferLiveUpdates: false);
    }
    private void RunTrade(Func<Task<TradingSnapshotDto>> action, string progress, string success, string? activeTradeId = null, bool refreshTrainer = true)
        => Run(async () =>
        {
            TradingSnapshotDto next;
            try { next = await InSession(action()); }
            catch { tradeRefreshRequested = true; throw; }
            var waiting = activeTradeId is not null && next.Active?.Id == activeTradeId;
            var refresh = refreshTrainer && (!waiting || trainer is null || TradeRosterChanged(trading, next, trainer));
            ApplyTrading(next);
            if (refresh)
            {
                try { await InSession(RefreshTrainer()); }
                catch (Exception error) when (error is not (StaleSessionException or ApiException { StatusCode: 401 or 426 }))
                {
                    RetryTrainerRefresh(error);
                    Plugin.Log.Warning(error, "Trade saved but trainer refresh failed.");
                    SetStatus("Trade saved. Retrying the collection update...", true);
                    return;
                }
            }
            SetStatus(activeTradeId is not null && !waiting ? "Trade closed." : success);
        }, progress);
    private PokemonDto? TradingSelection(bool wonder)
    {
        if (!ReferenceEquals(tradeSelectionSource, trainer))
        {
            tradeSelectionSource = trainer; cachedTradeId = cachedWonderId = null;
            cachedTradePokemon = cachedWonderPokemon = null;
        }
        var id = wonder ? wonderPokemonId : tradePokemonId;
        if (trainer is null || string.IsNullOrEmpty(id)) return null;
        if ((wonder ? cachedWonderId : cachedTradeId) == id) return wonder ? cachedWonderPokemon : cachedTradePokemon;
        PokemonDto? selected = null;
        foreach (var pokemon in trainer.Party) if (pokemon.Id == id) { selected = pokemon; break; }
        if (selected is null)
            foreach (var pokemon in trainer.Storage) if (pokemon.Id == id) { selected = pokemon; break; }
        if (wonder) { cachedWonderId = id; cachedWonderPokemon = selected; }
        else { cachedTradeId = id; cachedTradePokemon = selected; }
        return selected;
    }
    private bool IsRestrictedTradeSpecies(PokemonDto pokemon)
    {
        if (!ReferenceEquals(tradingBossSource, legendaryBosses))
        {
            tradingBossSource = legendaryBosses;
            tradingRestricted = legendaryBosses.Select(boss => SpeciesDisplayCatalog.Get(boss.Species)?.BaseSpecies ?? boss.Species).ToHashSet(StringComparer.Ordinal);
        }
        var species = SpeciesDisplayCatalog.Get(pokemon.DisplaySpecies)?.BaseSpecies ?? pokemon.Species;
        return restrictedTradeSpecies.Contains(species) || tradingRestricted.Contains(species);
    }
    private async Task ViewTradedPokemon(TradeReceiptDto receipt)
    {
        if (trainer is null) return;
        await InSession(ViewReceivedPokemon(receipt.Received.Id, "Traded Pokémon selected."));
        if (receipt.SeenAt is null)
            await InSession(MarkOpenedReceipt(async () => ApplyTrading(await InSession(plugin.Api.ReadTradeReceipt(receipt.Id)))));
    }

    private async Task MarkOpenedReceipt(Func<Task> mark)
    {
        try { await mark(); }
        catch (Exception error) when (error is not StaleSessionException
            && error is (UnconfirmedActionException or HttpRequestException or JsonException or ApiException { StatusCode: 404 or 408 or 429 or >= 500 }))
        {
            Plugin.Log.Debug(error, "Could not mark the opened receipt as read.");
        }
    }

    private async Task ViewReceivedPokemon(string? pokemonId, string message)
    {
        var owner = trainer?.User.Id;
        if (owner is null) return;
        if (string.IsNullOrEmpty(pokemonId))
        {
            SetStatus("This Pokémon is no longer in your collection.");
            return;
        }
        PokemonDto? Find() => trainer?.Party.Find(entry => entry.Id == pokemonId) ?? trainer?.Storage.Find(entry => entry.Id == pokemonId);
        var pokemon = Find();
        if (pokemon is null)
        {
            await InSession(RefreshTrainer());
            if (trainer?.User.Id != owner) return;
            pokemon = Find();
        }
        if (pokemon is null) { SetStatus("This Pokémon is no longer in your collection."); return; }
        mainSection = pokemon.PartySlot.HasValue ? 1 : 2;
        if (mainSection == 1) selectedPartyPokemon = pokemon.Id;
        else InspectStoredPokemon(pokemon);
        SetStatus(message);
    }
}
