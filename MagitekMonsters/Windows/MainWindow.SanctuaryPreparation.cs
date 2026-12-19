using System;
using System.Linq;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using MagitekMonsters.Models;
using MagitekMonsters.Services;

namespace MagitekMonsters.Windows;

public sealed partial class MainWindow
{
    private void DrawSanctuaryPreparation(SanctuaryEntry entry)
    {
        var scale = CompanionScale;
        var wide = ImGui.GetContentRegionAvail().X >= 705 * scale;
        ImGui.PushStyleVar(ImGuiStyleVar.CellPadding, new Vector2(7, 0) * scale);
        if (ImGui.BeginTable("SanctuaryPreparation", wide ? 2 : 1, ImGuiTableFlags.SizingStretchSame | ImGuiTableFlags.NoPadOuterX))
        {
            ImGui.TableNextColumn();
            DrawSanctuaryDetails(entry);
            ImGui.TableNextColumn();
            var party = trainer!.Party;
            var full = party.Count > 0 && party.All(p => p.Vitals is { MaxHp: > 0 } hp && hp.Hp == hp.MaxHp);
            var position = ImGui.GetCursorScreenPos();
            var width = ImGui.GetContentRegionAvail().X;
            ImGui.TextColored(CompanionAccent, $"YOUR PARTY · {party.Count}/6");
            if (full) DrawGoalRightText(position + new Vector2(width, 0), "Full HP", PokemonGreen);
            ImGui.PushStyleVar(ImGuiStyleVar.CellPadding, new Vector2(4, 3) * scale);
            if (ImGui.BeginTable("SanctuaryParty", width >= 328 * scale ? 3 : 2, ImGuiTableFlags.SizingStretchSame | ImGuiTableFlags.NoPadOuterX))
            {
                var leads = entry.Doubles ? 2 : 1;
                foreach (var pokemon in party.OrderBy(p => p.PartySlot))
                {
                    ImGui.TableNextColumn();
                    var leading = leads > 0 && pokemon.Vitals?.Hp != 0;
                    if (leading) leads--;
                    DrawSanctuaryMember(pokemon, leading);
                }
                ImGui.EndTable();
            }
            ImGui.PopStyleVar();
            ImGui.Spacing();
            DrawSanctuaryReward(entry, true);
            ImGui.Spacing();
            ImGui.TextWrapped(entry.Doubles ? "Use your current party and one Bag item per turn." : "Use your current party and any medicine you own.");
            DrawGoalText("Boss wins grant no ¥ or EXP. Catching, fleeing, losing or letting the encounter expire ends the attempt.", CompanionMuted);
            DrawPveDefeatNotice(party);
            ImGui.EndTable();
        }
        ImGui.PopStyleVar();

        ImGui.Spacing();
        ImGui.Separator();
        var reason = SanctuaryChallengeRestriction(entry);
        if (reason is not null) DrawGoalText(reason, PokemonOrange);
        var available = ImGui.GetContentRegionAvail().X;
        var enter = Math.Min(210 * scale, available);
        var start = ImGui.GetCursorPosX();
        if (DrawAccentButton("< Back to Sanctuaries", new Vector2(Math.Min(170 * scale, available), 36 * scale), CompanionMuted))
            sanctuaryPreparation = false;
        if (available >= enter + 170 * scale + ImGui.GetStyle().ItemSpacing.X)
        {
            ImGui.SameLine();
            ImGui.SetCursorPosX(start + available - enter);
        }
        ImGui.BeginDisabled(busy || reason is not null);
        if (DrawAccentButton("Enter Sanctuary", new Vector2(enter, 36 * scale), PokemonRed))
        {
            var id = entry.Boss.Id;
            var ids = trainer!.Party.OrderBy(p => p.PartySlot).Select(p => p.Id).ToArray();
            var capture = entry.CaptureSpecies.Count > 1 ? entry.CaptureSpecies[sanctuaryCaptureIndex] : null;
            Run(async () =>
            {
                await InSession(StartBattle(id, "standard", null, ids, sanctuaryCaptureSpecies: capture));
                refreshState.Trainer();
                sanctuaryPreparation = false;
            }, "Entering the Sanctuary...");
        }
        ImGui.EndDisabled();
    }

    private void DrawSanctuaryMember(PokemonDto pokemon, bool leading)
    {
        var scale = CompanionScale;
        var line = ImGui.GetTextLineHeight();
        var size = new Vector2(ImGui.GetContentRegionAvail().X, 89 * scale + 3 * line);
        ImGui.Dummy(size);
        var top = ImGui.GetItemRectMin();
        var draw = ImGui.GetWindowDrawList();
        draw.AddRectFilled(top, top + size, ImGui.GetColorU32(CompanionPanelSurface), 3 * scale);
        draw.AddRect(top, top + size, ImGui.GetColorU32(CompanionPanelBorder), 3 * scale);
        var vitals = pokemon.Vitals;
        DrawPokemonIconAt(pokemon.Appearance, pokemon.Shiny, top + new Vector2(size.X / 2 - 27 * scale, 6 * scale), new Vector2(54 * scale), pokemon.Gender, vitals?.Hp == 0);
        var name = pokemon.Nickname.Length > 0 ? pokemon.Nickname : SpeciesDisplayCatalog.Name(pokemon.Appearance);
        Write(name, 0, Vector4.One);
        Write((leading ? "Lead · " : "") + $"Lv. {pokemon.Level}", 1, leading ? PokemonYellow : CompanionMuted);
        var hp = vitals is { MaxHp: > 0 } ? Math.Clamp((float)vitals.Hp / vitals.MaxHp, 0, 1) : 0;
        var color = hp > .5f ? PokemonGreen : hp > .2f ? PokemonYellow : PokemonRed;
        Write(vitals is null ? "HP unavailable" : vitals.Hp == 0 ? "Fainted" : $"{vitals.Hp}/{vitals.MaxHp} HP {vitals.Status}".TrimEnd(),
            2, vitals is null ? CompanionMuted : color);
        var bar = top + new Vector2(12 * scale, size.Y - 10 * scale);
        var width = size.X - 24 * scale;
        draw.AddRectFilled(bar, bar + new Vector2(width, 4 * scale), ImGui.GetColorU32(new Vector4(.06f, .07f, .10f, 1)), scale);
        if (hp > 0) draw.AddRectFilled(bar, bar + new Vector2(width * hp, 4 * scale), ImGui.GetColorU32(color), scale);
        if (ImGui.IsItemHovered()) ImGui.SetTooltip($"{name} · {SpeciesDisplayCatalog.Name(pokemon.Appearance)}");

        void Write(string label, int row, Vector4 ink)
        {
            var x = Math.Max(5 * scale, (size.X - ImGui.CalcTextSize(label).X) / 2);
            RaidText(top + new Vector2(x, 64 * scale + row * (line + 3 * scale)), size.X - 2 * x, label, ink);
        }
    }

    private void DrawSanctuaryReward(SanctuaryEntry entry, bool preparing)
    {
        var scale = CompanionScale;
        var captures = entry.CaptureSpecies;
        var choice = preparing && captures.Count > 1;
        if (choice)
        {
            var names = captures.Select(SanctuarySpecies).ToArray();
            sanctuaryCaptureIndex = Math.Clamp(sanctuaryCaptureIndex, 0, captures.Count - 1);
            ImGui.TextColored(CompanionAccent, "Choose your encounter");
            ImGui.SetNextItemWidth(-1);
            ImGui.Combo("##SanctuaryCaptureChoice", ref sanctuaryCaptureIndex, names, names.Length);
        }
        var species = captures[choice ? sanctuaryCaptureIndex : 0];
        var name = preparing || captures.Count == 1 ? SanctuarySpecies(species) : string.Join(" or ", captures.Select(SanctuarySpecies));
        DrawCompanionPanel("SanctuaryReward", new Vector2(10, 8) * scale, () =>
        {
            if (preparing) DrawPokemonIcon(species, false, new Vector2(44 * scale));
            else
            {
                for (var i = 0; i < captures.Count; i++)
                {
                    if (i > 0) ImGui.SameLine();
                    DrawPokemonIcon(captures[i], false, new Vector2(44 * scale));
                }
            }
            ImGui.SameLine();
            ImGui.BeginGroup();
            DrawGoalText($"After victory · {name} Lv. {entry.Boss.CaptureLevel}", PokemonGreen);
            DrawGoalText("One wild encounter per win. Bring Poké Balls.", CompanionMuted);
            ImGui.EndGroup();
        });
    }
}
