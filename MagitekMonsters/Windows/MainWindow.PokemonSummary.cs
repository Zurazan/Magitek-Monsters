using System;
using System.Linq;
using System.Numerics;
using System.Text;
using Dalamud.Bindings.ImGui;
using MagitekMonsters.Models;
using MagitekMonsters.Services;

namespace MagitekMonsters.Windows;

public sealed partial class MainWindow
{
    private enum PokemonSummaryPanel { None, Evolution, PendingMove, Moves, Relearn, Tutor, HeldItem, Training, Ball }

    private (string PokemonId, PokemonSummaryPanel Panel, PokemonTrainingTool Tool, string? ItemId)? pokemonSummaryRequest;
    private string? pokemonSummaryId;
    private PokemonSummaryPanel pokemonSummaryPanel;
    private (string Species, string Appearance)? summaryEvolution;
    private (string LearningId, string Move)? summaryReplacement;
    private long pokemonSummaryGeneration;
    private string? summaryNickname;
    private bool focusSummaryNickname;
    private bool resetSummaryScroll;

    private void OpenPokemonSummary(string pokemonId, PokemonSummaryPanel panel = PokemonSummaryPanel.None,
        PokemonTrainingTool tool = PokemonTrainingTool.BottleCap, string? itemId = null) =>
        pokemonSummaryRequest = (pokemonId, panel, tool, itemId);

    private void ResetPokemonSummary()
    {
        pokemonSummaryRequest = null;
        pokemonSummaryId = null;
        summaryNickname = null;
        focusSummaryNickname = false;
        summaryEvolution = null;
        summaryReplacement = null;
        ResetSummaryEditors();
        ShowSummaryPanel(PokemonSummaryPanel.None);
    }

    private void ShowSummaryPanel(PokemonSummaryPanel panel)
    {
        if (panel != pokemonSummaryPanel)
        {
            if (panel is PokemonSummaryPanel.Relearn or PokemonSummaryPanel.Tutor) ResetSummaryMoves();
            if (pokemonSummaryPanel == PokemonSummaryPanel.Ball) ResetSummaryBall();
            summaryReplacement = null;
        }
        pokemonSummaryPanel = panel;
        resetSummaryScroll = true;
    }

    private void DrawPokemonSummary()
    {
        const string title = "Pokémon summary";
        if (pokemonSummaryRequest is { } request)
        {
            ResetPokemonSummary();
            ImGui.OpenPopup(title);
            pokemonSummaryId = request.PokemonId;
            ShowSummaryPanel(request.Panel);
            if (request.Panel == PokemonSummaryPanel.HeldItem) summaryHeldItem = request.ItemId;
            if (request.Panel == PokemonSummaryPanel.Training) SelectTrainingTool(request.Tool, request.ItemId);
            if (request.Panel == PokemonSummaryPanel.Tutor) summaryMoveItem = request.ItemId;
            pokemonSummaryGeneration = foregroundGeneration;
        }
        if (!ImGui.IsPopupOpen(title)) return;

        var scale = CompanionScale;
        var work = ImGui.GetWindowViewport().WorkSize;
        ImGui.SetNextWindowSize(new Vector2(Math.Min(764 * scale, work.X * 0.94f), Math.Min(610 * scale, work.Y * 0.92f)), ImGuiCond.Appearing);
        var open = true;
        if (!BeginCenteredModal(title, ref open, ImGuiWindowFlags.NoSavedSettings)) return;
        var pokemon = ObserveStorageOwner()?.Find(pokemonSummaryId);
        if (pokemon is null) ImGui.CloseCurrentPopup();
        else
        {
            ImGui.PushID(pokemon.Id);
            DrawPokemonSummaryContent(pokemon, CollectionLocked || pokemon.TradeLockId is not null || pokemon.FusionHostId.Length > 0);
            ImGui.PopID();
        }
        ImGui.EndPopup();
    }

    private static readonly string[] SummaryTabs = ["Quick view", "Held item", "Training"];

    private void DrawPokemonSummaryContent(PokemonDto pokemon, bool locked)
    {
        var wide = ImGui.GetContentRegionAvail().X >= 550 * CompanionScale;
        DrawPokemonSummaryIdentity(pokemon, wide, locked || busy);
        DrawCollectionEditNotice();
        if (pokemon.TradeLockId is not null)
            ImGui.TextWrapped("Reserved for trading. Cancel or withdraw it from Trading to make changes.");
        if (pokemon.FusionHostId.Length > 0)
        {
            var host = storageInventory?.Find(pokemon.FusionHostId);
            ImGui.TextWrapped($"Fusion partner of {host?.Nickname ?? "another Pokémon"}. Unfuse the host to edit this Pokémon.");
        }
        var active = pokemonSummaryPanel switch { PokemonSummaryPanel.HeldItem => 1, PokemonSummaryPanel.Training => 2, _ => 0 };
        var tab = SummarySegments("SummaryTabs", SummaryTabs, active);
        if (tab >= 0)
            ShowSummaryPanel(tab switch { 1 => PokemonSummaryPanel.HeldItem, 2 => PokemonSummaryPanel.Training, _ => PokemonSummaryPanel.None });

        var footer = ImGui.GetFrameHeight() + ImGui.GetStyle().ItemSpacing.Y * 3 + 2;
        if (ImGui.BeginChild($"SummaryPage{pokemonSummaryPanel}", new Vector2(0, Math.Max(90 * CompanionScale, ImGui.GetContentRegionAvail().Y - footer))))
        {
            if (resetSummaryScroll) { ImGui.SetScrollY(0); resetSummaryScroll = false; }
            DrawSummaryPage(pokemon, locked || busy);
        }
        ImGui.EndChild();
        ImGui.Separator();
        var right = ImGui.GetCursorScreenPos().X + ImGui.GetContentRegionAvail().X;
        if (DrawAccentButton("Close", Vector2.Zero, CompanionMuted)) ImGui.CloseCurrentPopup();
        SameLineIfFits("Copy summary", right);
        ImGui.BeginDisabled(locked || busy);
        if (DrawAccentButton("Copy summary", Vector2.Zero, CompanionAccent)) QueueTeamExport([pokemon.Id]);
        ImGui.EndDisabled();
        var location = pokemon.PartySlot is int slot ? $"Party slot {slot}" : $"Box {pokemon.BoxNumber} / Slot {pokemon.BoxSlot}";
        var feedback = foregroundGeneration != pokemonSummaryGeneration && (statusIsError || busy);
        var left = ImGui.GetItemRectMax().X + ImGui.GetStyle().ItemSpacing.X;
        if (right - left > 40 * CompanionScale)
        {
            var text = feedback ? status : location;
            ImGui.SameLine(0, Math.Max(ImGui.GetStyle().ItemSpacing.X, right - ImGui.GetItemRectMax().X - ImGui.CalcTextSize(text).X));
            ImGui.SetCursorPosY(ImGui.GetCursorPosY() + ImGui.GetStyle().FramePadding.Y);
            DrawClippedText(text, ImGui.GetContentRegionAvail().X, feedback && statusIsError ? PokemonRed : CompanionMuted);
        }
    }

    private void DrawSummaryPage(PokemonDto pokemon, bool locked)
    {
        switch (pokemonSummaryPanel)
        {
            case PokemonSummaryPanel.None: DrawSummaryOverview(pokemon); break;
            case PokemonSummaryPanel.HeldItem: DrawHeldItemManagement(pokemon, locked); break;
            case PokemonSummaryPanel.Training: DrawPokemonSummaryTraining(pokemon, locked); break;
            case PokemonSummaryPanel.Ball:
                DrawSummaryBack("Change ball");
                DrawSummaryBall(pokemon, locked);
                break;
            case PokemonSummaryPanel.Evolution:
                DrawSummaryBack("Evolution & forms");
                ImGui.BeginDisabled(locked);
                DrawEvolutionCare(pokemon);
                DrawCompanionEvolutionRoutes(pokemon);
                DrawAlcremieDetails(pokemon);
                DrawRareEvolutionDetails(pokemon);
                DrawPokemonForms(pokemon);
                DrawPokemonFusion(pokemon);
                DrawMegaEvolutionGuide(pokemon);
                ImGui.EndDisabled();
                break;
            case PokemonSummaryPanel.PendingMove:
                if (trainer!.PendingMoves.FirstOrDefault(entry => entry.PokemonId == pokemon.Id) is { } pending)
                {
                    DrawSummaryBack("New move");
                    ImGui.BeginDisabled(locked);
                    DrawPokemonSummaryPendingMove(pokemon, pending);
                    ImGui.EndDisabled();
                }
                else ShowSummaryPanel(PokemonSummaryPanel.None);
                break;
            default: DrawSummaryMoveEditor(pokemon, locked); break;
        }
    }

    private void DrawSummaryBack(string heading)
    {
        if (DrawAccentButton("Back to Quick view", Vector2.Zero, CompanionMuted)) ShowSummaryPanel(PokemonSummaryPanel.None);
        ImGui.SameLine();
        ImGui.TextColored(CompanionAccent, heading);
    }

    private void DrawPokemonSummaryIdentity(PokemonDto pokemon, bool wide, bool locked)
    {
        var scale = CompanionScale;
        var art = Math.Min(80 * scale, ImGui.GetContentRegionAvail().X / 4);
        if (ImGui.BeginTable("PokemonSummaryIdentity", wide ? 3 : 2, ImGuiTableFlags.SizingStretchProp))
        {
            ImGui.TableSetupColumn("Portrait", ImGuiTableColumnFlags.WidthFixed, art);
            ImGui.TableSetupColumn("Identity", ImGuiTableColumnFlags.WidthStretch, 1.3f);
            if (wide) ImGui.TableSetupColumn("Health", ImGuiTableColumnFlags.WidthStretch, 1f);
            ImGui.TableNextColumn();
            DrawPokemonImage(pokemon.Appearance, pokemon.Shiny, new Vector2(art), pokemon.Gender);
            ImGui.TableNextColumn();
            DrawPokemonSummaryName(pokemon, locked);
            ImGui.TextUnformatted($"Lv. {pokemon.Level}");
            if (pokemon.Types.Count > 0)
            {
                if (ImGui.GetContentRegionAvail().X > 196 * scale) ImGui.SameLine();
                DrawTypeBadges(pokemon.Types);
            }
            var nicknamed = pokemon.Nickname.Length > 0 && pokemon.Nickname != pokemon.DisplaySpecies;
            if (pokemonSummaryPanel == PokemonSummaryPanel.None)
            {
                var ball = BattleBallCue.Ball(pokemon.Pokeball);
                DrawItemImage(ball, new Vector2(18 * scale));
                ImGui.SameLine();
                if (DrawAccentSmallButton("Change ball", CompanionAccent)) ShowSummaryPanel(PokemonSummaryPanel.Ball);
                ImGui.SameLine();
                var name = TradingItemName(ball);
                DrawClippedText(nicknamed ? $"{name} / {pokemon.DisplaySpecies}" : name, ImGui.GetContentRegionAvail().X, CompanionMuted);
            }
            else
            {
                var detail = nicknamed ? pokemon.DisplaySpecies : TrainingPreview.Nature(pokemon);
                DrawClippedText($"{detail} / {pokemon.Ability} / {pokemon.TeraType} Tera", ImGui.GetContentRegionAvail().X, CompanionMuted);
            }
            if (wide) { ImGui.TableNextColumn(); DrawSummaryVitals(pokemon); }
            ImGui.EndTable();
        }
        if (!wide) DrawSummaryVitals(pokemon);
    }

    private void DrawSummaryVitals(PokemonDto pokemon)
    {
        if (CompanionVital(pokemon) is { } vital)
            DrawPokemonSummaryMeter("HP", $"{vital.Hp} / {vital.MaxHp}{HealthStatus(vital)}",
                vital.Hp / (float)Math.Max(1, vital.MaxHp), HpBarRed);
        var (progress, label) = ExperienceProgress(pokemon);
        DrawPokemonSummaryMeter("EXP", label, progress, ExpBarBlue);
    }

    private void DrawPokemonSummaryName(PokemonDto pokemon, bool locked)
    {
        var name = pokemon.Nickname.Length > 0 ? pokemon.Nickname : pokemon.DisplaySpecies;
        var available = ImGui.GetContentRegionAvail().X;
        var right = ImGui.GetCursorScreenPos().X + available;
        if (summaryNickname is null)
        {
            ImGui.AlignTextToFramePadding();
            DrawGenderedPokemonText(name, pokemon.Gender, CompanionAccent);
            var edit = !locked && ImGui.IsItemClicked();
            if (!locked && ImGui.IsItemHovered()) ImGui.SetMouseCursor(ImGuiMouseCursor.Hand);
            ImGui.BeginDisabled(locked);
            SameLineIfFits("Edit", right);
            edit |= DrawAccentButton("Edit##Nickname", Vector2.Zero, CompanionMuted);
            if (ImGui.IsItemHovered()) ImGui.SetTooltip("Edit nickname");
            var star = SummaryGlyph(pokemon.Favorite ? '★' : '☆', pokemon.Favorite ? "Unstar" : "Star");
            SameLineIfFits(star, right);
            if (DrawAccentButton($"{star}##SummaryFavourite", Vector2.Zero, pokemon.Favorite ? PokemonYellow : CompanionMuted))
                TogglePokemonFavourite(pokemon);
            if (ImGui.IsItemHovered(ImGuiHoveredFlags.AllowWhenDisabled))
                ImGui.SetTooltip(pokemon.Favorite ? "Unmark favourite" : "Mark favourite");
            ImGui.EndDisabled();
            if (edit)
            {
                summaryNickname = name;
                focusSummaryNickname = true;
            }
            return;
        }

        var draft = summaryNickname;
        var mark = PokemonGenderMark(pokemon.Gender);
        var iconSize = ImGui.GetTextLineHeight();
        var spacing = ImGui.GetStyle().ItemSpacing.X;
        var genderSpace = mark is null ? 0 : iconSize + spacing;
        ImGui.BeginDisabled(locked);
        if (focusSummaryNickname && !locked)
        {
            ImGui.SetKeyboardFocusHere();
            focusSummaryNickname = false;
        }
        ImGui.SetNextItemWidth(Math.Clamp(available - genderSpace, 1, 170 * CompanionScale));
        var submitted = ImGui.InputTextWithHint("##PokemonNickname", "Nickname", ref draft, 49,
            ImGuiInputTextFlags.EnterReturnsTrue | ImGuiInputTextFlags.AutoSelectAll);
        summaryNickname = draft;
        ImGui.EndDisabled();
        if (mark is { } gender)
        {
            ImGui.SameLine();
            var position = ImGui.GetCursorScreenPos();
            var frameHeight = ImGui.GetFrameHeight();
            ImGui.Dummy(new Vector2(iconSize, frameHeight));
            DrawPokemonGenderMark(gender, position + new Vector2(0, (frameHeight - iconSize) / 2), iconSize);
        }

        var trimmed = draft.Trim();
        var valid = trimmed.EnumerateRunes().Count() is >= 1 and <= 12 && trimmed.IndexOfAny(['[', ']', '|']) < 0;
        var canSave = !locked && valid && trimmed != name;
        SameLineIfFits("Save", right);
        ImGui.BeginDisabled(!canSave);
        var save = DrawAccentButton("Save##Nickname", Vector2.Zero, PokemonGreen);
        ImGui.EndDisabled();
        SameLineIfFits("Cancel", right);
        if (DrawAccentButton("Cancel##Nickname", Vector2.Zero, CompanionMuted)) summaryNickname = null;
        else if ((save || submitted) && canSave)
        {
            Run(async () =>
            {
                await UpdateCollection(plugin.Api.EditPokemon(pokemon.Id, trimmed), "Nickname updated.");
                if (pokemonSummaryId == pokemon.Id && summaryNickname == draft) summaryNickname = null;
            }, "Saving nickname...");
        }

        if (!valid) ImGui.TextWrapped("Use 1-12 visible characters without brackets or pipes.");
    }

    private void DrawSummaryOverview(PokemonDto pokemon)
    {
        var build = GetPokemonBuild(pokemon);
        var width = ImGui.GetContentRegionAvail().X;
        var columns = width >= 600 * CompanionScale ? 4 : 2;
        if (ImGui.BeginTable("QuickFields", columns, ImGuiTableFlags.SizingStretchSame))
        {
            ImGui.TableNextColumn();
            var held = EquippedItem(pokemon);
            if (SummaryTile("Held item", held?.Name ?? (pokemon.HeldItem.Length == 0 ? "None" : pokemon.HeldItem),
                item: pokemon.HeldItem, tooltip: held?.Description))
                ShowSummaryPanel(PokemonSummaryPanel.HeldItem);
            ImGui.TableNextColumn();
            if (SummaryTile("Nature", TrainingPreview.Nature(pokemon) + (pokemon.MintNature.Length > 0 ? " (mint)" : ""),
                tooltip: NatureHint(TrainingPreview.Nature(pokemon))))
                SelectTrainingTool(PokemonTrainingTool.Nature);
            ImGui.TableNextColumn();
            if (SummaryTile("Ability", pokemon.Ability, tooltip: build?.AbilityDescription)) SelectTrainingTool(PokemonTrainingTool.Ability);
            ImGui.TableNextColumn();
            if (SummaryTile("Tera type", pokemon.TeraType, type: pokemon.TeraType, tera: true)) SelectTrainingTool(PokemonTrainingTool.Tera);
            ImGui.EndTable();
        }
        SummaryColumns("QuickColumns", () =>
        {
            ImGui.TextColored(CompanionAccent, $"STATS    /    {pokemon.Evs.Values.Sum()} of 510 EVs");
            DrawSummaryStats(pokemon, build, false);
            var tool = SummarySegments("TrainStats", StatShortcuts, -1);
            if (tool >= 0) SelectTrainingTool(tool switch { 0 => PokemonTrainingTool.BottleCap, 1 => PokemonTrainingTool.Evs, _ => PokemonTrainingTool.RareCandy });
            DrawPokemonSummaryEvolutionButton(pokemon);
        }, _ =>
        {
            ImGui.TextColored(CompanionAccent, $"KNOWN MOVES    /    {pokemon.Moves.Count} of 4");
            DrawSummaryMoveSlots(pokemon, build);
            var review = SummarySegments("TeachMoves", MoveShortcuts, -1);
            if (review >= 0) ShowSummaryPanel(review == 0 ? PokemonSummaryPanel.Relearn : PokemonSummaryPanel.Tutor);
            DrawSummaryMoveReviewButton(pokemon);
        }, 1f);
    }

    private static readonly string[] StatShortcuts = ["Train IVs", "Train EVs", "Level up"];
    private static readonly string[] MoveShortcuts = ["Relearn", "TMs & Tutor"];

    private void DrawSummaryMoveReviewButton(PokemonDto pokemon)
    {
        if (trainer!.PendingMoves.FirstOrDefault(entry => entry.PokemonId == pokemon.Id) is { } pending
            && DrawAccentButton($"Review {pending.Move}", new Vector2(-1, 0), PokemonYellow))
            ShowSummaryPanel(PokemonSummaryPanel.PendingMove);
    }

    private static void DrawPokemonSummaryMeter(string label, string value, float progress, Vector4 color)
    {
        var right = ImGui.GetCursorScreenPos().X + ImGui.GetContentRegionAvail().X;
        ImGui.TextUnformatted(label);
        var valueWidth = ImGui.CalcTextSize(value).X;
        var gap = right - ImGui.GetItemRectMax().X - valueWidth;
        if (gap >= ImGui.GetStyle().ItemSpacing.X) ImGui.SameLine(0, gap);
        ImGui.PushStyleColor(ImGuiCol.Text, CompanionMuted);
        ImGui.TextWrapped(value);
        ImGui.PopStyleColor();
        DrawProgressBar(progress, new Vector2(-1, 5 * CompanionScale), "", color);
    }

    private void DrawPokemonSummaryPendingMove(PokemonDto pokemon, PendingMoveDto pending)
    {
        DrawLearningMoveDetails(pending.Move);
        ImGui.TextWrapped($"Unlocked at level {pending.Level}. Choose a move to replace.");
        var replacement = summaryReplacement is { } selected && selected.LearningId == pending.Id && pokemon.Moves.Contains(selected.Move)
            ? selected.Move : null;
        if (ImGui.BeginTable("ReplaceMove", 2, ImGuiTableFlags.SizingStretchSame))
        {
            foreach (var move in pokemon.Moves)
            {
                ImGui.TableNextColumn();
                if (DrawCompanionSegment(move, replacement == move, -1))
                    summaryReplacement = (pending.Id, replacement = move);
                DrawBattleMoveTooltip(move);
            }
            ImGui.EndTable();
        }
        ImGui.BeginDisabled(replacement is null);
        if (DrawAccentButton($"Learn {pending.Move}", Vector2.Zero, PokemonGreen))
            Run(() => ResolveMoveLearning(pending.Id, replacement), $"Teaching {pending.Move}...");
        ImGui.EndDisabled();
        SameLineIfFits("Keep current moves", ImGui.GetCursorScreenPos().X + ImGui.GetContentRegionAvail().X);
        if (DrawAccentButton("Keep current moves", Vector2.Zero, CompanionMuted))
            Run(() => ResolveMoveLearning(pending.Id, null), $"Skipping {pending.Move}...");
    }

    private void DrawPokemonSummaryEvolutionButton(PokemonDto pokemon)
    {
        var ready = GetEvolutionOptions(pokemon.Id).Count(option => option.Ready);
        var label = pokemon.HeldItem == "everstone" ? "Everstone held" : ready > 0 ? $"{ready} ready" : "";
        if (DrawAccentButton("Evolution & forms" + (label.Length == 0 ? "" : $" / {label}"), new Vector2(-1, 0),
                ready > 0 ? PokemonYellow : CompanionAccent))
            ShowSummaryPanel(PokemonSummaryPanel.Evolution);
    }

    private void DrawCompanionEvolutionRoutes(PokemonDto pokemon)
    {
        if (pokemon.HeldItem.Equals("everstone", StringComparison.OrdinalIgnoreCase))
        {
            ImGui.TextWrapped("Evolution is blocked by Everstone. Remove it from Held item when you want this Pokémon to evolve.");
            return;
        }
        var options = GetEvolutionOptions(pokemon.Id);
        if (options.Length == 0)
        {
            ImGui.TextWrapped("No further evolution routes are available for this Pokémon.");
            return;
        }
        if (options.Any(entry => entry.ReadyWithoutEnvironment.HasValue)) ImGui.TextWrapped(evolutionEnvironmentLabel);
        var stored = summaryEvolution is { } route ? options.FirstOrDefault(option => route == (option.TargetSpecies, option.TargetAppearance)) : null;
        var selected = stored ?? options.FirstOrDefault(option => option.Ready) ?? options[0];
        if (options.Length == 2)
        {
            var scale = CompanionScale;
            var width = ImGui.GetContentRegionAvail().X;
            if (ImGui.BeginTable("EvolutionRoutes", width >= 340 * scale ? 2 : 1, ImGuiTableFlags.SizingStretchSame))
            {
                for (var index = 0; index < options.Length; index++)
                {
                    ImGui.TableNextColumn();
                    var option = options[index];
                    var name = EvolutionLabel(option.TargetSpecies);
                    var label = $"{name}\n{option.Requirement}";
                    if (ImGui.CalcTextSize(label).X + 2 * ImGui.GetStyle().FramePadding.X > ImGui.GetContentRegionAvail().X)
                        label = $"{name}\n{(option.Ready ? "Ready" : "View requirements")}";
                    var color = option == selected ? CompanionAccent : option.Ready ? PokemonGreen : CompanionMuted;
                    if (DrawAccentButton($"{label}##EvolutionRoute{index}", new Vector2(-1, ImGui.GetTextLineHeight() * 2 + 10 * scale), color))
                        SelectRoute(option);
                    if (ImGui.IsItemHovered()) ImGui.SetTooltip($"{name}\n{option.Requirement}");
                }
                ImGui.EndTable();
            }
        }
        else if (options.Length > 2)
        {
            ImGui.SetNextItemWidth(-1);
            if (ImGui.BeginCombo("##EvolutionTarget", EvolutionLabel(selected.TargetSpecies)))
            {
                for (var index = 0; index < options.Length; index++)
                {
                    var option = options[index];
                    if (ImGui.Selectable($"{EvolutionLabel(option.TargetSpecies)} / {(option.Ready ? "Ready" : "Requirements")}##{index}", option == selected))
                        SelectRoute(option);
                }
                ImGui.EndCombo();
            }
        }
        else ImGui.TextColored(CompanionAccent, EvolutionLabel(selected.TargetSpecies));
        var appearance = selected.TargetAppearance.Length > 0 ? selected.TargetAppearance : selected.TargetSpecies;
        DrawPokemonImage(appearance, pokemon.Shiny, new Vector2(42 * CompanionScale), pokemon.Gender);
        ImGui.SameLine();
        ImGui.BeginGroup();
        if (SpeciesDisplayCatalog.Get(appearance)?.Types is { Length: > 0 } types)
            DrawTypeBadges(types);
        ImGui.TextWrapped(selected.Requirement);
        if (selected.TargetAppearance.StartsWith("Alcremie-", StringComparison.Ordinal))
            ImGui.TextWrapped("This consumes the held Sweet. The cream and decoration are permanent.");
        ImGui.EndGroup();
        var target = selected.TargetSpecies;
        ImGui.BeginDisabled(!selected.Ready);
        if (DrawAccentButton("Confirm evolution", Vector2.Zero, PokemonGreen))
            Run(() => EvolvePokemon(pokemon.Id, target), $"Evolving {pokemon.Nickname}...");
        ImGui.EndDisabled();

        void SelectRoute(EvolutionOptionDto option)
        {
            selected = option;
            summaryEvolution = (option.TargetSpecies, option.TargetAppearance);
        }
    }
}
