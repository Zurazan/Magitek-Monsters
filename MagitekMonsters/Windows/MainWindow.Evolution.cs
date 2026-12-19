using System;
using System.Linq;
using System.Numerics;
using System.Threading;
using System.Threading.Tasks;
using Dalamud.Bindings.ImGui;
using Dalamud.Plugin.Services;
using MagitekMonsters.Models;
using MagitekMonsters.Services;

namespace MagitekMonsters.Windows;

public sealed partial class MainWindow
{
    private const int TravelReportSeconds = 20;
    private const int HabitatRetrySeconds = 10;
    private const double MaxEvolutionTravel = 100_000;
    private Vector3? lastTravelPosition;
    private uint lastTravelTerritory;
    private object? travelPartySource;
    private string[] travelIds = [];
    private double travelDistance;
    private DateTimeOffset nextTravelReport = DateTimeOffset.MinValue;
    private bool travelReportBusy;
    private bool evolutionHabitatBusy;
    private DateTimeOffset nextEvolutionHabitatRead = DateTimeOffset.MinValue;
    private sealed record TravelBatch(string Id, string[] PokemonIds, double Distance);
    private TravelBatch? pendingTravel;
    private string? CurrentEvolutionTheme => loadedTerritory == Plugin.ClientState.TerritoryType ? habitat?.ThemeId : null;

    private void TrackEvolutionTravel(IFramework framework)
    {
        var player = Plugin.ObjectTable.LocalPlayer;
        if (!Plugin.ClientState.IsLoggedIn || player is null || trainer is null || plugin.Connection.State != ServerConnectionState.Connected)
        {
            lastTravelPosition = null;
            travelDistance = 0;
            return;
        }
        var now = DateTimeOffset.UtcNow;
        var territory = (uint)Plugin.ClientState.TerritoryType;
        if (CurrentEvolutionTheme is null && !evolutionHabitatBusy && now >= nextEvolutionHabitatRead)
        {
            evolutionHabitatBusy = true;
            nextEvolutionHabitatRead = now.AddSeconds(HabitatRetrySeconds);
            var context = CurrentTerritoryContext(territory);
            _ = ReadEvolutionHabitat(territory, context);
        }
        if (!ReferenceEquals(travelPartySource, trainer.Party))
        {
            var current = trainer.Party.Select(pokemon => pokemon.Id).Order().ToArray();
            if (!current.SequenceEqual(travelIds))
            {
                lastTravelPosition = null;
                travelDistance = 0;
            }
            travelIds = current;
            travelPartySource = trainer.Party;
        }
        if (lastTravelPosition.HasValue && territory == lastTravelTerritory)
        {
            var distance = Vector3.Distance(lastTravelPosition.Value, player.Position);
            if (float.IsFinite(distance) && distance < 30) travelDistance += distance;
        }
        lastTravelPosition = player.Position;
        lastTravelTerritory = territory;
        SendEvolutionTravel(now);
    }

    private void SendEvolutionTravel(DateTimeOffset now)
    {
        if (travelReportBusy || now < nextTravelReport || trainer is null) return;
        if (pendingTravel is null)
        {
            if (travelIds.Length == 0 || travelDistance < 1) return;
            if (trainer.Party.All(pokemon => pokemon.EvolutionProgress is { Travelled: >= MaxEvolutionTravel }))
            {
                travelDistance = 0;
                nextTravelReport = now.AddSeconds(TravelReportSeconds);
                return;
            }
            pendingTravel = new TravelBatch(Guid.NewGuid().ToString(), travelIds, Math.Min(1000, travelDistance));
            travelDistance -= pendingTravel.Distance;
        }
        travelReportBusy = true;
        nextTravelReport = now.AddSeconds(TravelReportSeconds);
        _ = ReportEvolutionTravel(pendingTravel);
    }

    private Task ReadEvolutionHabitat(uint territory, TerritoryContextInfo context) =>
        RunEvolutionRequest(async token =>
        {
            var result = await plugin.Api.GetHabitat(territory, context.LocalizedName, context.EnglishName, context.RegionName, context.ZoneName, token);
            return () => ApplyHabitat(territory, result);
        }, () => evolutionHabitatBusy = false, exception =>
        {
            ExtendRetry(ref nextEvolutionHabitatRead, ApiRetry.BackgroundRetryAt(DateTimeOffset.UtcNow, exception, HabitatRetrySeconds));
            Plugin.Log.Debug(exception, "Evolution territory lookup failed.");
        });

    private Task ReportEvolutionTravel(TravelBatch batch) =>
        RunEvolutionRequest(async token =>
        {
            var previous = trainer;
            var receipt = await plugin.Api.RecordEvolutionTravel(batch.Id, batch.PokemonIds, batch.Distance, token);
            return () =>
            {
                pendingTravel = null;
                if (receipt is not { ChangeId: { } change, Progress.Count: > 0 }
                    || previous is null || !ReferenceEquals(trainer, previous) || busy || backgroundRefreshing) return;
                foreach (var (id, distance) in receipt.Progress)
                {
                    if (previous.Party.FirstOrDefault(p => p.Id == id)?.EvolutionProgress is not { } saved) return;
                    saved.Travelled = Math.Max(saved.Travelled, distance);
                }
                refreshState.CoverTrainerChange(change);
            };
        }, () => travelReportBusy = false, exception =>
        {
            if (exception is ApiException { StatusCode: 400 or 404 or 409 })
                pendingTravel = null;
            else
                ExtendRetry(ref nextTravelReport, ApiRetry.BackgroundRetryAt(DateTimeOffset.UtcNow, exception, TravelReportSeconds));
            Plugin.Log.Debug(exception, "Evolution travel report failed.");
        });

    private async Task RunEvolutionRequest(Func<CancellationToken, Task<Action>> request, Action complete, Action<Exception> failed)
    {
        var session = sessionResponses.Generation;
        Action? apply = null;
        Exception? failure = null;
        try { apply = await InSession(request(disposeCancellation.Token)); }
        catch (StaleSessionException) { }
        catch (Exception exception) { failure = exception; }
        backgroundResults.Enqueue(() =>
        {
            if (!sessionResponses.IsCurrent(session) || disposeCancellation.IsCancellationRequested) return;
            complete();
            if (failure is ApiException { StatusCode: 401 })
            {
                Disconnect(false);
                SetStatus("Your session expired. Sign in again.", true);
            }
            else if (failure is ApiException { StatusCode: 426 } update) plugin.Api.Update.Require(update.Message);
            else if (failure is not null) failed(failure);
            else apply?.Invoke();
        });
    }

    private void DrawEvolutionCare(PokemonDto pokemon)
    {
        if (pokemon.EvolutionProgress is { } progress)
        {
            ImGui.PushStyleColor(ImGuiCol.Text, CompanionMuted);
            ImGui.TextWrapped($"Friendship: {progress.Friendship}/255   |   Party travel: {progress.Travelled:N0} yalms");
            ImGui.PopStyleColor();
            if (pokemon.Species == "Gimmighoul")
            {
                ImGui.PushStyleColor(ImGuiCol.Text, PokemonYellow);
                ImGui.TextWrapped($"Gimmighoul Coins: {progress.Coins}/999   |   Bag: {InventoryCount("gimmighoulcoin")}");
                ImGui.PopStyleColor();
                var count = Math.Min(99, Math.Min(999 - progress.Coins, InventoryCount("gimmighoulcoin")));
                ImGui.BeginDisabled(count <= 0);
                if (DrawAccentButton($"Feed {count} Gimmighoul Coins##Coins{pokemon.Id}", Vector2.Zero, PokemonYellow))
                    Run(() => UseTrainingItem(pokemon.Id, "gimmighoulcoin", null, count), "Feeding Gimmighoul Coins...");
                ImGui.EndDisabled();
            }
        }
        ImGui.PushStyleColor(ImGuiCol.Text, CompanionMuted);
        ImGui.TextWrapped("EV-reset berries also raise friendship, even with zero EVs.");
        ImGui.PopStyleColor();
    }
}
