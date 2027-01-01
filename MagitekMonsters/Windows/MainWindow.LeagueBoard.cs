using System;
using System.Linq;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using MagitekMonsters.Models;
using MagitekMonsters.Services;

namespace MagitekMonsters.Windows;

public sealed partial class MainWindow
{
    private static void DrawPveBoard(int count, Action<int, float> row, Action detail)
    {
        var scale = CompanionScale;
        var grid = PvePresentation.Board(ImGui.GetContentRegionAvail().X, scale, count);
        if (grid.Split)
        {
            if (!ImGui.BeginTable("PveBoard", 2, ImGuiTableFlags.SizingStretchProp | ImGuiTableFlags.NoPadOuterX)) return;
            ImGui.TableSetupColumn("Opponents", ImGuiTableColumnFlags.WidthStretch, .31f);
            ImGui.TableSetupColumn("Matchup", ImGuiTableColumnFlags.WidthStretch, .69f);
            ImGui.TableNextColumn();
        }
        ImGui.PushStyleVar(ImGuiStyleVar.CellPadding, new Vector2(3, 2.5f) * scale);
        if (ImGui.BeginTable("PveList", grid.ListColumns, ImGuiTableFlags.SizingStretchSame | ImGuiTableFlags.NoPadOuterX))
        {
            for (var index = 0; index < count; index++)
            {
                ImGui.TableNextColumn();
                row(index, grid.RowHeight);
            }
            ImGui.EndTable();
        }
        ImGui.PopStyleVar();
        if (grid.Split) ImGui.TableNextColumn();
        detail();
        if (grid.Split) ImGui.EndTable();
    }

    private bool DrawPveRow(OpponentDto opponent, bool selected, bool cleared, string? reason, float height, RegionalMilestoneDto? badge = null)
    {
        var state = cleared ? badge is null ? "Cleared" : "Earned" : reason is null ? "Ready" : "Locked";
        var format = opponent.GameType == "doubles" ? "Doubles" : $"Lv. {opponent.RecommendedLevel}";
        return DrawPveListItem(opponent.Id, opponent.Name, PvePartner(opponent), $"{state} · {format}",
            cleared ? PokemonGreen : reason is null ? CompanionAccent : CompanionMuted, selected, height, reason, badge, cleared);
    }

    private static string PvePartner(OpponentDto opponent) =>
        opponent.Ace.Length > 0 ? opponent.Ace : opponent.TeamSpecies.LastOrDefault() ?? "";

    private bool DrawPveListItem(string id, string name, string species, string label, Vector4 color,
        bool selected, float height, string? tooltip = null, RegionalMilestoneDto? badge = null, bool earned = false)
    {
        var clicked = DrawPveCardSurface("Choice##" + id, height, selected, out var min, out var max, out _);
        if (!ImGui.IsItemVisible()) return clicked;
        var scale = CompanionScale;
        var icon = Math.Min(height - 8 * scale, (max.X - min.X) * .24f);
        var origin = min + new Vector2(8 * scale, (height - icon) / 2);
        if (badge is not null) DrawAchievementIconAt("league:" + badge.Id, origin + new Vector2(icon * .1f), new(icon * .8f), earned);
        else if (species.Length > 0) DrawPokemonIconAt(species, false, origin, new(icon));
        var x = origin.X + icon + 6 * scale;
        var width = max.X - x - 5 * scale;
        var y = min.Y + height / 2;
        RaidText(new(x, y - ImGui.GetTextLineHeight() - scale), width, name, Vector4.One);
        RaidText(new(x, y + scale), width, label, color);
        if (ImGui.IsItemHovered())
            ImGui.SetTooltip($"{name}\n{label}" + (badge is null ? "" : "\n" + badge.Name) + (tooltip is null ? "" : "\n" + tooltip));
        return clicked;
    }

    private static Vector2 PveTile(Vector2 size, bool highlighted = false)
    {
        ImGui.Dummy(size);
        var min = ImGui.GetItemRectMin();
        var max = ImGui.GetItemRectMax();
        var draw = ImGui.GetWindowDrawList();
        draw.AddRectFilled(min, max, ImGui.GetColorU32(highlighted ? CompanionPanelSurface : CompanionSurface), 4 * CompanionScale);
        draw.AddRect(min, max, ImGui.GetColorU32(highlighted ? CompanionAccent with { W = .45f } : CompanionPanelBorder), 4 * CompanionScale);
        return min;
    }

    private static void DrawPveOpponentHeader(string role, string name, string format, int level)
    {
        var scale = CompanionScale;
        var line = ImGui.GetTextLineHeight();
        var size = new Vector2(ImGui.GetContentRegionAvail().X, 26 * scale + 2 * line);
        var min = PveTile(size, true);
        var left = min.X + 12 * scale;
        var right = min.X + size.X - 12 * scale;
        var top = min.Y + 9 * scale;
        var bottom = top + line + 4 * scale;
        var recommended = size.X >= 365 * scale ? $"Recommended Lv. {level}" : $"Lv. {level}";
        var formatWidth = ImGui.CalcTextSize(format).X;
        var levelWidth = ImGui.CalcTextSize(recommended).X;
        var nameWidth = Math.Max(1, right - left - levelWidth - 8 * scale);
        RaidText(new(left, top), right - left - formatWidth - 8 * scale, role.ToUpperInvariant(), CompanionAccent);
        RaidText(new(right - formatWidth, top), formatWidth, format, format == "Double battle" ? PokemonOrange : Vector4.One);
        RaidText(new(right - levelWidth, bottom + 2 * scale), levelWidth, recommended, CompanionMuted);
        var draw = ImGui.GetWindowDrawList();
        var ratio = Math.Clamp(nameWidth / Math.Max(1, ImGui.CalcTextSize(name).X), .85f, 1.18f);
        draw.PushClipRect(new(left, bottom), new(left + nameWidth, min.Y + size.Y), true);
        draw.AddText(ImGui.GetFont(), ImGui.GetFontSize() * ratio, new(left, bottom), ImGui.GetColorU32(ImGuiCol.Text), name);
        draw.PopClipRect();
        if (ImGui.IsItemHovered()) ImGui.SetTooltip($"{role}\n{name}\n{format} / Recommended Lv. {level}");
    }

    private void DrawPveMatchup(OpponentDto opponent, string reward, bool doublesEnabled = true, bool compact = false, CircuitLineupDto? lineup = null)
    {
        var role = opponent.TrainerClass;
        if (opponent.Specialty.Length > 0) role = role.Length > 0 ? role + " · " + opponent.Specialty : opponent.Specialty;
        DrawPveOpponentHeader(role, opponent.Name, doublesEnabled && opponent.GameType == "doubles" ? "Double battle" : "Single battle", opponent.RecommendedLevel);
        if (lineup is not null) ImGui.TextColored(CompanionAccent, "Rematch lineup");
        DrawPveTypedTeam("OpponentTeam", lineup?.TeamSpecies ?? opponent.TeamSpecies, opponent.Ace, compact);
        DrawCompanionPanel("MatchupNotes", new Vector2(11, 8) * CompanionScale, () =>
        {
            var bag = opponent.BagLimit is int limit ? $"Bag ×{limit}" : "Unlimited bag";
            var rewards = $"{PveRewardLabel(opponent)} · {bag}";
            var width = ImGui.GetContentRegionAvail().X;
            var right = ImGui.GetCursorScreenPos().X + width;
            ImGui.PushStyleColor(ImGuiCol.Text, CompanionAccent);
            ImGui.TextWrapped(reward);
            ImGui.PopStyleColor();
            var amount = ImGui.CalcTextSize(rewards).X;
            if (ImGui.GetItemRectMax().X + 8 * CompanionScale + amount <= right)
            {
                ImGui.SameLine();
                ImGui.SetCursorScreenPos(new(right - amount, ImGui.GetCursorScreenPos().Y));
            }
            ImGui.PushStyleColor(ImGuiCol.Text, PokemonYellow);
            ImGui.TextWrapped(rewards);
            ImGui.PopStyleColor();
            if (!compact) DrawPveTactics(opponent, lineup);
        });
    }

    private string PveRewardLabel(OpponentDto opponent)
    {
        var prize = $"¥ {opponent.RewardCurrency:N0}";
        if (opponent.RewardExperience <= 0) return prize;
        return $"{prize} · EXP varies by level{(InventoryCount("expshare") > 0 ? " (×2)" : "")}";
    }

    private static void DrawPveTactics(OpponentDto opponent, CircuitLineupDto? lineup = null)
    {
        var hint = lineup?.TacticalHint ?? opponent.TacticalHint;
        if (hint.Length > 0) ImGui.TextWrapped(hint);
    }

    private void DrawPveParty(bool compact = false)
    {
        var scale = CompanionScale;
        var width = ImGui.GetContentRegionAvail().X;
        ImGui.Separator();
        var start = ImGui.GetCursorScreenPos();
        ImGui.TextColored(CompanionAccent, "YOUR PARTY");
        var count = $"{trainer!.Party.Count} Pokémon";
        var tail = ImGui.CalcTextSize(count).X;
        if (width > tail + 110 * scale) RaidText(new(start.X + width - tail, start.Y), tail, count, CompanionMuted);
        var columns = compact && width >= 792 * scale ? 6 : width >= 585 * scale ? 3 : width >= 380 * scale ? 2 : 1;
        ImGui.PushStyleVar(ImGuiStyleVar.CellPadding, new Vector2(3, 2.5f) * scale);
        if (ImGui.BeginTable("PveParty", columns, ImGuiTableFlags.SizingStretchSame | ImGuiTableFlags.NoPadOuterX))
        {
            foreach (var member in GetOrderedParty())
                DrawPvePartyMember(member.Appearance, member.Shiny, member.Nickname, CompanionVital(member), member.Level, member.Gender, compact);
            ImGui.EndTable();
        }
        ImGui.PopStyleVar();
    }

    private void DrawPvePartyMember(string species, bool shiny, string name, LeagueVitalDto? vital, int? level, string? gender, bool compact = false)
    {
        ImGui.TableNextColumn();
        var scale = CompanionScale;
        var icon = (compact ? 30 : 48) * scale;
        var line = ImGui.GetTextLineHeight();
        var size = new Vector2(ImGui.GetContentRegionAvail().X, compact ? Math.Max(48 * scale, 2 * line + 19 * scale) : 60 * scale);
        var min = PveTile(size);
        if (!ImGui.IsItemVisible()) return;
        DrawPokemonIconAt(species, shiny, min + new Vector2(6 * scale, (size.Y - icon) / 2), new(icon), gender, vital?.Hp == 0);
        var left = min.X + icon + 12 * scale;
        var width = Math.Max(1, size.X - icon - 20 * scale);
        var top = min.Y + 7 * scale;
        var label = level.HasValue ? $"Lv. {level}" : "";
        var visibleLevel = compact ? "" : label;
        var tail = ImGui.CalcTextSize(visibleLevel).X;
        RaidText(new(left, top), width - tail - 4 * scale, name.Length > 0 ? name : species, Vector4.One);
        RaidText(new(left + width - tail, top), tail, visibleLevel, CompanionMuted);
        var hp = vital is null ? "HP unavailable" : $"{vital.Hp}/{vital.MaxHp} HP{HealthStatus(vital)}";
        var ratio = vital is { MaxHp: > 0 } ? Math.Clamp((float)vital.Hp / vital.MaxHp, 0, 1) : 0;
        var bar = new Vector2(left, compact ? top + line + 4 * scale : min.Y + 28 * scale);
        var draw = ImGui.GetWindowDrawList();
        draw.AddRectFilled(bar, bar + new Vector2(width, 4 * scale), ImGui.GetColorU32(ImGuiCol.WindowBg));
        if (ratio > 0) draw.AddRectFilled(bar, bar + new Vector2(width * ratio, 4 * scale),
            ImGui.GetColorU32(ratio <= .2f ? PokemonRed : ratio <= .5f ? PokemonYellow : PokemonGreen));
        RaidText(new(left, bar.Y + 7 * scale), width, hp, vital?.Hp == 0 ? PokemonOrange : CompanionMuted);
        if (ImGui.IsItemHovered() && (compact || vital is not null))
        {
            var title = compact && label.Length > 0 ? $"{name} · {label}" : name;
            var moves = vital is null ? "" : "\n" + string.Join("\n", vital.Moves.Select(move => $"{move.Name}   {move.Pp}/{move.MaxPp} PP"));
            ImGui.SetTooltip($"{title} / {hp}{moves}");
        }
    }

    private static void PveWarning(string reason)
    {
        ImGui.PushStyleColor(ImGuiCol.Text, PokemonYellow);
        ImGui.TextWrapped(reason);
        ImGui.PopStyleColor();
    }

    private static bool PveAction(string note, string action, bool disabled, bool compact = false)
    {
        var scale = CompanionScale;
        var width = ImGui.GetContentRegionAvail().X;
        var button = Math.Max((compact ? 120 : 200) * scale, ImGui.CalcTextSize(action).X + 22 * scale);
        var inline = width >= ImGui.CalcTextSize(note).X + button + 12 * scale;
        var right = ImGui.GetCursorScreenPos().X + width;
        if (inline) ImGui.AlignTextToFramePadding();
        ImGui.TextWrapped(note);
        if (inline)
        {
            ImGui.SameLine();
            ImGui.SetCursorScreenPos(new(right - button, ImGui.GetCursorScreenPos().Y));
        }
        ImGui.BeginDisabled(disabled);
        var clicked = DrawAccentButton(action, new(inline ? button : -1, 36 * scale), CompanionAccent);
        ImGui.EndDisabled();
        return clicked;
    }
}
