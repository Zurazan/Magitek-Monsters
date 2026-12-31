using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Runtime.CompilerServices;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using MagitekMonsters.Models;
using MagitekMonsters.Contracts;

namespace MagitekMonsters.Services;

public sealed class ApiClient : IDisposable, IConnectionRecoveryApi
{
    public Task<FriendInboxDto> GetFriendInbox(CancellationToken token) =>
        Send<FriendInboxDto>(HttpMethod.Get, "/api/friends/inbox", null, true, token);
    public Task<FriendPageDto> GetFriends(string group, string search, int offset, string? selected = null, CancellationToken token = default) =>
        Send<FriendPageDto>(HttpMethod.Get, $"/api/friends?group={Uri.EscapeDataString(group)}&search={Uri.EscapeDataString(search.Trim())}&offset={offset}&limit=50" + (selected is null ? "" : "&selected=" + Uri.EscapeDataString(selected)), null, true, token);
    public Task<FriendMutationDto> AddFriend(string trainerId) => Send<FriendMutationDto>(HttpMethod.Post, "/api/friends", new FriendAddRequest(trainerId), true, default);
    public Task<FriendMutationDto> RemoveFriend(string userId) => Send<FriendMutationDto>(HttpMethod.Post, $"/api/friends/{userId}/remove", EmptyRequest.Instance, true, default);
    public Task<FriendMutationDto> BlockFriend(string userId) => Send<FriendMutationDto>(HttpMethod.Post, $"/api/friends/{userId}/block", EmptyRequest.Instance, true, default);
    public Task<FriendMutationDto> UnblockFriend(string userId) => Send<FriendMutationDto>(HttpMethod.Post, $"/api/friends/{userId}/unblock", EmptyRequest.Instance, true, default);
    public Task<FriendMutationDto> AcceptFriendRequest(string requestId) => Send<FriendMutationDto>(HttpMethod.Post, $"/api/friends/requests/{requestId}/accept", EmptyRequest.Instance, true, default);
    public Task<FriendMutationDto> DeclineFriendRequest(string requestId) => Send<FriendMutationDto>(HttpMethod.Post, $"/api/friends/requests/{requestId}/decline", EmptyRequest.Instance, true, default);
    public Task<FriendMutationDto> CancelFriendRequest(string requestId) => Send<FriendMutationDto>(HttpMethod.Post, $"/api/friends/requests/{requestId}/cancel", EmptyRequest.Instance, true, default);
    public Task<FriendMutationDto> InviteFriendToDen(string userId, string roomId) => Send<FriendMutationDto>(HttpMethod.Post, "/api/friends/den-invites", new FriendDenRequest(userId, roomId), true, default);
    public Task<FriendDenInviteDto> ReviewDenInvitation(string inviteId) => Send<FriendDenInviteDto>(HttpMethod.Post, $"/api/friends/den-invites/{inviteId}/accept", EmptyRequest.Instance, true, default);
    public Task<FriendDenInviteDto> DeclineDenInvitation(string inviteId) => Send<FriendDenInviteDto>(HttpMethod.Post, $"/api/friends/den-invites/{inviteId}/decline", EmptyRequest.Instance, true, default);
    public Task<TradingSnapshotDto> GetTrades(CancellationToken token = default) => Send<TradingSnapshotDto>(HttpMethod.Get, "/api/trades", null, true, token);
    public Task<TradingSnapshotDto> CreateTrade(string trainer, string pokemon, string request) => Send<TradingSnapshotDto>(HttpMethod.Post, "/api/trades", new TradeCreateRequest(trainer, pokemon, request), true, default);
    public Task<TradingSnapshotDto> OfferTrade(string id, string pokemon, int revision) => Send<TradingSnapshotDto>(HttpMethod.Post, $"/api/trades/{id}/offer", new TradeOfferRequest(pokemon, revision), true, default);
    public Task<TradingSnapshotDto> ConfirmTrade(string id, int revision) => Send<TradingSnapshotDto>(HttpMethod.Post, $"/api/trades/{id}/confirm", new TradeConfirmRequest(revision), true, default);
    public Task<TradingSnapshotDto> CancelTrade(string id) => Send<TradingSnapshotDto>(HttpMethod.Post, $"/api/trades/{id}/cancel", EmptyRequest.Instance, true, default);
    public Task<TradingSnapshotDto> DepositWonder(string pokemon, string request) => Send<TradingSnapshotDto>(HttpMethod.Post, "/api/trades/wonder", new WonderDepositRequest(pokemon, request), true, default);
    public Task<TradingSnapshotDto> WithdrawWonder(string id) => Send<TradingSnapshotDto>(HttpMethod.Post, $"/api/trades/wonder/{id}/withdraw", EmptyRequest.Instance, true, default);
    public Task<TradingSnapshotDto> ReadTradeReceipt(string id) => Send<TradingSnapshotDto>(HttpMethod.Post, $"/api/trades/receipts/{id}/seen", EmptyRequest.Instance, true, default);
    private readonly ProtectedTokenStore tokenStore;
    private readonly HttpClient http = CreateHttpClient();
    private static HttpClient CreateHttpClient() => new(new HttpClientHandler { AutomaticDecompression = DecompressionMethods.GZip })
        { Timeout = TimeSpan.FromSeconds(15) };
    private readonly JsonSerializerOptions json = new(JsonSerializerDefaults.Web);
    private readonly ConditionalWeakTable<object, SnapshotChange> snapshotChanges = new();
    private readonly ConditionalWeakTable<object, EntityTagHeaderValue> snapshotTags = new();
    private readonly TrainerRosterCache rosterCache = new();
    private readonly TradingSnapshotCache tradingCache = new();
    private sealed record SnapshotChange(string Id);
    public ClientUpdateState Update { get; } = new();
    public CatalogVersions Catalogs { get; } = new();
    public ServerConnection? Live { get; set; }

    public ApiClient(ProtectedTokenStore tokenStore)
    {
        this.tokenStore = tokenStore;
    }

    public bool HasSession => !string.IsNullOrWhiteSpace(tokenStore.Read());
    internal int StorageBatchLimit { get; private set; } = 100;
    public async Task<ServerMetadataDto> GetMetadata(CancellationToken cancellationToken = default)
    {
        var metadata = await Send<ServerMetadataDto>(HttpMethod.Get, "/api/meta", null, false, cancellationToken).ConfigureAwait(false);
        var limit = metadata.Capabilities.Storage.MaximumBatchSize;
        StorageBatchLimit = limit > 0 ? Math.Min(limit, StorageLimits.MaximumBatch) : 100;
        return metadata;
    }
    public string? SnapshotChangeId(object snapshot) => snapshotChanges.TryGetValue(snapshot, out var change) ? change.Id : null;

    public Task<AuthorizationFlowDto> StartXivAuth(CancellationToken cancellationToken = default) =>
        Send<AuthorizationFlowDto>(HttpMethod.Post, "/api/auth/xivauth/start", EmptyRequest.Instance, false, cancellationToken);

    public Task<AuthorizationPollDto> PollXivAuth(string loginId, CancellationToken cancellationToken = default) =>
        Send<AuthorizationPollDto>(HttpMethod.Post, "/api/auth/xivauth/poll", new LoginPollRequest(loginId), false, cancellationToken);

    public Task<TrainerSnapshotDto> GetMe(CancellationToken cancellationToken = default) =>
        Send<TrainerSnapshotDto>(HttpMethod.Get, "/api/me", null, true, cancellationToken);
    public Task<DiscordLinkDto> GetDiscordLink(CancellationToken token) =>
        Send<DiscordLinkDto>(HttpMethod.Get, "/api/trainer/discord", null, true, token);
    public Task<DiscordLinkDto> StartDiscordLink() =>
        Send<DiscordLinkDto>(HttpMethod.Post, "/api/trainer/discord/start", EmptyRequest.Instance, true, default);
    public Task<DiscordLinkDto> RespondDiscordLink(string action, string requestId, string? discordId) =>
        Send<DiscordLinkDto>(HttpMethod.Post, "/api/trainer/discord", new DiscordLinkRequest(action, requestId, discordId), true, default);
    public Task<JsonElement> SaveVanity(string? code) =>
        Send<JsonElement>(HttpMethod.Put, "/api/trainer/vanity", new TrainerVanityRequest(code), true, default);
    public Task<TrainerProfileDto> GetTrainerProfile(string trainerId, CancellationToken cancellationToken = default) =>
        Send<TrainerProfileDto>(HttpMethod.Get, $"/api/trainers/{Uri.EscapeDataString(trainerId.Trim())}/card", null, true, cancellationToken);
    public Task<TrainerCardPreferences> SaveTrainerCard(TrainerCardPreferences card, bool onlyIfMissing = false, TrainerCardPreferences? baseline = null) =>
        Send<TrainerCardPreferences>(HttpMethod.Put, "/api/trainer/card", new TrainerCardSaveRequest(card, onlyIfMissing, baseline), true, default);
    public Task<GiftInboxDto> GetGifts(CancellationToken cancellationToken = default, GiftInboxDto? previous = null) =>
        Send<GiftInboxDto>(HttpMethod.Get, "/api/gifts", null, true, cancellationToken, previousInbox: previous);
    public Task<GiftInboxDto> ReadGift(string receipt, CancellationToken cancellationToken = default) =>
        Send<GiftInboxDto>(HttpMethod.Post, $"/api/gifts/{receipt}/seen", null, true, cancellationToken);
    public Task<TrainerSnapshotDto> ClaimGift(string receipt, CancellationToken cancellationToken = default) =>
        Send<TrainerSnapshotDto>(HttpMethod.Post, $"/api/gifts/{receipt}/claim", EmptyRequest.Instance, true, cancellationToken);

    public Task<RaidBoardDto> GetRaids(CancellationToken cancellationToken = default) =>
        Send<RaidBoardDto>(HttpMethod.Get, "/api/raids", null, true, cancellationToken);
    public Task<RaidRoomDto> GetRaid(string id, CancellationToken cancellationToken = default) =>
        Send<RaidRoomDto>(HttpMethod.Get, $"/api/raids/{id}", null, true, cancellationToken);
    internal Task<RaidRoomDto> PollRaid(string id, RaidRoomDto? previous, CancellationToken token) =>
        Send<RaidRoomDto>(HttpMethod.Get, $"/api/raids/{id}", null, true, token,
            previousSnapshot: previous?.Id == id ? previous : null);
    public Task<RaidRoomDto> RaidAction(string? id, string action, IClientRequest body, CancellationToken cancellationToken = default) =>
        Send<RaidRoomDto>(HttpMethod.Post, id is null ? $"/api/raids/{action}" : $"/api/raids/{id}/{action}", body, true, cancellationToken);

    public Task<RecurringEventScheduleDto> GetRecurringEvents(CancellationToken cancellationToken = default) =>
        Send<RecurringEventScheduleDto>(HttpMethod.Get, "/api/recurring-events", null, true, cancellationToken);

    public Task<EncounterDto> SearchRecurringEvent(string occurrenceId, string species, string requestId) =>
        Send<EncounterDto>(HttpMethod.Post, "/api/recurring-events/encounter", new EventEncounterRequest(occurrenceId, species, requestId), true, default);

    public Task<BattleSnapshotDto> StartEventSanctuary(string opponentId, string eventOccurrenceId, string[] pokemonIds) =>
        Send<BattleSnapshotDto>(HttpMethod.Post, "/api/battles/pve", new TrainerBattleRequest(opponentId, "standard", pokemonIds, EventOccurrenceId: eventOccurrenceId), true, default);

    public Task<StarterCatalogDto> GetStarters(CancellationToken cancellationToken = default) =>
        Send<StarterCatalogDto>(HttpMethod.Get, "/api/catalog/starters", null, false, cancellationToken);

    private sealed record ShopCache(string Tag, ShopCatalogDto Catalog);
    private volatile ShopCache? shopCache;

    public Task<ShopCatalogDto> GetShop(CancellationToken cancellationToken = default) =>
        Send<ShopCatalogDto>(HttpMethod.Get, "/api/catalog/shop", null, false, cancellationToken);

    public Task<CollectionRewardCatalogDto> GetCollectionRewards(CancellationToken cancellationToken = default) =>
        Send<CollectionRewardCatalogDto>(HttpMethod.Get, "/api/catalog/collection-rewards", null, false, cancellationToken);

    public Task<TrainerSnapshotDto> RedeemCollectionReward(string requestId, string rewardId, string mode, CancellationToken cancellationToken = default) =>
        Send<TrainerSnapshotDto>(HttpMethod.Post, "/api/collection-exchange/redeem", new CollectionRewardRequest(requestId, rewardId, mode), true, cancellationToken);

    public Task<PrizePokemonCatalogDto> GetPrizePokemon(CancellationToken cancellationToken = default) =>
        Send<PrizePokemonCatalogDto>(HttpMethod.Get, "/api/catalog/prize-pokemon", null, false, cancellationToken);

    public Task<OpponentCatalogDto> GetOpponents(CancellationToken cancellationToken = default) =>
        Send<OpponentCatalogDto>(HttpMethod.Get, "/api/catalog/pve-opponents", null, false, cancellationToken);

    public Task<PokedexCatalogDto> GetPokedexCatalog(CancellationToken cancellationToken = default, PokedexCatalogDto? previous = null) =>
        Send<PokedexCatalogDto>(HttpMethod.Get, "/api/catalog/pokedex", null, true, cancellationToken, previousPokedex: previous);

    public Task<TrainerSnapshotDto> SelectStarter(string species, CancellationToken cancellationToken = default) =>
        Send<TrainerSnapshotDto>(HttpMethod.Post, "/api/trainer/starter", new SpeciesRequest(species), true, cancellationToken);

    public Task<FieldReportsDto> GetFieldReports(uint? territoryId, CancellationToken cancellationToken = default) =>
        Send<FieldReportsDto>(HttpMethod.Get, territoryId.HasValue
            ? $"/api/habitats/reports?territoryId={territoryId.Value}" : "/api/habitats/reports", null, true, cancellationToken, changesState: false);

    public Task<HabitatDto> GetHabitat(
        uint territoryId,
        string territoryName,
        string englishName,
        string regionName,
        string zoneName,
        CancellationToken cancellationToken = default) =>
        Send<HabitatDto>(HttpMethod.Get,
            $"/api/habitats/current?territoryId={territoryId}" +
            $"&territoryName={Uri.EscapeDataString(territoryName)}" +
            $"&englishName={Uri.EscapeDataString(englishName)}" +
            $"&regionName={Uri.EscapeDataString(regionName)}" +
            $"&zoneName={Uri.EscapeDataString(zoneName)}",
            null, true, cancellationToken);

    public Task<EncounterDto> PreviewWildEncounter(WildSearchRequest body, CancellationToken cancellationToken) =>
        Send<EncounterDto>(HttpMethod.Post, "/api/encounters/walk", body, true, cancellationToken, changesState: false);

    public Task<EncounterDto> RespondToEncounter(WildOfferRequest body, CancellationToken cancellationToken) =>
        Send<EncounterDto>(HttpMethod.Post, "/api/encounters/respond", body, true, cancellationToken, changesState: !body.Ignore);

    public Task<BattleSnapshotDto> StartWildBattle(string encounterId, CancellationToken cancellationToken = default) =>
        Send<BattleSnapshotDto>(HttpMethod.Post, "/api/battles/wild", new WildBattleRequest(encounterId), true, cancellationToken);

    public Task<TrainerSnapshotDto> MovePokemon(string pokemonId, string destination, int? slot = null, CancellationToken cancellationToken = default)
    {
        var body = new StorageMoveRequest(pokemonId, destination, slot);
        return Send<TrainerSnapshotDto>(HttpMethod.Post, "/api/storage/move", body, true, cancellationToken);
    }

    public Task<TrainerSnapshotDto> ReleasePokemon(string pokemonId, CancellationToken cancellationToken = default) =>
        Send<TrainerSnapshotDto>(HttpMethod.Delete, $"/api/pokemon/{pokemonId}", null, true, cancellationToken);

    public Task<TrainerSnapshotDto> EditPokemon(string pokemonId, string? nickname = null, bool? favorite = null) =>
        Send<TrainerSnapshotDto>(HttpMethod.Post, $"/api/pokemon/{pokemonId}/collection",
            nickname is not null ? new PokemonCollectionRequest(Nickname: nickname) : new PokemonCollectionRequest(Favorite: favorite), true, default);

    public Task<TrainerSnapshotDto> ChangePokeball(string pokemonId, string ballId, string expectedBallId) =>
        Send<TrainerSnapshotDto>(HttpMethod.Post, $"/api/pokemon/{pokemonId}/collection",
            new PokemonCollectionRequest(BallId: ballId, ExpectedBallId: expectedBallId), true, default);

    public Task<TrainerSnapshotDto> SaveTeam(string id, string name, IEnumerable<string> pokemonIds) =>
        Send<TrainerSnapshotDto>(HttpMethod.Post, "/api/teams", new SavedTeamRequest(id, name, pokemonIds.ToArray()), true, default);

    public Task<TrainerSnapshotDto> ApplyTeam(string id) =>
        Send<TrainerSnapshotDto>(HttpMethod.Post, $"/api/teams/{id}/apply", EmptyRequest.Instance, true, default);

    public Task<TrainerSnapshotDto> DeleteTeam(string id) =>
        Send<TrainerSnapshotDto>(HttpMethod.Delete, $"/api/teams/{id}", null, true, default);

    public Task<TrainerSnapshotDto> RenameBox(int boxNumber, string name) =>
        Send<TrainerSnapshotDto>(HttpMethod.Post, $"/api/boxes/{boxNumber}/name", new BoxNameRequest(name), true, default);

    internal Task<TrainerSnapshotDto> SetBoxSortLock(int boxNumber, bool locked, CancellationToken cancellationToken) =>
        Send<TrainerSnapshotDto>(HttpMethod.Post, $"/api/boxes/{boxNumber}/sort-lock", new BoxSortLockRequest(locked), true, cancellationToken);

    internal Task<TrainerSnapshotDto> SetBoxSkin(int boxNumber, string skinId) =>
        Send<TrainerSnapshotDto>(HttpMethod.Post, $"/api/boxes/{boxNumber}/skin", new BoxSkinRequest(skinId), true, default);

    public Task<TrainerSnapshotDto> MoveToBox(string pokemonId, int boxNumber) =>
        Send<TrainerSnapshotDto>(HttpMethod.Post, "/api/storage/box", new StorageBoxRequest(pokemonId, boxNumber), true, default);

    public Task<TrainerSnapshotDto> StorageBatch(string requestId, string action, IEnumerable<string> pokemonIds, int boxNumber = 1, bool favorite = true, CancellationToken cancellationToken = default)
    {
        var ids = pokemonIds.ToArray();
        var body = action switch
        {
            "box" => new StorageBatchRequest(requestId, action, ids, BoxNumber: boxNumber),
            "favorite" => new StorageBatchRequest(requestId, action, ids, Favorite: favorite),
            "release" => new StorageBatchRequest(requestId, action, ids, Confirmed: true),
            _ => new StorageBatchRequest(requestId, action, ids)
        };
        return Send<TrainerSnapshotDto>(HttpMethod.Post, "/api/storage/batch", body, true, cancellationToken);
    }

    internal Task<TrainerSnapshotDto> PlaceStoragePokemon(string requestId, string pokemonId, StorageSlotPlacement placement, CancellationToken cancellationToken) =>
        ChangeStorageLayout(new(requestId, "place", [pokemonId], Placement: placement), cancellationToken);

    internal Task<TrainerSnapshotDto> SortStorageBox(string requestId, int box, string[] pokemonIds, int[] expectedSlots, CancellationToken cancellationToken) =>
        ChangeStorageLayout(new(requestId, "sort", pokemonIds, BoxNumber: box, ExpectedSlots: expectedSlots), cancellationToken);

    internal Task<TrainerSnapshotDto> SortAllStorage(string requestId, StorageSortLayout layout, CancellationToken cancellationToken) =>
        ChangeStorageLayout(new(requestId, "sort-all", [], Layout: layout), cancellationToken);

    private async Task<TrainerSnapshotDto> ChangeStorageLayout(StorageBatchRequest request, CancellationToken cancellationToken)
    {
        try
        {
            return await Send<TrainerSnapshotDto>(HttpMethod.Post, "/api/storage/batch", request, true, cancellationToken).ConfigureAwait(false);
        }
        catch (ApiException exception) when (exception is { StatusCode: 400, Code: "invalid_request" })
        {
            ServerMetadataDto? metadata = null;
            try { metadata = await GetMetadata(cancellationToken).ConfigureAwait(false); }
            catch (Exception error) when (!cancellationToken.IsCancellationRequested
                && error is ApiException or HttpRequestException or JsonException or OperationCanceledException)
            {
                Plugin.Log.Debug(error, "Could not check server support for PC layout changes.");
            }
            var storage = metadata?.Capabilities.Storage;
            var unavailable = (request.Action, storage) switch
            {
                ("sort-all", { FullStorageSorting: false }) => "The server needs an update before you can sort all PC boxes.",
                ("sort", { BoxSorting: false }) => "The server needs an update before you can sort PC boxes.",
                ("place", { PartySlotPlacement: false }) when request.Placement?.IncludesParty == true => "The server needs an update before you can move or swap party slots from the PC.",
                ("place", { ExactSlotPlacement: false }) => "The server needs an update before you can move or swap PC slots.",
                _ => null
            };
            if (unavailable is not null) throw new ApiException(400, unavailable, "storage_layout_unavailable");
            throw;
        }
    }

    public Task<TextExportDto> ExportTeam(IEnumerable<string> pokemonIds) =>
        Send<TextExportDto>(HttpMethod.Post, "/api/teams/export", new TeamExportRequest([.. pokemonIds]), true, default, changesState: false);

    public Task<BattleHelpDto> GetBattleHelp(CancellationToken cancellationToken = default) =>
        Send<BattleHelpDto>(HttpMethod.Get, "/api/catalog/battle-help", null, true, cancellationToken);

    public Task<PvpFormatCatalogDto> GetFriendlyFormats(CancellationToken cancellationToken = default) => Send<PvpFormatCatalogDto>(HttpMethod.Get, "/api/catalog/pvp-formats", null, false, cancellationToken);
    public Task<PvpStatusDto> ChallengeTrainer(string trainerId, IEnumerable<string> pokemonIds, string formatId) =>
        Send<PvpStatusDto>(HttpMethod.Post, "/api/pvp/challenges", new ChallengeRequest(trainerId, pokemonIds.ToArray(), formatId), true, default);

    public Task<PvpStatusDto> AcceptChallenge(string id, IEnumerable<string> pokemonIds) =>
        Send<PvpStatusDto>(HttpMethod.Post, $"/api/pvp/challenges/{id}/accept", new ChallengeAcceptRequest(pokemonIds.ToArray()), true, default);

    public Task<PvpStatusDto> ResolveChallenge(string id, string action) =>
        Send<PvpStatusDto>(HttpMethod.Post, $"/api/pvp/challenges/{id}/{action}", EmptyRequest.Instance, true, default);

    public Task<FrontierCatalogDto> GetFrontierCatalog(CancellationToken cancellationToken = default) =>
        Send<FrontierCatalogDto>(HttpMethod.Get, "/api/catalog/frontier", null, false, cancellationToken);

    public Task<SpecialTrialCatalogDto> GetSpecialTrials(CancellationToken cancellationToken = default) =>
        Send<SpecialTrialCatalogDto>(HttpMethod.Get, "/api/catalog/special-trials", null, false, cancellationToken);

    public Task<LegendaryCatalogDto> GetLegendaryCatalog(CancellationToken cancellationToken = default) =>
        Send<LegendaryCatalogDto>(HttpMethod.Get, "/api/catalog/legendary-bosses", null, false, cancellationToken);

    public Task<TrainerSnapshotDto> BuyLegendaryPermit(string requestId, string bossId, string? currency = null) =>
        Send<TrainerSnapshotDto>(HttpMethod.Post, "/api/legendary/redeem", new LegendaryPermitRequest(requestId, bossId, currency), true, default);

    public Task<RogueCatalogDto> GetRogueCatalog() =>
        Send<RogueCatalogDto>(HttpMethod.Get, "/api/rogue/catalog", null, true, default);

    public Task<RogueStateDto> GetRogue() =>
        Send<RogueStateDto>(HttpMethod.Get, "/api/rogue", null, true, default);

    public Task<RogueStandingsDto> GetRogueStandings(CancellationToken token) =>
        Send<RogueStandingsDto>(HttpMethod.Get, "/api/rogue/standings", null, true, token);

    public Task<RogueStateDto> ActInRogue(RogueCommandRequest request) =>
        Send<RogueStateDto>(HttpMethod.Post, "/api/rogue/action", request, true, default);

    public Task<BattleSnapshotDto> StartFrontier(string bracket, string teamMode, string rentalId, IEnumerable<string> pokemonIds) =>
        Send<BattleSnapshotDto>(HttpMethod.Post, "/api/frontier/start", teamMode == "rental"
            ? new FrontierStartRequest(bracket, teamMode, RentalId: rentalId) : new FrontierStartRequest(bracket, teamMode, PokemonIds: pokemonIds.ToArray()), true, default);

    public Task<FrontierRunDto> DraftFactory(string bracket) =>
        Send<FrontierRunDto>(HttpMethod.Post, "/api/frontier/factory/draft", new FactoryDraftRequest(bracket), true, default);

    public Task<BattleSnapshotDto> PickFactory(string runId, int revision, IEnumerable<string> pokemonIds) =>
        Send<BattleSnapshotDto>(HttpMethod.Post, "/api/frontier/factory/pick", new FactoryPickRequest(runId, revision, pokemonIds.ToArray()), true, default);

    public Task<BattleSnapshotDto> NextFrontier(string runId, int revision, string? swapOutId = null, string? swapInId = null) =>
        Send<BattleSnapshotDto>(HttpMethod.Post, "/api/frontier/next", new FrontierNextRequest(runId, revision, swapOutId, swapInId), true, default);

    public Task<FrontierRunDto> AbandonFrontier(string runId, int revision) =>
        Send<FrontierRunDto>(HttpMethod.Post, "/api/frontier/abandon", new RunRequest(runId, revision), true, default);

    public Task<TrainerSnapshotDto> RedeemFrontierReward(string requestId, string rewardId, int quantity) =>
        Send<TrainerSnapshotDto>(HttpMethod.Post, "/api/frontier/redeem", new RewardPurchaseRequest(requestId, rewardId, quantity), true, default);

    public Task<EncounterDto> StartParadoxResearch(string permitId) =>
        Send<EncounterDto>(HttpMethod.Post, "/api/frontier/paradox/encounter", new ParadoxEncounterRequest(permitId), true, default);

    public Task<TrainerSnapshotDto> BuyItem(string itemId, int quantity, CancellationToken cancellationToken = default) =>
        BuyItem(new ShopPurchaseRequest(itemId, quantity, Guid.NewGuid().ToString()), cancellationToken);

    internal Task<TrainerSnapshotDto> BuyItem(ShopPurchaseRequest purchase, CancellationToken cancellationToken) =>
        Send<TrainerSnapshotDto>(HttpMethod.Post, "/api/shop/buy", purchase, true, cancellationToken);

    public Task<EvTrainingPlanDto> PreviewEvTraining(string pokemonId, Dictionary<string, int> targetEvs, bool useResetItem, CancellationToken cancellationToken = default) =>
        Send<EvTrainingPlanDto>(HttpMethod.Post, "/api/items/ev-plan/preview", new EvTrainingRequest(pokemonId, targetEvs, useResetItem), true, cancellationToken, changesState: false);

    public Task<TrainerSnapshotDto> ApplyEvTraining(string pokemonId, Dictionary<string, int> targetEvs, bool useResetItem, string previewHash, string requestId) =>
        Send<TrainerSnapshotDto>(HttpMethod.Post, "/api/items/ev-plan/apply", new EvTrainingRequest(pokemonId, targetEvs, useResetItem, previewHash, requestId), true, default);

    public Task<TrainerSnapshotDto> UseTeraShard(string pokemonId, string teraType, CancellationToken cancellationToken = default) =>
        Send<TrainerSnapshotDto>(HttpMethod.Post, "/api/items/train", new TrainingItemRequest(pokemonId, "terashard", 1, TeraType: teraType), true, cancellationToken);

    public Task<TrainerSnapshotDto> RedeemPrizePokemon(PrizePurchaseRequest request, CancellationToken cancellationToken = default) =>
        Send<TrainerSnapshotDto>(HttpMethod.Post, "/api/prize-exchange/redeem", request, true, cancellationToken);

    public Task<TrainerSnapshotDto> UseTrainingItem(
        string pokemonId,
        string itemId,
        string? stat,
        int quantity = 1,
        int? targetIv = null,
        CancellationToken cancellationToken = default)
    {
        var body = new TrainingItemRequest(pokemonId, itemId, quantity, stat, TargetIv: targetIv);
        return Send<TrainerSnapshotDto>(HttpMethod.Post, "/api/items/train", body, true, cancellationToken);
    }

    public Task<PokemonBuildDto> GetPokemonBuild(string pokemonId, CancellationToken cancellationToken = default) =>
        Send<PokemonBuildDto>(HttpMethod.Get, $"/api/pokemon/{pokemonId}/build", null, true, cancellationToken);

    public Task<TrainerSnapshotDto> TeachMove(string pokemonId, string itemId, string? forgetMove, CancellationToken cancellationToken = default)
    {
        var body = new TeachMoveRequest(pokemonId, itemId, forgetMove);
        return Send<TrainerSnapshotDto>(HttpMethod.Post, "/api/moves/teach", body, true, cancellationToken);
    }

    public Task<TrainerSnapshotDto> UseRareCandy(string pokemonId, CancellationToken cancellationToken = default) =>
        Send<TrainerSnapshotDto>(HttpMethod.Post, "/api/items/rare-candy", new PokemonRequest(pokemonId), true, cancellationToken);

    public Task<EvolutionTravelResult> RecordEvolutionTravel(string requestId, string[] pokemonIds, double distance, CancellationToken cancellationToken = default) =>
        Send<EvolutionTravelResult>(HttpMethod.Post, "/api/pokemon/travel", new EvolutionTravelRequest(requestId, pokemonIds, distance), true, cancellationToken);

    public Task<TrainerSnapshotDto> EvolvePokemon(string pokemonId, string targetSpecies, EvolutionEnvironment? environment, CancellationToken cancellationToken = default, bool includeTerritory = false) =>
        Send<TrainerSnapshotDto>(HttpMethod.Post, "/api/pokemon/evolve", new EvolveRequest(pokemonId, targetSpecies, environment?.ToRequest(includeTerritory)), true, cancellationToken);

    public Task<TrainerSnapshotDto> SetHeldItem(string pokemonId, string? itemId, CancellationToken cancellationToken = default) =>
        Send<TrainerSnapshotDto>(HttpMethod.Post, "/api/pokemon/held-item", new HeldItemRequest(pokemonId, itemId), true, cancellationToken);

    public Task<TrainerSnapshotDto> ChangeForm(string pokemonId, string targetSpecies, string? targetAbility, string? forgetMove, EvolutionEnvironment? environment, CancellationToken cancellationToken = default) =>
        Send<TrainerSnapshotDto>(HttpMethod.Post, "/api/pokemon/form", new FormChangeRequest(pokemonId, targetSpecies, environment?.ToRequest(), targetAbility, forgetMove), true, cancellationToken);

    public Task<TrainerSnapshotDto> FusePokemon(string requestId, string pokemonId, string partnerId, string targetSpecies, string? forgetMove, CancellationToken cancellationToken = default) =>
        Send<TrainerSnapshotDto>(HttpMethod.Post, "/api/pokemon/fuse", new FusionRequest(requestId, pokemonId, partnerId, targetSpecies, forgetMove), true, cancellationToken);

    public Task<TrainerSnapshotDto> UnfusePokemon(string requestId, string pokemonId, string fusionId, CancellationToken cancellationToken = default) =>
        Send<TrainerSnapshotDto>(HttpMethod.Post, "/api/pokemon/unfuse", new UnfusionRequest(requestId, pokemonId, fusionId), true, cancellationToken);

    public Task<TrainerSnapshotDto> ResolveMoveLearning(
        string learningId,
        string? forgetMove,
        CancellationToken cancellationToken = default)
    {
        var body = new ResolveMoveRequest(forgetMove);
        return Send<TrainerSnapshotDto>(HttpMethod.Post, $"/api/moves/{learningId}/resolve", body, true, cancellationToken);
    }

    public Task<TrainerSnapshotDto> RelearnMove(
        string pokemonId,
        string move,
        string? forgetMove,
        CancellationToken cancellationToken = default)
    {
        var body = new RelearnMoveRequest(pokemonId, move, forgetMove);
        return Send<TrainerSnapshotDto>(HttpMethod.Post, "/api/moves/relearn", body, true, cancellationToken);
    }

    public Task<BattleSnapshotDto> StartBattle(string opponentId, string challenge, string? monotype, string[] pokemonIds, CancellationToken cancellationToken = default,
        string? circuitId = null, string? sanctuaryCaptureSpecies = null)
    {
        var body = new TrainerBattleRequest(opponentId, challenge, pokemonIds, monotype, circuitId, SanctuaryCaptureSpecies: sanctuaryCaptureSpecies);
        return Send<BattleSnapshotDto>(HttpMethod.Post, "/api/battles/pve", body, true, cancellationToken);
    }

    public Task<BattleSnapshotDto> ChooseBattleAction(string battleId, string choice, int? revision = null, CancellationToken cancellationToken = default) =>
        Send<BattleSnapshotDto>(HttpMethod.Post, $"/api/battles/{battleId}/choose",
            new BattleChoiceRequest(choice, revision), true, cancellationToken);

    public Task<BattleSnapshotDto> GetBattle(string battleId, CancellationToken cancellationToken = default) =>
        Send<BattleSnapshotDto>(HttpMethod.Get, $"/api/battles/{battleId}", null, true, cancellationToken);

    internal Task<BattleSnapshotDto> PollBattle(string battleId, BattleSnapshotDto? previous, bool pvp, CancellationToken token) =>
        Send<BattleSnapshotDto>(HttpMethod.Get, $"/api/{(pvp ? "pvp/" : "")}battles/{battleId}", null, true, token,
            previousSnapshot: previous?.Id == battleId ? previous : null);

    public Task<BattleSnapshotDto> StartLeague(string[] pokemonIds, bool rematch = false, CancellationToken cancellationToken = default, string? circuitId = null) =>
        Send<BattleSnapshotDto>(HttpMethod.Post, "/api/league/start", new LeagueStartRequest(pokemonIds, rematch, circuitId), true, cancellationToken);
    public Task<BattleSnapshotDto> NextLeague(string runId, int revision, CancellationToken cancellationToken = default) =>
        Send<BattleSnapshotDto>(HttpMethod.Post, "/api/league/next", new RunRequest(runId, revision), true, cancellationToken);
    public Task<LeagueRunDto> HealLeague(string runId, int revision, string itemId, string pokemonId, string? moveId, CancellationToken cancellationToken = default) =>
        Send<LeagueRunDto>(HttpMethod.Post, "/api/league/medicine", new LeagueMedicineRequest(runId, revision, itemId, pokemonId, moveId), true, cancellationToken);
    public Task<LeagueRunDto> AbandonLeague(string runId, int revision, CancellationToken cancellationToken = default) =>
        Send<LeagueRunDto>(HttpMethod.Post, "/api/league/abandon", new RunRequest(runId, revision), true, cancellationToken);

    public async Task<LeaderboardDto> GetLeaderboard(string category, string? seasonId, CancellationToken token)
    {
        if (category != "rogue")
            return await Send<LeaderboardDto>(HttpMethod.Get, "/api/leaderboards/" + Uri.EscapeDataString(category)
                + (seasonId is null ? "" : "?seasonId=" + Uri.EscapeDataString(seasonId)), null, true, token);
        var scores = await GetRogueStandings(token);
        return new()
        {
            Category = category, SeasonId = "all-time", Seasons = [new("all-time", "All time", true)],
            Entries = scores.Entries.Select(Row).ToList(), Mine = scores.Own is { } own ? Row(own) : null
        };

        static LeaderboardEntryDto Row(RogueScoreDto row) => new(row.Place,
            string.IsNullOrEmpty(row.TrainerCode) ? null : row.TrainerCode, row.Bosses - 3, row.IsOwn, null, 0, 0, 0);
    }

    public Task<RankedHallDto> GetHallPreview(CancellationToken token) =>
        Send<RankedHallDto>(HttpMethod.Get, "/api/pvp/hall-of-fame?preview=true", null, true, token);

    public Task<RankedHallDto> GetRankedHall(string? seasonId = null, CancellationToken cancellationToken = default) =>
        Send<RankedHallDto>(HttpMethod.Get, "/api/pvp/hall-of-fame" + (seasonId is null ? "" : "?seasonId=" + Uri.EscapeDataString(seasonId)), null, true, cancellationToken);

    public Task<PvpStatusDto> GetPvpStatus(CancellationToken cancellationToken = default) =>
        Send<PvpStatusDto>(HttpMethod.Get, "/api/pvp/status", null, true, cancellationToken);

    public Task<PvpStatusDto> JoinPvpQueue(string mode, string formatId, IEnumerable<string> pokemonIds, CancellationToken cancellationToken = default) =>
        Send<PvpStatusDto>(HttpMethod.Post, "/api/pvp/queue", new PvpQueueRequest(mode, formatId, pokemonIds.ToArray()), true, cancellationToken);

    public Task<PvpStatusDto> LeavePvpQueue(CancellationToken cancellationToken = default) =>
        Send<PvpStatusDto>(HttpMethod.Delete, "/api/pvp/queue", null, true, cancellationToken);

    public Task<BattleSnapshotDto> GetPvpBattle(string battleId, CancellationToken cancellationToken = default) =>
        Send<BattleSnapshotDto>(HttpMethod.Get, $"/api/pvp/battles/{battleId}", null, true, cancellationToken);

    public Task<BattleSnapshotDto> ChoosePvpBattleAction(string battleId, string choice, CancellationToken cancellationToken = default, int? revision = null) =>
        Send<BattleSnapshotDto>(HttpMethod.Post, $"/api/pvp/battles/{battleId}/choose", new BattleChoiceRequest(choice, revision), true, cancellationToken);

    public Task<BattleSnapshotDto> ForfeitPvpBattle(string battleId, CancellationToken cancellationToken = default) =>
        Send<BattleSnapshotDto>(HttpMethod.Post, $"/api/pvp/battles/{battleId}/forfeit", EmptyRequest.Instance, true, cancellationToken);

    public Task<PvpStatusDto> DismissPvpBattle(CancellationToken cancellationToken = default) =>
        Send<PvpStatusDto>(HttpMethod.Delete, "/api/pvp/battle", null, true, cancellationToken);

    public void SaveSession(SessionDto session) { tokenStore.Write(session.AccessToken); rosterCache.Reset(); tradingCache.Reset(); }

    public Task<TrainerSnapshotDto> RestParty(int? expectedPrice, CancellationToken cancellationToken = default) =>
        Send<TrainerSnapshotDto>(HttpMethod.Post, "/api/trainer/rest", new PartyRestRequest(expectedPrice), true, cancellationToken);

    public void Logout() { tokenStore.Clear(); rosterCache.Reset(); tradingCache.Reset(); Catalogs.Reset(); }

    public async Task Disconnect(PvpStatusDto? pvp)
    {
        var token = tokenStore.Read();
        Logout();
        if (string.IsNullOrWhiteSpace(token)) return;

        try
        {
            if (pvp?.State == "queued") await SendDisconnectRequest(HttpMethod.Delete, "/api/pvp/queue", token).ConfigureAwait(false);
            else if (pvp?.Battle is { Status: "active" } battle && Guid.TryParseExact(battle.Id, "D", out var battleId))
                await SendDisconnectRequest(HttpMethod.Post, $"/api/pvp/battles/{battleId:D}/forfeit", token).ConfigureAwait(false);
        }
        catch (Exception exception) when (exception is HttpRequestException or OperationCanceledException or ObjectDisposedException)
        { Plugin.Log.Warning(exception, "Magitek Monsters could not cleanly leave PvP during disconnect"); }

        await SendDisconnectRequest(HttpMethod.Post, "/api/auth/logout", token).ConfigureAwait(false);
    }

    private async Task SendDisconnectRequest(HttpMethod method, string path, string token)
    {
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(5));
        using var request = CreateRequest(method, path);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        if (method == HttpMethod.Post) request.Content = JsonContent.Create(EmptyRequest.Instance);
        using var response = await http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, deadline.Token).ConfigureAwait(false);
        if (response.StatusCode != HttpStatusCode.Unauthorized) response.EnsureSuccessStatusCode();
    }

    public void Dispose() { rosterCache.Reset(); tradingCache.Reset(); http.Dispose(); }

    private async Task<T> Send<T>(HttpMethod method, string path, IClientRequest? body, bool authenticated, CancellationToken cancellationToken, bool changesState = true, bool fullRoster = false, TrainerRosterCache.Request? recoveryOf = null, GiftInboxDto? previousInbox = null, PokedexCatalogDto? previousPokedex = null, T? previousSnapshot = default)
    {
        if (Update.Required) throw new ApiException(426, Update.Message, "client_update_required");
        var contract = body is null ? null : ApiRequestContracts.Find(method.Method, path);
        if (body is not null && contract?.BodyType != body.GetType())
            throw new InvalidOperationException("The request does not match its API contract.");
        var started = System.Diagnostics.Stopwatch.GetTimestamp();
        var serverTiming = "unavailable";
        var transport = "HTTP";
        var statusCode = 0;
        double setupMs = -1, requestMs = -1, parseMs = -1;
        var dispatched = false;
        var catalogRequest = Catalogs.BeginRequest();
        TrainerRosterCache.Request? rosterRequest = null;
        TradingSnapshotCache.Request? tradingRequest = null;
        string? requestToken = null;
        var snapshotTag = previousSnapshot is not null && snapshotTags.TryGetValue(previousSnapshot, out var savedTag) ? savedTag : null;
        try
        {
            if (authenticated && Live is { CanInvoke: true } live && ServerConnection.Command(method, path, body) is { } command)
            {
                transport = "SignalR";
                setupMs = System.Diagnostics.Stopwatch.GetElapsedTime(started).TotalMilliseconds;
                var sent = System.Diagnostics.Stopwatch.GetTimestamp();
                dispatched = true;
                try
                {
                    var sentTag = snapshotTag?.ToString();
                    var isRaid = typeof(T) == typeof(RaidRoomDto);
                    if (sentTag is not null)
                        command = isRaid ? command with { RaidTag = sentTag } : command with { BattleTag = sentTag };
                    var reply = await live.Invoke(command, cancellationToken).ConfigureAwait(false);
                    requestMs = System.Diagnostics.Stopwatch.GetElapsedTime(sent).TotalMilliseconds;
                    parseMs = 0;
                    object? value = typeof(T) == typeof(BattleSnapshotDto) ? reply.Battle : isRaid ? reply.Raid : reply.Pvp;
                    var replyTag = isRaid ? reply.RaidTag : reply.BattleTag;
                    if (value is null && previousSnapshot is not null && sentTag is not null && replyTag == sentTag)
                        return previousSnapshot;
                    if (value is BattleSnapshotDto or RaidRoomDto && EntityTagHeaderValue.TryParse(replyTag, out var tag))
                        snapshotTags.Add(value, tag);
                    return value is T liveResult ? liveResult : throw new HttpRequestException("The live response was incomplete.");
                }
                catch (Exception exception) when (method == HttpMethod.Get && !cancellationToken.IsCancellationRequested
                    && exception is HttpRequestException or OperationCanceledException)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    transport = "SignalR to HTTP";
                }
            }
            using var request = CreateRequest(method, path);
            if (snapshotTag is not null) request.Headers.IfNoneMatch.Add(snapshotTag);
            ShopCache? previousShop = null;
            if (typeof(T) == typeof(ShopCatalogDto))
            {
                request.Headers.Add(ProtocolInfo.ShopHeader, "ids");
                previousShop = shopCache;
                if (previousShop is not null) request.Headers.IfNoneMatch.Add(new EntityTagHeaderValue(previousShop.Tag));
            }
            if (authenticated)
            {
                var token = tokenStore.Read();
                if (string.IsNullOrWhiteSpace(token))
                    throw new ApiException(401, "Log in before using this feature.");
                request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
                if ((previousInbox?.Version ?? previousPokedex?.Version) is { Length: 64 } version && version.All(Uri.IsHexDigit))
                    request.Headers.IfNoneMatch.Add(new EntityTagHeaderValue($"\"{version}\""));
                if (typeof(T) == typeof(TradingSnapshotDto))
                {
                    tradingRequest = tradingCache.Begin(token);
                    if (method == HttpMethod.Get && tradingRequest.Basis is { } basis) request.Headers.IfNoneMatch.Add(new EntityTagHeaderValue(basis.ETag));
                }
                if (typeof(T) == typeof(TrainerSnapshotDto))
                {
                    requestToken = token;
                    rosterRequest = rosterCache.Begin(token, fullRoster, recoveryOf);
                    var storageDeltaVersion = ProtocolInfo.StorageDeltaFor(method.Method, path,
                        body is StorageBatchRequest { Placement: { IncludesParty: true } });
                    rosterRequest.ApplyHeaders(request.Headers, storageDeltaVersion);
                }
            }
            if (body is not null)
                request.Content = JsonContent.Create(body, body.GetType(), options: json);

            setupMs = System.Diagnostics.Stopwatch.GetElapsedTime(started).TotalMilliseconds;
            var sentAt = System.Diagnostics.Stopwatch.GetTimestamp();
            dispatched = true;
            using var response = await http.SendAsync(request, cancellationToken).ConfigureAwait(false);
            requestMs = System.Diagnostics.Stopwatch.GetElapsedTime(sentAt).TotalMilliseconds;
            if (response.Headers.Date is { } serverTime && requestMs < 1500) Live?.ObserveServerTime(serverTime, precise: false);
            statusCode = (int)response.StatusCode;
            if (response.Headers.TryGetValues("Server-Timing", out var timings)) serverTiming = string.Join(",", timings);
            if (await Update.Observe(response, cancellationToken).ConfigureAwait(false))
                throw new ApiException(426, Update.Message, "client_update_required");
            var catalogVersion = response.Headers.TryGetValues(ProtocolInfo.CatalogHeader, out var versions) ? string.Join(",", versions) : null;
            Catalogs.Observe(catalogVersion, catalogRequest);
            if (response.StatusCode == HttpStatusCode.NotModified && previousSnapshot is not null && snapshotTag is not null && snapshotTag.Equals(response.Headers.ETag))
                return previousSnapshot;
            if (response.StatusCode == HttpStatusCode.NotModified && previousShop is not null && response.Headers.ETag?.Tag == previousShop.Tag)
            {
                var cached = previousShop.Catalog;
                var copy = new ShopCatalogDto { InventoryItems = cached.InventoryItems, Items = cached.Items, TrainingItems = cached.TrainingItems };
                Catalogs.Record(copy, catalogVersion, catalogRequest);
                return (T)(object)copy;
            }
            if (response.StatusCode == HttpStatusCode.NotModified && previousPokedex?.Version is { Length: 64 } dexVersion
                && response.Headers.ETag?.Tag == $"\"{dexVersion}\"" && request.Headers.IfNoneMatch.Count != 0)
            {
                var copy = new PokedexCatalogDto { Version = dexVersion, Pokemon = previousPokedex.Pokemon };
                Catalogs.Record(copy, catalogVersion, catalogRequest);
                return (T)(object)copy;
            }
            if (response.StatusCode == HttpStatusCode.NotModified && previousInbox?.Version is { Length: 64 } previousVersion
                && response.Headers.ETag?.Tag == $"\"{previousVersion}\"" && request.Headers.IfNoneMatch.Count != 0)
                return (T)(object)previousInbox;
            if (response.StatusCode == HttpStatusCode.NotModified && method == HttpMethod.Get && tradingRequest is not null)
                return (T)(object)tradingCache.Reuse(tradingRequest, response.Headers.ETag?.Tag);
            if (!response.IsSuccessStatusCode)
            {
                ApiErrorDto? payload = null;
                try
                {
                    payload = await response.Content.ReadFromJsonAsync<ApiErrorDto>(json, cancellationToken).ConfigureAwait(false);
                }
                catch (JsonException)
                {
                    // Non-JSON proxy errors use the HTTP status below.
                }
                throw new ApiException((int)response.StatusCode, payload?.Message ?? $"Server returned HTTP {(int)response.StatusCode}.", payload?.Error,
                    ApiRetry.RetryDelay(payload, response.Headers.RetryAfter, response.Headers.Date ?? DateTimeOffset.UtcNow));
            }

            var parseStarted = System.Diagnostics.Stopwatch.GetTimestamp();
            var result = await response.Content.ReadFromJsonAsync<T>(json, cancellationToken).ConfigureAwait(false)
                ?? throw new ApiException((int)response.StatusCode, "The server returned an empty response.");
            if (result is BattleSnapshotDto or RaidRoomDto && response.Headers.ETag is { } receivedTag)
                snapshotTags.Add(result, receivedTag);
            if (result is ShopCatalogDto stock)
                shopCache = response.Headers.ETag is { IsWeak: false } shopTag ? new(shopTag.Tag, stock) : null;
            if (result is TradingSnapshotDto trades && tradingRequest is not null)
            {
                if (method == HttpMethod.Get) tradingCache.Complete(tradingRequest, response.Headers.ETag is { IsWeak: false } tag ? tag.Tag : null, trades);
                else tradingCache.Invalidate(tradingRequest);
            }
            if (result is TrainerSnapshotDto roster && rosterRequest is not null)
            {
                try { rosterCache.Complete(rosterRequest, roster); }
                catch (TrainerRosterCacheException) when (!fullRoster && rosterCache.IsCurrent(rosterRequest) && tokenStore.Read() == requestToken)
                {
                    TrainerSnapshotDto recovered;
                    try
                    {
                        recovered = await Send<TrainerSnapshotDto>(HttpMethod.Get, "/api/me", null, true, cancellationToken,
                            fullRoster: true, recoveryOf: rosterRequest).ConfigureAwait(false);
                    }
                    catch (Exception error) when (method != HttpMethod.Get && changesState && !cancellationToken.IsCancellationRequested
                        && error is not ApiException { StatusCode: 401 or 426 })
                    {
                        throw new ApiException(409, "Your change was saved. Trainer data could not refresh.", "mutation_committed",
                            (error as ApiException)?.RetryAfterSeconds);
                    }
                    if (response.Headers.TryGetValues(ProtocolInfo.ChangeHeader, out var committed)
                        && Guid.TryParseExact(string.Join(",", committed), "D", out var committedId))
                    {
                        snapshotChanges.Remove(recovered);
                        snapshotChanges.Add(recovered, new(committedId.ToString("D")));
                    }
                    return (T)(object)recovered;
                }
            }
            if (result is ServerMetadataDto metadata && catalogVersion is null)
            {
                catalogVersion = metadata.CatalogVersion;
                Catalogs.Observe(catalogVersion, catalogRequest);
            }
            if (!typeof(T).IsValueType) Catalogs.Record(result, catalogVersion, catalogRequest);
            parseMs = System.Diagnostics.Stopwatch.GetElapsedTime(parseStarted).TotalMilliseconds;
            if (result is TrainerSnapshotDto or TrainerCardPreferences
                && response.Headers.TryGetValues(ProtocolInfo.ChangeHeader, out var changes)
                && Guid.TryParseExact(string.Join(",", changes), "D", out var change))
                snapshotChanges.Add(result, new(change.ToString("D")));
            if (result is TrainerSnapshotDto snapshot)
            {
                Plugin.Log.Debug("Trainer snapshot response: {Method} / {PokemonCount} Pokemon / {Bytes} bytes / request {RequestMs:F1} ms / parse {ParseMs:F1} ms / server {ServerTiming}",
                    method.Method, snapshot.Party.Count + snapshot.Storage.Count, response.Content.Headers.ContentLength ?? -1, requestMs, parseMs, serverTiming);
            }
            return result;
        }
        catch (ApiException exception) when (exception is { StatusCode: 503, Code: "server_busy" }
            && contract?.Path is "/api/pvp/battles/{battleId}/choose" or "/api/pvp/battles/{battleId}/forfeit"
                or "/api/battles/{battleId}/choose" or "/api/encounters/walk" or "/api/rogue/action")
        {
            throw;
        }
        catch (Exception exception) when (dispatched && authenticated && changesState && method != HttpMethod.Get && method != HttpMethod.Head
            && !cancellationToken.IsCancellationRequested && (exception is HttpRequestException or OperationCanceledException or JsonException
                or ApiException { StatusCode: (>= 200 and < 300) or 408 or 500 or 502 or 503 or 504 }))
        {
            Plugin.Log.Warning(exception, "Magitek Monsters action outcome unknown: {Method} {Route} / {Transport} / HTTP {StatusCode} / {ElapsedMs:F0} ms / server {ServerTiming}",
                method.Method, DiagnosticRoute(method, path), transport, exception is ApiException error ? error.StatusCode : statusCode,
                System.Diagnostics.Stopwatch.GetElapsedTime(started).TotalMilliseconds, serverTiming);
            throw new UnconfirmedActionException(exception);
        }
        finally
        {
            var elapsed = System.Diagnostics.Stopwatch.GetElapsedTime(started).TotalMilliseconds;
            if (elapsed >= 500 && !cancellationToken.IsCancellationRequested
                && (path.StartsWith("/api/battles/", StringComparison.Ordinal) || path.StartsWith("/api/pvp/", StringComparison.Ordinal) || path == "/api/me"))
                Plugin.Log.Information("Slow Magitek Monsters request: {Method} {Route} took {ElapsedMs:F0} ms / {Transport} / HTTP {StatusCode} / setup {SetupMs:F1} ms / request {RequestMs:F1} ms / parse {ParseMs:F1} ms / server {ServerTiming}",
                    method.Method, DiagnosticRoute(method, path), elapsed, transport, statusCode, setupMs, requestMs, parseMs, serverTiming);
        }
    }

    private static string DiagnosticRoute(HttpMethod method, string path) => ApiRequestContracts.Find(method.Method, path)?.Path
        ?? (path == "/api/me" ? path : path.StartsWith("/api/battles/", StringComparison.Ordinal) ? "/api/battles/{battleId}"
            : path.StartsWith("/api/pvp/battles/", StringComparison.Ordinal) ? "/api/pvp/battles/{battleId}" : "/api");

    private HttpRequestMessage CreateRequest(HttpMethod method, string path)
    {
        var request = new HttpRequestMessage(method, BuildUri(path));
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
        request.Headers.TryAddWithoutValidation(ProtocolInfo.ProtocolHeader, ProtocolInfo.Version);
        request.Headers.TryAddWithoutValidation(ProtocolInfo.ClientHeader, ClientBuildVersion.Current);
        return request;
    }

    private Uri BuildUri(string path)
    {
        var root = Configuration.OfficialServerUrl;
        if (!Uri.TryCreate(root + path, UriKind.Absolute, out var uri) || (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps))
            throw new ApiException(0, "The configured server URL is invalid.");
        return uri;
    }
}
