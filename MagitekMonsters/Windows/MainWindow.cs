using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Linq;
using System.Net.Http;
using System.Numerics;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Dalamud.Bindings.ImGui;
using Dalamud.Game;
using Dalamud.Interface.Windowing;
using Dalamud.Utility;
using Lumina.Excel.Sheets;
using MagitekMonsters.Models;
using MagitekMonsters.Services;

namespace MagitekMonsters.Windows;

public sealed partial class MainWindow : Window, IDisposable
{
    private const int PokemonThemeColorCount = 41;
    private const int PokemonThemeStyleCount = 11;
    private static readonly Vector4 PokemonRed = new(0.88f, 0.15f, 0.18f, 1f);
    private static readonly Vector4 PokemonBlue = new(0.18f, 0.48f, 0.91f, 1f);
    private static readonly Vector4 PokemonYellow = new(1f, 0.80f, 0.18f, 1f);
    private static readonly Vector4 PokemonGreen = new(0.25f, 0.76f, 0.40f, 1f);
    private static readonly Vector4 PokemonOrange = new(1f, 0.52f, 0.16f, 1f);
    private static readonly Vector4 HpBarRed = new(0.88f, 0.16f, 0.19f, 1f);
    private static readonly Vector4 ExpBarBlue = new(0.15f, 0.48f, 0.92f, 1f);
    private static readonly Vector4 PanelSurface = new(0.12f, 0.12f, 0.13f, 1f);

    private readonly Plugin plugin;
    private EvolutionEnvironment? evolutionEnvironment;
    private string evolutionEnvironmentLabel = string.Empty;
    private DateTimeOffset nextEnvironmentReadAt = DateTimeOffset.MinValue;
    private TrainerSnapshotDto? trainerState;
    private TrainerSnapshotDto? trainer
    {
        get => trainerState;
        set
        {
            if (trainerState?.User.Id != value?.User.Id) { ResetAdventure(); walkSearchRetryAt = default; giftPage = 0; headerFeedback.Clear(); ResetTrainerProfiles(); ResetEvTrainingPlanner(); ResetTeamAnalysis(); ResetCollectionWishlist(); ResetStorageSearches(); ResetBattleLog(); ResetRegionalLeagues(); ResetFrontierDesk(); ResetMartCatalog(); ResetPokemonBuildCache(); ResetTrading(); ResetFriends(); ResetBrowseCaches(); ResetSanctuaries(); ResetRogue(); ResetPokemonSummary(); }
            else if (value is not null && trainerState is not null)
                RequestPokedexIfChanged(trainerState.Pokedex, value.Pokedex);
            navigationAlertTrainer = null;
            cardEditorCache = null;
            trainerState = value;
            value?.Pokedex.SetHabitats(researchHabitats);
            if (value is not null && plugin.Api?.SnapshotChangeId(value) is { } change) refreshState.CoverTrainerChange(change);
            ExtendRetry(ref nextGiftRefreshAt, DateTimeOffset.UtcNow.AddSeconds(60));
        }
    }
    private List<StarterDto> starters = [];
    private List<ShopItemDto> shop = [];
    private List<ShopItemDto> itemCatalog = [];
    private List<ShopItemDto> trainingItems = [];
    private List<PrizePokemonDto> prizePokemon = [];
    private List<OpponentDto> opponents = [];
    private List<PokedexEntryDto> pokedexCatalog = [];
    private HabitatDto? habitat;
    private List<ResearchHabitat> researchHabitats = [];
    private BattleSnapshotDto? battle;
    private EncounterDto? observedEncounter;
    private DateTimeOffset? encounterRefreshAt;
    private PvpStatusDto? pvpStatus;
    private AuthorizationFlowDto? authorizationFlow;
    private CancellationTokenSource? authorizationCancellation;
    private DateTimeOffset? sessionRetryAt;
    private int sessionRetrySeconds;
    private bool sessionThrottled;
    private string status = "Ready.";
    private bool statusIsError;
    private bool initialized;
    private bool busy;
    private int starterIndex;
    private int starterGeneration = 1;
    private bool confirmStarter;
    private int targetIndex;
    private int pveTierIndex;
    private int pvpModeIndex = 1;
    private int mainSection;
    private string pokedexSearch = string.Empty;
    private int pokedexPage;
    private string? selectedPokedexSpecies;
    private readonly HashSet<string> pvpTeamIds = [];
    private volatile int onlineTrainers = -1;
    private uint loadedTerritory = uint.MaxValue;
    private string? catalogError;
    private DateTimeOffset nextCatalogRetryAt = DateTimeOffset.MinValue;
    private volatile bool serverPvpRefreshRequested;
    private DateTimeOffset nextBattlePollAt = DateTimeOffset.MinValue;
    private DateTimeOffset nextPvpPollAt = DateTimeOffset.MinValue;
    private (string? BattleId, DateTimeOffset Until, string? Message) battleActionRetry;
    private DateTimeOffset trainerIdCopiedUntil = DateTimeOffset.MinValue;
    private readonly CancellationTokenSource disposeCancellation = new();

    public MainWindow(Plugin plugin)
        : base("Magitek Monsters###MagitekMonstersMain")
    {
        this.plugin = plugin;
        battleLogArchive = plugin.BattleLogs;
        compactAdventureWindow = new CompactAdventureWindow(this);
        SizeConstraints = new WindowSizeConstraints
        {
            MinimumSize = new Vector2(780, 560),
            MaximumSize = new Vector2(float.MaxValue, float.MaxValue)
        };
        Size = new Vector2(980, 720);
        SizeCondition = ImGuiCond.FirstUseEver;
        plugin.Connection.EventReceived += OnServerEvent;
        plugin.Connection.StateReceived += OnLiveState;
        Plugin.Framework.Update += TrackEvolutionTravel;
    }

    internal static void PushPokemonTheme()
    {
        ImGui.PushStyleVar(ImGuiStyleVar.Alpha, 1f);
        ImGui.PushStyleVar(ImGuiStyleVar.WindowPadding, new Vector2(6, 6));
        ImGui.PushStyleVar(ImGuiStyleVar.ChildRounding, 4f);
        ImGui.PushStyleVar(ImGuiStyleVar.FramePadding, new Vector2(5, 4));
        ImGui.PushStyleVar(ImGuiStyleVar.FrameRounding, 4f);
        ImGui.PushStyleVar(ImGuiStyleVar.FrameBorderSize, 0f);
        ImGui.PushStyleVar(ImGuiStyleVar.ItemSpacing, new Vector2(6, 5));
        ImGui.PushStyleVar(ImGuiStyleVar.CellPadding, new Vector2(4, 4));
        ImGui.PushStyleVar(ImGuiStyleVar.ChildBorderSize, 1f);
        ImGui.PushStyleVar(ImGuiStyleVar.ScrollbarRounding, 4f);
        ImGui.PushStyleVar(ImGuiStyleVar.TabRounding, 4f);

        ImGui.PushStyleColor(ImGuiCol.Text, new Vector4(0.91f, 0.91f, 0.93f, 1f));
        ImGui.PushStyleColor(ImGuiCol.TextDisabled, new Vector4(0.60f, 0.60f, 0.65f, 1f));
        ImGui.PushStyleColor(ImGuiCol.WindowBg, new Vector4(0.09f, 0.09f, 0.10f, 1f));
        ImGui.PushStyleColor(ImGuiCol.ChildBg, new Vector4(0.09f, 0.09f, 0.10f, 1f));
        ImGui.PushStyleColor(ImGuiCol.PopupBg, PanelSurface);
        ImGui.PushStyleColor(ImGuiCol.Border, new Vector4(0.20f, 0.20f, 0.22f, 1f));
        ImGui.PushStyleColor(ImGuiCol.BorderShadow, Vector4.Zero);
        ImGui.PushStyleColor(ImGuiCol.TitleBg, new Vector4(0.105f, 0.105f, 0.115f, 1f));
        ImGui.PushStyleColor(ImGuiCol.TitleBgActive, new Vector4(0.13f, 0.13f, 0.14f, 1f));
        ImGui.PushStyleColor(ImGuiCol.TitleBgCollapsed, new Vector4(0.115f, 0.115f, 0.125f, 1f));
        ImGui.PushStyleColor(ImGuiCol.FrameBg, new Vector4(0.14f, 0.14f, 0.15f, 1f));
        ImGui.PushStyleColor(ImGuiCol.FrameBgHovered, new Vector4(0.22f, 0.22f, 0.24f, 1f));
        ImGui.PushStyleColor(ImGuiCol.FrameBgActive, new Vector4(0.13f, 0.16f, 0.22f, 1f));
        ImGui.PushStyleColor(ImGuiCol.Button, new Vector4(1f, 1f, 1f, 0.12f));
        ImGui.PushStyleColor(ImGuiCol.ButtonHovered, new Vector4(0.15f, 0.28f, 0.52f, 1f));
        ImGui.PushStyleColor(ImGuiCol.ButtonActive, new Vector4(0.11f, 0.22f, 0.41f, 1f));
        ImGui.PushStyleColor(ImGuiCol.Header, Vector4.Zero);
        ImGui.PushStyleColor(ImGuiCol.HeaderHovered, new Vector4(0.18f, 0.20f, 0.24f, 1f));
        ImGui.PushStyleColor(ImGuiCol.HeaderActive, new Vector4(0.19f, 0.23f, 0.30f, 1f));
        ImGui.PushStyleColor(ImGuiCol.Tab, new Vector4(0.16f, 0.16f, 0.17f, 1f));
        ImGui.PushStyleColor(ImGuiCol.TabHovered, new Vector4(0.14f, 0.25f, 0.47f, 1f));
        ImGui.PushStyleColor(ImGuiCol.TabActive, new Vector4(0.17f, 0.20f, 0.26f, 1f));
        ImGui.PushStyleColor(ImGuiCol.TabUnfocused, new Vector4(0.16f, 0.15f, 0.16f, 1f));
        ImGui.PushStyleColor(ImGuiCol.TabUnfocusedActive, new Vector4(0.17f, 0.19f, 0.23f, 1f));
        ImGui.PushStyleColor(ImGuiCol.CheckMark, PokemonBlue);
        ImGui.PushStyleColor(ImGuiCol.ScrollbarBg, Vector4.Zero);
        ImGui.PushStyleColor(ImGuiCol.ScrollbarGrab, new Vector4(0.24f, 0.24f, 0.25f, 1f));
        ImGui.PushStyleColor(ImGuiCol.ScrollbarGrabHovered, new Vector4(0.30f, 0.30f, 0.31f, 1f));
        ImGui.PushStyleColor(ImGuiCol.ScrollbarGrabActive, new Vector4(0.34f, 0.34f, 0.35f, 1f));
        ImGui.PushStyleColor(ImGuiCol.ResizeGrip, Vector4.Zero);
        ImGui.PushStyleColor(ImGuiCol.ResizeGripHovered, Vector4.Zero);
        ImGui.PushStyleColor(ImGuiCol.ResizeGripActive, PokemonBlue with { W = 0.70f });
        ImGui.PushStyleColor(ImGuiCol.Separator, new Vector4(0.29f, 0.29f, 0.31f, 0.47f));
        ImGui.PushStyleColor(ImGuiCol.SeparatorHovered, PokemonBlue with { W = 0.65f });
        ImGui.PushStyleColor(ImGuiCol.SeparatorActive, PokemonBlue with { W = 0.85f });
        ImGui.PushStyleColor(ImGuiCol.PlotHistogram, PokemonBlue);
        ImGui.PushStyleColor(ImGuiCol.TableHeaderBg, new Vector4(0.19f, 0.19f, 0.20f, 1f));
        ImGui.PushStyleColor(ImGuiCol.TableBorderStrong, new Vector4(0.31f, 0.31f, 0.35f, 1f));
        ImGui.PushStyleColor(ImGuiCol.TableBorderLight, new Vector4(0.23f, 0.23f, 0.25f, 1f));
        ImGui.PushStyleColor(ImGuiCol.TableRowBgAlt, new Vector4(1f, 1f, 1f, 0.06f));
        ImGui.PushStyleColor(ImGuiCol.TextSelectedBg, PokemonBlue with { W = 0.50f });
    }

    internal static void PopPokemonTheme()
    {
        ImGui.PopStyleColor(PokemonThemeColorCount);
        ImGui.PopStyleVar(PokemonThemeStyleCount);
    }

    private static void DrawSectionHeader(string title, string subtitle)
    {
        ImGui.TextUnformatted(title);
        if (!string.IsNullOrWhiteSpace(subtitle))
        {
            ImGui.PushStyleColor(ImGuiCol.Text, CompanionMuted);
            ImGui.TextWrapped(subtitle);
            ImGui.PopStyleColor();
        }
        ImGui.Spacing();
        ImGui.Separator();
        ImGui.Spacing();
    }

    private static void DrawProgressBar(float value, Vector2 size, string label, Vector4 fillColor)
    {
        ImGui.PushStyleColor(ImGuiCol.PlotHistogram, fillColor);
        ImGui.PushStyleColor(ImGuiCol.PlotHistogramHovered, fillColor);
        ImGui.PushStyleColor(ImGuiCol.FrameBg, new Vector4(0.035f, 0.045f, 0.07f, 1f));
        ImGui.ProgressBar(Math.Clamp(value, 0f, 1f), size, label);
        ImGui.PopStyleColor(3);
    }

    private static void PushAccentButtonStyle(Vector4 accent)
    {
        var baseColor = Vector4.Lerp(new Vector4(0.105f, 0.105f, 0.12f, 1f), accent, 0.12f);
        var hoverColor = Vector4.Lerp(new Vector4(0.12f, 0.12f, 0.135f, 1f), accent, 0.24f);
        var activeColor = Vector4.Lerp(new Vector4(0.10f, 0.10f, 0.12f, 1f), accent, 0.24f);
        ImGui.PushStyleColor(ImGuiCol.Button, baseColor);
        ImGui.PushStyleColor(ImGuiCol.ButtonHovered, hoverColor);
        ImGui.PushStyleColor(ImGuiCol.ButtonActive, activeColor);
        ImGui.PushStyleColor(ImGuiCol.Border, accent with { W = 0.38f });
        ImGui.PushStyleColor(ImGuiCol.Text, Vector4.Lerp(new Vector4(0.93f, 0.93f, 0.95f, 1), accent, 0.70f) with { W = 1 });
        ImGui.PushStyleVar(ImGuiStyleVar.FrameBorderSize, 1f);
    }

    private static bool DrawAccentButton(string label, Vector2 size, Vector4 accent)
    {
        PushAccentButtonStyle(accent);
        if (size.X == 0)
        {
            size.X = ImGui.CalcTextSize(label, true).X + ImGui.GetStyle().FramePadding.X * 2;
            if ((ImGui.GetCurrentContext().CurrentWindow.Flags & ImGuiWindowFlags.AlwaysAutoResize) == 0)
                size.X = Math.Max(1, Math.Min(size.X, ImGui.GetContentRegionAvail().X));
        }
        var pressed = ImGui.Button(label, size);
        ImGui.PopStyleVar();
        ImGui.PopStyleColor(5);
        return pressed;
    }

    private static bool DrawAccentSmallButton(string label, Vector4 accent)
    {
        PushAccentButtonStyle(accent);
        var pressed = ImGui.SmallButton(label);
        ImGui.PopStyleVar();
        ImGui.PopStyleColor(5);
        return pressed;
    }

    private static void DrawMetricCard(string id, string label, string value, Vector4 accent)
    {
        ImGui.BeginChild(id, new Vector2(0, 58 * CompanionScale), true, ImGuiWindowFlags.NoScrollbar | ImGuiWindowFlags.NoScrollWithMouse);
        DrawClippedText(label.ToUpperInvariant(), ImGui.GetContentRegionAvail().X, CompanionMuted);
        DrawClippedText(value, ImGui.GetContentRegionAvail().X, accent);
        ImGui.EndChild();
    }

    private static void DrawPager(string id, ref int page, int totalItems, int pageSize)
    {
        var pageCount = Math.Max(1, (int)Math.Ceiling(totalItems / (double)pageSize));
        page = Math.Clamp(page, 0, pageCount - 1);

        if (page > 0)
        {
            if (ImGui.SmallButton($"‹ Previous##{id}"))
                page--;
        }
        else
        {
            ImGui.TextDisabled("‹ Previous");
        }

        ImGui.SameLine();
        ImGui.Text($"Page {page + 1:N0} / {pageCount:N0}");
        ImGui.SameLine();
        if (page + 1 < pageCount)
        {
            if (ImGui.SmallButton($"Next ›##{id}"))
                page++;
        }
        else
        {
            ImGui.TextDisabled("Next ›");
        }

        ImGui.SameLine();
        ImGui.TextDisabled($"{totalItems:N0} result{(totalItems == 1 ? string.Empty : "s")}");
    }

    public void Dispose()
    {
        FlushSeen();
        ClearVictory();
        sessionResponses.Invalidate();
        ResetTrainerProfiles();
        ResetEvTrainingPlanner();
        ResetTeamAnalysis();
        ResetCollectionWishlist();
        ResetStorageSearches();
        ResetBattleLog();
        foregroundGeneration++;
        plugin.Connection.EventReceived -= OnServerEvent;
        plugin.Connection.StateReceived -= OnLiveState;
        Plugin.Framework.Update -= TrackEvolutionTravel;
        CancelBackgroundRefresh();
        disposeCancellation.Cancel();
        disposeCancellation.Dispose();
    }

    public override void PreDraw() => PushPokemonTheme();

    public override void PostDraw() => PopPokemonTheme();

    internal void UpdateBackground()
    {
        while (backgroundResults.TryDequeue(out var result)) result();
        if (seenSaveAt is { } due && DateTimeOffset.UtcNow >= due) FlushSeen();
        ApplyLiveUpdates();
        PrioritizeBattleUpdates();
        ObserveCompactAdventure();
        ObserveAdventure();
        ObserveBattleLogs();
        if (plugin.Api.Update.Required)
        {
            CancelBackgroundRefresh();
            if (plugin.Connection.State != ServerConnectionState.Disconnected) plugin.Connection.Stop();
            UpdateNotifications();
            return;
        }
        if (!initialized && !CompanionOpen) { UpdateNotifications(); return; }
        if (CompanionOpen && DateTimeOffset.UtcNow >= nextEnvironmentReadAt)
        {
            nextEnvironmentReadAt = DateTimeOffset.UtcNow.AddSeconds(1);
            (evolutionEnvironment, evolutionEnvironmentLabel) = EvolutionEnvironment.Read(CurrentEvolutionTheme);
        }
        UpdateEvolutionReadiness();
        ObserveShopVisibility();
        ObserveCatalogVersion();
        if (!initialized)
        {
            initialized = true;
            Run(Initialize, "Connecting to Magitek Monsters...");
        }
        else if (CompanionOpen && !busy && trainer is null && sessionRetryAt <= DateTimeOffset.UtcNow)
            Run(LoadSession, "Reconnecting to Magitek Monsters...");
        else if (trainer is null && sessionRetryAt is null && !busy && (catalogError is not null || catalogRefreshRequested || loadedCatalogGeneration != plugin.Api.Catalogs.Generation)
            && DateTimeOffset.UtcNow >= nextCatalogRetryAt)
        {
            nextCatalogRetryAt = DateTimeOffset.UtcNow.AddSeconds(5);
            Run(() => LoadCatalogs(), "Loading Magitek Monsters game data...");
        }
        else if (!busy && !backgroundRefreshing && trainer is not null)
        {
            ObserveEncounterExpiry();
            var now = DateTimeOffset.UtcNow;
            var syncing = connectionSyncGeneration != 0 && plugin.Connection.State == ServerConnectionState.Syncing
                && plugin.Connection.Generation == connectionSyncGeneration;
            if (syncing && CanReadConnectionSync(now))
            {
                BackgroundConnectionSync();
            }
            else if (ShouldRefreshRaids(now))
            {
                raidRefreshRequested = false; BackgroundRaids();
            }
            else if (ShouldRefreshBattle(now))
                BackgroundBattle();
            else if (ShouldRefreshPvp(now))
                BackgroundPvp();
            else if (!syncing)
                UpdateBackgroundAccountReads(now);
        }

        UpdateNotifications();
    }

    private void UpdateBackgroundAccountReads(DateTimeOffset now)
    {
        if ((catalogRefreshRequested || catalogError is not null || loadedCatalogGeneration != plugin.Api.Catalogs.Generation)
            && now >= nextCatalogRetryAt && battle?.Status != "active" && pvpStatus?.Battle?.Status != "active" && raidRoom?.Status != "active")
            BackgroundCatalogs();
        else if ((battle?.Status != "active" || battle.LeagueId is not null || battle.FrontierId is not null)
            && now >= trainerRetryAfter && pvpStatus?.Battle?.Status != "active" && refreshState.TakeTrainer())
            BackgroundTrainer();
        else if (ShouldDismissWalkedPastOffer(now))
            DismissWalkedPastOffer();
        else if (IsOpen && mainSection == 5 && shopRefreshRequested && now >= shopRetryAfter)
            BackgroundShop();
        else if (nextBattleHelpAt <= now)
            BackgroundBattleHelp();
        else if (ShouldRefreshPokedex(now))
            BackgroundPokedex();
        else if (ShouldRefreshTrading(now))
            BackgroundTrading();
        else if (ShouldRefreshFriends(now))
            BackgroundFriends();
        else if (now >= giftRetryAfter && (giftRefreshRequested || now >= nextGiftRefreshAt)
            && battle?.Status != "active" && pvpStatus?.Battle?.Status != "active" && raidRoom?.Status != "active")
            BackgroundGifts();
        else if (ShouldRefreshHallPreview(now))
            BackgroundHallPreview(pvpStatus!.Profile.Season.Id);
        else if (CompanionOpen && trainer is { StarterChosen: true } && battle?.Status != "active" && pvpStatus?.Battle?.Status != "active" && raidRoom?.Status != "active")
            RefreshFieldReports();
    }

    public override void Draw()
    {
        if (plugin.Api.Update.Required)
        {
            ImGui.Spacing();
            ImGui.TextColored(PokemonOrange, "CLIENT UPDATE REQUIRED");
            ImGui.TextWrapped(plugin.Api.Update.Message);
            ImGui.Spacing();
            ImGui.TextDisabled($"Installed version: {ClientBuildVersion.Current}");
            if (DrawAccentButton("Open Plugin Installer", new Vector2(220, 36) * CompanionScale, PokemonBlue))
                Plugin.CommandManager.ProcessCommand("/xlplugins");
            return;
        }
        var clipboard = Interlocked.Exchange(ref pendingClipboard, null);
        if (clipboard is not null) ImGui.SetClipboardText(clipboard);
        RestoreTrainerBattle();
        ImGui.BeginChild("MagitekMonstersContent", Vector2.Zero, false, trainer is not null
            ? ImGuiWindowFlags.NoScrollbar | ImGuiWindowFlags.NoScrollWithMouse : ImGuiWindowFlags.None);
        if (trainer is null)
            DrawLogin();
        else if (!trainer.StarterChosen)
            DrawStarterOnboarding();
        else
            DrawGameShell();
        ImGui.EndChild();
    }

    private void DrawGameShell()
    {
        if (trainer is null) return;
        if (DrawCompanionHeader()) { Disconnect(); return; }
        DrawCompanionError();
        DrawGiftNotice();
        var scale = CompanionScale;
        var available = ImGui.GetContentRegionAvail();
        var bodyHeight = Math.Max(1, available.Y);
        var navigationWidth = Math.Min(160 * scale, available.X * 0.25f);
        var gap = 8 * scale;
        var (partyAlerts, storageAlerts) = GetNavigationAlerts();
        ImGui.PushStyleVar(ImGuiStyleVar.WindowPadding, new Vector2(8, 12) * scale);
        ImGui.PushStyleColor(ImGuiCol.ChildBg, new Vector4(0.105f, 0.105f, 0.114f, 1));
        if (ImGui.BeginChild("CompanionNavigation", new Vector2(navigationWidth, bodyHeight), false))
        {
            ImGui.TextColored(CompanionMuted, "JOURNEY");
            DrawNavigationItem($"Adventure{NavigationAlert(ActiveReportCount())}", 0, 32 * scale);
            DrawNavigationItem("Trainer Card", 14, 32 * scale);
            DrawNavigationItem($"Party {trainer.Party.Count}/6{NavigationAlert(partyAlerts)}", 1, 32 * scale);
            DrawNavigationItem($"PC Storage{NavigationAlert(storageAlerts)}", 2, 32 * scale);
            DrawNavigationItem($"Friends{(friendInbox is { IncomingCount: > 0 } or { DenCount: > 0 } ? " [!]" : "")}", 17, 32 * scale);
            ImGui.Spacing(); ImGui.Separator(); ImGui.Spacing();
            ImGui.TextColored(CompanionMuted, "BATTLE");
            DrawNavigationItem("PvE League", 3, 32 * scale);
            DrawNavigationItem("Battle Frontier", 8, 32 * scale);
            DrawNavigationItem("Cooperative Dens", 12, 32 * scale);
            DrawNavigationItem("Sanctuaries", 9, 32 * scale);
            DrawNavigationItem("Rogue", RogueSection, 32 * scale);
            DrawNavigationItem("Online Battles", 4, 32 * scale);
            DrawNavigationItem("Leaderboards", 18, 32 * scale);
            ImGui.Spacing(); ImGui.Separator(); ImGui.Spacing();
            ImGui.TextColored(CompanionMuted, "COLLECTION");
            DrawNavigationItem("Poké Mart", 5, 32 * scale);
            DrawNavigationItem("Bag", 11, 32 * scale);
            DrawNavigationItem("Pokédex", 6, 32 * scale);
            DrawNavigationItem("Collection goals", 7, 32 * scale);
            DrawNavigationItem("Events", 10, 32 * scale);
            DrawNavigationItem($"Trading{(trading?.Unread > 0 ? $" [{trading.Unread}]" : "")}", 16, 32 * scale);
            DrawNavigationItem($"Mystery Gifts{(trainer.Gifts.Unread > 0 ? $" [{trainer.Gifts.Unread}]" : "")}", 13, 32 * scale);
        }
        ImGui.EndChild();
        ImGui.PopStyleColor(); ImGui.PopStyleVar();
        ImGui.SameLine(0, gap);
        ImGui.PushStyleVar(ImGuiStyleVar.WindowPadding, new Vector2(14, 12) * scale);
        var consoleVisible = mainSection == RogueSection && rogueState?.Run?.Battle is not null
            || mainSection == 4 && pvpStatus?.Battle is not null
            || mainSection == 0 && battle?.Kind == "wild"
            || mainSection == 3 && battle is not null && battle.Kind != "wild"
            || mainSection == 8 && battle?.FrontierId is not null
            || mainSection == 9 && battle?.Kind == "trainer" && battle.OpponentId.StartsWith("legendary-", StringComparison.Ordinal)
            || mainSection == 10 && battle is { Kind: "trainer" } eventBattle && IsEventBattle(eventBattle);
        if (ImGui.BeginChild("CompanionPage", new Vector2(Math.Max(1, available.X - navigationWidth - gap), bodyHeight), false,
                consoleVisible || mainSection == 17 || mainSection == 12 && raidRoom?.Status == "active" ? FixedBattlePanel : ImGuiWindowFlags.None))
        {
            if (!ReturnToPokedex()) switch (mainSection)
            {
                case 0: DrawAdventure(); break;
                case 1: DrawCompanionParty(); break;
                case 2: DrawStorageBrowser(); break;
                case 3: DrawPve(); break;
                case 4: DrawPvp(); break;
                case 5: DrawShop(); break;
                case 6:
                    DrawCompanionPokedex();
                    if (pokedexReturnSection is not null)
                    {
                        pokedexReturnScroll = ImGui.GetScrollY();
                        ImGui.SetScrollY(0);
                    }
                    break;
                case 7: DrawCollectionGoals(); break;
                case 8: DrawFrontier(); break;
                case 9: DrawLegendary(); break;
                case 10: DrawRecurringEvents(); break;
                case 11: DrawBag(); break;
                case 12: DrawRaids(); break;
                case 13: DrawMysteryGifts(); break;
                case 14: DrawTrainerCard(); break;
                case 16: DrawTrading(); break;
                case 17: DrawFriends(); break;
                case 18: DrawLeaderboards(); break;
                case RogueSection: DrawRogue(); break;
                default: mainSection = 0; DrawAdventure(); break;
            }
        }
        ImGui.EndChild();
        ImGui.PopStyleVar();
        if (mainSection != 2) previewBoxSkinId = null;
        if (mainSection != 1) partyMenu = PartyMenu.Browse;
        DrawPokemonSummary();
        DrawFriendPicker();
    }

    private void DrawNavigationItem(string label, int section, float height)
    {
        var selected = mainSection == section;
        ImGui.PushStyleColor(ImGuiCol.Button, selected
            ? CompanionAccent with { W = 0.12f }
            : Vector4.Zero);
        ImGui.PushStyleColor(ImGuiCol.ButtonHovered, selected
            ? CompanionAccent with { W = 0.18f }
            : new Vector4(1f, 1f, 1f, 0.06f));
        ImGui.PushStyleColor(ImGuiCol.ButtonActive, CompanionAccent with { W = 0.22f });
        ImGui.PushStyleVar(ImGuiStyleVar.ButtonTextAlign, new Vector2(0.06f, 0.5f));
        var itemWidth = Math.Max(1f, ImGui.GetContentRegionAvail().X);
        if (ImGui.Button($"{label}##MainSection{section}", new Vector2(itemWidth, height)))
        {
            if (!selected && section == 4 && pvpStatus is not null) serverPvpRefreshRequested = true;
            if (!selected && section == 12 && raidBoard is null) raidRefreshRequested = true;
            if (!selected && section == 13) giftRefreshRequested = true;
            if (!selected && section == 18) OpenLeaderboard();
            else if (!selected && section == 8) OpenFrontier();
            else mainSection = section;
        }
        ImGui.PopStyleVar();
        ImGui.PopStyleColor(3);

        if (!selected)
            return;
        var min = ImGui.GetItemRectMin();
        var max = ImGui.GetItemRectMax();
        ImGui.GetWindowDrawList().AddRectFilled(min, new Vector2(min.X + 3 * CompanionScale, max.Y), ImGui.GetColorU32(CompanionAccent));
    }

    private static string NavigationAlert(int count) => count > 0 ? $"  [{count}]" : string.Empty;

    private void DrawCopyableTrainerId(string trainerId, float? availableWidth = null)
    {
        if (string.IsNullOrWhiteSpace(trainerId))
        {
            ImGui.TextDisabled("TRAINER ID PENDING");
            return;
        }

        var copied = DateTimeOffset.UtcNow < trainerIdCopiedUntil;
        var size = new Vector2(availableWidth ?? ImGui.CalcTextSize(trainerId).X + 10, ImGui.GetTextLineHeight());
        ImGui.PushStyleColor(ImGuiCol.Text, copied ? PokemonGreen : CompanionAccent);
        ImGui.PushStyleColor(ImGuiCol.Header, Vector4.Zero);
        ImGui.PushStyleColor(ImGuiCol.HeaderHovered, PokemonBlue with { W = 0.22f });
        ImGui.PushStyleColor(ImGuiCol.HeaderActive, PokemonBlue with { W = 0.34f });
        var pressed = ImGui.Selectable($"{trainerId}##CopyTrainerId", false, ImGuiSelectableFlags.None, size);
        ImGui.PopStyleColor(4);

        if (ImGui.IsItemHovered())
        {
            ImGui.SetMouseCursor(ImGuiMouseCursor.Hand);
            ImGui.SetTooltip(copied ? "Trainer ID copied." : "Click to copy Trainer ID");
        }

        if (!pressed)
            return;

        ImGui.SetClipboardText(trainerId);
        trainerIdCopiedUntil = DateTimeOffset.UtcNow.AddSeconds(2);
        SetStatus($"Trainer ID {trainerId} copied to clipboard.", quiet: true);
    }


    private void DrawLogin()
    {
        DrawSectionHeader("Trainer login", "Link your verified FFXIV character with XIVAuth");
        ImGui.TextWrapped("Catch, train and battle Pokémon inside this companion window while you play FFXIV.");
        ImGui.TextWrapped("Your game data lives on the official service. This computer stores only your protected session token.");
        ImGui.Spacing();
        ImGui.BeginDisabled(busy || authorizationFlow is not null);
        if (sessionRetryAt is { } retry)
        {
            ImGui.TextWrapped($"Retrying your saved login in {Math.Max(0, Math.Ceiling((retry - DateTimeOffset.UtcNow).TotalSeconds))}s.");
            if (!sessionThrottled && DrawAccentButton("Retry connection", new Vector2(190, 36) * CompanionScale, CompanionAccent))
                Run(LoadSession, "Reconnecting to Magitek Monsters...");
        }
        if (DrawAccentButton("Sign in with XIVAuth", new Vector2(190, 36) * CompanionScale, CompanionAccent))
            Run(() => StartXivAuth(url => Util.OpenLink(url)), "Starting XIVAuth login...");
        ImGui.EndDisabled();
        if (authorizationFlow is { } flow)
        {
            ImGui.Spacing();
            ImGui.TextWrapped("Choose a verified FFXIV character on XIVAuth. Waiting for the server callback.");
            if (DrawAccentButton("Open authorization page again", Vector2.Zero, CompanionAccent))
                Util.OpenLink(flow.AuthorizationUrl);
            if (DrawAccentButton("Cancel sign-in", Vector2.Zero, CompanionMuted))
                CancelXivAuth();
        }
        ImGui.Spacing();
        ImGui.PushStyleColor(ImGuiCol.Text, statusIsError ? PokemonRed : CompanionMuted);
        ImGui.TextWrapped(status);
        ImGui.PopStyleColor();
    }

    private void DrawAdventure()
    {
        if (DrawRogueActivityPause("Adventure paused")) return;
        if (LeagueBusy || FrontierBusy || battle is { Kind: "trainer", Status: "active" })
        {
            DrawSectionHeader("ADVENTURE PAUSED", "Your battle or checkpoint is saved");
            ImGui.TextWrapped("Resume or end the saved run in its battle section. Disconnecting does not reset progress.");
            if (DrawAccentButton(FrontierBusy ? "Resume Battle Frontier" : "Resume PvE League", new Vector2(210, 34), PokemonBlue)) mainSection = FrontierBusy ? 8 : 3;
            return;
        }
        if (battle?.Kind == "wild")
        {
            DrawBattleConsole(battle);
            return;
        }
        if (trainer?.ActiveEncounter is { Status: "active" } activeEncounter)
        {
            DrawEncounter(activeEncounter);
            return;
        }
        var territoryId = (uint)Plugin.ClientState.TerritoryType;
        var territoryContext = CurrentTerritoryContext(territoryId);
        DrawAdventureFieldGuide(territoryId, territoryContext);
    }

    private void DrawEncounter(EncounterDto encounter)
    {
        if (encounter.TerritoryId > 0)
        {
            if (busy || adventureBattleRequested != encounter.Id)
            {
                ImGui.TextDisabled("Opening wild battle...");
                if (!busy) Run(() => EnterWildBattle(encounter), "Opening wild battle...");
            }
            else if (DrawAccentButton("Resume wild battle", new Vector2(180, 32), PokemonBlue))
                Run(() => EnterWildBattle(encounter), "Resuming the wild battle...");
            return;
        }
        var pokemon = encounter.Pokemon;
        var name = pokemon.Shiny ? $"★ {pokemon.DisplaySpecies}" : pokemon.DisplaySpecies;
        ImGui.TextColored(pokemon.Shiny ? new Vector4(1f, 0.75f, 0.15f, 1f) : Vector4.One, $"A wild {name} appeared!");
        DrawPokemonImage(pokemon.Appearance, pokemon.Shiny, new Vector2(256, 256), pokemon.Gender);
        ImGui.SameLine();
        ImGui.BeginGroup();
        ImGui.Text($"Level {pokemon.Level}");
        ImGui.Text($"Nature effects: {(string.IsNullOrWhiteSpace(pokemon.MintNature) ? pokemon.Nature : pokemon.MintNature)}");
        ImGui.Text($"Ability: {pokemon.Ability}");
        ImGui.Text($"Capture attempts: {encounter.Attempts}");
        ImGui.Spacing();
        ImGui.TextWrapped("Fight, weaken and catch it, or try to Run. Failed throws and escape attempts spend your turn.");
        if (DrawAccentButton("Resume wild battle", new Vector2(180, 32), PokemonBlue))
            Run(() => ResumeWildBattle(encounter.Id), "Resuming the wild battle...");
        ImGui.EndGroup();
    }

    private void DrawPve()
    {
        if (DrawRogueActivityPause("PvE League paused")) return;
        if (FrontierBusy && mainSection != 8)
        {
            ImGui.TextWrapped("Your saved run is in Battle Frontier. Continue or end it before starting another challenge.");
            if (DrawAccentButton("Open Battle Frontier", new Vector2(200, 34), PokemonBlue)) OpenFrontier();
            return;
        }
        if (battle is { Status: not "active", Kind: "trainer" }) { DrawBattleConsole(battle); return; }
        if (DrawLeagueCheckpoint()) return;
        if (battle?.Kind == "wild")
        {
            ImGui.TextWrapped("Your wild battle is in Adventure. Finish it before challenging the League.");
            if (DrawAccentButton("Open wild battle", new Vector2(180, 32), PokemonBlue))
                mainSection = 0;
            return;
        }
        if (battle is null)
        {
            DrawCompanionPveDirectory();
            return;
        }

        DrawBattleConsole(battle);
    }

    private static bool CanUseBattleItem(ShopItemDto item, BattleSidePokemonDto pokemon) => BattleBag.Reason(item, pokemon).Length == 0;

    private void DrawPvp()
    {
        if (trainer is null)
            return;
        if (pvpRecoveryPending)
        {
            ImGui.TextDisabled("Restoring online battle status...");
            return;
        }
        if (pvpStatus is null)
        {
            ImGui.TextDisabled(DateTimeOffset.UtcNow < nextPvpPollAt ? "Retrying online battle status..." : "Loading online battle status...");
            return;
        }

        var profile = pvpStatus.Profile;
        var season = profile.Season;
        if (pvpStatus.Battle is not null)
        {
            DrawBattleConsole(pvpStatus.Battle, true);
            return;
        }
        if (hallOpen && pvpStatus.State != "queued")
        {
            if (ImGui.BeginChild("RankedHall", Vector2.Zero, false)) DrawRankedHall();
            ImGui.EndChild();
            return;
        }
        if (pvpStatus.State == "queued")
        {
            DrawStadiumBanner(profile, pvpStatus.QueuedMode == "ranked" ? 1 : 0);
            var queuedFormat = season.Formats.FirstOrDefault(format => format.Id == pvpStatus.QueuedFormatId);
            OnlineText($"SEARCHING / {pvpStatus.QueuedMode?.ToUpperInvariant()} / {queuedFormat?.Name}", PokemonYellow);
            ImGui.TextWrapped("Your selected team is locked on the server while matchmaking searches for another connected Trainer.");
            OnlineText("You can keep playing FFXIV while the queue is active. The match will appear here automatically.", CompanionMuted);
            if (DrawAccentButton("Leave queue", new Vector2(140, 34), PokemonOrange))
                Run(LeavePvpQueue, "Leaving the PvP queue...");
            return;
        }

        DrawOnlineLobby(profile);
    }

    private void DrawShop()
    {
        if (trainer is null)
            return;
        DrawSectionHeader("POKÉ MART", "Items and Pokémon exchanges");
        DrawCurrencyGuideShortcut();
        DrawPendingShopPurchase();
        ImGui.Spacing();
        if (ImGui.GetContentRegionAvail().X < 620 * CompanionScale)
        {
            shopCompact = true;
            DrawCompactShop();
            return;
        }
        if (shopCompact) { requestedShopTab ??= ShopExchanges[shopExchange]; shopCompact = false; }

        if (!ImGui.BeginTabBar("MagitekMonstersShopTabs"))
            return;
        if (ImGui.BeginTabItem("Items", requestedShopTab == "Items" ? ImGuiTabItemFlags.SetSelected : ImGuiTabItemFlags.None))
        {
            shopExchange = 0;
            DrawCompanionItemShop(rankTokensOnly: false);
            ImGui.EndTabItem();
        }
        if (ImGui.BeginTabItem("Rank Token Exchange", requestedShopTab == "Rank Token Exchange" ? ImGuiTabItemFlags.SetSelected : ImGuiTabItemFlags.None))
        {
            shopExchange = 1;
            ImGui.TextWrapped("Spend ranked-season tokens on guaranteed captures. Master Balls do not skip Sanctuary boss fights or unlock requirements.");
            ImGui.Spacing();
            DrawCompanionItemShop(true);
            ImGui.EndTabItem();
        }
        if (ImGui.BeginTabItem("Prize Exchange", requestedShopTab == "Prize Exchange" ? ImGuiTabItemFlags.SetSelected : ImGuiTabItemFlags.None))
        {
            shopExchange = 2;
            DrawPrizeExchange();
            ImGui.EndTabItem();
        }
        if (ImGui.BeginTabItem("Collection Exchange", openCollectionExchange || requestedShopTab == "Collection Exchange" ? ImGuiTabItemFlags.SetSelected : ImGuiTabItemFlags.None))
        {
            shopExchange = 3;
            openCollectionExchange = false;
            DrawCollectionExchange();
            ImGui.EndTabItem();
        }
        requestedShopTab = null;
        ImGui.EndTabBar();
        DrawPurchaseConfirmation();
    }

    private bool DrawPokedexEntryCard(PokedexEntryDto entry, bool registered, bool selected)
    {
        var scale = CompanionScale;
        var size = new Vector2(Math.Max(1, ImGui.GetContentRegionAvail().X), 158 * scale);
        var clicked = registered && ImGui.InvisibleButton($"##Dex{entry.DexNumber}", size);
        if (!registered) ImGui.Dummy(size);
        var hovered = registered && ImGui.IsItemHovered();
        if (hovered) ImGui.SetMouseCursor(ImGuiMouseCursor.Hand);
        if (!registered && ImGui.IsItemHovered()) ImGui.SetTooltip("Catch this species to unlock its details.");
        var min = ImGui.GetItemRectMin();
        var draw = ImGui.GetWindowDrawList();
        var border = selected || hovered ? CompanionAccent : new Vector4(0.22f, 0.22f, 0.25f, 1);
        draw.AddRectFilled(min, min + size, ImGui.GetColorU32(selected ? new Vector4(0.14f, 0.17f, 0.22f, 1) : CompanionSurface), 4 * scale);
        if (hovered) draw.AddRect(min - Vector2.One, min + size + Vector2.One, ImGui.GetColorU32(CompanionAccent with { W = 0.2f }), 4 * scale, ImDrawFlags.None, 4 * scale);
        if (selected || hovered) draw.AddRect(min, min + size, ImGui.GetColorU32(border), 4 * scale);
        DrawOnboardingText(min, size.X, 8 * scale, entry.DexNumber > 0 ? $"#{entry.DexNumber:0000}" : "#????", CompanionMuted, scale);
        if (registered)
        {
            var after = ImGui.GetCursorScreenPos();
            var portrait = Math.Max(1, Math.Min(78 * scale, size.X - 16 * scale));
            ImGui.SetCursorScreenPos(min + new Vector2((size.X - portrait) / 2, 26 * scale));
            DrawPokemonImage(entry.Species, false, new Vector2(portrait));
            ImGui.SetCursorScreenPos(after);
            DrawOnboardingText(min, size.X, 112 * scale, entry.Species, ImGui.GetStyle().Colors[(int)ImGuiCol.Text], scale);
            DrawOnboardingText(min, size.X, 134 * scale, selected ? "Selected" : "Registered", selected ? CompanionAccent : CompanionMuted, scale);
        }
        else
        {
            DrawOnboardingText(min, size.X, 51 * scale, "?", CompanionMuted, scale);
            DrawOnboardingText(min, size.X, 95 * scale, "Undiscovered", CompanionMuted, scale);
        }
        return clicked;
    }


    private List<ShopItemDto>? indexedCatalog;
    private Dictionary<string, ShopItemDto>? itemsById;

    private ShopItemDto? CatalogItem(string? itemId)
    {
        if (string.IsNullOrEmpty(itemId)) return null;
        if (itemsById is null || !ReferenceEquals(indexedCatalog, itemCatalog) || itemsById.Count != itemCatalog.Count)
        {
            itemsById = itemCatalog.ToDictionary(item => item.Id, StringComparer.Ordinal);
            indexedCatalog = itemCatalog;
        }
        return itemsById.GetValueOrDefault(itemId);
    }

    private string ItemIconId(string itemId) => CatalogItem(itemId)?.IconId is { Length: > 0 } icon ? icon : itemId;

    private void DrawItemImage(string itemId, Vector2 size)
    {
        var hasArtwork = DrawItemImageAt(itemId, ImGui.GetCursorScreenPos(), size);
        ImGui.Dummy(size);
        if (!hasArtwork && ImGui.IsItemHovered()) ImGui.SetTooltip("Item artwork is not available in the asset pack.");
    }

    private bool DrawItemImageAt(string itemId, Vector2 pos, Vector2 size)
    {
        var key = itemId.StartsWith("tm-", StringComparison.Ordinal) || itemId.StartsWith("tutor-", StringComparison.Ordinal)
            ? ItemIconId(itemId) : itemId;
        if (EmeraldUi.Draw("item/" + key, pos, size)) return true;
        var path = ItemArtworkPath(itemId);
        if (path.Length == 0) return false;
        var texture = Plugin.TextureProvider.GetFromFile(path).GetWrapOrDefault();
        if (texture is not null) ImGui.GetWindowDrawList().AddImage(texture.Handle, pos, pos + size);
        return true;
    }

    private string ItemArtworkPath(string itemId)
    {
        var iconId = plugin.Assets.HasItem(itemId) ? itemId : ItemIconId(itemId);
        return plugin.Assets.Item(iconId);
    }

    private List<InventoryEntryDto>? inventoryCountSource;
    private Dictionary<string, int> inventoryCounts = new(StringComparer.Ordinal);
    private int InventoryCount(string itemId)
    {
        if (trainer is null) return 0;
        if (!ReferenceEquals(inventoryCountSource, trainer.Inventory))
        {
            inventoryCounts = new(StringComparer.Ordinal);
            foreach (var entry in trainer.Inventory) inventoryCounts.TryAdd(entry.ItemId, entry.Quantity);
            inventoryCountSource = trainer.Inventory;
        }
        return inventoryCounts.GetValueOrDefault(itemId);
    }

    private async Task Initialize()
    {
        await InSession(LoadCatalogs(false));
        await LoadSession();
    }

    private async Task LoadSession()
    {
        sessionRetryAt = null;
        if (!plugin.Api.HasSession)
        {
            sessionRetrySeconds = 0;
            SetStatus("Log in to begin.", quiet: true);
            return;
        }
        try
        {
            plugin.Connection.Start();
            var readyGeneration = await InSession(plugin.Connection.WaitForSync(TimeSpan.FromMilliseconds(750), disposeCancellation.Token));
            var snapshot = await InSession(plugin.Api.GetMe(disposeCancellation.Token));
            trainer = snapshot;
            if (readyGeneration is { } generation) CompleteInitialSync(generation, snapshot);
            sessionRetrySeconds = 0;
            if (battleHelp is null) nextBattleHelpAt ??= DateTimeOffset.MinValue;
            RequestPokedexRefresh();
            await InSession(MigrateTrainerCard());
        }
        catch (ApiException exception) when (exception.StatusCode == 401)
        {
            Disconnect(false);
            return;
        }
        catch (Exception error) when (trainer is null && !disposeCancellation.IsCancellationRequested
            && error is not StaleSessionException && error is (HttpRequestException or OperationCanceledException or JsonException
                or ApiException { StatusCode: 408 or 429 or >= 500 }))
        {
            sessionThrottled = error is ApiException { RetryAfterSeconds: not null } or ApiException { StatusCode: 429 };
            sessionRetrySeconds = Math.Clamp(sessionRetrySeconds * 2, 5, 60);
            sessionRetryAt = ApiRetry.BackgroundRetryAt(DateTimeOffset.UtcNow, error, sessionRetrySeconds);
            SetStatus(error.Message, true);
            return;
        }

        if (catalogError is null)
            SetStatus("Trainer data loaded.", quiet: true);
        else
            SetStatus("Connected. Retrying unavailable game data automatically.", true);
    }

    private async Task LoadCatalogs(bool includePokedex = true)
    {
        try
        {
            var apply = await InSession(FetchCatalogs(includePokedex, false, disposeCancellation.Token));
            apply();
        }
        catch (StaleSessionException) { throw; }
        catch (ApiException exception) when (exception.StatusCode is 401 or 426) { throw; }
        catch (Exception exception)
        {
            catalogError = exception.Message;
            RetryCatalogs();
            ExtendRetry(ref nextCatalogRetryAt, ApiRetry.BackgroundRetryAt(DateTimeOffset.UtcNow, exception, 5));
            Plugin.Log.Warning(exception, "Magitek Monsters catalog loading was incomplete");
        }
    }

    private (uint Territory, ClientLanguage Language, TerritoryContextInfo Value)? lastTerritory;
    private TerritoryContextInfo CurrentTerritoryContext(uint territoryId)
    {
        var language = Plugin.ClientState.ClientLanguage;
        if (lastTerritory is { } cached && cached.Territory == territoryId && cached.Language == language) return cached.Value;
        var localizedName = $"Territory #{territoryId}";
        var englishName = string.Empty;
        var regionName = string.Empty;
        var zoneName = string.Empty;
        try
        {
            var territory = Plugin.DataManager.GetExcelSheet<TerritoryType>().GetRow(territoryId);
            if (territory.PlaceName.IsValid)
            {
                var name = territory.PlaceName.Value.Name.ToString().Trim();
                if (!string.IsNullOrWhiteSpace(name))
                    localizedName = name;
            }

            var englishTerritory = Plugin.DataManager.GetExcelSheet<TerritoryType>(ClientLanguage.English).GetRow(territoryId);
            if (englishTerritory.PlaceName.IsValid)
            {
                englishName = englishTerritory.PlaceName.Value.Name.ToString().Trim();
            }
            if (englishTerritory.PlaceNameRegion.IsValid)
            {
                regionName = englishTerritory.PlaceNameRegion.Value.Name.ToString().Trim();
            }
            if (englishTerritory.PlaceNameZone.IsValid)
            {
                zoneName = englishTerritory.PlaceNameZone.Value.Name.ToString().Trim();
            }
        }
        catch
        {
            // Some territories have no place-name row.
        }
        var result = new TerritoryContextInfo(localizedName, string.IsNullOrWhiteSpace(englishName) ? localizedName : englishName, regionName, zoneName);
        if (englishName.Length > 0 && !localizedName.StartsWith("Territory #", StringComparison.Ordinal))
            lastTerritory = (territoryId, language, result);
        return result;
    }

    private readonly record struct TerritoryContextInfo(
        string LocalizedName,
        string EnglishName,
        string RegionName,
        string ZoneName);

    private void CancelXivAuth()
    {
        try { authorizationCancellation?.Cancel(); }
        catch (ObjectDisposedException) { }
    }

    private async Task StartXivAuth(Action<string> openLink)
    {
        sessionRetryAt = null;
        sessionRetrySeconds = 0;
        using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(disposeCancellation.Token);
        var token = cancellation.Token;
        var flow = await InSession(plugin.Api.StartXivAuth(token));
        authorizationFlow = flow;
        authorizationCancellation = cancellation;
        try
        {
            openLink(flow.AuthorizationUrl);
            SetStatus("Waiting for the XIVAuth callback...");
            var expiresAt = DateTimeOffset.TryParse(flow.ExpiresAt, out var parsed) ? parsed : ServerNow.AddMinutes(10);
            var delay = TimeSpan.FromSeconds(2);
            var retrySeconds = 2;
            while (true)
            {
                var remaining = expiresAt - ServerNow;
                if (remaining <= TimeSpan.Zero) break;
                await InSession(Task.Delay(delay < remaining ? delay : remaining, token));
                if (delay >= remaining || ServerNow >= expiresAt) break;
                AuthorizationPollDto result;
                try { result = await InSession(plugin.Api.PollXivAuth(flow.LoginId, token)); }
                catch (Exception error) when (!token.IsCancellationRequested && error is not StaleSessionException
                    && error is (HttpRequestException or OperationCanceledException or JsonException or ApiException { StatusCode: 408 or 429 or >= 500 }))
                {
                    var now = ServerNow;
                    delay = ApiRetry.BackgroundRetryAt(now, error, retrySeconds) - now;
                    retrySeconds = Math.Min(30, retrySeconds * 2);
                    SetStatus("Could not check XIVAuth sign-in. Retrying...");
                    continue;
                }
                token.ThrowIfCancellationRequested();
                if (retrySeconds != 2) SetStatus("Waiting for the XIVAuth callback...");
                retrySeconds = 2;
                if (result.Status == "failed")
                    throw new ApiException(0, result.Message ?? "XIVAuth login could not be completed.");
                if (result.Status != "complete" || result.Session is null)
                {
                    delay = TimeSpan.FromSeconds(Math.Clamp(result.RetryAfterSeconds, 2, 3600));
                    continue;
                }
                plugin.Api.SaveSession(result.Session);
                authorizationFlow = null;
                authorizationCancellation = null;
                sessionResponses.Invalidate();
                await LoadSession();
                return;
            }
            throw new ApiException(0, "The XIVAuth login request expired.");
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested && !disposeCancellation.IsCancellationRequested
            && ReferenceEquals(authorizationFlow, flow))
        {
            SetStatus("Sign-in cancelled.", quiet: true);
        }
        finally
        {
            if (ReferenceEquals(authorizationFlow, flow))
            {
                authorizationFlow = null;
                authorizationCancellation = null;
            }
        }
    }

    private async Task ChooseStarter(string species)
    {
        trainer = await InSession(plugin.Api.SelectStarter(species));
        SetStatus($"{species} joined your party!");
    }

    private async Task LoadHabitat(uint territoryId, TerritoryContextInfo context)
    {
        var next = await InSession(plugin.Api.GetHabitat(
            territoryId, context.LocalizedName, context.EnglishName, context.RegionName, context.ZoneName));
        if (ApplyHabitat(territoryId, next)) SetStatus($"Surveyed {next.Name}.");
    }

    private Task OpenEncounter(EncounterDto encounter, bool fromEvent = false)
    {
        var initial = encounter.InitialBattle;
        encounter.InitialBattle = null;
        if (initial is not { Status: "active", Kind: "wild" } || initial.Id != encounter.Id)
            return ResumeWildBattle(encounter.Id, fromEvent);
        ShowWildBattle(initial, fromEvent);
        return Task.CompletedTask;
    }

    private bool InCaptureBattle(EncounterDto encounter) =>
        battle is { Kind: "wild", Status: "active" } && battle.Id == encounter.Id;

    private void ObserveEncounterExpiry()
    {
        var encounter = trainer?.ActiveEncounter;
        if (!ReferenceEquals(observedEncounter, encounter))
        {
            encounterRefreshAt = DateTimeOffset.TryParse(encounter?.ExpiresAt, out var expires) ? expires : null;
            if (encounter is not null && observedEncounter?.Id == encounter.Id && encounterRefreshAt <= ServerNow)
                encounterRefreshAt = ServerNow.AddSeconds(10);
            observedEncounter = encounter;
        }
        if (encounterRefreshAt is not { } due || encounter is null || InCaptureBattle(encounter) || ServerNow < due) return;
        encounterRefreshAt = null;
        refreshState.Trainer();
    }

    private async Task ResumeWildBattle(string encounterId, bool fromEvent = false)
    {
        try { ShowWildBattle(await InSession(plugin.Api.StartWildBattle(encounterId)), fromEvent); }
        catch (ApiException error) when (error.Code is "encounter_ended" or "encounter_not_found")
        {
            if (trainer?.ActiveEncounter is { } encounter && encounter.Id == encounterId)
            {
                if (!InCaptureBattle(encounter)) trainer.ActiveEncounter = null;
                refreshState.Trainer();
            }
            throw;
        }
    }

    private void ShowWildBattle(BattleSnapshotDto snapshot, bool fromEvent)
    {
        ApplyBattleResponse(snapshot);
        if (battle is null) return;
        if (fromEvent) eventBattleId = battle.Id;
        nextBattlePollAt = DateTimeOffset.UtcNow.AddSeconds(1);
        SetStatus("Wild battle ready. Choose your action.");
    }

    private async Task MovePokemon(string pokemonId, string destination)
    {
        trainer = await InSession(plugin.Api.MovePokemon(pokemonId, destination));
        SetStatus(destination == "party" ? "Pokémon added to the party." : "Pokémon sent to PC storage.");
    }

    private async Task ReleasePokemon(string pokemonId, string nickname)
    {
        trainer = await InSession(plugin.Api.ReleasePokemon(pokemonId));
        SetStatus($"{nickname} was released.");
    }

    private async Task UseTrainingItem(string pokemonId, string itemId, string? stat, int quantity = 1, int? targetIv = null)
    {
        trainer = await InSession(plugin.Api.UseTrainingItem(pokemonId, itemId, stat, quantity, targetIv));
        SetStatus($"Used {quantity} x {CatalogItem(itemId)?.Name ?? itemId}.");
    }

    private async Task UseRareCandy(string pokemonId)
    {
        trainer = await InSession(plugin.Api.UseRareCandy(pokemonId));
        var pokemon = trainer.Party.Concat(trainer.Storage).FirstOrDefault(entry => entry.Id == pokemonId);
        SetStatus(pokemon is null ? "Rare Candy used." : $"{pokemon.Nickname} grew to level {pokemon.Level}!");
    }

    private async Task EvolvePokemon(string pokemonId, string targetSpecies)
    {
        (evolutionEnvironment, evolutionEnvironmentLabel) = EvolutionEnvironment.Read(CurrentEvolutionTheme);
        var includeTerritory = trainer?.EvolutionOptions.Any(option => option.PokemonId == pokemonId && option.TargetSpecies == targetSpecies
            && option.EnvironmentChecks.Any(check => check.Kind == "territory")) == true;
        var next = await InSession(plugin.Api.EvolvePokemon(pokemonId, targetSpecies, evolutionEnvironment, includeTerritory: includeTerritory));
        trainer = next;
        var evolved = trainer.Party.Concat(trainer.Storage).FirstOrDefault(entry => entry.Id == pokemonId);
        SetStatus(evolved is null ? $"Evolution into {targetSpecies} complete!" : $"Congratulations! Your Pokémon evolved into {evolved.Species}!");
    }

    private async Task SetHeldItem(string pokemonId, string? itemId)
    {
        trainer = await InSession(plugin.Api.SetHeldItem(pokemonId, itemId));
        var pokemon = trainer.Party.Concat(trainer.Storage).FirstOrDefault(entry => entry.Id == pokemonId);
        var item = CatalogItem(itemId);
        SetStatus(itemId is null
            ? $"{pokemon?.Nickname ?? "Pokémon"} is no longer holding an item."
            : $"{pokemon?.Nickname ?? "Pokémon"} is now holding {item?.Name ?? itemId}.");
    }

    private async Task ResolveMoveLearning(string learningId, string? forgetMove)
    {
        trainer = await InSession(plugin.Api.ResolveMoveLearning(learningId, forgetMove));
        SetStatus(forgetMove is null ? "The move was not learned." : "The new move was learned.");
    }

    private async Task RelearnMove(string pokemonId, string move, string? forgetMove)
    {
        trainer = await InSession(plugin.Api.RelearnMove(pokemonId, move, forgetMove));
        SetStatus(forgetMove is null ? $"Relearned {move}." : $"Forgot {forgetMove} and relearned {move}.");
    }

    private async Task StartBattle(string opponentId, string challenge, string? monotype, string[] pokemonIds, string? circuitId = null, string? sanctuaryCaptureSpecies = null)
    {
        var current = await InSession(plugin.Api.StartBattle(opponentId, challenge, monotype, pokemonIds, circuitId: circuitId, sanctuaryCaptureSpecies: sanctuaryCaptureSpecies));
        ApplyBattleResponse(current);
        nextBattlePollAt = DateTimeOffset.UtcNow.AddSeconds(1);
        SetStatus(current.Request is not null && current.Request.Wait != true ? "Battle started. Choose your move." : "Battle started. Preparing the field...");
    }

    private async Task ChooseBattle(string choice)
    {
        if (mainSection == RogueSection && rogueState?.Run?.Battle is { } rogueBattle)
        {
            battleMoveEffects?.Skip();
            try { await RogueAction("turn", choice); }
            catch (ApiException error) when (error is { StatusCode: 503, Code: "server_busy" })
            { DelayBattleAction(rogueBattle, error); }
            return;
        }
        if (battle is not { } current || BattleActionRetryNotice(current) is not null) return;
        battleMoveEffects?.Skip();
        try
        {
            ApplyBattleResponse(await InSession(plugin.Api.ChooseBattleAction(current.Id, choice, current.Revision)), choice);
        }
        catch (ApiException error) when (error is { StatusCode: 503, Code: "server_busy" })
        {
            DelayBattleAction(current, error);
            return;
        }
        catch (ApiException exception) when (exception.StatusCode == 409)
        {
            ApplyBattleResponse(await InSession(plugin.Api.GetBattle(current.Id)));
            refreshState.Trainer();
            if (battle is null) return;
            throw;
        }
        if (battle is null) return;
        nextBattlePollAt = DateTimeOffset.UtcNow.AddSeconds(1);
        SetStatus(battle.Status == "lost" && battle.CurrencyLost > 0 ? $"Defeat. Lost ¥ {battle.CurrencyLost:N0}."
            : battle.OpponentRetired && battle.Status != "active" ? "Battle cancelled. No penalty was applied."
            : battle.Status != "active" ? $"Battle ended: {battle.Status}."
            : battle.Request is not null && battle.Request.Wait != true ? "Choose your next action."
            : "Resolving the turn...");
    }


    [MemberNotNull(nameof(pvpStatus))]
    private void ApplyPvpStatus(PvpStatusDto next)
    {
        pvpStatus = next;
        if (trainer is not null) trainer.PvpProfile = next.Profile;
    }

    private async Task JoinPvpQueue()
    {
        var mode = pvpModeIndex == 1 ? "ranked" : "casual";
        pvpTeamError = string.Empty;
        try
        {
            ApplyPvpStatus(await InSession(plugin.Api.JoinPvpQueue(mode, selectedPvpFormat, SelectedOnlineTeam())));
        }
        catch (ApiException exception) when (exception.StatusCode == 400)
        {
            pvpTeamError = exception.Message;
            SetStatus("Team rejected. See the validation details in Online Battles.", true);
            return;
        }
        nextPvpPollAt = DateTimeOffset.UtcNow.AddSeconds(1);
        SetStatus(pvpStatus.State == "battle" ? "Opponent found. The PvP match is starting!" : $"Joined the {mode} queue.");
    }

    private async Task LeavePvpQueue()
    {
        ApplyPvpStatus(await InSession(plugin.Api.LeavePvpQueue()));
        SetStatus("Left the PvP queue.");
    }

    private async Task ChoosePvpBattle(string choice)
    {
        if (pvpStatus?.Battle is not { } current) return;
        BattleSnapshotDto? next;
        try { next = await SendPvpBattleAction(current, choice); }
        catch (ApiException error) when (error.Code == "stale_battle_choice" || choice == "undo"
            && error.Code is "choice_no_longer_editable" or "battle_ended" or "pvp_settlement_pending")
        {
            ApplyPvpBattleUpdate(await InSession(plugin.Api.GetPvpBattle(current.Id)));
            SetStatus(choice == "undo" ? "That choice has locked in." : "The battle changed. Choose from the current actions."); return;
        }
        if (next is null || !ApplyPvpBattleUpdate(next)) return;
        nextPvpPollAt = DateTimeOffset.UtcNow.AddSeconds(1);
        if (next.Status != "active")
            SetStatus(BattleResultPresentation.Outcome(next.Status));
        else
            SetStatus(next.Request is not null && next.Request.Wait != true
                ? "Choose your next PvP action."
                : "Waiting for the other Trainer...");
    }

    private async Task ForfeitPvpBattle()
    {
        if (pvpStatus?.Battle is not { } current) return;
        var result = await SendPvpBattleAction(current, null);
        if (result is not null && ApplyPvpBattleUpdate(result)) SetStatus("The PvP match was forfeited.");
    }

    private string? BattleActionRetryNotice(BattleSnapshotDto current) =>
        current.Status == "active" && battleActionRetry.BattleId == current.Id && DateTimeOffset.UtcNow < battleActionRetry.Until
            ? battleActionRetry.Message : null;

    private void DelayBattleAction(BattleSnapshotDto current, ApiException error)
    {
        battleActionRetry = (current.Id, ApiRetry.BackgroundRetryAt(DateTimeOffset.UtcNow, error), error.Message);
        SetStatus(error.Message, quiet: true);
    }

    private async Task<BattleSnapshotDto?> SendPvpBattleAction(BattleSnapshotDto current, string? choice)
    {
        if (BattleActionRetryNotice(current) is { } waiting)
        {
            SetStatus(waiting, quiet: true);
            return null;
        }

        if (choice is not null) battleMoveEffects?.Skip();
        try
        {
            return await InSession(choice is null
                ? plugin.Api.ForfeitPvpBattle(current.Id)
                : plugin.Api.ChoosePvpBattleAction(current.Id, choice, revision: current.Revision));
        }
        catch (ApiException error) when (error is { StatusCode: 503, Code: "server_busy" })
        {
            DelayBattleAction(current, error);
            return null;
        }
    }

    private async Task DismissPvpBattle()
    {
        ApplyPvpStatus(await InSession(plugin.Api.DismissPvpBattle()));
        SetStatus("Ready for another PvP match.");
    }

    private async Task RefreshTrainer()
    {
        if (!plugin.Api.HasSession)
        {
            trainer = null;
            SetStatus("Log in to begin.");
            return;
        }
        var session = sessionResponses.Generation;
        var pending = refreshState.TakeTrainer();
        var coveredBattle = battle;
        TrainerSnapshotDto next;
        try { next = await InSession(plugin.Api.GetMe(disposeCancellation.Token)); }
        catch
        {
            if (pending && sessionResponses.IsCurrent(session)) refreshState.Trainer();
            throw;
        }
        trainer = next;
        AcknowledgeBattleResultTrainer(coveredBattle);
        SetStatus("Trainer data refreshed.", quiet: true);
    }

    private void Run(Func<Task> action, string progress)
    {
        if (busy)
            return;
        CancelBackgroundRefresh();
        headerFeedback.Clear();
        busy = true;
        foregroundGeneration++;
        status = progress;
        statusIsError = false;
        _ = RunGuarded(action);
    }

    private async Task RunGuarded(Func<Task> action)
    {
        var generation = foregroundGeneration;
        try
        {
            await action();
        }
        catch (StaleSessionException) { }
        catch (Exception) when (generation != foregroundGeneration || disposeCancellation.IsCancellationRequested) { }
        catch (ApiException exception) when (exception.StatusCode == 401 && plugin.Api.HasSession)
        {
            Disconnect(false);
            SetStatus("Your session expired. Sign in again.", true);
        }
        catch (ApiException exception) when (exception.StatusCode == 426)
        {
            plugin.Api.Update.Require(exception.Message);
            SetStatus(exception.Message, true);
        }
        catch (ApiException exception) when (exception.Code == "mutation_committed")
        {
            await RecoverAction(true, exception);
        }
        catch (UnconfirmedActionException exception)
        {
            await RecoverAction(false, exception.InnerException as ApiException);
        }
        catch (ApiException exception) when (exception.Code is "stale_league_choice" or "stale_frontier_choice" or "league_not_found" or "frontier_not_found")
        {
            refreshState.Trainer();
            SetStatus(exception.Message, true);
        }
        catch (ApiException exception) when (exception.StatusCode == 429)
        {
            SetStatus(exception.Message);
        }
        catch (Exception exception)
        {
            Plugin.Log.Error(exception, "Magitek Monsters operation failed");
            SetStatus(exception.Message, true);
        }
        finally
        {
            if (generation == foregroundGeneration) busy = false;
        }
    }

    private void SetStatus(string message, bool isError = false, bool quiet = false)
    {
        status = message;
        statusIsError = isError;
        headerFeedback.Observe(message, isError, quiet);
    }

    private void Disconnect(bool leavePvp = true)
    {
        FlushSeen();
        catalogRetry = null;
        releasePreview = null;
        fieldGuide = null;
        if (leavePvp)
        {
            _ = plugin.Api.Disconnect(pvpStatus).ContinueWith(task => Plugin.Log.Warning(task.Exception, "Magitek Monsters could not revoke the server session"),
                TaskContinuationOptions.OnlyOnFaulted);
        }
        else plugin.Api.Logout();
        CancelBackgroundRefresh();
        refreshState.Reset();
        ResetRefreshDelays();
        resultActions = null;
        requirementKey = default; formProgress = null;
        indexedDenBoard = null;
        openDenRooms?.Clear();
        resultTrainerBattle = string.Empty;
        sessionResponses.Invalidate();
        foregroundGeneration++;
        busy = false;
        Interlocked.Exchange(ref pendingClipboard, null);
        pendingTravel = null;
        travelReportBusy = evolutionHabitatBusy = false;
        nextTravelReport = nextEvolutionHabitatRead = default;
        lastTravelPosition = null;
        travelDistance = 0;
        travelPartySource = null;
        travelIds = [];
        plugin.Connection.Stop();
        connectionSyncGeneration = 0;
        pvpRecoveryPending = false;
        battleRecoveryId = null;
        observedEncounter = null;
        adventureBattleRequested = null;
        encounterRefreshAt = null;
        trainer = null;
        nextGiftRefreshAt = shopRetryAfter = default;
        giftRetryAfter = default;
        giftRefreshRequested = false;
        selectedPartyPokemon = null;
        partyMenu = PartyMenu.Browse;
        releasePokemonId = null;
        requestRelease = false;
        pendingPurchase = null;
        requestPurchase = false;
        savedTeamEdit = null;
        savedTeamEditName = string.Empty;
        savedTeamLibraryOwner = string.Empty;
        requestSavedTeamLibrary = requestSavedTeamEdit = closeSavedTeamLibrary = savedTeamEditComplete = false;
        requestedShopTab = null;
        selectedBagItem = null;
        bagPokemonId = null;
        bagSearch = string.Empty;
        bagPocket = 0;
        bagPage = 0;
        ResetCollectionView();
        pendingLegendaryPermit = null;
        legendaryRequests.Clear();
        recurringSchedule = null;
        eventRotationSource = null;
        eventRotation = [];
        ResetFieldReports();
        eventLoadedAt = DateTimeOffset.MinValue;
        nextEventRefresh = eventRetryAfter = default;
        eventRequests.Clear();
        eventPage = 0;
        selectedEvent = selectedEventForm = null;
        pokedexCatalog = [];
        pokedexBasis = null;
        ClearPokedexShortcut();
        pokedexRefreshRequested = false;
        nextPokedexRefreshAt = pokedexRetryAfter = default;
        selectedPokedexSpecies = null;
        habitat = null;
        showHabitatJournal = incompleteHabitatsOnly = false;
        adventureConditions = null;
        battle = null;
        eventBattleId = sanctuaryCaptureBattleId = string.Empty;
        ResetTrading();
        ResetFriends();
        pvpStatus = null;
        battleActionRetry = default;
        ClearRaidView(); raidBoard = null; raidPicker = null; raidPokemonId = ""; raidJoinCode = ""; raidRefreshRequested = false;
        selectedDenKey = ""; raidPrivate = false; raidJoinError = null; raidShowCode = false;
        pvpTeamIds.Clear();
        friendlyTeamIds.Clear();
        pvpPresetOrder = friendlyPresetOrder = null;
        onlineSavedTeams = false;
        onlineTeamPage = 0;
        onlineReplacementId = null;
        hallPreview = null;
        hallPreviewSeason = null;
        hallPreviewRetry = hallPreviewFreshUntil = hallBackoff = default;
        CloseHall();
        ResetLeaderboard();
        ClearVictory();
        onlineTeamInitialized = false;
        friendlyTeamInitialized = false;
        requestOnlineRosterPicker = false;
        onlineRosterFormat = null;
        onlineRosterSearch = string.Empty;
        onlineView = 1;
        onlineInvitationId = null;
        opponentPreviewSource = default;
        opponentPreview = [];
        previewBattleId = string.Empty;
        previewOrder.Clear();
        previewRoster = [];
        previewChosenCount = 0;
        pvpTeamError = string.Empty;
        serverPvpRefreshRequested = false;
        nextPvpPollAt = nextPvpAccountPollAt = DateTimeOffset.MinValue;
        authorizationFlow = null;
        CancelXivAuth();
        authorizationCancellation = null;
        sessionRetryAt = null;
        sessionRetrySeconds = 0;
        onlineTrainers = -1;
        trainerIdCopiedUntil = DateTimeOffset.MinValue;
        SetStatus("Disconnected from Magitek Monsters.");
    }

    private static (string Text, Vector4 Color) FormatBattleLine(string line, string? previous)
    {
        var parts = line.Split('|');
        if (parts.Length < 2)
            return (line, Vector4.One);
        var text = parts[1] switch
        {
            "start" => "The battle began!",
            "turn" when parts.Length > 2 => $"- Turn {parts[2]} -",
            "move" when parts.Length > 3 => $"{BattleActor(parts[2])} used {parts[3]}!",
            "switch" when parts.Length > 3 => parts[2].StartsWith("p1", StringComparison.Ordinal)
                ? $"You sent out {CleanIdent(parts[2])}!"
                : $"The opponent sent out {CleanIdent(parts[2])}!",
            "-damage" when parts.Length > 3 => FormatBattleDamage(BattleActor(parts[2]), parts),
            "-sethp" when parts.Length > 3 => $"{BattleActor(parts[2])} now has {parts[3].Split(' ', 2)[0]} HP.",
            "-heal" when parts.Length > 3 => $"{BattleActor(parts[2])} recovered to {parts[3].Split(' ', 2)[0]} HP.",
            "faint" when parts.Length > 2 => $"{BattleActor(parts[2])} fainted!",
            "-supereffective" when parts.Length > 2 => "It's super effective!",
            "-resisted" when parts.Length > 2 => "It's not very effective...",
            "-miss" when parts.Length > 3 && parts[3] != parts[2] && !string.IsNullOrWhiteSpace(parts[3]) => $"{BattleActor(parts[3])} avoided the attack.",
            "-miss" => "The attack missed.",
            "-crit" when parts.Length > 2 => "A critical hit!",
            "-activate" when parts.Length > 3 && parts[3] == "move: Psychic Terrain" => $"{BattleActor(parts[2])} was protected from the priority move by Psychic Terrain.",
            "-status" when parts.Length > 3 => $"{BattleActor(parts[2])} is now {parts[3].ToUpperInvariant()}.",
            "-curestatus" when parts.Length > 3 => $"{BattleActor(parts[2])} recovered from {parts[3].ToUpperInvariant()}.",
            "-mega" or "-burst" when parts.Length > 2 => FormatTransformation(parts[2], parts[1] == "-mega", previous),
            "-terastallize" when parts.Length > 3 => $"{BattleActor(parts[2])} Terastallized into the {parts[3]} type!",
            "-zpower" when parts.Length > 2 => $"{BattleActor(parts[2])} is using its Z-Power!",
            "-start" when parts.Length > 3 && parts[3] == "Dynamax" => $"{BattleActor(parts[2])} {(parts.Contains("Gmax") ? "Gigantamaxed" : "Dynamaxed")}!",
            "-end" when parts.Length > 3 && parts[3] == "Dynamax" => $"{BattleActor(parts[2])} returned to normal size.",
            "-weather" when parts.Length > 2 && !parts.Contains("[upkeep]") => parts[2] == "none" ? "The weather cleared." : $"Weather: {BattleConditions.WeatherName(parts[2]) ?? parts[2]}. {WeatherHint(parts[2])}".TrimEnd(),
            "-sidestart" when parts.Length > 3 => $"{CleanIdent(parts[2])}: {BattleConditions.EffectName(parts[3])} started. {FieldHint(parts[3])}",
            "-sideend" when parts.Length > 3 => $"{CleanIdent(parts[2])}: {BattleConditions.EffectName(parts[3])} ended.",
            "-fieldstart" when parts.Length > 2 => $"{BattleConditions.EffectName(parts[2])} started. {FieldHint(parts[2])}",
            "-fieldend" when parts.Length > 2 => $"{BattleConditions.EffectName(parts[2])} ended.",
            "-boost" when parts.Length > 4 => $"{BattleActor(parts[2])}: {parts[3]} rose {parts[4]} stage(s).",
            "-unboost" when parts.Length > 4 => $"{BattleActor(parts[2])}: {parts[3]} fell {parts[4]} stage(s).",
            "-immune" when parts.Length > 2 => $"{BattleActor(parts[2])} is immune!",
            "message" when parts.Length > 2 => parts[2],
            "win" when parts.Length > 2 => $"{parts[2]} won the battle!",
            "tie" => "The battle ended in a draw.",
            _ => string.Empty
        };
        var subject = parts[1] == "-miss" ? 3 : 2;
        return (text, BattleLogColor(parts[1], parts.Length > subject ? parts[subject] : ""));
    }

    private static string FormatTransformation(string ident, bool mega, string? previous)
    {
        var actor = BattleActor(ident);
        if (previous?.StartsWith("|detailschange|", StringComparison.Ordinal) == true
            && previous.Split('|') is [_, _, var changed, var details, ..] && changed == ident
            && details.Split(',', 2)[0] is { Length: > 0 } form)
            return mega ? $"{actor} Mega Evolved into {form}!" : $"{actor} transformed into {form}!";
        return mega ? $"{actor} Mega Evolved!" : $"{actor} used Ultra Burst!";
    }

    private static string FormatBattleDamage(string actor, string[] parts)
    {
        const string from = "[from] ";
        var hp = parts[3].Split(' ', 2)[0];
        var source = parts.Skip(4).FirstOrDefault(part => part.StartsWith(from, StringComparison.Ordinal));
        if (source is null) return $"{actor} now has {hp} HP.";
        var cause = CleanIdent(source[from.Length..]) switch
        {
            "Recoil" => "recoil",
            "brn" => "burn",
            "psn" or "tox" => "poison",
            var effect => effect
        };
        return $"{actor} took damage from {cause} ({hp} HP left).";
    }

    private static string WeatherHint(string weather) => weather switch
    {
        "RainDance" => "Water attacks are stronger; Fire attacks are weaker.",
        "SunnyDay" => "Fire attacks are stronger; Water attacks are weaker.",
        "Sandstorm" => "Sand chips most Pokémon; Rock types gain special bulk.",
        "Snow" => "Ice types gain physical bulk.",
        _ => string.Empty
    };

    private static string FieldHint(string effect) => BattleConditions.EffectName(effect) switch
    {
        "Reflect" => "Physical damage is reduced.", "Light Screen" => "Special damage is reduced.",
        "Aurora Veil" => "Physical and special damage are reduced.",
        "Trick Room" => "Slower Pokémon act first within the same priority bracket.",
        "Psychic Terrain" => "Grounded Pokémon are protected from opposing priority moves.",
        "Grassy Terrain" => "Grounded Pokémon recover HP each turn. Grass moves get a boost.",
        "Electric Terrain" => "Grounded Pokémon stay awake and their Electric moves get a boost.",
        "Misty Terrain" => "Grounded Pokémon resist Dragon moves and avoid new status conditions.",
        "Gravity" => "Flying and levitating Pokémon are grounded. Accuracy increases.",
        "Wonder Room" => "Defense and Special Defense are swapped.",
        "Magic Room" => "Held item effects are suppressed.",
        "Tailwind" => "This side's Speed is doubled.",
        "Stealth Rock" or "Spikes" => "Switching in causes damage.",
        "Toxic Spikes" => "Grounded switch-ins can be poisoned.", "Sticky Web" => "Grounded switch-ins lose Speed.",
        _ => string.Empty
    };

    private static string CleanIdent(string value)
    {
        var colon = value.IndexOf(':');
        return colon >= 0 ? value[(colon + 1)..].Trim() : value.Trim();
    }

    private static string BattleActor(string ident)
    {
        var name = CleanIdent(ident);
        if (ident.StartsWith("p1", StringComparison.Ordinal))
            return $"Your {name}";
        if (ident.StartsWith("p2", StringComparison.Ordinal))
            return $"Foe {name}";
        return name;
    }

    private static (float Ratio, string Label) ExperienceProgress(PokemonDto pokemon)
    {
        if (pokemon.Level >= 100)
            return (1f, $"{pokemon.Experience:N0} total XP  •  MAX LEVEL");
        var levelFloor = pokemon.Level * pokemon.Level * pokemon.Level;
        var nextLevel = pokemon.Level + 1;
        var nextFloor = nextLevel * nextLevel * nextLevel;
        var earnedThisLevel = Math.Clamp(pokemon.Experience - levelFloor, 0, nextFloor - levelFloor);
        var requiredThisLevel = Math.Max(1, nextFloor - levelFloor);
        return ((float)earnedThisLevel / requiredThisLevel, $"{earnedThisLevel:N0} / {requiredThisLevel:N0} XP to Lv. {nextLevel}");
    }

    private static Vector4 BattleLogColor(string kind, string subject)
    {
        if (subject.StartsWith("p1", StringComparison.Ordinal))
            return new Vector4(0.65f, 0.82f, 1f, 1f);
        if (subject.StartsWith("p2", StringComparison.Ordinal))
            return new Vector4(1f, 0.68f, 0.58f, 1f);
        if (kind == "turn")
            return new Vector4(1f, 0.82f, 0.2f, 1f);
        return new Vector4(0.88f, 0.88f, 0.88f, 1f);
    }

    private static Vector4 TypeColor(string type) => type switch
    {
        "Grass" => new Vector4(0.35f, 0.85f, 0.35f, 1f),
        "Fire" => new Vector4(1f, 0.35f, 0.2f, 1f),
        "Water" => new Vector4(0.25f, 0.55f, 1f, 1f),
        "Bug" => new Vector4(0.65f, 0.78f, 0.25f, 1f),
        "Dark" => new Vector4(0.68f, 0.59f, 0.55f, 1f),
        "Dragon" => new Vector4(0.65f, 0.46f, 1f, 1f),
        "Electric" => new Vector4(1f, 0.83f, 0.2f, 1f),
        "Fairy" => new Vector4(1f, 0.65f, 0.85f, 1f),
        "Fighting" => new Vector4(0.95f, 0.45f, 0.35f, 1f),
        "Flying" => new Vector4(0.65f, 0.73f, 1f, 1f),
        "Ghost" => new Vector4(0.65f, 0.55f, 0.86f, 1f),
        "Ground" => new Vector4(0.88f, 0.72f, 0.42f, 1f),
        "Ice" => new Vector4(0.55f, 0.92f, 0.95f, 1f),
        "Normal" => new Vector4(0.8f, 0.8f, 0.7f, 1f),
        "Poison" => new Vector4(0.86f, 0.45f, 0.85f, 1f),
        "Psychic" => new Vector4(1f, 0.42f, 0.65f, 1f),
        "Rock" => new Vector4(0.8f, 0.73f, 0.4f, 1f),
        "Steel" => new Vector4(0.72f, 0.76f, 0.85f, 1f),
        "Stellar" => new Vector4(1f, 0.9f, 0.55f, 1f),
        _ => Vector4.One
    };

    private void OnServerEvent(string eventName, string data)
    {
        if (eventName == "raid.updated") raidRefreshRequested = true;
        if (eventName == "hello") friendsRefreshRequested = true;
        if (eventName == "friends.updated")
        {
            try
            {
                using var update = JsonDocument.Parse(data);
                if (update.RootElement.ValueKind == JsonValueKind.Object && update.RootElement.TryGetProperty("reason", out var reason)
                    && reason.ValueKind == JsonValueKind.String && reason.ValueEquals("presence"))
                {
                    Interlocked.Exchange(ref friendPresenceChanged, 1);
                    return;
                }
            }
            catch (JsonException) { }
            friendsRefreshRequested = true;
        }
        if (eventName == "trades.updated")
        {
            try
            {
                using var update = JsonDocument.Parse(data);
                if (update.RootElement.ValueKind == JsonValueKind.Object && update.RootElement.TryGetProperty("changeId", out var receipt)
                    && receipt.ValueKind == JsonValueKind.String && receipt.TryGetGuid(out var change))
                {
                    refreshState.Trade(change);
                    return;
                }
            }
            catch (JsonException) { }
            tradeRefreshRequested = true;
        }
        if (eventName is "trainer.updated" or "encounter.updated" or "battle.updated")
        {
            try
            {
                using var update = JsonDocument.Parse(data);
                var id = update.RootElement.TryGetProperty("battleId", out var battleId) && battleId.ValueKind == JsonValueKind.String ? battleId.GetString() : null;
                var revision = update.RootElement.TryGetProperty("revision", out var value) && value.ValueKind == JsonValueKind.Number && value.TryGetInt32(out var number) ? (int?)number : null;
                var change = update.RootElement.TryGetProperty("changeId", out var receipt) && receipt.ValueKind == JsonValueKind.String ? receipt.GetString() : null;
                if (eventName == "battle.updated") { if (id is not null) refreshState.Battle(id, revision); }
                else
                {
                    refreshState.Trainer(id, revision, change);
                    if (update.RootElement.TryGetProperty("reason", out var reason) && reason.ValueKind == JsonValueKind.String)
                    {
                        if (reason.ValueEquals("pvp-season-started")) serverPvpRefreshRequested = true;
                        if (reason.ValueEquals("recurring-event-updated")) backgroundResults.Enqueue(() => nextEventRefresh = eventRetryAfter);
                    }
                }
            }
            catch (JsonException) { refreshState.Trainer(); }
        }
        if (eventName is "pvp.queue.updated" or "pvp.match.found" or "pvp.battle.updated" or "pvp.challenge.updated")
            serverPvpRefreshRequested = true;
        if (eventName is "hello" or "presence.updated")
        {
            try
            {
                using var document = JsonDocument.Parse(data);
                if (eventName == "hello")
                    plugin.Api.Catalogs.Greeting(document.RootElement.TryGetProperty("catalogVersion", out var version) && version.ValueKind == JsonValueKind.String ? version.GetString() : null);
                if (document.RootElement.TryGetProperty("onlineTrainers", out var count) && count.TryGetInt32(out var online))
                    onlineTrainers = online;
            }
            catch (JsonException exception)
            {
                Plugin.Log.Warning(exception, "Magitek Monsters received malformed presence data");
            }
            if (eventName == "hello") QueueConnectionSync();
        }
    }

    private static Vector4 ConnectionColor(ServerConnectionState connectionState) => connectionState switch
    {
        ServerConnectionState.Connected => new Vector4(0.3f, 0.9f, 0.4f, 1f),
        ServerConnectionState.Connecting or ServerConnectionState.Reconnecting or ServerConnectionState.Syncing => new Vector4(1f, 0.8f, 0.25f, 1f),
        ServerConnectionState.Unauthorized or ServerConnectionState.Incompatible => new Vector4(1f, 0.3f, 0.3f, 1f),
        _ => new Vector4(0.55f, 0.55f, 0.55f, 1f)
    };
}
