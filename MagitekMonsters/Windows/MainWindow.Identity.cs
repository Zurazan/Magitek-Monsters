using System;
using System.Threading.Tasks;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using MagitekMonsters.Contracts;
using MagitekMonsters.Services;

namespace MagitekMonsters.Windows;

public sealed partial class MainWindow
{
    private string vanityDraft = string.Empty;

    private void DrawTrainerIdentity()
    {
        if (trainer is null) return;
        const string popup = "Edit vanity code";
        if (CardAccountAction(FontAwesomeIcon.At, "Vanity code", trainer.User.VanityCode ?? "Not set",
            "Edit code", CompanionMuted, busy))
        {
            vanityDraft = trainer.User.VanityCode ?? "";
            ImGui.OpenPopup(popup);
        }
        if (!ImGui.IsPopupOpen(popup) || !BeginConfirmationModal(popup)) return;
        ImGui.TextUnformatted("PERMANENT UID");
        DrawCopyableTrainerId(trainer.User.TrainerId, ImGui.GetContentRegionAvail().X);
        ImGui.Spacing(); ImGui.Separator(); ImGui.Spacing();
        ImGui.TextUnformatted("VANITY CODE");
        ImGui.TextWrapped("A free, optional alias for invitations and trainer lookups. You can change or remove it whenever you like.");
        ImGui.SetNextItemWidth(-1);
        ImGui.InputText("##VanityCode", ref vanityDraft, 15);
        var valid = TrainerUid.TryVanity(vanityDraft, out var code);
        ImGui.TextWrapped("Use 3-15 letters, numbers, underscores or hyphens. Codes are unique regardless of capitals.");
        if (trainer.User.VanityCode is not null)
        {
            ImGui.BeginDisabled(busy);
            if (DrawAccentSmallButton("Remove vanity code", CompanionMuted))
            {
                ImGui.CloseCurrentPopup();
                Run(() => SaveVanityCode(null), "Removing vanity code...");
            }
            ImGui.EndDisabled();
        }
        if (DrawConfirmationActions("Save code", CompanionAccent, busy || !valid || code == trainer.User.VanityCode))
        {
            ImGui.CloseCurrentPopup();
            Run(() => SaveVanityCode(code), "Saving vanity code...");
        }
        EndConfirmationModal();
    }

    private async Task SaveVanityCode(string? code)
    {
        var saved = await InSession(plugin.Api.SaveVanity(code));
        if (saved.TryGetProperty("changeId", out var receipt) && receipt.GetString() is { } change)
        {
            var user = trainer!.User;
            user.VanityCode = saved.TryGetProperty("vanityCode", out var value) ? value.GetString() : code;
            user.DisplayName = user.VanityCode ?? user.TrainerId;
            refreshState.CoverTrainerChange(change);
        }
        else await RefreshTrainer();
        trainerProfiles.Clear();
        SetStatus(code is null ? "Vanity code removed." : "Vanity code saved.");
    }
}
