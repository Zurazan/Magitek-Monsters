using System;
using System.Collections.Generic;
using System.Linq;
using System.Net.Http;
using System.Numerics;
using System.Text.Json;
using System.Threading.Tasks;
using Dalamud.Bindings.ImGui;
using MagitekMonsters.Contracts;
using MagitekMonsters.Models;
using MagitekMonsters.Services;

namespace MagitekMonsters.Windows;

public sealed partial class MainWindow
{
    private const int RogueSection = 19;
    private static readonly int[] RoguePerkLevels = [1, 3, 6, 9];
    private RogueCatalogDto? rogueCatalog;
    private RogueStateDto? rogueState;
    private int roguePage, rogueClass, rogueInspectClass, rogueBonus, rogueBorrowSlot, rogueBorrowClass;
    private readonly string?[] roguePerks = new string?[3];
    private string rogueStarter = "", rogueLessonMove = "", rogueLessonMember = "";
    private bool rogueOpenParty;
    private bool rogueRequested, rogueOpened, rogueResults, rogueBagOpen;
    private DateTimeOffset? rogueRecoveryAt;
    private bool RogueRunActive => rogueState?.Run is not null || trainer?.RogueRunActive == true;

    private void ResetRogue()
    {
        rogueState = null;
        rogueRequested = rogueOpened = rogueResults = rogueBagOpen = false;
        roguePage = rogueClass = rogueInspectClass = rogueBonus = 0;
        rogueStarter = rogueLessonMove = rogueLessonMember = "";
        ResetRoguePartyMenu();
        rogueOpenParty = false;
        rogueRecoveryAt = null;
        rogueRouteId = 0;
        rogueMapPaths = null;
        rogueMapLayout = null;
        Array.Clear(roguePerks);
    }

    private void OpenRogue()
    {
        mainSection = RogueSection;
        roguePage = 0;
    }

    private bool DrawRogueActivityPause(string title)
    {
        if (!RogueRunActive) return false;
        DrawSectionHeader(title, "Rogue run in progress");
        ImGui.TextWrapped("Resume or end your Rogue run before starting another battle.");
        if (DrawAccentButton("Resume Rogue run", new Vector2(220, 38) * CompanionScale, CompanionAccent))
        {
            rogueOpened = true;
            OpenRogue();
        }
        return true;
    }

    private bool IsRogueBattle(BattleSnapshotDto current) =>
        mainSection == RogueSection && rogueState?.Run?.Battle?.Id == current.Id;

    private async Task LoadRogue()
    {
        rogueCatalog ??= await InSession(plugin.Api.GetRogueCatalog());
        var state = await InSession(plugin.Api.GetRogue());
        ApplyRogue(state);
        if (RogueEscaped(state)) await RogueAction("battle-continue");
        if (rogueState is { Run: null, Drafts.Count: 0 } && mainSection == RogueSection)
            await RogueAction("draft", rogueCatalog.Classes[rogueClass].Name);
    }

    private static bool RogueEscaped(RogueStateDto state) =>
        state.Run is { Phase: "battle-result", Battle: { Kind: "wild", Status: "fled" } };

    private void ApplyRogue(RogueStateDto state)
    {
        var before = rogueState?.Run;
        rogueState = state;
        if (before?.Id != state.Run?.Id) ResetRoguePartyMenu();
        rogueRecoveryAt = null;
        if (trainer is not null)
        {
            trainer.RoguePoints = state.Points;
            trainer.RogueRunActive = state.Run is not null;
        }
        if (state.Run?.Battle is { } current && (before?.Battle?.Id != current.Id || before?.Battle?.Revision != current.Revision))
            ObserveBattleLog("rogue", current);
        if (before is not null && state.Run is null && state.History.FirstOrDefault()?.Id == before.Id)
        {
            rogueResults = true;
            leaderboardCache?.Remove(("rogue", null));
        }
    }

    private async Task RogueAction(string action, string? value = null, string? target = null, string[]? perks = null)
    {
        if (rogueRecoveryAt is not null || rogueState is not { } state) return;
        try
        {
            var next = await InSession(plugin.Api.ActInRogue(new(action, state.Revision, value, target, perks)));
            ApplyRogue(next);
            var escaped = action == "turn" && RogueEscaped(next);
            if (escaped) ApplyRogue(await InSession(plugin.Api.ActInRogue(new("battle-continue", next.Revision))));
            if (escaped || action == "battle-continue" && RogueEscaped(state)) SetStatus("Escaped safely!");
            if (action == "begin") { rogueOpened = true; rogueStarter = ""; }
        }
        catch (ApiException exception) when (exception.Code == "rogue_stale")
        {
            await RecoverRogue(exception);
        }
        catch (UnconfirmedActionException exception)
        {
            await RecoverRogue(exception.InnerException as ApiException);
        }
    }

    private async Task RecoverRogue(ApiException? response)
    {
        rogueRecoveryAt = response?.RetryAfterSeconds is > 0
            ? ApiRetry.BackgroundRetryAt(DateTimeOffset.UtcNow, response) : DateTimeOffset.UtcNow;
        if (response?.RetryAfterSeconds is > 0) SetStatus("Waiting to refresh the saved Rogue run.");
        else await RefreshRogueRun();
    }

    private async Task RefreshRogueRun()
    {
        try
        {
            ApplyRogue(await InSession(plugin.Api.GetRogue()));
            SetStatus("Saved Rogue progress refreshed.");
        }
        catch (Exception exception) when (exception is HttpRequestException or JsonException
            or ApiException { StatusCode: 408 or 429 or >= 500 }
            || exception is OperationCanceledException and not StaleSessionException && !disposeCancellation.IsCancellationRequested)
        {
            rogueRecoveryAt = ApiRetry.BackgroundRetryAt(DateTimeOffset.UtcNow, exception);
            SetStatus("Waiting to refresh the saved Rogue run.");
        }
        catch (Exception exception) when (exception is not StaleSessionException && !disposeCancellation.IsCancellationRequested)
        {
            rogueRecoveryAt = null;
            rogueState = null;
            rogueRequested = true;
            throw;
        }
    }

    private void RunRogue(string action, string? value = null, string? target = null, string[]? perks = null) =>
        Run(() => RogueAction(action, value, target, perks), "Saving Rogue progress...");

    private void DrawRogue()
    {
        if (rogueRecoveryAt is { } recovery)
        {
            if (!busy && DateTimeOffset.UtcNow >= recovery)
                Run(RefreshRogueRun, "Refreshing saved Rogue progress...");
            ImGui.TextWrapped("Refreshing saved Rogue progress...");
            return;
        }
        if (roguePage == 0 && rogueOpened && rogueState is { Run.Battle: { } battle } battleState)
        {
            if (RogueEscaped(battleState))
            {
                ImGui.TextWrapped("Escaped safely!");
                if (!busy && DrawAccentButton("Continue run", new Vector2(-1, 36 * CompanionScale), CompanionAccent))
                    RunRogue("battle-continue");
            }
            else DrawBattleConsole(battle);
            return;
        }
        var width = ImGui.GetContentRegionAvail().X;
        var gap = ImGui.GetStyle().ItemSpacing.X;
        var names = new[] { "Run", "Classes & Starters", "Feats" };
        ImGui.BeginDisabled(busy);
        for (var i = 0; i < names.Length; i++)
        {
            if (i > 0) ImGui.SameLine();
            if (DrawCompanionSegment(names[i], roguePage == i, (width - 2 * gap) / 3)) roguePage = i;
        }
        ImGui.EndDisabled();
        if (rogueCatalog is not { } catalog || rogueState is not { } state)
        {
            if (!rogueRequested && !busy)
            {
                rogueRequested = true;
                Run(LoadRogue, "Loading Rogue...");
            }
            ImGui.TextDisabled(busy ? "Loading Rogue..." : "Rogue unavailable.");
            ImGui.BeginDisabled(busy);
            if (DrawAccentButton("Refresh##Rogue", Vector2.Zero, CompanionMuted)) Run(LoadRogue, "Loading Rogue...");
            ImGui.EndDisabled();
            return;
        }

        ImGui.BeginDisabled(busy);
        switch (roguePage)
        {
            case 1: DrawRogueClasses(catalog, state); break;
            case 2: DrawRogueFeats(state); break;
            default:
                if (rogueResults && state.History.FirstOrDefault() is { } result) DrawRogueResult(result);
                else if (state.Run is { } run) DrawRogueRun(state, run);
                else DrawRogueSetup(catalog, state);
                break;
        }
        ImGui.EndDisabled();
    }

    private void DrawRogueBanner(string title, string detail, int points)
    {
        var scale = CompanionScale;
        var origin = ImGui.GetCursorScreenPos();
        var size = new Vector2(ImGui.GetContentRegionAvail().X, 74 * scale);
        var draw = ImGui.GetWindowDrawList();
        draw.AddRectFilled(origin, origin + size, ImGui.GetColorU32(CompanionSurface), 4 * scale);
        if (RogueTileTexture() is { } texture)
        {
            var end = origin + size;
            var cell = new Vector2(26 * scale);
            draw.PushClipRect(origin, end, true);
            for (var j = 0; j < 3; j++)
                for (var i = 0; i < (int)Math.Ceiling(size.X / cell.X); i++)
                    DrawSpriteRegion(texture, RogueAtlas.Value.Tiles[1],
                        origin + new Vector2(i, j) * cell, cell, 0xff526068, false);
            draw.PopClipRect();
            draw.AddRectFilledMultiColor(origin, end, 0xdd19181a, 0x40181819, 0x40181819, 0xdd19181a);
        }
        LobbyLabel(origin + new Vector2(10, 9) * scale, size.X - 20 * scale, title, Vector4.One, 1.25f);
        LobbyLabel(origin + new Vector2(10, 38) * scale, size.X - 20 * scale, $"{detail}  /  {points:N0} RP", CompanionAccent);
        ImGui.Dummy(size);
    }

    private void DrawRogueSetup(RogueCatalogDto catalog, RogueStateDto state)
    {
        DrawRogueBanner("New Rogue run", "Three stages · Endless after the third boss", state.Points);
        var current = catalog.Classes[rogueClass];
        DrawRogueClassGrid(catalog, state, false);
        var draft = state.Drafts.FirstOrDefault(value => value.ClassName == current.Name);
        var progress = RogueProgress(state, current.Name);
        if (ImGui.BeginTable("RogueLoadout", ImGui.GetContentRegionAvail().X >= 440 * CompanionScale ? 2 : 1,
            ImGuiTableFlags.SizingStretchSame | ImGuiTableFlags.BordersOuter | ImGuiTableFlags.BordersInnerV))
        {
            ImGui.TableNextColumn();
            ImGui.TextColored(CompanionAccent, current.Name == "Echo" ? "BORROWED PERKS" : $"{current.Name.ToUpperInvariant()} PERKS");
            if (current.Name == "Echo") DrawRogueBorrowedPerks(catalog, state);
            else DrawRoguePerks(current, progress.Level, progress.Unlocked);
            ImGui.TableNextColumn();
            ImGui.TextColored(CompanionAccent, "RUN BONUS");
            var bonusColumns = ImGui.GetContentRegionAvail().X >= 300 * CompanionScale ? 2 : 1;
            if (ImGui.BeginTable("RogueBonuses", bonusColumns, ImGuiTableFlags.SizingStretchSame | ImGuiTableFlags.NoPadOuterX))
            {
                for (var index = 0; index < catalog.Bonuses.Length; index++)
                {
                    var bonus = catalog.Bonuses[index];
                    if (!RogueUnlocked(state, bonus.Name)) continue;
                    ImGui.TableNextColumn();
                    ImGui.PushID(index);
                    if (DrawRogueCard(bonus.Name, bonus.Detail, null, rogueBonus == index, -1)) rogueBonus = index;
                    ImGui.PopID();
                }
                ImGui.EndTable();
            }
            ImGui.EndTable();
        }
        ImGui.Spacing();
        ImGui.TextColored(CompanionAccent, progress.Level == 10 ? "CHOOSE A STARTER / SHINY" : "CHOOSE A STARTER");
        if (draft is null)
        {
            if (DrawAccentButton("Draft starters", Vector2.Zero, CompanionAccent)) RunRogue("draft", current.Name);
        }
        else if (ImGui.BeginTable("RogueStarterDraft", 3, ImGuiTableFlags.SizingStretchSame))
        {
            foreach (var species in draft.Offers)
            {
                ImGui.TableNextColumn();
                ImGui.PushID(species);
                if (DrawRogueCard(species, "Lv. 5", species, rogueStarter == species, -1, progress.Level == 10))
                    rogueStarter = species;
                ImGui.PopID();
            }
            ImGui.EndTable();
        }

        var ready = draft?.Offers.Contains(rogueStarter) == true && RogueUnlocked(state, catalog.Bonuses[rogueBonus].Name);
        ImGui.BeginDisabled(!ready);
        if (DrawAccentButton("Begin run", new Vector2(-1, 36 * CompanionScale), PokemonGreen))
            RunRogue("begin", current.Name, rogueStarter + "/" + catalog.Bonuses[rogueBonus].Name,
                current.Name == "Echo" ? roguePerks.OfType<string>().ToArray() : null);
        ImGui.EndDisabled();
        ImGui.TextWrapped("Earn Rogue Points from boss 3 onward and spend them on Sanctuary permits.");
        DrawRogueBorrowPicker(catalog, state);
    }

    private void DrawRogueClassGrid(RogueCatalogDto catalog, RogueStateDto state, bool browse)
    {
        var available = ImGui.GetContentRegionAvail().X;
        var cols = Math.Clamp((int)(available / (125 * CompanionScale)), 1, 6);
        if (!ImGui.BeginTable("RogueClasses", cols, ImGuiTableFlags.SizingStretchSame | ImGuiTableFlags.NoPadOuterX)) return;
        for (var i = 0; i < catalog.Classes.Length; i++)
        {
            var job = catalog.Classes[i];
            var progress = RogueProgress(state, job.Name);
            if (!browse && !progress.Unlocked) continue;
            ImGui.TableNextColumn();
            ImGui.PushID(i);
            if (DrawRogueCard(job.Name, progress.Unlocked ? $"Lv. {progress.Level}" : "Locked", job.Base[0], (browse ? rogueInspectClass : rogueClass) == i, -1))
            {
                if (browse) rogueInspectClass = i;
                else
                {
                    rogueClass = i;
                    rogueStarter = "";
                    if (!state.Drafts.Any(draft => draft.ClassName == job.Name)) RunRogue("draft", job.Name);
                }
            }
            ImGui.PopID();
        }
        ImGui.EndTable();
    }

    private void DrawRogueClasses(RogueCatalogDto catalog, RogueStateDto state)
    {
        DrawRogueBanner("Classes & Starters", "Class mastery and starter pools", state.Points);
        DrawRogueClassGrid(catalog, state, true);
        var job = catalog.Classes[rogueInspectClass];
        var progress = RogueProgress(state, job.Name);
        ImGui.Separator();
        ImGui.TextColored(CompanionAccent, job.Name);
        ImGui.TextWrapped(job.Theme);
        if (!progress.Unlocked) ImGui.TextWrapped(job.Unlock ?? "");
        else if (progress.Level < 10)
            DrawProgressBar(Math.Clamp((float)progress.Experience / progress.NextLevel, 0, 1),
                new Vector2(-1, ImGui.GetFrameHeight()), $"{progress.Experience:N0} / {progress.NextLevel:N0} class XP", CompanionAccent);
        DrawRoguePerks(job, progress.Level, progress.Unlocked);
        ImGui.Spacing();
        ImGui.TextColored(CompanionAccent, "STARTER POOL");
        var cols = Math.Clamp((int)(ImGui.GetContentRegionAvail().X / (126 * CompanionScale)), 1, 4);
        if (ImGui.BeginTable("RoguePool", cols, ImGuiTableFlags.SizingStretchSame | ImGuiTableFlags.NoPadOuterX))
        {
            foreach (var species in job.Base.Concat(job.Recruits))
            {
                ImGui.TableNextColumn();
                ImGui.PushID(species);
                var open = progress.Unlocked && (job.Base.Contains(species) || progress.Recruited.Contains(species));
                DrawRogueCard(species, open ? "Available" : $"Recruit as {job.Name}", species, false, -1, interactive: false);
                ImGui.PopID();
            }
            ImGui.EndTable();
        }
        var all = catalog.Classes.Where(entry => entry.Name != "Echo").ToArray();
        var total = all.Sum(entry => entry.Recruits.Length);
        var found = all.Sum(entry => RogueProgress(state, entry.Name).Recruited.Length);
        ImGui.Spacing();
        DrawRogueCard("Porygon · Shared starter", $"{found:N0} / {total:N0} class-specific recruits", "Porygon", false, -1, interactive: false);
    }

    private static void DrawRoguePerks(RogueClassDto job, int level, bool unlocked)
    {
        foreach (var rank in RoguePerkLevels)
        {
            if (!job.Perks.TryGetValue(rank, out var effect)) continue;
            ImGui.TextColored(unlocked && level >= rank ? CompanionAccent : CompanionMuted, $"Lv. {rank}");
            ImGui.SameLine();
            ImGui.TextWrapped(effect);
        }
    }

    private void DrawRogueBorrowedPerks(RogueCatalogDto catalog, RogueStateDto state)
    {
        for (var slot = 0; slot < roguePerks.Length; slot++)
        {
            var perk = roguePerks[slot];
            var source = catalog.Classes.FirstOrDefault(job => perk?.StartsWith(job.Name + "/", StringComparison.Ordinal) == true);
            var rank = source is null ? 0 : int.Parse(perk!.Split('/')[1], System.Globalization.CultureInfo.InvariantCulture);
            var text = source is null ? "Choose a perk" : source.PerkNames.GetValueOrDefault(rank, source.Name);
            var effect = source is null ? "" : $"{source.Name} · Lv. {rank}";
            ImGui.PushID(slot);
            var clicked = DrawRogueCard(text, effect, source?.Base[0], false, -1);
            ImGui.PopID();
            if (clicked)
            {
                rogueBorrowSlot = slot;
                rogueBorrowClass = source is null ? 0 : Array.IndexOf(catalog.Classes, source);
                ImGui.OpenPopup("Borrow a perk");
            }
        }
    }

    private void DrawRogueBorrowPicker(RogueCatalogDto catalog, RogueStateDto state)
    {
        if (!BeginConfirmationModal("Borrow a perk", 680)) return;
        var split = ImGui.GetContentRegionAvail().X >= 470 * CompanionScale;
        if (ImGui.BeginTable("RogueBorrow", split ? 2 : 1,
            ImGuiTableFlags.SizingStretchSame | ImGuiTableFlags.BordersOuter | ImGuiTableFlags.BordersInnerV))
        {
            ImGui.TableNextColumn();
            ImGui.TextColored(CompanionAccent, $"CLASSES / SLOT {rogueBorrowSlot + 1}");
            if (ImGui.BeginTable("RogueSources", 2, ImGuiTableFlags.SizingStretchSame))
            {
                for (var i = 0; i < catalog.Classes.Length; i++)
                {
                    var job = catalog.Classes[i];
                    if (job.Name == "Echo") continue;
                    var progress = RogueProgress(state, job.Name);
                    ImGui.TableNextColumn();
                    ImGui.PushID(i);
                    if (DrawRogueCard(job.Name, progress.Unlocked ? $"Lv. {progress.Level}" : "Locked", job.Base[0], rogueBorrowClass == i, -1))
                        rogueBorrowClass = i;
                    ImGui.PopID();
                }
                ImGui.EndTable();
            }
            ImGui.TableNextColumn();
            var donor = catalog.Classes[rogueBorrowClass];
            var donorProgress = RogueProgress(state, donor.Name);
            ImGui.TextColored(CompanionAccent, donor.Name);
            if (!donorProgress.Unlocked) ImGui.TextWrapped(donor.Unlock ?? "");
            foreach (var level in RoguePerkLevels)
            {
                var key = $"{donor.Name}/{level}";
                var equipped = roguePerks[rogueBorrowSlot] == key;
                var other = roguePerks.Contains(key) && !equipped;
                ImGui.BeginDisabled(other || !donorProgress.Unlocked || donorProgress.Level < level);
                ImGui.PushID(level);
                var label = donor.PerkNames.GetValueOrDefault(level, "Perk") + $" · Lv. {level}" + (other ? " · Equipped" : "");
                if (DrawRogueCard(label, donor.Perks[level], null, equipped, -1))
                {
                    roguePerks[rogueBorrowSlot] = key;
                    ImGui.CloseCurrentPopup();
                }
                ImGui.PopID();
                ImGui.EndDisabled();
            }
            ImGui.EndTable();
        }
        if (roguePerks[rogueBorrowSlot] is not null && DrawAccentButton("Clear slot", Vector2.Zero, CompanionMuted))
        {
            roguePerks[rogueBorrowSlot] = null;
            ImGui.CloseCurrentPopup();
        }
        DrawConfirmationActions(null, CompanionAccent, cancelLabel: "Close");
        EndConfirmationModal();
    }

    private void DrawRogueFeats(RogueStateDto state)
    {
        DrawRogueBanner("Feats", $"{state.Feats.Count(feat => feat.Pinned)}/3 pinned", state.Points);
        foreach (var feat in state.Feats.OrderByDescending(feat => feat.Pinned))
        {
            ImGui.PushID(feat.Name);
            ImGui.TextColored(feat.Value >= feat.Target ? PokemonGreen : CompanionAccent, feat.Name);
            ImGui.TextWrapped(feat.Detail);
            DrawProgressBar((float)feat.Value / feat.Target, new Vector2(-1, ImGui.GetFrameHeight()),
                $"{feat.Value:N0} / {feat.Target:N0}", PokemonGreen);
            ImGui.BeginDisabled(!feat.Pinned && state.Feats.Count(entry => entry.Pinned) >= 3);
            if (DrawAccentButton(feat.Pinned ? "Unpin" : "Pin", Vector2.Zero, CompanionAccent)) RunRogue("pin", feat.Name);
            ImGui.EndDisabled();
            ImGui.Separator();
            ImGui.PopID();
        }
    }

    private void DrawRogueResult(RogueClearDto result)
    {
        DrawRogueBanner(result.Outcome, result.ClassName, rogueState!.Points);
        ImGui.TextWrapped($"{result.Bosses:N0} bosses defeated · +{result.Experience:N0} class XP · +{result.Points:N0} Rogue Points");
        if (DrawAccentButton("Back to Run setup", Vector2.Zero, CompanionAccent)) { rogueResults = false; rogueOpened = false; }
    }

    private static RogueProgressDto RogueProgress(RogueStateDto state, string name) =>
        state.Progress.Find(entry => entry.Name == name) ?? new(name, 1, 0, 30, false, []);
    private static bool RogueUnlocked(RogueStateDto state, string name) =>
        state.Feats.Find(entry => entry.Name == name) is not { } feat || feat.Value >= feat.Target;

    private bool DrawRogueCard(string label, string detail, string? species, bool selected, float width,
        bool shiny = false, bool interactive = true, string? itemId = null)
    {
        var scale = CompanionScale;
        var gap = 6 * scale;
        var actualWidth = width < 0 ? ImGui.GetContentRegionAvail().X : width;
        var sprite = species is null && itemId is null ? 0 : 32 * scale;
        var textWidth = MathF.Max(1, actualWidth - gap * 2 - (sprite == 0 ? 0 : sprite + gap));
        var height = MathF.Max(44 * scale, gap * 2 + ImGui.GetTextLineHeightWithSpacing() +
            (detail.Length == 0 ? 0 : ImGui.CalcTextSize(detail, false, textWidth).Y));
        ImGui.PushStyleColor(ImGuiCol.Button, selected ? CompanionAccent with { W = .20f } : CompanionSurface);
        ImGui.PushStyleColor(ImGuiCol.ButtonHovered, selected ? CompanionAccent with { W = .27f } : CompanionAccent with { W = .11f });
        ImGui.PushID(label);
        var clicked = interactive && ImGui.Button("##RogueCard", new Vector2(actualWidth, height));
        ImGui.PopID();
        if (!interactive) ImGui.Dummy(new(actualWidth, height));
        ImGui.PopStyleColor(2);
        var origin = ImGui.GetItemRectMin();
        var end = ImGui.GetItemRectMax();
        var draw = ImGui.GetWindowDrawList();
        if (!interactive) draw.AddRectFilled(origin, end, ImGui.GetColorU32(CompanionSurface), 4 * scale);
        draw.AddRect(origin, end, ImGui.GetColorU32(CompanionAccent with { W = selected ? .75f : .22f }), 4 * scale);
        if (sprite > 0)
        {
            var art = origin + new Vector2(gap, (height - sprite) / 2);
            if (itemId is not null) DrawItemImageAt(itemId, art, new(sprite));
            else if (species is not null) DrawPokemonIconAt(species, shiny, art, new(sprite));
        }
        var text = origin + new Vector2(gap + (sprite == 0 ? 0 : sprite + gap), gap);
        LobbyLabel(text, textWidth, label, selected ? CompanionAccent : Vector4.One);
        if (detail.Length > 0)
            draw.AddText(ImGui.GetFont(), ImGui.GetFontSize(), text + new Vector2(0, ImGui.GetTextLineHeightWithSpacing()),
                ImGui.GetColorU32(CompanionMuted), detail, textWidth);
        if (ImGui.IsItemHovered() && ImGui.CalcTextSize(label).X > textWidth) ImGui.SetTooltip(label);
        return clicked;
    }
}
