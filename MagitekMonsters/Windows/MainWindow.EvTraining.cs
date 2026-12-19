using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Text.Json;
using System.Threading.Tasks;
using Dalamud.Bindings.ImGui;
using MagitekMonsters.Models;
using MagitekMonsters.Services;

namespace MagitekMonsters.Windows;

public sealed partial class MainWindow
{
    private sealed class EvTrainingDraft(string owner, PokemonDto pokemon)
    {
        public string Owner = owner;
        public string PokemonId = pokemon.Id;
        public Dictionary<string, int> Target = BuildStats.ToDictionary(stat => stat.Id, stat => pokemon.Evs.GetValueOrDefault(stat.Id));
        public bool UseResetItem;
        public int Preset;
        public EvTrainingPlanDto? Plan;
        public string Stamp = string.Empty;
    }
    private sealed record EvTrainingConfirmation(string Owner, string PokemonId, Dictionary<string, int> Target,
        bool UseResetItem, EvTrainingPlanDto Plan, string Stamp, string RequestId);
    private EvTrainingDraft? evTrainingDraft;
    private bool manualEvTraining;
    private PokemonDto? evStampPokemon;
    private List<InventoryEntryDto>? evStampInventory;
    private List<ShopItemDto>? evStampTrainingItems;
    private string evStamp = string.Empty;
    private static readonly string[] EvPresets = ["Current", "Physical", "Special", "Bulky"];
    private void ResetEvTrainingPlanner()
    {
        evTrainingDraft = null;
        evStampPokemon = null;
        evStampInventory = null;
        evStampTrainingItems = null;
        evStamp = string.Empty;
        manualEvTraining = false;
    }

    private EvTrainingDraft PrepareEvTraining(PokemonDto pokemon)
    {
        if (evTrainingDraft?.Owner != trainer!.User.Id || evTrainingDraft.PokemonId != pokemon.Id)
            evTrainingDraft = new(trainer.User.Id, pokemon);
        return evTrainingDraft;
    }

    private string EvTrainingStamp(PokemonDto pokemon)
    {
        var inventory = trainer!.Inventory;
        if (ReferenceEquals(evStampPokemon, pokemon) && ReferenceEquals(evStampInventory, inventory)
            && ReferenceEquals(evStampTrainingItems, trainingItems)) return evStamp;
        var trainingIds = trainingItems.Where(item => item.TrainingEffect?.Kind is "ev" or "ev-reset")
            .Select(item => item.Id).ToHashSet(StringComparer.Ordinal);
        var trainingInventory = new List<InventoryEntryDto>();
        foreach (var item in inventory)
            if (item.Quantity > 0 && trainingIds.Contains(item.ItemId)) trainingInventory.Add(item);
        evStamp = JsonSerializer.Serialize(new
        {
            Pokemon = pokemon,
            Inventory = trainingInventory.OrderBy(item => item.ItemId, StringComparer.Ordinal)
        });
        evStampPokemon = pokemon;
        evStampInventory = inventory;
        evStampTrainingItems = trainingItems;
        return evStamp;
    }

    private void DrawEvTraining(PokemonDto pokemon)
    {
        if (manualEvTraining)
        {
            if (DrawAccentButton("Back to EV planner", Vector2.Zero, CompanionAccent)) manualEvTraining = false;
            DrawEvTrainingManual(pokemon);
            return;
        }
        var draft = PrepareEvTraining(pokemon);
        if (draft.Plan is not null && draft.Stamp != EvTrainingStamp(pokemon)) draft.Plan = null;
        SummaryColumns("EvPlanColumns", () =>
        {
            var preset = SummarySegments("EvPreset", EvPresets, draft.Preset);
            if (preset >= 0)
            {
                int[] values = preset switch
                {
                    1 => [4, 252, 0, 0, 0, 252],
                    2 => [4, 0, 0, 252, 0, 252],
                    3 => [252, 252, 0, 0, 0, 4],
                    _ => BuildStats.Select(stat => pokemon.Evs.GetValueOrDefault(stat.Id)).ToArray()
                };
                for (var i = 0; i < BuildStats.Length; i++) draft.Target[BuildStats[i].Id] = values[i];
                draft.Preset = preset;
                draft.Plan = null;
            }
            DrawEvTrainingTargets(pokemon, draft);
            if (DrawAccentButton("Manual training & reset", new Vector2(-1, 0), CompanionMuted)) manualEvTraining = true;
        }, bottom =>
        {
            var total = draft.Target.Values.Sum();
            DrawPokemonSummaryMeter("EV TOTAL", $"{total} / 510", Math.Min(1, total / 510f), total > 510 ? PokemonRed : PokemonBlue);
            if (total > 510) ImGui.TextColored(PokemonRed, $"Remove {total - 510} EVs.");
            else ImGui.TextDisabled($"{510 - total} available / 252 per stat");
            if (ImGui.Checkbox("Use Fresh-Start Mochi", ref draft.UseResetItem)) draft.Plan = null;
            if (ImGui.IsItemHovered()) ImGui.SetTooltip("Use one Mochi and rebuild the entire target spread.");
            ImGui.Separator();
            DrawEvTrainingItems(draft.Plan);
            var row = bottom - ImGui.GetFrameHeight() - ImGui.GetStyle().ItemSpacing.Y - 33 * CompanionScale;
            if (row > ImGui.GetCursorPosY()) ImGui.SetCursorPosY(row);
            if (DrawAccentButton("Reset edits", new Vector2(-1, 0), CompanionMuted))
            {
                evTrainingDraft = null;
                return;
            }
            if (draft.Plan is not { CanApply: true } plan)
            {
                if (SummaryApply("Preview item cost", !busy && total <= 510))
                    Run(() => PreviewEvTraining(pokemon), "Checking EV training...");
                return;
            }
            var count = plan.Items.Sum(item => item.Quantity);
            if (SummaryApply($"Apply EVs ({count} {(count == 1 ? "item" : "items")})", !busy && total <= 510 && draft.Stamp == EvTrainingStamp(pokemon)))
            {
                var command = new EvTrainingConfirmation(draft.Owner, pokemon.Id, new(draft.Target), draft.UseResetItem,
                    plan, draft.Stamp, Guid.NewGuid().ToString());
                Run(() => ApplyEvTraining(command), "Applying EV training...");
            }
        });
    }

    private static void DrawEvTrainingTargets(PokemonDto pokemon, EvTrainingDraft draft)
    {
        var scale = CompanionScale;
        var width = ImGui.GetContentRegionAvail().X;
        if (!ImGui.BeginTable("EvPlanTargets", 4, ImGuiTableFlags.RowBg | ImGuiTableFlags.SizingStretchProp)) return;
        ImGui.TableSetupColumn("Stat", ImGuiTableColumnFlags.WidthStretch, 1);
        ImGui.TableSetupColumn("Value", ImGuiTableColumnFlags.WidthStretch, 1.25f);
        ImGui.TableSetupColumn("EVs", ImGuiTableColumnFlags.WidthFixed, 32 * scale);
        ImGui.TableSetupColumn("Target", ImGuiTableColumnFlags.WidthFixed, Math.Min(138 * scale, width * .44f));
        ImGui.TableHeadersRow();
        foreach (var stat in BuildStats)
        {
            ImGui.PushID(stat.Id);
            var value = draft.Target[stat.Id];
            var before = draft.Plan?.CurrentStats.GetValueOrDefault(stat.Id) ?? TrainingPreview.Stat(pokemon, stat.Id);
            var after = draft.Plan?.TargetStats.GetValueOrDefault(stat.Id) ?? TrainingPreview.Stat(pokemon, stat.Id, ev: value);
            ImGui.TableNextRow(ImGuiTableRowFlags.None, 37 * scale);
            ImGui.TableNextColumn(); ImGui.AlignTextToFramePadding(); ImGui.TextUnformatted(stat.Label);
            ImGui.TableNextColumn(); ImGui.AlignTextToFramePadding(); DrawStatDelta(before, after);
            ImGui.TableNextColumn(); ImGui.AlignTextToFramePadding(); ImGui.TextUnformatted(pokemon.Evs.GetValueOrDefault(stat.Id).ToString());
            ImGui.TableNextColumn();
            var gap = 3 * scale;
            var input = Math.Max(1, ImGui.GetContentRegionAvail().X - 68 * scale - 2 * gap);
            var zero = ImGui.Button("0", new Vector2(26 * scale, 0));
            ImGui.SameLine(0, gap);
            ImGui.SetNextItemWidth(input);
            var changed = ImGui.InputInt("##Target", ref value, 0, 0);
            ImGui.SameLine(0, gap);
            var max = ImGui.Button("Max", new Vector2(42 * scale, 0));
            if (zero || changed || max)
            {
                draft.Target[stat.Id] = zero ? 0 : max ? 252 : Math.Clamp(value, 0, 252);
                draft.Preset = -1;
                draft.Plan = null;
            }
            ImGui.PopID();
        }
        ImGui.EndTable();
    }

    private int evStatIndex;
    private int evTrainingQuantity = 1;
    private static readonly string[] EvStatLabels = ["HP", "Attack", "Defense", "Sp. Atk", "Sp. Def", "Speed"];
    private string? manualEvItem;

    private void DrawEvTrainingManual(PokemonDto pokemon)
    {
        var total = pokemon.Evs.Values.Sum();
        ShopItemDto? selected = null;
        SummaryColumns("ManualEvs", () =>
        {
            var index = SummarySegments("Stat", EvStatLabels, evStatIndex);
            if (index >= 0)
            {
                evStatIndex = index;
                manualEvItem = null;
                evTrainingQuantity = 1;
            }
            var stat = BuildStats[evStatIndex];
            ImGui.TextColored(CompanionAccent, $"{stat.Label} EVs   {pokemon.Evs.GetValueOrDefault(stat.Id)} / 252     Total   {total} / 510");
            var any = false;
            foreach (var item in trainingItems)
            {
                if (item.TrainingEffect is not { } effect) continue;
                var reset = effect.Kind == "ev-reset";
                if (!reset && (effect.Kind != "ev" || effect.Stat != stat.Id)) continue;
                var owned = InventoryCount(item.Id);
                if (owned == 0) continue;
                any = true;
                var detail = reset ? "Reset all six stats" : effect.Amount < 0 ? "-10 EVs / Friendship" : $"+{effect.Amount} EVs";
                if (SummaryTile(item.Name, detail, item.Id, trailing: $"×{owned}", selected: item.Id == manualEvItem))
                {
                    manualEvItem = item.Id;
                    evTrainingQuantity = 1;
                }
                if (manualEvItem == item.Id) selected = item;
            }
            if (!any) ImGui.TextWrapped("Buy vitamins, feathers or EV-reset berries in the Poké Mart.");
        }, bottom =>
        {
            if (selected is not { TrainingEffect: { } effect } item)
            {
                ImGui.TextWrapped("Select an item to preview its effect.");
                return;
            }
            var name = pokemon.Nickname.Length > 0 ? pokemon.Nickname : pokemon.DisplaySpecies;
            if (effect.Kind == "ev-reset")
            {
                ImGui.TextColored(PokemonOrange, "RESET ALL EVs");
                ImGui.TextWrapped($"Remove all {total} EVs from {name}? This uses 1 Fresh-Start Mochi.");
                if (SummaryApply("Confirm reset", total > 0, true, bottom)) Apply(1);
                return;
            }

            var stat = BuildStats[evStatIndex];
            var current = pokemon.Evs.GetValueOrDefault(stat.Id);
            var amount = effect.Amount;
            var friendship = pokemon.EvolutionProgress?.Friendship ?? 50;
            var maximum = 0;
            var owned = Math.Min(99, InventoryCount(item.Id));
            var points = current;
            var bond = friendship;
            while (maximum < owned && (amount > 0 ? points < 252 && total + points - current < 510 : points > 0 || bond < 255))
            {
                points = Math.Max(0, points + amount);
                if (amount < 0)
                {
                    var gain = bond < 100 ? 10 : bond < 200 ? 5 : 1;
                    if (pokemon.Pokeball == "luxuryball") gain *= 2;
                    if (pokemon.HeldItem == "soothebell") gain = gain * 3 / 2;
                    bond = Math.Min(255, bond + gain);
                }
                maximum++;
            }
            ImGui.TextColored(CompanionAccent, item.Name);
            if (maximum == 0) { ImGui.TextWrapped("This item would have no effect."); return; }
            ImGui.TextUnformatted($"Quantity / {maximum} max");
            ImGui.SetNextItemWidth(-1);
            ImGui.InputInt("##Quantity", ref evTrainingQuantity);
            evTrainingQuantity = Math.Clamp(evTrainingQuantity, 1, maximum);
            var target = Math.Clamp(current + amount * evTrainingQuantity, 0, Math.Min(252, current + 510 - total));
            ImGui.TextUnformatted($"{stat.Label} EVs");
            DrawStatDelta(current, target);
            ImGui.TextUnformatted($"Stat at Lv. {pokemon.Level}");
            DrawStatDelta(TrainingPreview.Stat(pokemon, stat.Id), TrainingPreview.Stat(pokemon, stat.Id, ev: target));
            if (SummaryApply($"Use {evTrainingQuantity} × {item.Name}", true, amount < 0, bottom)) Apply(evTrainingQuantity);

            void Apply(int quantity)
            {
                Run(async () =>
                {
                    await UseTrainingItem(pokemon.Id, item.Id, null, quantity);
                    if (evTrainingDraft?.PokemonId == pokemon.Id) evTrainingDraft = null;
                }, "Applying EV training...");
            }
        });
    }

    private static void DrawEvTrainingItems(EvTrainingPlanDto? plan)
    {
        ImGui.TextColored(CompanionAccent, "ITEMS FROM YOUR BAG");
        if (plan is null) { ImGui.TextWrapped("Preview the plan to check item costs and shortages. No items are used by the preview."); return; }
        if (plan.Items.Count == 0) { ImGui.TextWrapped("This Pokémon already has this spread. No items needed."); return; }
        if (ImGui.BeginTable("EvPlanItems", 3, ImGuiTableFlags.RowBg | ImGuiTableFlags.SizingStretchProp))
        {
            ImGui.TableSetupColumn("Item", ImGuiTableColumnFlags.WidthStretch, 3);
            ImGui.TableSetupColumn("Use", ImGuiTableColumnFlags.WidthStretch, 1);
            ImGui.TableSetupColumn("Owned", ImGuiTableColumnFlags.WidthStretch, 1);
            ImGui.TableHeadersRow();
            foreach (var item in plan.Items)
            {
                ImGui.TableNextRow(); ImGui.TableNextColumn(); ImGui.TextWrapped(item.Name);
                ImGui.TableNextColumn(); ImGui.TextUnformatted(item.Quantity.ToString());
                ImGui.TableNextColumn(); ImGui.TextColored(item.Missing > 0 ? PokemonRed : CompanionMuted, item.Owned.ToString());
            }
            ImGui.EndTable();
        }
        if (plan.CanApply) ImGui.TextColored(PokemonGreen, "All required items are owned.");
        else ImGui.TextWrapped("Missing: " + string.Join(", ", plan.Items.Where(item => item.Missing > 0).Select(item => $"{item.Missing} {item.Name}")));
        if (plan.FriendshipAfter != plan.FriendshipBefore) ImGui.TextDisabled($"Berry friendship: {plan.FriendshipBefore} > {plan.FriendshipAfter}");
    }

    private async Task PreviewEvTraining(PokemonDto pokemon)
    {
        var draft = PrepareEvTraining(pokemon);
        var stamp = EvTrainingStamp(pokemon);
        var target = new Dictionary<string, int>(draft.Target);
        var reset = draft.UseResetItem;
        var plan = await InSession(plugin.Api.PreviewEvTraining(pokemon.Id, target, reset, disposeCancellation.Token));
        if (!ReferenceEquals(draft, evTrainingDraft) || draft.UseResetItem != reset
            || target.Any(stat => draft.Target[stat.Key] != stat.Value)) return;
        draft.Plan = plan; draft.Stamp = stamp;
        SetStatus(plan.CanApply ? "Training preview ready. No items used." : plan.Items.Count == 0 ? "This Pokémon already has this spread." : "Training preview ready. Some items are missing.");
    }

    private async Task ApplyEvTraining(EvTrainingConfirmation command)
    {
        if (trainer?.User.Id != command.Owner) return;
        if (evTrainingDraft is not null) evTrainingDraft.Plan = null;
        trainer = await InSession(plugin.Api.ApplyEvTraining(command.PokemonId, new(command.Target), command.UseResetItem,
            command.Plan.PreviewHash, command.RequestId));
        evTrainingDraft = null;
        SetStatus("EV training applied.");
    }
}
