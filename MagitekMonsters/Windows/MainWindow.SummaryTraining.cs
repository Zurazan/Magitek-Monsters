using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using MagitekMonsters.Models;
using MagitekMonsters.Services;

namespace MagitekMonsters.Windows;

public sealed partial class MainWindow
{
    private static void DrawTrainingComparison(PokemonDto pokemon, int? level = null, string? nature = null)
    {
        if (!ImGui.BeginTable("StatChanges", 2, ImGuiTableFlags.RowBg | ImGuiTableFlags.SizingStretchSame)) return;
        foreach (var stat in BuildStats)
        {
            var current = TrainingPreview.Stat(pokemon, stat.Id);
            var next = TrainingPreview.Stat(pokemon, stat.Id, level: level, nature: nature);
            if (nature is not null && next == current) continue;
            ImGui.TableNextRow(ImGuiTableRowFlags.None, 30 * CompanionScale);
            ImGui.TableNextColumn();
            ImGui.TextUnformatted(stat.Label);
            ImGui.TableNextColumn();
            DrawStatDelta(current, next);
        }
        ImGui.EndTable();
    }

    private void DrawRareCandyTraining(PokemonDto pokemon)
    {
        var owned = InventoryCount("rarecandy");
        var next = Math.Min(100, pokemon.Level + 1);
        SummaryColumns("LevelColumns", () =>
        {
            ImGui.TextColored(CompanionAccent, pokemon.Level >= 100 ? "CURRENT STATS" : "STATS AT NEXT LEVEL");
            DrawTrainingComparison(pokemon, level: next);
        }, bottom =>
        {
            SummaryItemHeading("rarecandy", "Rare Candy", $"{owned} in Bag");
            ImGui.Separator();
            if (pokemon.Level >= 100) { ImGui.TextWrapped("Maximum level reached."); return; }
            ImGui.TextUnformatted($"Lv. {pokemon.Level} {SummaryArrow} {next}");
            if (owned == 0) ImGui.TextWrapped("No Rare Candy in your Bag.");
            if (SummaryApply("Use 1 Rare Candy", owned > 0, bottom: bottom))
                Run(() => UseRareCandy(pokemon.Id), $"Raising {pokemon.Nickname} to level {next}...");
        });
    }

    private static string NatureHint(string name)
    {
        static string Label(string stat) => BuildStats.First(s => s.Id == stat).Label;
        return SpeciesDisplayCatalog.Nature(name) is { Plus: { } plus, Minus: { } minus }
            ? $"+{Label(plus)} / -{Label(minus)}" : "Neutral stat effects";
    }

    private List<ShopItemDto>? mintSource;
    private List<InventoryEntryDto>? mintInventory;
    private ShopItemDto[] ownedMints = [];

    private void DrawMintTraining(PokemonDto pokemon)
    {
        if (!ReferenceEquals(mintSource, trainingItems) || !ReferenceEquals(mintInventory, trainer?.Inventory))
        {
            mintSource = trainingItems;
            mintInventory = trainer?.Inventory;
            ownedMints = trainingItems.Where(x => x.TrainingEffect is { Kind: "mint", Nature: not null } && InventoryCount(x.Id) > 0)
                .OrderBy(x => x.Name).ToArray();
        }
        var current = TrainingPreview.Nature(pokemon);
        SummaryColumns("MintColumns", () =>
        {
            if (ownedMints.Length == 0)
            {
                ImGui.TextWrapped("No mints in your Bag. Exchange BP for Nature Mints at the Battle Frontier.");
                return;
            }
            const int size = 5;
            var index = Array.FindIndex(ownedMints, x => x.Id == summaryMint);
            var mintPage = index < 0 ? 0 : index / size;
            if (index < 0) index = 0;
            for (var i = mintPage * size; i < Math.Min(ownedMints.Length, (mintPage + 1) * size); i++)
            {
                var mint = ownedMints[i];
                var name = mint.TrainingEffect!.Nature!;
                if (SummaryTile(name, NatureHint(name), mint.Id, trailing: $"×{InventoryCount(mint.Id)}", selected: i == index))
                    index = i;
            }
            var page = SummaryPager(mintPage, ownedMints.Length, size);
            summaryMint = ownedMints[page == mintPage ? index : page * size].Id;
        }, bottom =>
        {
            ImGui.TextColored(CompanionAccent, "NATURE");
            ImGui.TextWrapped($"{current} / {NatureHint(current)}");
            ImGui.TextWrapped($"Original nature stays {pokemon.Nature}.");
            if (ownedMints.FirstOrDefault(x => x.Id == summaryMint) is not { } mint) return;
            var target = mint.TrainingEffect!.Nature!;
            ImGui.Separator();
            ImGui.TextColored(CompanionAccent, $"{current} {SummaryArrow} {target}");
            var same = TrainingPreview.SameEffect(current, target);
            if (same) ImGui.TextWrapped("This mint has the same stat effects.");
            else DrawTrainingComparison(pokemon, nature: target);
            if (SummaryApply($"Use {mint.Name}", !same && InventoryCount(mint.Id) > 0, bottom: bottom))
                Run(() => UseTrainingItem(pokemon.Id, mint.Id, null), "Applying mint...");
        });
    }

    private void DrawAbilityTraining(PokemonDto pokemon, PokemonBuildDto? build)
    {
        if (build is null) { ImGui.TextWrapped("Ability details unavailable."); return; }
        var normal = build.CanUseCapsule ? build.Abilities.FirstOrDefault(x => !x.Hidden && x.Name != pokemon.Ability)?.Name : null;
        var patch = build.PatchAbility == pokemon.Ability ? null : build.PatchAbility;
        summaryAbilityItem ??= normal != null && (InventoryCount("abilitycapsule") > 0 || patch == null) ? "abilitycapsule" : "abilitypatch";
        SummaryColumns("Abilities", () =>
        {
            ImGui.TextColored(CompanionAccent, "CURRENT ABILITY");
            ImGui.TextUnformatted(pokemon.Ability);
            ImGui.TextWrapped(build.AbilityDescription);
            ImGui.Separator();
            if (SummaryTile("Ability Capsule", normal ?? "Unavailable", "abilitycapsule", trailing: $"×{InventoryCount("abilitycapsule")}",
                selected: summaryAbilityItem == "abilitycapsule")) summaryAbilityItem = "abilitycapsule";
            if (SummaryTile("Ability Patch", patch ?? "Unavailable", "abilitypatch", trailing: $"×{InventoryCount("abilitypatch")}",
                selected: summaryAbilityItem == "abilitypatch")) summaryAbilityItem = "abilitypatch";
        }, bottom =>
        {
            var item = summaryAbilityItem!;
            var capsule = item == "abilitycapsule";
            var target = capsule ? normal : patch;
            var name = capsule ? "Ability Capsule" : "Ability Patch";
            if (string.IsNullOrWhiteSpace(target))
            {
                ImGui.TextWrapped(capsule ? "A Capsule switches between two regular abilities. This Pokémon cannot use one right now."
                    : "This Pokémon has no available Ability Patch change.");
                return;
            }
            var ability = build.Abilities.FirstOrDefault(x => x.Name == target);
            ImGui.TextColored(CompanionAccent, ability?.Hidden == true ? "HIDDEN ABILITY" : "REGULAR ABILITY");
            ImGui.TextWrapped(target);
            if (ability != null) ImGui.TextWrapped(ability.Description);
            ImGui.Separator();
            if (InventoryCount(item) == 0) ImGui.TextWrapped($"No {name} in your Bag.");
            if (SummaryApply($"Use {name}", InventoryCount(item) > 0, bottom: bottom))
                Run(() => UseTrainingItem(pokemon.Id, item, null), $"Applying {name}...");
        });
    }

    private void DrawTeraTraining(PokemonDto pokemon, PokemonBuildDto? build)
    {
        if (build is null) { ImGui.TextWrapped("Tera type details unavailable."); return; }
        var current = build.TeraType;
        var types = build.AllowedTeraTypes;
        if (types.Count <= 1)
        {
            DrawTeraBadge(current);
            ImGui.TextWrapped($"This Pokémon requires {current} Tera. Its species or held form determines the type.");
            return;
        }
        if (summaryTera is null || !types.Contains(summaryTera)) summaryTera = current;
        SummaryColumns("TeraColumns", () =>
        {
            var scale = CompanionScale;
            if (!ImGui.BeginTable("Types", ImGui.GetContentRegionAvail().X < 270 * scale ? 2 : 3, ImGuiTableFlags.SizingStretchSame)) return;
            foreach (var type in types)
            {
                ImGui.TableNextColumn();
                var width = Math.Clamp(ImGui.GetContentRegionAvail().X - 6 * scale, 1, 48 * scale);
                if (DrawCompanionSegment($"##Tera{type}", type == summaryTera, -1)) summaryTera = type;
                var center = (ImGui.GetItemRectMin() + ImGui.GetItemRectMax()) / 2;
                if (!DrawTypeBadgeAt(type, center - new Vector2(width / 2, width / 4), width, true))
                    ImGui.GetWindowDrawList().AddText(center - ImGui.CalcTextSize(type) / 2, ImGui.GetColorU32(TypeColor(type)), type);
                if (ImGui.IsItemHovered()) ImGui.SetTooltip($"Tera type: {type}");
            }
            ImGui.EndTable();
        }, bottom =>
        {
            var target = summaryTera!;
            var owned = InventoryCount("terashard");
            SummaryItemHeading("terashard", "Tera Shard", $"{owned} in Bag");
            ImGui.Separator();
            ImGui.TextColored(TypeColor(target), current == target ? $"Current type / {current}" : $"{current} {SummaryArrow} {target}");
            ImGui.TextWrapped("Only your Tera type changes. Your regular types stay the same.");
            if (SummaryApply("Use 1 Tera Shard", current != target && types.Contains(target) && owned > 0, bottom: bottom))
                Run(async () =>
                {
                    trainer = await InSession(plugin.Api.UseTeraShard(pokemon.Id, target, disposeCancellation.Token));
                    SetStatus($"Tera type changed to {target}.");
                }, "Changing Tera type...");
        });
    }

    private void DrawGigantamaxTraining(PokemonDto pokemon, PokemonBuildDto? build)
    {
        if (build?.CanGigantamax != true)
        {
            ImGui.TextWrapped(build is null ? "Gigantamax details unavailable." : "This Pokémon cannot Gigantamax.");
            return;
        }
        var enabled = pokemon.EvolutionProgress?.Gigantamax == true;
        var owned = InventoryCount("maxmushrooms");
        SummaryColumns("Gigantamax", () =>
        {
            ImGui.TextColored(CompanionAccent, "GIGANTAMAX FACTOR");
            ImGui.TextUnformatted(enabled ? $"Enabled {SummaryArrow} Disabled" : $"Disabled {SummaryArrow} Enabled");
            ImGui.TextWrapped("Changing the factor uses three Max Mushrooms. A Dynamax Band is still required for PvE battles.");
        }, bottom =>
        {
            SummaryItemHeading("maxmushrooms", "Max Mushrooms", $"{owned} in Bag");
            if (SummaryApply(enabled ? "Remove factor" : "Add factor", owned >= 3, enabled, bottom))
                Run(() => UseTrainingItem(pokemon.Id, "maxmushrooms", null, 3), "Applying Max Mushrooms...");
        });
    }
}
