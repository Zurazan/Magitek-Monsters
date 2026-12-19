using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Textures.TextureWraps;
using MagitekMonsters.Services;

namespace MagitekMonsters.Windows;

public sealed partial class MainWindow
{
    private void DrawSanctuaryBoard()
    {
        var scale = CompanionScale;
        var width = ImGui.GetContentRegionAvail().X;
        var wide = width >= 660 * scale;
        ImGui.PushStyleVar(ImGuiStyleVar.CellPadding, new Vector2(6, 0) * scale);
        if (ImGui.BeginTable("SanctuaryBoard", wide ? 2 : 1, ImGuiTableFlags.NoPadOuterX))
        {
            if (wide)
            {
                ImGui.TableSetupColumn("Sanctuaries", ImGuiTableColumnFlags.WidthFixed, Math.Clamp(width * .32f, 233 * scale, 345 * scale));
                ImGui.TableSetupColumn("Challenge", ImGuiTableColumnFlags.WidthStretch);
            }
            ImGui.TableNextColumn();
            var browse = wide || ImGui.CollapsingHeader("Choose a Sanctuary");
            if (browse) DrawSanctuaryFilters();
            var entries = sanctuaryCatalog.Filter(legendarySearch, legendaryAvailability, legendaryCategory);
            if (entries.Count > 0)
            {
                var index = 0;
                for (var i = 0; i < entries.Count; i++)
                {
                    if (entries[i].Boss.Id != selectedSanctuary) continue;
                    index = i;
                    break;
                }
                var selected = entries[index];
                selectedSanctuary = selected.Boss.Id;
                const int pageSize = SanctuaryCatalog.PageSize;
                legendaryPage = index / pageSize;
                if (browse)
                {
                    var first = legendaryPage * pageSize;
                    for (var i = first; i < Math.Min(entries.Count, first + pageSize); i++)
                        if (DrawSanctuaryRow(entries[i])) selected = entries[i];
                    if (DrawSanctuaryPager(entries.Count)) selected = entries[legendaryPage * pageSize];
                    selectedSanctuary = selected.Boss.Id;
                }
                ImGui.TableNextColumn();
                DrawSanctuaryDetails(selected);
                ImGui.Spacing();
                DrawSanctuaryReward(selected, false);
                ImGui.Spacing();
                DrawSanctuaryAction(selected);
            }
            else
            {
                ImGui.TableNextColumn();
                ImGui.TextWrapped("No Sanctuaries match your search.");
                if (DrawAccentSmallButton("Clear filters", CompanionAccent)) FocusSanctuary("");
            }
            ImGui.EndTable();
        }
        ImGui.PopStyleVar();
    }

    private void DrawSanctuaryFilters()
    {
        var scale = CompanionScale;
        ImGui.PushStyleVar(ImGuiStyleVar.FramePadding, new Vector2(6, 7) * scale);
        ImGui.SetNextItemWidth(-1);
        ImGui.InputTextWithHint("##SanctuarySearch", "Search Pokémon or type", ref legendarySearch, 80);
        var width = ImGui.GetContentRegionAvail().X;
        var stacked = width < (ImGui.CalcTextSize("Need permitLegendary").X + 2 * ImGui.GetFrameHeight() + 26 * scale);
        ImGui.SetNextItemWidth(stacked ? -1 : (width - ImGui.GetStyle().ItemSpacing.X) * .53f);
        ImGui.Combo("##SanctuaryAvailability", ref legendaryAvailability, SanctuaryCatalog.Availability, SanctuaryCatalog.Availability.Length);
        if (!stacked) ImGui.SameLine();
        ImGui.SetNextItemWidth(-1);
        ImGui.Combo("##SanctuaryCategory", ref legendaryCategory, SanctuaryCatalog.Categories, SanctuaryCatalog.Categories.Length);
        ImGui.PopStyleVar();
    }

    private bool DrawSanctuaryRow(SanctuaryEntry entry)
    {
        var scale = CompanionScale;
        var boss = entry.Boss;
        var selected = boss.Id == selectedSanctuary;
        var clicked = DrawPveCardSurface("Sanctuary##" + boss.Id, 60 * scale, selected, out var min, out var max, out _);
        if (ImGui.IsItemHovered()) ImGui.SetTooltip($"{entry.Name} · {string.Join(" / ", entry.Types)}");
        if (entry.Doubles)
        {
            for (var i = 0; i < boss.TeamSpecies.Count; i++)
                DrawPokemonIconAt(boss.TeamSpecies[i], false, min + new Vector2(5 + i * 18, 19 - i * 11) * scale, new Vector2(34 * scale));
        }
        else DrawPokemonIconAt(boss.Species, false, min + new Vector2(7, 7) * scale, new Vector2(46 * scale));
        var origin = min + new Vector2(61, 0) * scale;
        var width = max.X - origin.X - 9 * scale;
        var status = boss.Final ? entry.Owned ? "Final · Unlocked" : "Final · Locked"
            : !entry.Owned ? "Permit needed" : entry.Cleared ? "Defeated" : "Permit owned";
        var line = ImGui.GetTextLineHeight();
        var text = origin + new Vector2(0, 30 * scale - line - 3 * scale);
        RaidText(text, width, entry.Name, selected ? CompanionAccent : Vector4.One);
        var bottom = origin + new Vector2(0, 33 * scale);
        var price = !entry.Owned && !boss.Final ? $"{boss.Price:N0} RT" : "";
        var right = bottom + new Vector2(width, 0);
        var badge = price.Length > 0 ? ImGui.CalcTextSize(price).X : 24 * scale;
        RaidText(bottom, width - badge - 4 * scale, entry.Caught && entry.Cleared ? "Caught" : status, CompanionMuted);
        if (price.Length > 0) DrawGoalRightText(right, price, PokemonYellow);
        else if (entry.Owned && (entry.Cleared || !boss.Final))
            DrawSanctuaryMark(right + new Vector2(-badge / 2, line / 2), entry.Cleared, entry.Caught);
        return clicked;
    }

    private static void DrawSanctuaryMark(Vector2 center, bool cleared = false, bool caught = false)
    {
        var icon = !cleared ? "sanctuary/permit" : caught ? "caught" : "sanctuary/defeated";
        var size = new Vector2((cleared ? 16 : 24) * CompanionScale);
        EmeraldUi.Draw(icon, center - size / 2, size);
    }

    private bool DrawSanctuaryPager(int count)
    {
        var pages = (count + SanctuaryCatalog.PageSize - 1) / SanctuaryCatalog.PageSize;
        if (pages <= 1) return false;
        var scale = CompanionScale;
        var width = ImGui.GetContentRegionAvail().X;
        var pos = ImGui.GetCursorScreenPos();
        var size = new Vector2(34, 30) * scale;
        var page = legendaryPage;
        ImGui.BeginDisabled(page == 0);
        if (ImGui.Button("<##PreviousSanctuaries", size)) legendaryPage--;
        ImGui.EndDisabled();
        var label = $"{count} Sanctuaries · {page + 1} / {pages}";
        if (ImGui.CalcTextSize(label).X > width - 2 * size.X - 8 * scale) label = $"Page {page + 1} / {pages}";
        ImGui.GetWindowDrawList().AddText(pos + (new Vector2(width, size.Y) - ImGui.CalcTextSize(label)) / 2, ImGui.GetColorU32(CompanionMuted), label);
        ImGui.SameLine();
        ImGui.SetCursorScreenPos(pos + new Vector2(width - size.X, 0));
        ImGui.BeginDisabled(page + 1 == pages);
        if (ImGui.Button(">##NextSanctuaries", size)) legendaryPage++;
        ImGui.EndDisabled();
        return legendaryPage != page;
    }

    private void DrawSanctuaryDetails(SanctuaryEntry entry)
    {
        var scale = CompanionScale;
        var boss = entry.Boss;
        DrawSanctuaryScene(entry);
        ImGui.Spacing();
        var permit = boss.Final ? "Final Sanctuary" : entry.Owned ? "Permit owned" : $"{boss.Price:N0} RT · Permanent permit";
        var line = ImGui.GetTextLineHeight();
        var nameWidth = ImGui.CalcTextSize(entry.Name).X * 1.24f;
        var width = ImGui.GetContentRegionAvail().X;
        var pos = ImGui.GetCursorScreenPos();
        var right = pos + new Vector2(width, 3 * scale);
        var stacked = nameWidth + ImGui.CalcTextSize(permit + "Lv. 100").X + (entry.Owned && !boss.Final ? 44 : 16) * scale > width;
        ImGui.Dummy(new Vector2(width, Math.Max(24 * scale, line * 1.3f)));
        ImGui.GetWindowDrawList().AddText(ImGui.GetFont(), 1.24f * ImGui.GetFontSize(), pos, ImGui.GetColorU32(Vector4.One), entry.Name);
        RaidText(pos + new Vector2(nameWidth + 8 * scale, 3 * scale), width - nameWidth - 8 * scale, "Lv. 100", CompanionMuted);
        var ink = entry.Owned ? PokemonGreen : PokemonYellow;
        if (stacked) DrawGoalText(permit, ink);
        else
        {
            DrawGoalRightText(right, permit, ink);
            if (entry.Owned && !boss.Final)
                DrawSanctuaryMark(right + new Vector2(-ImGui.CalcTextSize(permit).X - 16 * scale, line / 2));
        }

        if (entry.Doubles)
        {
            ImGui.PushStyleVar(ImGuiStyleVar.CellPadding, new Vector2(4, 0) * scale);
            if (ImGui.BeginTable("SanctuaryBosses", width >= 374 * scale ? 2 : 1, ImGuiTableFlags.SizingStretchSame | ImGuiTableFlags.NoPadOuterX))
            {
                for (var i = 0; i < boss.TeamSpecies.Count; i++)
                {
                    ImGui.TableNextColumn();
                    ImGui.PushID(i);
                    var member = boss.TeamSpecies[i];
                    DrawSanctuaryMoves(SanctuarySpecies(member), SpeciesDisplayCatalog.Get(member)?.Types ?? [], boss.TeamMoves.ElementAtOrDefault(i) ?? [], true);
                    ImGui.PopID();
                }
                ImGui.EndTable();
            }
            ImGui.PopStyleVar();
        }
        else DrawSanctuaryMoves("BOSS MOVES", entry.Types, boss.Moves, false);
        ImGui.Spacing();
        DrawCompanionPanel("SanctuaryRules", new Vector2(10, 7) * scale, () =>
        {
            var raid = boss.Raid;
            var hintEnd = boss.TacticalHint.IndexOf(". ", StringComparison.Ordinal);
            if (raid is not null) DrawGoalText($"{raid.HpMultiplier}x HP · Enrage on turn {raid.EnrageTurn} · {raid.TurnLimit} turn limit", Vector4.One);
            else DrawGoalText(hintEnd < 0 ? boss.TacticalHint : boss.TacticalHint[..(hintEnd + 1)], Vector4.One);
            if (!ImGui.TreeNode("Battle rules")) return;
            DrawGoalText(entry.Doubles ? "The first two healthy Pokémon lead. Use one Bag item per turn."
                : "Your first healthy Pokémon leads. Use any medicine you own.", CompanionAccent);
            if (raid is null)
            {
                if (hintEnd >= 0) ImGui.TextWrapped(boss.TacticalHint[(hintEnd + 2)..]);
            }
            else
            {
                ImGui.TextWrapped(boss.TacticalHint);
                DrawGoalText("At 65% HP the boss gains an extra action on even turns. At 30% it gains one every turn. Each phase clears status, confusion and stat drops once. Healing never resets phases.", CompanionMuted);
                DrawGoalText("The boss has at least 350 base HP and a minimum offensive stat. Defenses stay normal. Indirect damage and healing use unscaled HP. PP refills each turn. Enrage adds 0.10x damage per turn.", CompanionMuted);
            }
            DrawGoalText("Bring up to six Pokémon. Boss wins grant no ¥ or EXP.", CompanionMuted);
            ImGui.TreePop();
        });
        if (boss.Final) DrawMewRequirements();
    }

    private void DrawSanctuaryMoves(string title, string[] types, IReadOnlyList<string> moves, bool paired)
    {
        var scale = CompanionScale;
        DrawCompanionPanel("SanctuaryMoves", new Vector2(9, 7) * scale, () =>
        {
            var width = ImGui.GetContentRegionAvail().X;
            var badges = BattleLayout.Types(width, scale, types.Length).Width;
            var inline = ImGui.CalcTextSize(title).X + 8 * scale + badges <= width;
            var start = ImGui.GetCursorPosX();
            ImGui.TextColored(CompanionAccent, title);
            if (types.Length > 0)
            {
                if (inline)
                {
                    ImGui.SameLine();
                    ImGui.SetCursorPosX(start + width - badges);
                }
                DrawTypeBadges(types, badges);
            }
            DrawMoveTiles(moves, paired);
        });
    }

    // Row order in the editor's Sanctuaries.png, independent of server ordering.
    private static readonly string[] SanctuaryTiles =
    [
        "legendary-articuno", "legendary-articunogalar", "legendary-zapdos", "legendary-zapdosgalar", "legendary-moltres", "legendary-moltresgalar", "legendary-mewtwo",
        "legendary-mew", "legendary-raikou", "legendary-entei", "legendary-suicune", "legendary-lugia", "legendary-hooh", "legendary-celebi",
        "legendary-regirock", "legendary-regice", "legendary-registeel", "legendary-latias", "legendary-latios", "legendary-kyogre", "legendary-groudon",
        "legendary-rayquaza", "legendary-jirachi", "legendary-deoxys", "legendary-uxie", "legendary-mesprit", "legendary-azelf", "legendary-dialga",
        "legendary-palkia", "legendary-heatran", "legendary-regigigas", "legendary-giratina", "legendary-cresselia", "legendary-phione", "legendary-manaphy",
        "legendary-darkrai", "legendary-shaymin", "legendary-arceus", "legendary-victini", "legendary-cobalion", "legendary-terrakion", "legendary-virizion",
        "legendary-tornadus", "legendary-thundurus", "legendary-reshiram", "legendary-zekrom", "legendary-landorus", "legendary-kyurem", "legendary-keldeo",
        "legendary-meloetta", "legendary-genesect", "legendary-xerneas", "legendary-yveltal", "legendary-zygarde", "legendary-diancie", "legendary-hoopa",
        "legendary-volcanion", "legendary-silvally", "legendary-tapukoko", "legendary-tapulele", "legendary-tapubulu", "legendary-tapufini", "legendary-solgaleolunala",
        "legendary-necrozma", "legendary-magearna", "legendary-marshadow", "legendary-zeraora", "legendary-melmetal", "legendary-zacian", "legendary-zamazenta",
        "legendary-eternatus", "legendary-urshifu", "legendary-zarude", "legendary-regieleki", "legendary-regidrago", "legendary-glastrier", "legendary-spectrier",
        "legendary-calyrex", "legendary-enamorus", "legendary-wochien", "legendary-chienpao", "legendary-tinglu", "legendary-chiyu", "legendary-koraidon",
        "legendary-miraidon", "legendary-okidogi", "legendary-munkidori", "legendary-fezandipiti", "legendary-ogerpon", "legendary-terapagos", "legendary-pecharunt",
    ];

    private const string SanctuarySheet = "MagitekMonsters.Battlefields.Sanctuaries.png";

    private static void DrawSanctuaryBackground(IDalamudTextureWrap art, int tile, Vector2 start, Vector2 size)
    {
        var crop = Math.Clamp((int)Math.Round(size.X / size.Y * 108), 1, 320);
        DrawSpriteRegion(art, new(tile % 7 * 320 + (320 - crop) / 2, tile / 7 * 108, crop, 108), start, size, uint.MaxValue, false);
    }

    private void DrawSanctuaryScene(SanctuaryEntry entry)
    {
        var scale = CompanionScale;
        var width = ImGui.GetContentRegionAvail().X;
        var height = Math.Clamp(width * .33f, 165 * scale, 205 * scale);
        var size = new Vector2(width, height);
        ImGui.Dummy(size);
        var start = ImGui.GetItemRectMin();
        var draw = ImGui.GetWindowDrawList();
        var tile = Math.Max(0, Array.IndexOf(SanctuaryTiles, entry.Boss.Id));
        if (Plugin.TextureProvider?.GetFromManifestResource(typeof(MainWindow).Assembly, SanctuarySheet)?.GetWrapOrDefault() is { } art)
            DrawSanctuaryBackground(art, tile, start, size);
        else draw.AddRectFilled(start, start + size, ImGui.GetColorU32(CompanionPanelSurface));
        var title = entry.Doubles ? "Double battle" : "Single battle";
        var corner = start + new Vector2(7, 7) * scale;
        draw.AddRectFilled(corner, corner + ImGui.CalcTextSize(title) + new Vector2(16, 10) * scale,
            ImGui.GetColorU32(new Vector4(.06f, .05f, .13f, .86f)), 3 * scale);
        draw.AddText(corner + new Vector2(8, 5) * scale, ImGui.GetColorU32(Vector4.One), title);
        var count = entry.Doubles ? entry.Boss.TeamSpecies.Count : 1;
        for (var i = 0; i < count; i++)
        {
            var species = entry.Doubles ? entry.Boss.TeamSpecies[i] : entry.Boss.Species;
            var x = width * (i + .5f) / count;
            var side = Math.Min(width / count, height * (entry.Doubles ? .64f : .71f));
            DrawPokemonImageAt(species, false, start + new Vector2(x - side / 2, height * .82f - side), new Vector2(side));
        }
        draw.AddRect(start, start + size, ImGui.GetColorU32(CompanionPanelBorder), 3 * scale);
    }
}
