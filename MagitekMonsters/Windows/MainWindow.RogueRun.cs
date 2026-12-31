using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Text.Json;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Textures.TextureWraps;
using MagitekMonsters.Contracts;
using MagitekMonsters.Models;
using MagitekMonsters.Services;

namespace MagitekMonsters.Windows;

public sealed partial class MainWindow
{
    private const int RogueMapColumns = 24, RogueMapRows = 12;
    private const int RoguePreviewRow = 2, RogueChoiceRow = 5, RoguePlayerRow = 10;
    private sealed record RogueFieldAtlas(Dictionary<int, SpriteRegion> Tiles, Dictionary<string, SpriteRegion> Sprites);
    private sealed record RogueFieldData(Dictionary<int, int[]> Tiles, Dictionary<string, int[]> Sprites);
    private sealed record RogueMapLayout(string Biome, int Seed, int Selection, int[] Forks, RogueTileDto[] Next, int[] NextColumns,
        SpriteRegion[] Tiles, string? ExtendedPreview);
    private IReadOnlyList<RoguePathDto>? rogueMapPaths;
    private RogueMapLayout? rogueMapLayout;
    private static readonly Lazy<RogueFieldAtlas> RogueAtlas = new(() =>
    {
        using var stream = typeof(MainWindow).Assembly.GetManifestResourceStream("MagitekMonsters.RogueField.json");
        var data = JsonSerializer.Deserialize<RogueFieldData>(stream!, new JsonSerializerOptions(JsonSerializerDefaults.Web))!;
        return new(data.Tiles.ToDictionary(entry => entry.Key, entry => Frame(entry.Value)),
            data.Sprites.ToDictionary(entry => entry.Key, entry => Frame(entry.Value)));
        static SpriteRegion Frame(int[] rectangle) => new(rectangle[0], rectangle[1], rectangle[2], rectangle[3]);
    });
    private static IDalamudTextureWrap? RogueTileTexture() => Plugin.TextureProvider?
        .GetFromManifestResource(typeof(MainWindow).Assembly, "MagitekMonsters.RogueField.png")?.GetWrapOrDefault();

    private int rogueRouteId;

    private void DrawRogueRun(RogueStateDto state, RogueRunDto run)
    {
        var mode = run.Leg > run.StandardStages ? $"Endless · Stage {run.Leg}" : $"Stage {run.Leg}/{run.StandardStages}";
        DrawRogueBanner($"{mode} / {run.ClassName}", $"{run.Bosses} bosses · {run.Coins:N0} run coins", state.Points);
        if (!rogueOpened)
        {
            if (DrawAccentButton("Resume run", Vector2.Zero, CompanionAccent)) rogueOpened = true;
            return;
        }
        var scale = CompanionScale;
        var width = ImGui.GetContentRegionAvail().X;
        var actions = width >= 480 * scale ? 4 : 2;
        var gap = ImGui.GetStyle().ItemSpacing.X;
        var size = new Vector2(Math.Max(1, (width - (actions - 1) * gap) / actions), 36 * scale);
        if (DrawAccentButton("Scout boss", size, CompanionAccent)) ImGui.OpenPopup("Rogue boss");
        ImGui.SameLine();
        if (DrawAccentButton("Pokémon##RogueParty", size, CompanionAccent))
        {
            rogueBagOpen = false;
            ImGui.OpenPopup("Rogue party and Bag");
        }
        if (actions == 4) ImGui.SameLine();
        if (DrawAccentButton("Bag##RogueBag", size, CompanionAccent))
        {
            rogueBagOpen = true;
            ImGui.OpenPopup("Rogue party and Bag");
        }
        ImGui.SameLine();
        if (DrawAccentButton("End run", size, PokemonRed)) ImGui.OpenPopup("End Rogue run?");
        if (rogueOpenParty)
        {
            rogueOpenParty = false;
            ImGui.OpenPopup("Rogue party and Bag");
        }
        DrawRogueRunPopups(run);
        if (run.Message.Length > 0) ImGui.TextWrapped(run.Message);

        var split = width >= 585 * scale;
        if (!ImGui.BeginTable("RogueBoard", split ? 2 : 1, ImGuiTableFlags.SizingStretchProp | ImGuiTableFlags.NoPadOuterX)) return;
        ImGui.TableSetupColumn("Route", ImGuiTableColumnFlags.WidthStretch, split ? 3.2f : 1f);
        if (split) ImGui.TableSetupColumn("Party", ImGuiTableColumnFlags.WidthStretch, 1.15f);
        ImGui.TableNextColumn();
        if (run.Phase == "route") DrawRogueRoute(run);
        else DrawRogueStop(run);
        ImGui.TableNextColumn();
        DrawRogueRunSide(state, run);
        ImGui.EndTable();
    }

    private void DrawRogueRunSide(RogueStateDto state, RogueRunDto run)
    {
        ImGui.TextColored(CompanionAccent, "PARTY");
        for (var index = 0; index < run.Party.Count; index++)
        {
            var member = run.Party[index];
            ImGui.PushID(member.Pokemon.Id);
            var name = string.IsNullOrWhiteSpace(member.Pokemon.Nickname) ? member.Pokemon.DisplaySpecies : member.Pokemon.Nickname;
            if (DrawCompanionCard(name, $"Lv. {member.Pokemon.Level} · {member.Vitals.Hp}/{member.Vitals.MaxHp} HP",
                member.Pokemon.Appearance, false, -1, member.Pokemon.Shiny))
            {
                rogueMemberId = member.Pokemon.Id;
                rogueBagOpen = false;
                rogueOpenParty = true;
            }
            ImGui.PopID();
        }
        ImGui.Separator();
        var pins = state.Feats.Where(feat => feat.Pinned).ToArray();
        if (pins.Length == 0) return;
        ImGui.TextColored(CompanionAccent, "PINNED FEATS");
        foreach (var feat in pins)
        {
            ImGui.TextWrapped(feat.Name);
            DrawProgressBar((float)feat.Value / feat.Target, new Vector2(-1, ImGui.GetFrameHeight()),
                $"{feat.Value:N0} / {feat.Target:N0}", PokemonGreen);
        }
    }

    private void DrawRogueRoute(RogueRunDto run)
    {
        if (run.Paths.Count == 0)
        {
            ImGui.TextDisabled("No trail is available.");
            return;
        }
        var index = 0;
        while (index < run.Paths.Count && run.Paths[index].Tile.Id != rogueRouteId) index++;
        if (index == run.Paths.Count) index = 0;
        var selected = run.Paths[index];
        var scale = CompanionScale;
        var width = ImGui.GetContentRegionAvail().X;
        var columns = width >= 485 * scale ? Math.Min(run.Paths.Count, 3) : Math.Min(run.Paths.Count, 2);
        ImGui.TextColored(CompanionAccent, run.Tile is null ? "TRAILHEAD" : "CHOOSE A PATH");
        DrawRogueCaptainTypes(run.BossTypes);
        var layout = GetRogueMapLayout(run.Paths, run.Tile?.Biome ?? "forest", run.Tile?.Id ?? 0, index);
        DrawRogueMap(layout, run.Paths, selected.Tile.Id);
        if (ImGui.BeginTable("RoguePaths", columns, ImGuiTableFlags.SizingStretchSame | ImGuiTableFlags.NoPadOuterX))
        {
            foreach (var path in run.Paths)
            {
                ImGui.TableNextColumn();
                ImGui.PushID(path.Tile.Id);
                if (DrawCompanionCard(path.Tile.Name, path.Tile.Detail, path.Tile.Species, path.Tile.Id == selected.Tile.Id, -1))
                    rogueRouteId = path.Tile.Id;
                ImGui.PopID();
            }
            ImGui.EndTable();
        }
        if (layout.ExtendedPreview is { } preview) ImGui.TextWrapped(preview);
        if (DrawAccentButton("Enter trail", new Vector2(-1, 34 * scale), CompanionAccent))
        {
            RunRogue("travel", selected.Tile.Id.ToString(System.Globalization.CultureInfo.InvariantCulture));
            rogueRouteId = 0;
        }
    }

    private void DrawRogueStop(RogueRunDto run)
    {
        var title = run.Phase switch
        {
            "checkpoint" => "Boss checkpoint", "clear" => "Standard run cleared", "bargain" => "Rift bargain",
            "replacement" => "Party full", "reward" => "Choose a reward", _ => run.Tile?.Name ?? "Rogue"
        };
        ImGui.TextColored(CompanionAccent, title);
        if (run.Phase == "tile" && run.Tile is { } tile)
        {
            DrawRogueMap(GetRogueMapLayout(null, tile.Biome, tile.Id, 0), [], 0, tile);
            ImGui.TextWrapped(tile.Detail);
        }
        if (run.Pending is { } pending)
            DrawCompanionCard(pending.Pokemon.DisplaySpecies, $"Lv. {pending.Pokemon.Level} · Choose who to keep",
                pending.Pokemon.Appearance, false, -1, pending.Pokemon.Shiny, interactive: false);
        var lead = run.Party.FirstOrDefault();
        if (lead?.Vitals.Hp == 0 && (run.Phase == "lesson-recovery" || run.Phase == "tile" && run.Tile?.Kind == "camp")
            && !run.Choices.Any(choice => choice.Action == "revive" && choice.Value == lead.Pokemon.Id))
            ImGui.TextWrapped("Your lead has fainted. Use a Revive from the Bag to bring it back.");
        foreach (var choice in run.Choices)
        {
            if ((choice is { Action: "recover", Value: "lead" } || choice.Action == "camp-wager") &&
                (lead is null || lead.Vitals.Hp <= 0 || lead.Vitals.Hp >= lead.Vitals.MaxHp)) continue;
            var card = RogueChoicePresentation(choice);
            ImGui.PushID(choice.Action + "/" + choice.Value);
            var clicked = DrawCompanionCard(card.Label, card.Detail, null, false, -1, itemId: card.ItemId);
            ImGui.PopID();
            if (!clicked) continue;
            if (choice.Action == "lesson" && run.Party[0].Pokemon.Moves.Count == 4)
            {
                rogueLessonMove = choice.Value ?? "";
                rogueLessonMember = "";
                ImGui.OpenPopup("Replace a Rogue move");
            }
            else RunRogue(choice.Action, choice.Value);
        }
        DrawRogueLesson(run);
    }

    private (string Label, string Detail, string? ItemId) RogueChoicePresentation(RogueChoiceDto choice)
    {
        if (choice is { Action: "recover", Value: "lead", Label: "Rest lead" })
            return ("Heal lead", "Restore up to 50% of the lead's maximum HP. Fainted Pokémon need a Revive.", null);
        var itemId = (choice.Action, choice.Value) switch
        {
            ("reward" or "buy" or "supply-swap" or "reward-swap" or "merchant-swap" or "supplies", { Length: > 0 } id) => id,
            ("bargain", "revive") => "revive",
            ("rift", _) or ("bargain", "balls" or "held") => "ultraball",
            _ => null
        };
        if (itemId is null) return (choice.Label, choice.Detail, null);
        var (name, effect) = RogueItemText(itemId);
        var label = choice.Action switch
        {
            "reward" or "buy" => name == itemId ? choice.Label : name,
            "supply-swap" or "reward-swap" => "Offer " + name,
            _ => choice.Label
        };
        var detail = effect.Length == 0 ? choice.Detail
            : choice.Detail.Length == 0 ? effect : choice.Detail + "\n" + effect;
        return (label, detail, itemId);
    }

    private (string Name, string Description) RogueItemText(string itemId)
    {
        if (RogueItems.RunExclusive(itemId) is { } rogue) return (rogue.Name, rogue.Description);
        var catalog = CatalogItem(itemId);
        var effect = itemId switch
        {
            "potion" => $"Restores {RogueItems.PotionRecovery(itemId)} HP to a conscious Pokémon.",
            "revive" => "Revives a fainted Pokémon with half its maximum HP.",
            "ether" => "Restores 10 PP to one move. Between battles, it restores the first move missing PP.",
            "maxether" => "Fully restores one move's PP. Between battles, it restores the first move missing PP.",
            "lumberry" => "Cures status when used from the Bag. A Pokémon holding it also eats it to cure confusion.",
            "razorclaw" => "Equip to Sneasel to evolve into Weavile or Hisuian Sneasel to evolve into Sneasler when their requirements are met.",
            "peatblock" => "Evolves Ursaring into Ursaluna on a full moon night.",
            "tartapple" => "Evolves Applin into Flapple.",
            "sweetapple" => "Evolves Applin into Appletun.",
            "syrupyapple" => "Evolves Applin into Dipplin.",
            "blackaugurite" => "Evolves Scyther into Kleavor.",
            "gimmighoulcoin" => $"Adds {RogueItems.GimmighoulCoinValue} evolution coins to Gimmighoul. It needs 999 to evolve.",
            _ => catalog?.Description ?? ""
        };
        return (catalog?.Name ?? itemId, effect);
    }

    private void DrawRogueLesson(RogueRunDto run)
    {
        if (!BeginConfirmationModal("Replace a Rogue move")) return;
        var member = run.Party.Find(entry => entry.Pokemon.Id == rogueLessonMember) ?? run.Party[0];
        ImGui.TextWrapped($"{member.Pokemon.Nickname} can learn {rogueLessonMove}.");
        foreach (var move in member.Pokemon.Moves)
        {
            if (!DrawAccentButton(move, new Vector2(-1, 32 * CompanionScale), CompanionAccent)) continue;
            if (rogueLessonMember.Length == 0) RunRogue("lesson", rogueLessonMove, move);
            else RunRogue("learn", rogueLessonMove + "/" + move, rogueLessonMember);
            ImGui.CloseCurrentPopup();
        }
        DrawConfirmationActions(null, CompanionAccent);
        EndConfirmationModal();
    }

    private void DrawRogueCaptainTypes(string[][] team)
    {
        if (team.Length != 2 || !ImGui.BeginTable("RogueCaptainTypes", 2, ImGuiTableFlags.SizingStretchSame)) return;
        ImGui.TableNextColumn();
        ImGui.TextColored(CompanionMuted, "Captain lead");
        DrawTypeBadges(team[0]);
        ImGui.TableNextColumn();
        ImGui.TextColored(CompanionMuted, "Captain ace");
        DrawTypeBadges(team[1]);
        ImGui.EndTable();
    }

    private void DrawRogueRunPopups(RogueRunDto run)
    {
        if (BeginConfirmationModal("Rogue boss"))
        {
            if (run.Boss is { } boss)
            {
                DrawCompanionCard(boss.Name, boss.Detail, boss.Species, false, -1, interactive: false);
                if (boss.Species is not null) ImGui.TextWrapped("Ace · " + boss.Species);
                DrawRogueCaptainTypes(run.BossTypes);
            }
            DrawConfirmationActions(null, CompanionAccent, cancelLabel: "Close");
            EndConfirmationModal();
        }
        if (BeginConfirmationModal("End Rogue run?"))
        {
            ImGui.TextWrapped("Finish the run and save your earned class XP, unlocks, and Rogue Points.");
            if (DrawConfirmationActions("End run", PokemonRed))
            {
                ImGui.CloseCurrentPopup();
                RunRogue("retire");
            }
            EndConfirmationModal();
        }
        DrawRoguePartyPopup(run);
    }

    private void DrawRogueBattleResult(BattleSnapshotDto current)
    {
        var scale = CompanionScale;
        ImGui.TextColored(current.Status is "won" or "caught" ? PokemonGreen : CompanionAccent,
            BattleResultPresentation.Outcome(current.Status));
        ImGui.TextWrapped(current.OpponentName);
        if (rogueState?.Run is { } run)
        {
            RogueMemberDto? review = null;
            var continueHeight = 36 * scale;
            var partyHeight = Math.Max(1, ImGui.GetContentRegionAvail().Y - continueHeight - ImGui.GetStyle().ItemSpacing.Y);
            if (ImGui.BeginChild("RogueBattleParty", new Vector2(0, partyHeight), false))
            {
                foreach (var party in run.Party)
                {
                    var progress = current.Result?.Party.Find(entry => entry.PokemonId == party.Pokemon.Id);
                    var level = progress is not null ? BattleResultPresentation.Level(progress, frontier: false) : $"Lv. {party.Pokemon.Level}";
                    var xp = progress is null ? "" : $" · +{BattleResultPresentation.ExperienceGained(progress):N0} XP";
                    ImGui.TextWrapped($"{party.Pokemon.DisplaySpecies} · {level} · {party.Vitals.Hp}/{party.Vitals.MaxHp} HP{xp}");
                    if (progress?.LearnedMoves is { Count: > 0 } learned)
                        ImGui.TextWrapped($"Learned {string.Join(", ", learned)}.");
                    if (party.NewMoves.Count > 0) ImGui.TextWrapped($"Moves available · {string.Join(", ", party.NewMoves)}");
                    var hasEvolution = party.BuildOptions.Any(choice => choice.Action == "evolve");
                    if (hasEvolution) ImGui.TextWrapped($"Evolution ready · {string.Join(", ", party.BuildOptions.Where(choice => choice.Action == "evolve").Select(choice => choice.Value))}");
                    if ((party.NewMoves.Count > 0 || hasEvolution) &&
                        DrawAccentButton($"Review {PartyPokemonName(party.Pokemon)}##RogueReview{party.Pokemon.Id}", Vector2.Zero, CompanionAccent))
                        review = party;
                }
            }
            ImGui.EndChild();
            if (review is not null)
            {
                rogueMemberId = review.Pokemon.Id;
                rogueChoosingHeldItemFor = null;
                rogueLessonMember = "";
                rogueBagOpen = false;
                ImGui.OpenPopup("Rogue party and Bag");
            }
            if (DrawAccentButton("Continue", new Vector2(-1, continueHeight), CompanionAccent))
                RunRogue("battle-continue");
            DrawRoguePartyPopup(run);
        }
    }

    private RogueMapLayout GetRogueMapLayout(IReadOnlyList<RoguePathDto>? source, string biome, int seed, int selection)
    {
        if (ReferenceEquals(rogueMapPaths, source) && rogueMapLayout is { } cached && cached.Biome == biome
            && cached.Seed == seed && cached.Selection == selection)
            return cached;

        const int mid = RogueMapColumns / 2;
        var paths = source ?? [];
        var forks = Columns(Math.Max(1, paths.Count));
        var selected = paths.Count == 0 ? null : paths[selection];
        var next = selected?.Ahead ?? [];
        var nextColumns = Columns(next.Length);
        var trail = new bool[RogueMapColumns, RogueMapRows];
        foreach (var fork in forks)
            Connect(mid, RogueMapRows - 2, fork, RogueChoiceRow, 8);
        foreach (var column in nextColumns)
            Connect(forks[selection], RogueChoiceRow, column, RoguePreviewRow - 1, RoguePreviewRow);

        var ground = new int[RogueMapColumns, RogueMapRows];
        for (var y = 0; y < RogueMapRows; y++)
            for (var x = 0; x < RogueMapColumns; x++)
            {
                var hash = (uint)(x * 31337 + y * 15731 + seed * 311);
                hash ^= hash >> 7;
                ground[x, y] = hash % 61 == 0 ? 4 : hash % 47 == 0 ? 21 : 1;
            }

        if (biome is "coast" or "swamp")
            Stamp(0, 7, 3, 5, 200, 8);

        if (biome is "ruins" or "mountain")
            Stamp(4, 0, 3, 2, 104, 8);

        const int westForest = 468, eastForest = 470;
        for (var y = 0; y + 1 < RogueMapRows; y += 2)
        {
            Stamp(0, y, 2, 2, westForest, 8);
            Stamp(RogueMapColumns - 2, y, 2, 2, eastForest, 8);
        }

        var tiles = new SpriteRegion[RogueMapColumns * RogueMapRows];
        var atlas = RogueAtlas.Value;

        for (var y = 0; y < RogueMapRows; y++)
            for (var x = 0; x < RogueMapColumns; x++)
            {
                var image = ground[x, y];
                if (trail[x, y])
                {
                    var side = IsTrail(x - 1, y) ? (IsTrail(x + 1, y) ? 1 : 2) : 0;
                    var depth = IsTrail(x, y - 1) ? (IsTrail(x, y + 1) ? 1 : 2) : 0;
                    image = 280 + 8 * depth + side;
                }
                tiles[y * RogueMapColumns + x] = atlas.Tiles[image];
            }

        var extendedPreview = selected is { Extended.Length: > 0 }
            ? "Tracker preview · " + string.Join(" / ", selected.Extended.Select(stop => stop.Species ?? stop.Name).Distinct())
            : null;
        rogueMapPaths = source;
        return rogueMapLayout = new(biome, seed, selection, forks, next, nextColumns, tiles, extendedPreview);

        bool IsTrail(int x, int y) => (uint)x < RogueMapColumns && (uint)y < RogueMapRows && trail[x, y];

        void Connect(int from, int fromRow, int to, int toRow, int bend)
        {
            Paint(from - 1, bend, from, fromRow + 1);
            Paint(Math.Min(from, to) - 1, bend, Math.Max(from, to), bend + 1);
            Paint(to - 1, toRow, to, bend + 1);
        }

        void Paint(int left, int top, int right, int bottom)
        {
            for (var y = top; y <= bottom; y++)
                for (var x = left; x <= right; x++)
                    trail[x, y] = true;
        }

        void Stamp(int left, int top, int width, int height, int firstTile, int rowStride)
        {
            for (var y = 0; y < height; y++)
                for (var x = 0; x < width; x++)
                    if (trail[left + x, top + y] || ground[left + x, top + y] >= 100) return;

            for (var y = 0; y < height; y++)
                for (var x = 0; x < width; x++)
                    ground[left + x, top + y] = firstTile + Math.Min(y, 1) * rowStride + x;
        }

        static int[] Columns(int count) => Enumerable.Range(0, count).Select(i => ((i + 1) * RogueMapColumns) / (count + 1)).ToArray();
    }

    private void DrawRogueMap(RogueMapLayout layout, IReadOnlyList<RoguePathDto> paths, int selection, RogueTileDto? tile = null)
    {
        var width = ImGui.GetContentRegionAvail().X;
        var scale = CompanionScale;
        var height = Math.Clamp(width / 2, 130 * scale, 350 * scale);
        var origin = ImGui.GetCursorScreenPos();
        var size = new Vector2(width, height);
        var cell = size / new Vector2(RogueMapColumns, RogueMapRows);
        var draw = ImGui.GetWindowDrawList();
        var forks = layout.Forks;
        ImGui.Dummy(size);
        var tail = ImGui.GetCursorScreenPos();
        draw.AddRectFilled(origin, origin + size, 0xff244737, 4 * scale);
        draw.PushClipRect(origin, origin + size, true);
        if (RogueTileTexture() is { } texture)
        {
            var atlas = RogueAtlas.Value;
            for (var y = 0; y < RogueMapRows; y++)
                for (var x = 0; x < RogueMapColumns; x++)
                {
                    var min = CellEdge(x, y);
                    var max = CellEdge(x + 1, y + 1);
                    DrawSpriteRegion(texture, layout.Tiles[y * RogueMapColumns + x], min, max - min, uint.MaxValue, false);
                }
            DrawProp(atlas.Sprites["ranger"], new Vector2(RogueMapColumns / 2, RoguePlayerRow + .9f));
            for (var i = 0; i < forks.Length; i++)
            {
                var landmark = paths.Count == 0 ? tile : paths[i].Tile;
                if (landmark is null) continue;
                DrawProp(atlas.Sprites[RogueLandmark(landmark)], new Vector2(forks[i], RogueChoiceRow + .9f));
            }
            for (var i = 0; i < layout.Next.Length; i++)
                DrawProp(atlas.Sprites[RogueLandmark(layout.Next[i])], new Vector2(layout.NextColumns[i], RoguePreviewRow + .8f));

            void DrawProp(SpriteRegion region, Vector2 foot)
            {
                var dimensions = new Vector2(region.Width, region.Height) * (Math.Min(cell.X, cell.Y) / 16);
                var position = origin + foot * cell - dimensions * new Vector2(.5f, 1);
                DrawSpriteRegion(texture, region, position, dimensions, uint.MaxValue, false);
            }
        }
        var labelHeight = ImGui.GetTextLineHeight() + 6 * scale;
        var nextWidth = LabelWidth(layout.Next.Length);
        var mapHovered = ImGui.IsWindowHovered();
        var choiceHitTop = origin.Y + (RogueChoiceRow - 1) * cell.Y;
        for (var index = 0; index < layout.Next.Length; index++)
        {
            var landmark = layout.Next[index];
            var caption = origin + new Vector2(layout.NextColumns[index] * cell.X - nextWidth / 2, (RoguePreviewRow + .95f) * cell.Y);
            var max = caption + new Vector2(nextWidth, labelHeight);
            DrawCaption(caption, max, landmark.Species ?? landmark.Name, 0xe6232f39, CompanionAccent);
            var hoverMax = max with { Y = Math.Min(max.Y, choiceHitTop) };
            if (mapHovered && ImGui.IsMouseHoveringRect(caption - new Vector2(0, cell.Y * 2), hoverMax))
                ShowStopTooltip(landmark);
        }

        var textWidth = LabelWidth(forks.Length);
        for (var index = 0; index < paths.Count; index++)
        {
            var landmark = paths[index].Tile;
            var caption = origin + new Vector2(forks[index] * cell.X - textWidth / 2, (RogueChoiceRow + 1.15f) * cell.Y);
            var markerTop = new Vector2(caption.X, choiceHitTop);
            ImGui.SetCursorScreenPos(markerTop);
            ImGui.PushID(landmark.Id);
            if (ImGui.InvisibleButton("##RogueLandmark", new Vector2(textWidth, caption.Y - markerTop.Y + labelHeight)))
                rogueRouteId = landmark.Id;
            ImGui.PopID();
            var hovering = ImGui.IsItemHovered();
            if (hovering) ShowStopTooltip(landmark);
            DrawCaption(caption, caption + new Vector2(textWidth, labelHeight), landmark.Name, 0xee23242a,
                landmark.Id == selection ? CommandGold : Vector4.One, landmark.Id == selection || hovering);
        }
        draw.PopClipRect();
        ImGui.SetCursorScreenPos(tail);

        Vector2 CellEdge(int x, int y) => new(MathF.Round(origin.X + x * cell.X), MathF.Round(origin.Y + y * cell.Y));

        float LabelWidth(int count) => Math.Clamp(width / (count + 1) - 4 * scale, 1f, 132 * scale);

        void DrawCaption(Vector2 min, Vector2 max, string text, uint background, Vector4 color, bool highlight = false)
        {
            draw.AddRectFilled(min, max, background, 3 * scale);
            if (highlight) draw.AddRect(min, max, ImGui.GetColorU32(CommandGold), 3 * scale);
            LobbyLabel(min + new Vector2(4, 3) * scale, max.X - min.X - 8 * scale, text, color);
        }

        static void ShowStopTooltip(RogueTileDto stop)
        {
            ImGui.BeginTooltip();
            ImGui.TextUnformatted(stop.Name);
            if (stop.Species is { } species) ImGui.TextUnformatted(species);
            if (stop.Detail.Length > 0) ImGui.TextUnformatted(stop.Detail);
            ImGui.EndTooltip();
        }
    }

    private static string RogueLandmark(RogueTileDto tile) => (tile.Kind, tile.Name) switch
    {
        ("event", "Trade Caravan") => "trader",
        ("event", "Move Tutor") => "tutor",
        ("event", "Lost Satchel") => "event",
        ("trainer", _) => "trainer",
        ("boss", _) => "boss",
        ("merchant", _) => "shop",
        ("rare", _) => "rare",
        ("wild", _) => "grass",
        ("camp", _) => "camp",
        _ => "sign"
    };

    private void DrawRogueHistory(RogueStateDto? state)
    {
        ImGui.Separator();
        ImGui.TextColored(CompanionAccent, "YOUR ROGUE RUNS");
        if (state is null)
        {
            if (DrawAccentButton("Load your runs", Vector2.Zero, CompanionAccent)) Run(LoadRogue, "Loading Rogue records...");
            return;
        }
        if (state.History.Count == 0) { ImGui.TextDisabled("No completed runs yet."); return; }
        if (!ImGui.BeginTable("RogueHistory", 5, ImGuiTableFlags.RowBg | ImGuiTableFlags.BordersOuter | ImGuiTableFlags.SizingStretchSame)) return;
        foreach (var label in new[] { "Result", "Class", "Bosses", "Class XP", "RP" }) ImGui.TableSetupColumn(label);
        ImGui.TableHeadersRow();
        foreach (var entry in state.History)
        {
            ImGui.TableNextRow();
            foreach (var value in new[] { entry.Outcome, entry.ClassName, entry.Bosses.ToString("N0"), "+" + entry.Experience.ToString("N0"), "+" + entry.Points.ToString("N0") })
            {
                ImGui.TableNextColumn();
                DrawClippedText(value, ImGui.GetContentRegionAvail().X, Vector4.One);
            }
        }
        ImGui.EndTable();
    }
}
