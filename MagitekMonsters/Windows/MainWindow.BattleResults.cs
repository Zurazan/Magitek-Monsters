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
    private sealed record ResultActions(BattleResultDto Result, List<PendingMoveDto>? Moves, int Count,
        List<EvolutionOptionDto>? Options, PendingMoveDto[] Pending, List<(EvolutionOptionDto First, int Count)> Evolutions);

    private ResultActions? resultActions;
    private ResultActions GetResultActions(BattleResultDto result, TrainerSnapshotDto? player)
    {
        var moves = player?.PendingMoves;
        var count = moves?.Count ?? 0;
        if (resultActions is { } cached && cached.Result == result && cached.Moves == moves
            && cached.Count == count && cached.Options == player?.EvolutionOptions) return cached;
        var ids = result.Party.Select(entry => entry.PokemonId).ToHashSet();
        return resultActions = new(result, moves, count, player?.EvolutionOptions,
            moves?.Where(move => ids.Contains(move.PokemonId)).ToArray() ?? [],
            player is null ? [] : ReadyBattleResultEvolutions(ids));
    }

    private string resultObservedBattle = string.Empty;
    private string resultTrainerBattle = string.Empty;
    private int? resultTrainerRevision;
    private string resultMoveId = string.Empty;
    private string resultForgetMove = string.Empty;
    private string resultEvolutionPokemon = string.Empty;
    private string resultEvolutionTarget = string.Empty;
    private long? resultMoveGeneration;
    private string? resultMoveOutcome;
    private bool requestResultEvolution;
    private string eventBattleId = string.Empty;
    private string sanctuaryCaptureBattleId = string.Empty;

    private static bool IsEventEncounter(EncounterDto encounter) => encounter.HabitatId.StartsWith("event:", StringComparison.Ordinal)
        || encounter.Pokemon.Source == "recurring-event";

    private bool IsEventBattle(BattleSnapshotDto current) => current.Id.Length > 0 && (current.RecurringEvent || eventBattleId == current.Id
        || current.Kind == "wild" && trainer?.ActiveEncounter is { } encounter && encounter.Id == current.Id && IsEventEncounter(encounter));

    private (int? Section, string Label) BattleResultDestination(BattleSnapshotDto current)
    {
        if (IsEventBattle(current))
            return (10, "Return to Events");
        if (current.Kind == "trainer" && current.OpponentId.StartsWith("legendary-", StringComparison.Ordinal)
            || current.Kind == "wild" && current.Id.Length > 0 && current.Id == sanctuaryCaptureBattleId)
            return (9, "Return to Sanctuaries");
        if (current.Kind == "wild") return (null, "Continue adventuring");
        if (current.FrontierId is not null) return (8, "Return to Frontier");
        return (null, current.LeagueId is not null ? "Return to League" : "Return to challengers");
    }

    private void AcknowledgeBattleResultTrainer(BattleSnapshotDto? covered)
    {
        if (covered is not { Status: not "active" } || battle?.Id != covered.Id || battle.Revision != covered.Revision) return;
        resultTrainerBattle = covered.Id;
        resultTrainerRevision = covered.Revision;
    }

    private void DrawBattleResults(BattleSnapshotDto current)
    {
        var newResult = resultObservedBattle != current.Id;
        if (newResult)
        {
            ClearVictory();
            showVictory = current.Result?.LeagueVictory is not null;
            victoryUid = imageOnly = false;
            resultObservedBattle = current.Id;
            CloseBattleResultMoveReview();
            resultMoveOutcome = null;
            resultEvolutionPokemon = resultEvolutionTarget = string.Empty;
            if (resultTrainerBattle != current.Id) refreshState.Trainer();
        }
        var scale = CompanionScale;
        var width = ImGui.GetContentRegionAvail().X;
        if (current.Result?.LeagueVictory is { } victory)
        {
            if (showVictory) { DrawLeagueVictory(victory); return; }
            if (DrawAccentSmallButton("Hall of Fame", PokemonYellow)) showVictory = true;
        }
        var label = current.Kind == "wild" ? "WILD ENCOUNTER" : current.FrontierId is not null ? "BATTLE FRONTIER" : current.LeagueId is not null ? "LEAGUE RUN" : "TRAINER BATTLE";
        DrawClippedText($"{label} / RESULTS", width, CompanionAccent);
        ImGui.TextColored(current.Status is "won" or "caught" ? PokemonGreen : current.Status == "lost" ? PokemonRed : PokemonOrange,
            current.OpponentRetired ? "Battle cancelled" : BattleResultPresentation.Outcome(current.Status));
        if (current.OpponentRetired && current.Error is not null) ImGui.TextWrapped(current.Error);
        if (current.Result?.FirstClear == true) { ImGui.SameLine(); ImGui.TextColored(PokemonGreen, "First clear"); }
        DrawClippedText($"{current.OpponentName} / {current.Turn} turns", width, CompanionMuted);
        ImGui.Spacing();
        DrawBattleResultRewards(current);
        ImGui.Spacing();
        var rematch = RematchOpponent(current);
        var spacing = ImGui.GetStyle().ItemSpacing.X;
        var healLabel = CenterButtonLabel();
        var healWidth = Math.Max(100 * scale, PartyButtonWidth(healLabel));
        var footerInline = width >= (rematch is null ? 190 : 300) * scale + healWidth + spacing * (rematch is null ? 1 : 2);
        var partyActionsInline = rematch is not null && width >= 110 * scale + healWidth + spacing;
        var footerRows = footerInline ? 1 : rematch is null || partyActionsInline ? 2 : 3;
        var footerHeight = footerRows * (31 * scale + ImGui.GetStyle().ItemSpacing.Y) + ImGui.GetTextLineHeightWithSpacing() + 20 * scale;
        var bodyHeight = Math.Max(1, ImGui.GetContentRegionAvail().Y - footerHeight);
        ImGui.BeginChild("BattleResultBody", new Vector2(0, bodyHeight), false, ImGuiWindowFlags.AlwaysVerticalScrollbar);
        if (newResult) ImGui.SetScrollY(0);
        if (current.Result is { } result)
        {
            var roster = ObserveStorageOwner();
            var resultTrainer = resultTrainerBattle == current.Id ? trainer : null;
            var actions = GetResultActions(result, resultTrainer);
            var pending = actions.Pending;
            var evolutions = actions.Evolutions;
            var milestones = result.Capture is not null || result.CaptureAvailable || result.Badges.Count > 0
                || result.Medals.Count > 0 || result.CollectionPoints > 0 || result.Party.Any(entry => entry.LearnedMoves.Count > 0)
                || evolutions.Count > 0;
            var split = width >= 900 * scale && milestones && ImGui.BeginTable("BattleResultColumns", 2, ImGuiTableFlags.SizingStretchProp);
            if (split)
            {
                ImGui.TableSetupColumn("Party", ImGuiTableColumnFlags.WidthStretch);
                ImGui.TableSetupColumn("Milestones", ImGuiTableColumnFlags.WidthFixed, 205 * scale);
                ImGui.TableNextColumn(); DrawBattleResultParty(current, result, roster);
                ImGui.TableNextColumn(); DrawBattleResultMilestones(current, result, roster, evolutions, pending.Length > 0);
                ImGui.EndTable();
            }
            else DrawBattleResultParty(current, result, roster);

            if (resultTrainer is not null) DrawBattleResultMoves(current.Id, roster, pending);
            if (!split)
            {
                ImGui.Spacing(); DrawBattleResultMilestones(current, result, roster, evolutions, pending.Length > 0);
            }
        }
        else
        {
            ImGui.TextWrapped(current.Status == "caught" ? "Your new Pokémon is saved to your collection." : "Your battle progress is saved.");
            ImGui.TextWrapped("Return to your party to review its current levels, moves and evolution options.");
        }
        ImGui.EndChild();
        ImGui.Spacing(); ImGui.Separator(); ImGui.Spacing();
        DrawBattleResultFooter(current, rematch, footerInline, partyActionsInline, healLabel, healWidth);
        DrawBattleResultEvolutionPopup();
        DrawBattleConsolePopups(current);
    }

    private void DrawBattleResultRewards(BattleSnapshotDto current)
    {
        var result = current.Result;
        var won = current.Status is "won" or "caught";
        var currency = result?.Currency ?? (current.CurrencyLost > 0 ? -current.CurrencyLost : won ? current.RewardCurrency : 0);
        var bp = result?.BattlePoints ?? (won ? current.RewardBP : 0);
        var experience = result?.Party.Select(BattleResultPresentation.ExperienceGained).DefaultIfEmpty(0).Max()
            ?? (won ? current.RewardExperience * (InventoryCount("expshare") > 0 ? 2 : 1) : 0);
        if (!ImGui.BeginTable("BattleResultRewards", 3, ImGuiTableFlags.SizingStretchSame)) return;
        ImGui.TableNextColumn(); DrawMetricCard("ResultMoney", currency < 0 ? "Defeat fee" : "Prize money", $"{(currency > 0 ? "+" : currency < 0 ? "−" : "")}¥ {Math.Abs(currency):N0}", currency < 0 ? PokemonRed : CompanionAccent);
        ImGui.TableNextColumn();
        if (current.FrontierId is not null) DrawMetricCard("ResultBP", "BP earned", $"+{bp:N0} BP", PokemonYellow);
        else DrawMetricCard("ResultEXP", "EXP earned", $"Up to +{experience:N0}", ExpBarBlue);
        ImGui.TableNextColumn();
        if (result?.CollectionPoints > 0) DrawMetricCard("ResultMilestone", "CP earned", $"+{result.CollectionPoints:N0} CP", PokemonYellow);
        else if (result?.Badges.Count > 0) DrawMetricCard("ResultMilestone", "Badges", result.Badges.Count.ToString(), PokemonYellow);
        else if (current.FrontierId is not null) DrawMetricCard("ResultMilestone", "Streak", trainer?.FrontierRun?.Streak.ToString() ?? "Saved", PokemonGreen);
        else DrawMetricCard("ResultMilestone", current.Kind == "wild" ? "Collection" : "Challenge", current.Status == "caught" ? result?.Capture?.NewSpecies == true ? "New species" : "Caught" : result?.FirstClear == true ? "First clear" : current.Status == "won" ? "Cleared" : "No rewards", CompanionMuted);
        ImGui.EndTable();
    }

    private void DrawBattleResultParty(BattleSnapshotDto current, BattleResultDto result, StorageInventory? roster)
    {
        ImGui.TextColored(CompanionMuted, current.FrontierId is not null ? "YOUR BATTLE TEAM" : "YOUR PARTY");
        var scale = CompanionScale;
        var layout = BattleResultPresentation.PartyLayout(ImGui.GetContentRegionAvail().X, scale, ImGui.GetTextLineHeight());
        ImGui.PushStyleVar(ImGuiStyleVar.CellPadding, new Vector2(4 * scale));
        if (!ImGui.BeginTable("BattleResultPartyCards", layout.Columns, ImGuiTableFlags.SizingStretchSame)) { ImGui.PopStyleVar(); return; }
        foreach (var entry in result.Party)
        {
            ImGui.TableNextColumn();
            var pokemon = roster?.Find(entry.PokemonId);
            var synchronized = resultTrainerBattle == current.Id;
            var vital = synchronized && current.FrontierId is null && current.LeagueId is null ? pokemon?.Vitals ?? entry.Vitals : entry.Vitals;
            var leveled = entry.LevelAfter > entry.LevelBefore;
            ImGui.PushID(entry.PokemonId);
            ImGui.PushStyleVar(ImGuiStyleVar.WindowPadding, new Vector2(8, 6) * scale);
            ImGui.PushStyleVar(ImGuiStyleVar.ItemSpacing, new Vector2(5, 3) * scale);
            ImGui.PushStyleColor(ImGuiCol.ChildBg, leveled ? new Vector4(0.13f, 0.17f, 0.23f, 1) : CompanionSurface);
            ImGui.BeginChild("ResultPokemon", new Vector2(0, layout.CardHeight), true, FixedBattlePanel);
            var origin = ImGui.GetCursorPos();
            DrawPokemonIcon(pokemon?.Appearance ?? entry.Species, entry.Shiny, new Vector2(40 * scale), pokemon?.Gender ?? entry.Gender, vital?.Hp == 0);
            var textOrigin = origin + new Vector2(48 * scale, 0);
            ImGui.SetCursorPos(textOrigin);
            var available = ImGui.GetContentRegionAvail().X;
            var level = BattleResultPresentation.Level(entry, current.FrontierId is not null);
            var levelWidth = ImGui.CalcTextSize(level).X;
            DrawClippedText((entry.Shiny ? "★ " : "") + (synchronized ? pokemon?.Nickname ?? entry.Name : entry.Name), Math.Max(1, available - levelWidth - 8 * scale), Vector4.One);
            ImGui.SameLine(0, 8 * scale); ImGui.TextColored(leveled ? CompanionAccent : CompanionMuted, level);
            ImGui.SetCursorPos(textOrigin + new Vector2(0, ImGui.GetTextLineHeight() + 4 * scale));
            DrawClippedText(current.FrontierId is null ? $"+{BattleResultPresentation.ExperienceGained(entry):N0} EXP earned" : entry.Rental ? "Rental Pokémon" : "Normal party unchanged", available, CompanionMuted);
            var meterWidth = Math.Max(1, ImGui.GetWindowContentRegionMax().X - origin.X);
            if (vital is not null)
            {
                DrawBattleResultMeter(origin + new Vector2(0, layout.HealthLabelY), origin.Y + layout.HealthBarY, meterWidth,
                    $"HP {vital.Hp:N0}/{vital.MaxHp:N0}{HealthStatus(vital)}", vital.Hp / (float)Math.Max(1, vital.MaxHp),
                    vital.Hp == 0 ? PokemonRed : CompanionMuted, HpBarRed, layout.BarHeight);
            }
            else
            {
                ImGui.SetCursorPos(origin + new Vector2(0, layout.HealthLabelY));
                DrawClippedText("HP unavailable", meterWidth, CompanionMuted);
            }
            if (current.FrontierId is null)
            {
                var (ratio, next) = BattleResultPresentation.Experience(entry);
                DrawBattleResultMeter(origin + new Vector2(0, layout.ExperienceLabelY), origin.Y + layout.ExperienceBarY,
                    meterWidth, $"EXP / {next}", ratio, CompanionAccent, ExpBarBlue, layout.BarHeight);
            }
            else
            {
                ImGui.SetCursorPos(origin + new Vector2(0, layout.ExperienceLabelY));
                DrawClippedText("EXP / Not earned in Frontier", meterWidth, CompanionMuted);
            }
            ImGui.EndChild(); ImGui.PopStyleColor(); ImGui.PopStyleVar(2); ImGui.PopID();
        }
        ImGui.EndTable(); ImGui.PopStyleVar();
        if (current.LeagueId is not null) ImGui.TextWrapped("EXP goes to your normal party. Your League team keeps its locked levels, moves and carried HP/PP until the run ends.");
        if (current.FrontierId is not null) ImGui.TextWrapped("Frontier battles use level 50. Your normal party’s levels and health are unchanged.");
    }

    private static void DrawBattleResultMeter(Vector2 labelPosition, float barY, float width, string label, float ratio, Vector4 textColor, Vector4 fillColor, float height)
    {
        ImGui.SetCursorPos(labelPosition);
        DrawClippedText(label, width, textColor);
        ImGui.SetCursorPos(new Vector2(labelPosition.X, barY));
        DrawProgressBar(ratio, new Vector2(width, height), "", fillColor);
    }

    private List<(EvolutionOptionDto First, int Count)> ReadyBattleResultEvolutions(HashSet<string> participants)
    {
        List<(EvolutionOptionDto First, int Count)> ready = [];
        foreach (var id in participants)
        {
            EvolutionOptionDto? first = null;
            var count = 0;
            foreach (var option in GetEvolutionOptions(id))
            {
                if (!option.Ready) continue;
                first ??= option;
                count++;
            }
            if (first is not null) ready.Add((first, count));
        }
        return ready;
    }

    private void DrawBattleResultMilestones(BattleSnapshotDto current, BattleResultDto result, StorageInventory? roster,
        List<(EvolutionOptionDto First, int Count)> evolutions, bool hasPendingMoves)
    {
        var synchronized = resultTrainerBattle == current.Id;
        if (result.Capture is { } capture)
        {
            ImGui.TextColored(capture.NewSpecies ? PokemonGreen : CompanionAccent, capture.NewSpecies ? "NEW POKÉDEX ENTRY" : "POKÉMON CAUGHT");
            DrawPokemonImage(capture.Species, capture.Shiny, new Vector2(58 * CompanionScale), capture.Gender);
            ImGui.TextWrapped($"{(capture.Shiny ? "★ " : "")}{capture.Name} / Lv. {capture.Level}");
            ImGui.TextWrapped(capture.InParty ? "Added to your party." : "Added to PC Storage.");
            ImGui.BeginDisabled(busy || !synchronized);
            if (DrawAccentButton("Pokémon summary", new Vector2(-1, 29 * CompanionScale), CompanionAccent))
                OpenPokemonSummary(capture.PokemonId);
            ImGui.EndDisabled(); ImGui.Spacing(); ImGui.Separator(); ImGui.Spacing();
        }
        foreach (var badge in result.Badges) { ImGui.TextColored(PokemonYellow, "BADGE EARNED"); ImGui.TextWrapped(badge); ImGui.Spacing(); }
        foreach (var medal in result.Medals) { ImGui.TextColored(PokemonYellow, "MEDAL EARNED"); ImGui.TextWrapped(medal.Replace('-', ' ').Replace(':', ' ')); ImGui.Spacing(); }
        if (result.CollectionPoints > 0)
        {
            ImGui.TextColored(PokemonYellow, $"+{result.CollectionPoints:N0} COLLECTION POINTS");
            if (DrawAccentButton("Collection goals", new Vector2(-1, 29 * CompanionScale), PokemonYellow)) mainSection = 7;
            ImGui.Spacing();
        }
        if (result.CaptureAvailable)
        {
            ImGui.TextColored(PokemonGreen, "CAPTURE OPPORTUNITY");
            var (encounter, message) = ResultCaptureOffer(current, result, synchronized);
            ImGui.TextWrapped(message);
            if (encounter is not null)
            {
                ImGui.BeginDisabled(busy);
                if (DrawAccentButton("Start capture battle", new Vector2(-1, 30 * CompanionScale), PokemonGreen))
                    Run(async () => { await InSession(ResumeWildBattle(encounter.Id, IsEventEncounter(encounter))); mainSection = 0; }, "Opening your capture opportunity...");
                ImGui.EndDisabled();
            }
            ImGui.Spacing();
        }
        if (!synchronized || roster is null)
        {
            ImGui.TextColored(CompanionMuted, "Updating your party...");
            return;
        }
        foreach (var (first, count) in evolutions)
        {
            var pokemon = roster.Find(first.PokemonId);
            if (pokemon is null) continue;
            ImGui.PushID($"ResultEvolution{first.PokemonId}");
            ImGui.TextColored(PokemonYellow, "EVOLUTION AVAILABLE");
            ImGui.TextWrapped(count == 1 ? $"{pokemon.Nickname} → {EvolutionLabel(first.TargetSpecies)}" : $"{pokemon.Nickname} / {count} routes");
            ImGui.BeginDisabled(CollectionLocked);
            if (DrawAccentButton($"Evolve {pokemon.Nickname}", new Vector2(-1, 29 * CompanionScale), PokemonYellow))
            { resultEvolutionPokemon = pokemon.Id; resultEvolutionTarget = first.TargetSpecies; requestResultEvolution = true; }
            ImGui.EndDisabled(); ImGui.Spacing(); ImGui.PopID();
        }
        foreach (var entry in result.Party.Where(entry => entry.LearnedMoves.Count > 0))
        {
            ImGui.TextColored(PokemonGreen, "MOVE LEARNED");
            ImGui.TextWrapped($"{entry.Name}: {string.Join(", ", entry.LearnedMoves)}");
            ImGui.Spacing();
        }
        if (evolutions.Count > 0 && CollectionEditRestriction is { } restriction) ImGui.TextWrapped(restriction);
        else if (evolutions.Count > 0) ImGui.TextWrapped("You can also evolve later from your Pokémon’s menu.");
        else if (!hasPendingMoves && resultMoveOutcome is null && result.Capture is null && !result.CaptureAvailable && result.Badges.Count == 0 && result.Medals.Count == 0)
            ImGui.TextWrapped(current.Status == "lost" ? "Your progress is saved. Rest your party before trying again." : "Party progress saved. Ready for your next challenge.");
    }

    private (EncounterDto? Encounter, string Message) ResultCaptureOffer(BattleSnapshotDto current, BattleResultDto result, bool synchronized)
    {
        var now = ServerNow;
        if (synchronized && trainer?.ActiveEncounter is { Status: "active" } encounter && encounter.BossBattleId == current.Id
            && DateTimeOffset.TryParse(encounter.ExpiresAt, out var expires))
            return expires <= now ? (null, "This capture opportunity has expired.")
                : (encounter, "The boss is defeated. Catch it in the follow-up wild battle.");
        if (result.CaptureExpiresAt <= now) return (null, "This capture opportunity has expired.");
        return (null, synchronized ? "This capture opportunity has closed." : "Checking your capture opportunity…");
    }

    private void DrawBattleResultFooter(BattleSnapshotDto current, OpponentDto? rematch, bool footerInline, bool partyActionsInline, string healLabel, float healWidth)
    {
        var (_, label) = BattleResultDestination(current);
        var scale = CompanionScale;
        ImGui.BeginDisabled(busy);
        var width = ImGui.GetContentRegionAvail().X;
        if (DrawAccentButton(label, new Vector2(Math.Min(width, 190 * scale), 31 * scale), CompanionAccent)) Run(ReturnFromBattle, "Returning from battle...");
        ImGui.EndDisabled();
        if (footerInline) ImGui.SameLine();
        if (rematch is not null)
        {
            var restriction = TrainerRematchRestriction(current);
            ImGui.BeginDisabled(restriction is not null);
            if (DrawAccentButton("Rematch", new Vector2(Math.Min(width, 110 * scale), 31 * scale), PokemonBlue))
                Run(() => RematchTrainer(current, rematch), $"Challenging {rematch.Name} again...");
            ImGui.EndDisabled();
            if (ImGui.IsItemHovered(ImGuiHoveredFlags.AllowWhenDisabled))
            {
                var lineup = current.Rules?.Challenge is null or "standard"
                    ? trainer?.PveProgress.CircuitLineups.GetValueOrDefault(rematch.Id) : null;
                ImGui.SetTooltip(restriction ?? (lineup is null ? "Fight this trainer again with the same Pokémon and challenge rules."
                    : $"Next lineup\n{string.Join(", ", lineup.TeamSpecies.Select(SpeciesDisplayCatalog.Name))}"));
            }
            if (partyActionsInline) ImGui.SameLine();
        }
        var available = trainer?.CenterRest?.Available ?? (trainer?.Party.Any(NeedsRest) == true);
        var centerRestriction = CenterRestriction();
        ImGui.BeginDisabled(resultTrainerBattle != current.Id || CollectionLocked || !available || centerRestriction.Length > 0);
        if (DrawAccentButton(healLabel, new Vector2(Math.Min(width, healWidth), 31 * scale), PokemonGreen)) Run(HealPartyAtCenter, "Healing your party at the Pokémon Center...");
        ImGui.EndDisabled();
        if (ImGui.IsItemHovered(ImGuiHoveredFlags.AllowWhenDisabled)) ImGui.SetTooltip(centerRestriction.Length > 0 ? centerRestriction : CenterCareDescription());
        DrawClippedText(current.FrontierId is not null ? "Frontier health is separate from your party." : current.LeagueId is not null && LeagueBusy ? "League HP, PP and status carry over." : "You can also visit the Pokémon Center from Party.", ImGui.GetContentRegionAvail().X, CompanionMuted);
    }

    private async Task ReturnFromBattle()
    {
        var current = battle;
        var section = current is null ? null : BattleResultDestination(current).Section;
        if (current is null || trainer is null || current.Status == "active" || current.Revision is null || resultTrainerBattle != current.Id
            || resultTrainerRevision != current.Revision || !RegionalLeaguePresentation.ResultReady(current, trainer.LeagueRun))
        {
            if (trainer is not null && current is { Status: not "active", LeagueId: null, FrontierId: null })
                refreshState.Trainer();
            else
                await InSession(RefreshTrainer());
        }
        if (current is not null && !RegionalLeaguePresentation.ResultReady(current, trainer?.LeagueRun))
        {
            refreshState.Trainer();
            SetStatus("Your League checkpoint is still updating. Try Return to League again in a moment.");
            return;
        }
        battle = null;
        eventBattleId = sanctuaryCaptureBattleId = string.Empty;
        if (section == 8) OpenFrontier();
        else if (section is int destination) mainSection = destination;
        if (current is { Kind: "wild", Status: not "active" })
        {
            if (trainer is { } player && player.ActiveEncounter?.Id == current.Id) player.ActiveEncounter = null;
            ResumeCompactAdventure();
        }
        SetStatus("Battle results closed.", quiet: true);
    }

    private void ReturnFromEscape(BattleSnapshotDto current)
    {
        var (section, _) = BattleResultDestination(current);
        ObserveBattleLogs();
        if (trainer is { } player && player.ActiveEncounter?.Id == current.Id) player.ActiveEncounter = null;
        battle = null;
        eventBattleId = sanctuaryCaptureBattleId = string.Empty;
        if (mainSection == 0 && section is int destination) mainSection = destination;
        ResumeCompactAdventure();
        SetStatus(string.IsNullOrWhiteSpace(current.Error) ? BattleResultPresentation.Outcome(current.Status) : current.Error);
    }

    private void CloseBattleResultMoveReview()
    {
        resultMoveId = resultForgetMove = string.Empty;
        resultMoveGeneration = null;
    }

    private void DrawBattleResultMoves(string battleId, StorageInventory? roster, PendingMoveDto[] pending)
    {
        if (!pending.Any(move => move.Id == resultMoveId)) CloseBattleResultMoveReview();
        if (resultMoveOutcome is { } outcome) DrawGoalText(outcome, PokemonGreen);
        foreach (var learning in pending)
        {
            var pokemon = roster?.Find(learning.PokemonId);
            if (pokemon is null) continue;
            ImGui.Spacing();
            DrawBattleResultMoveReview(battleId, learning, pokemon);
        }
    }

    private void DrawBattleResultMoveReview(string battleId, PendingMoveDto learning, PokemonDto pokemon)
    {
        var scale = CompanionScale;
        ImGui.PushID(learning.Id);
        ImGui.PushStyleVar(ImGuiStyleVar.CellPadding, new Vector2(10, 8) * scale);
        ImGui.PushStyleVar(ImGuiStyleVar.FramePadding, new Vector2(8, 4) * scale);
        ImGui.PushStyleColor(ImGuiCol.TableBorderStrong, resultMoveId == learning.Id ? CompanionAccent with { W = .65f } : ImGui.GetStyle().Colors[(int)ImGuiCol.Border]);
        if (ImGui.BeginTable("ResultMoveReview", 1, ImGuiTableFlags.SizingStretchSame | ImGuiTableFlags.BordersOuter))
        {
            ImGui.TableNextColumn();
            ImGui.TableSetBgColor(ImGuiTableBgTarget.RowBg0, ImGui.GetColorU32(CompanionSurface));
            var right = ImGui.GetCursorScreenPos().X + ImGui.GetContentRegionAvail().X;
            ImGui.TextColored(CompanionAccent, "NEW MOVE AVAILABLE");
            ImGui.TextWrapped($"{pokemon.Nickname} can learn {learning.Move}");
            if (resultMoveId != learning.Id)
            {
                var space = right - ImGui.GetItemRectMax().X - GoalButtonWidth("Review move");
                if (space >= ImGui.GetStyle().ItemSpacing.X) ImGui.SameLine(0, space);
                if (DrawAccentButton("Review move", Vector2.Zero, CompanionAccent))
                {
                    CloseBattleResultMoveReview();
                    resultMoveId = learning.Id;
                    ImGui.SetScrollHereY(0f);
                }
            }
            if (resultMoveId == learning.Id) DrawBattleResultMoveEditor(battleId, learning, pokemon);
            ImGui.EndTable();
        }
        ImGui.PopStyleColor();
        ImGui.PopStyleVar(2);
        ImGui.PopID();
    }

    private void DrawBattleResultMoveEditor(string battleId, PendingMoveDto learning, PokemonDto pokemon)
    {
        var scale = CompanionScale;
        var restriction = CollectionEditRestriction;
        var locked = busy || restriction is not null;
        var replacement = pokemon.Moves.Contains(resultForgetMove) ? resultForgetMove : null;

        ImGui.Separator();
        var split = ImGui.GetContentRegionAvail().X >= 520 * scale &&
            ImGui.BeginTable("ResultMoveDetails", 2, ImGuiTableFlags.SizingStretchSame);
        if (split) ImGui.TableNextColumn();
        ImGui.TextColored(CompanionMuted, $"Unlocked at Lv. {learning.Level}");
        DrawLearningMoveDetails(learning.Move);
        if (split) ImGui.TableNextColumn();
        else ImGui.Spacing();
        ImGui.TextUnformatted("Choose a move to replace");
        ImGui.BeginDisabled(locked);
        replacement = DrawBattleResultMoveChoices(pokemon, replacement);
        ImGui.EndDisabled();
        if (split) ImGui.EndTable();

        var feedback = restriction ?? (resultMoveGeneration == foregroundGeneration ? status : null);
        if (feedback is not null) DrawGoalText(feedback, restriction is not null || statusIsError ? PokemonRed : CompanionMuted);
        ImGui.Separator();
        var gap = ImGui.GetStyle().ItemSpacing.X;
        var actionsWidth = GoalButtonWidth("Skip this move") + GoalButtonWidth("Decide later") + GoalButtonWidth("Learn move") + 2 * gap;
        var right = ImGui.GetCursorScreenPos().X + ImGui.GetContentRegionAvail().X;
        if (replacement is not null)
        {
            ImGui.AlignTextToFramePadding();
            DrawGoalText($"{replacement} → {learning.Move}", CompanionAccent);
            var space = right - ImGui.GetItemRectMax().X - actionsWidth;
            if (space >= gap) ImGui.SameLine(0, space);
        }
        var extraWidth = ImGui.GetContentRegionAvail().X - actionsWidth;
        if (extraWidth > 0) ImGui.SetCursorPosX(ImGui.GetCursorPosX() + extraWidth);

        ImGui.BeginDisabled(locked);
        if (DrawAccentButton("Skip this move", Vector2.Zero, CompanionMuted))
            SubmitBattleResultMove(battleId, learning, pokemon.Nickname, null);
        ImGui.EndDisabled();
        SameLineIfFits("Decide later", right);
        ImGui.BeginDisabled(busy);
        if (DrawAccentButton("Decide later", Vector2.Zero, CompanionMuted)) CloseBattleResultMoveReview();
        ImGui.EndDisabled();
        SameLineIfFits("Learn move", right);
        ImGui.BeginDisabled(locked || replacement is null);
        if (DrawAccentButton("Learn move", Vector2.Zero, PokemonGreen) && replacement is not null)
            SubmitBattleResultMove(battleId, learning, pokemon.Nickname, replacement);
        ImGui.EndDisabled();
    }

    private string? DrawBattleResultMoveChoices(PokemonDto pokemon, string? replacement)
    {
        var scale = CompanionScale;
        var columns = pokemon.Moves.Count > 1 &&
            ImGui.GetContentRegionAvail().X >= 2 * Math.Max(118 * scale, pokemon.Moves.Max(move => ImGui.CalcTextSize(move).X) + 25 * scale) ? 2 : 1;
        ImGui.PushStyleVar(ImGuiStyleVar.CellPadding, new Vector2(3, 2) * scale);
        ImGui.PushStyleVar(ImGuiStyleVar.ButtonTextAlign, new Vector2(0, .5f));
        if (ImGui.BeginTable("ResultMoveChoices", columns, ImGuiTableFlags.SizingStretchSame))
        {
            var height = 2 * ImGui.GetTextLineHeight() + 8 * scale;
            foreach (var move in pokemon.Moves)
            {
                ImGui.TableNextColumn();
                var label = move;
                if (battleMoveHelp.TryGetValue(move, out var details))
                    label += $"\n{details.Type} / {(details.Power > 0 ? $"Power {details.Power}" : details.Category)}";
                if (DrawAccentButton(label, new Vector2(-1, height), replacement == move ? CompanionAccent : CompanionMuted))
                    resultForgetMove = replacement = move;
                DrawBattleMoveTooltip(move);
            }
            ImGui.EndTable();
        }
        ImGui.PopStyleVar(2);
        return replacement;
    }

    private void SubmitBattleResultMove(string battleId, PendingMoveDto learning, string pokemonName, string? replacement)
    {
        resultMoveGeneration = foregroundGeneration + 1;
        Run(async () =>
        {
            await ResolveMoveLearning(learning.Id, replacement);
            if (resultObservedBattle == battleId)
                resultMoveOutcome = replacement is null ? $"{pokemonName} kept its current moves." : $"{pokemonName} learned {learning.Move}.";
        }, replacement is null ? $"Skipping {learning.Move}..." : $"Teaching {learning.Move}...");
    }

    private void DrawBattleResultEvolutionPopup()
    {
        if (requestResultEvolution) { ImGui.OpenPopup("Evolve battle partner"); requestResultEvolution = false; }
        if (!BeginConfirmationModal("Evolve battle partner")) return;
        var pokemon = ObserveStorageOwner()?.Find(resultEvolutionPokemon);
        if (pokemon is null) { ImGui.CloseCurrentPopup(); EndConfirmationModal(); return; }
        var routes = GetEvolutionOptions(pokemon.Id).Where(option => option.Ready).ToArray();
        var route = routes.FirstOrDefault(option => option.TargetSpecies == resultEvolutionTarget) ?? routes.FirstOrDefault();
        ImGui.TextColored(PokemonYellow, $"Evolve {pokemon.Nickname}?");
        ImGui.TextWrapped("Evolution is optional. You can keep your partner as it is and decide later.");
        if (route is not null)
        {
            if (routes.Length > 1 && ImGui.BeginCombo("Evolution", EvolutionLabel(route.TargetSpecies)))
            {
                foreach (var option in routes) if (ImGui.Selectable(EvolutionLabel(option.TargetSpecies), option == route)) resultEvolutionTarget = option.TargetSpecies;
                ImGui.EndCombo();
            }
            if (ImGui.BeginTable("ResultEvolutionSprites", 2, ImGuiTableFlags.SizingStretchSame))
            {
                ImGui.TableNextColumn(); DrawPokemonImage(pokemon.Appearance, pokemon.Shiny, new Vector2(90 * CompanionScale), pokemon.Gender); ImGui.TextUnformatted(pokemon.DisplaySpecies);
                ImGui.TableNextColumn(); DrawPokemonImage(route.TargetAppearance.Length > 0 ? route.TargetAppearance : route.TargetSpecies, pokemon.Shiny, new Vector2(90 * CompanionScale), pokemon.Gender); ImGui.TextUnformatted(EvolutionLabel(route.TargetSpecies));
                ImGui.EndTable();
            }
            ImGui.TextWrapped(route.Requirement);
        }
        else ImGui.TextWrapped("This evolution is no longer available. Check its requirements in your Pokémon’s menu.");
        if (DrawConfirmationActions("Evolve", PokemonYellow, CollectionLocked || route is null, "Not now") && route is not null)
        { var target = route.TargetSpecies; ImGui.CloseCurrentPopup(); Run(() => EvolvePokemon(pokemon.Id, target), $"Evolving {pokemon.Nickname}..."); }
        EndConfirmationModal();
    }
}
