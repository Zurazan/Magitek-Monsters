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
    private string factoryViewKey = string.Empty;
    private readonly List<string> factoryPicks = [];
    private string factorySwapOut = string.Empty;
    private string factorySwapIn = string.Empty;

    private void DrawFactory(FrontierRunDto run, bool drafting)
    {
        var key = $"{trainer!.User.Id}:{run.Id}:{run.Revision}";
        if (factoryViewKey != key)
        {
            factoryViewKey = key;
            frontierFocus = 0;
            factoryPicks.Clear();
            factorySwapOut = factorySwapIn = string.Empty;
        }

        if (drafting)
        {
            DrawFrontierPicker(run.Offers, true);
            var remaining = 3 - factoryPicks.Count;
            if (FrontierRunActions(remaining == 0 ? "Start Factory run" : $"Choose {remaining} more", remaining != 0))
            {
                var picks = factoryPicks.ToArray();
                Run(() => ConfirmFactory(picks), "Saving your Factory team...");
            }
            return;
        }

        ImGui.BeginDisabled(busy);
        FrontierLine("YOUR RENTALS", "One optional swap");
        DrawFactoryRow(run.Team, false);
        FrontierLine("OPPONENT'S RENTALS", "Choose one from each team to swap");
        DrawFactoryRow(run.Offers, true);
        ImGui.EndDisabled();

        var outgoing = run.Team.FirstOrDefault(entry => entry.Id == factorySwapOut);
        var incoming = run.Offers.FirstOrDefault(entry => entry.Id == factorySwapIn);
        var focus = incoming ?? outgoing ?? run.Team.FirstOrDefault();
        if (focus is not null) DrawFrontierDetails(focus.Pokemon, false);

        var swapping = factorySwapOut.Length > 0 || factorySwapIn.Length > 0;
        var error = swapping ? FactoryPresentation.SwapError(run, factorySwapOut, factorySwapIn) : "";
        if (swapping)
        {
            var right = ImGui.GetCursorScreenPos().X + ImGui.GetContentRegionAvail().X;
            ImGui.AlignTextToFramePadding();
            if (error.Length > 0) DrawGoalText(error, PokemonYellow);
            else DrawGoalText($"Swap {outgoing!.Pokemon.DisplaySpecies} for {incoming!.Pokemon.DisplaySpecies}", CompanionAccent);
            var width = ImGui.CalcTextSize("Cancel swap").X + 20 * CompanionScale;
            if (right - ImGui.GetItemRectMax().X > width + ImGui.GetStyle().ItemSpacing.X)
                ImGui.SameLine(0, right - width - ImGui.GetItemRectMax().X);
            ImGui.BeginDisabled(busy);
            if (DrawCompanionSegment("Cancel swap", false, width)) factorySwapOut = factorySwapIn = string.Empty;
            ImGui.EndDisabled();
        }
        if (!FrontierRunActions(swapping ? "Swap and continue" : "Keep team and continue", error.Length > 0)) return;
        if (swapping) Run(() => ContinueFactory(outgoing!.Id, incoming!.Id), "Saving your rental swap...");
        else Run(ContinueFrontier, "Starting the next Factory fight...");
    }

    private void DrawFactoryRow(IReadOnlyList<FrontierMemberDto> entries, bool offers)
    {
        if (entries.Count == 0)
        {
            DrawGoalText("No rentals are available.", CompanionMuted);
            return;
        }
        var scale = CompanionScale;
        var width = ImGui.GetContentRegionAvail().X;
        var horizontal = width >= 655 * scale || width < 365 * scale;
        var columns = horizontal && width < 365 * scale ? 1 : FactoryPresentation.Columns(width, scale);
        ImGui.PushStyleVar(ImGuiStyleVar.CellPadding, new Vector2(4, 3) * scale);
        if (ImGui.BeginTable(offers ? "FactoryOffers" : "FactoryCurrent", columns, ImGuiTableFlags.SizingStretchSame | ImGuiTableFlags.NoPadOuterX))
        {
            for (var i = 0; i < entries.Count; i++)
            {
                ImGui.TableNextColumn();
                var entry = entries[i];
                var selected = (offers ? factorySwapIn : factorySwapOut) == entry.Id;
                ImGui.PushID(entry.Id);
                if (DrawFrontierMember(entry.Pokemon, !offers && i == 0 ? "LEAD" : "", selected, horizontal))
                {
                    if (offers) factorySwapIn = selected ? string.Empty : entry.Id;
                    else factorySwapOut = selected ? string.Empty : entry.Id;
                }
                ImGui.PopID();
            }
            ImGui.EndTable();
        }
        ImGui.PopStyleVar();
    }

    private async Task BeginFactoryDraft(string bracket)
    {
        trainer!.FrontierRun = await InSession(plugin.Api.DraftFactory(bracket));
        trainer.ActiveTrainerBattle = battle = null;
        refreshState.Trainer();
        SetStatus("Factory draft saved. Choose three rentals in lead order.");
    }
    private async Task ConfirmFactory(string[] ids)
    {
        var run = trainer!.FrontierRun!;
        ApplyCheckpointBattle(await InSession(plugin.Api.PickFactory(run.Id, run.Revision, ids)));
        SetStatus("Factory team saved. Your first fight is ready.");
    }
    private async Task ContinueFactory(string outgoing, string incoming)
    {
        var run = trainer!.FrontierRun!;
        ApplyCheckpointBattle(await InSession(plugin.Api.NextFrontier(run.Id, run.Revision, outgoing, incoming)));
        SetStatus("Rental swap saved. Your team is fully healed.");
    }
}
