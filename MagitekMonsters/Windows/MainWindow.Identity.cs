using System;
using System.Threading.Tasks;
using Dalamud.Bindings.ImGui;
using MagitekMonsters.Contracts;
using MagitekMonsters.Services;

namespace MagitekMonsters.Windows;

public sealed partial class MainWindow
{
    private string identityDraftOwner = string.Empty;
    private string vanityDraft = string.Empty;

    private void DrawTrainerIdentity()
    {
        if (trainer is null) return;
        if (identityDraftOwner != trainer.User.Id)
        {
            identityDraftOwner = trainer.User.Id;
            vanityDraft = trainer.User.VanityCode ?? string.Empty;
        }
        ImGui.TextUnformatted("PERMANENT UID");
        DrawCopyableTrainerId(trainer.User.TrainerId, ImGui.GetContentRegionAvail().X);
        ImGui.Spacing(); ImGui.Separator(); ImGui.Spacing();
        ImGui.TextUnformatted("VANITY CODE");
        ImGui.TextWrapped("A free, optional alias for invitations and trainer lookups. You can change or remove it whenever you like.");
        ImGui.SetNextItemWidth(Math.Min(300 * CompanionScale, ImGui.GetContentRegionAvail().X));
        ImGui.InputText("##VanityCode", ref vanityDraft, 15);
        var valid = TrainerUid.TryVanity(vanityDraft, out var code);
        ImGui.TextWrapped("Use 3-15 letters, numbers, underscores or hyphens. Codes are unique regardless of capitals.");
        var actionStart = ImGui.GetCursorPosX();
        var actionWidth = ImGui.GetContentRegionAvail().X;
        ImGui.BeginDisabled(busy || !valid || code == trainer.User.VanityCode);
        if (DrawAccentSmallButton("Save vanity code", CompanionAccent)) Run(() => SaveVanityCode(code), "Saving vanity code...");
        ImGui.EndDisabled();
        if (trainer.User.VanityCode is not null)
        {
            if (ImGui.GetItemRectSize().X + ImGui.GetStyle().ItemSpacing.X + ImGui.CalcTextSize("Remove").X + ImGui.GetStyle().FramePadding.X * 2 <= actionWidth) ImGui.SameLine();
            else ImGui.SetCursorPosX(actionStart);
            ImGui.BeginDisabled(busy);
            if (DrawAccentSmallButton("Remove", CompanionMuted)) Run(() => SaveVanityCode(null), "Removing vanity code...");
            ImGui.EndDisabled();
        }
    }

    private async Task SaveVanityCode(string? code)
    {
        await InSession(plugin.Api.SaveVanity(code));
        try { trainer = await InSession(plugin.Api.GetMe()); }
        catch (StaleSessionException) { throw; }
        catch (Exception) { throw new ApiException(409, "Your code was saved. Refresh your trainer data to see it.", "mutation_committed"); }
        identityDraftOwner = string.Empty;
        trainerProfiles.Clear();
        SetStatus(code is null ? "Vanity code removed." : "Vanity code saved.");
    }
}
