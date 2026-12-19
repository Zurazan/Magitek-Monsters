using System;
using System.Threading.Tasks;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using MagitekMonsters.Models;
using MagitekMonsters.Services;

namespace MagitekMonsters.Windows;

public sealed partial class MainWindow
{
    private DiscordLinkDto? discordLink;
    private DateTimeOffset discordRefreshAt, discordCheckedAt, discordBackoff;
    private int lastDiscordFrame;
    private bool discordLinkError;

    private void ApplyDiscordLink(DiscordLinkDto next)
    {
        if (next is { Linked: false, DiscordId: null, RequestId: not null } && next.RequestId == discordLink?.RequestId)
            next.Code ??= discordLink.Code;
        discordLink = next;
        discordCheckedAt = ServerNow;
        discordLinkError = false;
        discordRefreshAt = next is { Linked: false, RequestId: not null, DiscordId: null }
            ? ServerNow.AddSeconds(4) : DateTimeOffset.MaxValue;
    }

    private void DrawDiscordVerification()
    {
        const string popup = "Discord verification";
        const string unlink = "Unlink Discord?";
        var now = ServerNow;
        var frame = ImGui.GetFrameCount();
        if (frame != lastDiscordFrame + 1 && now - discordCheckedAt > TimeSpan.FromSeconds(15))
            discordRefreshAt = default;
        lastDiscordFrame = frame;
        var refreshDelayed = DateTimeOffset.UtcNow < discordBackoff;
        if (initialized && !busy && !backgroundRefreshing && !refreshDelayed && now >= discordRefreshAt)
        {
            var previous = discordLink;
            discordRefreshAt = DateTimeOffset.MaxValue;
            RunBackground(async token =>
            {
                var response = await plugin.Api.GetDiscordLink(token);
                return () => ApplyDiscordLink(response);
            }, () =>
            {
                if (ReferenceEquals(previous, discordLink)) discordRefreshAt = default;
            }, until =>
            {
                if (!ReferenceEquals(previous, discordLink)) return;
                ExtendRetry(ref discordBackoff, until);
                discordLinkError = true;
                discordRefreshAt = discordLink?.ExpiresAt > ServerNow ? ServerNow.AddSeconds(10) : DateTimeOffset.MaxValue;
            }, deferLiveUpdates: false);
        }

        var link = discordLink;
        if (link?.ExpiresAt <= now) link.Code = null;
        var pending = link is { Linked: false, RequestId: not null } && link.ExpiresAt > now;
        var (status, action, color) = discordLinkError ? ("Refresh failed", "Retry", PokemonOrange)
            : link is null ? ("Checking...", "Link Discord", CompanionMuted)
            : link.Linked ? ($"Verified as @{link.Username}", "Manage", PokemonGreen)
            : pending && link.DiscordId is not null ? ($"Review @{link.Username}", "Review", PokemonYellow)
            : pending ? ("Waiting for /verify", "Continue", CompanionAccent)
            : (link.RequestId is null ? "Not linked" : "Code expired", "Link Discord", CompanionMuted);
        if (CardAccountAction(FontAwesomeIcon.Comment, popup, status, action, color,
            busy || link is null && !discordLinkError || discordLinkError && refreshDelayed))
        {
            if (discordLinkError) RefreshDiscord();
            else if (!pending && link is { Linked: false }) Run(() => ChangeDiscordLink(null, "start"), "Creating a one-time code...");
            ImGui.OpenPopup(popup);
        }
        if (!ImGui.IsPopupOpen(popup) || !BeginConfirmationModal(popup)) return;
        ImGui.TextWrapped("Verify your leaderboard identity with MM staff. Your Discord account stays off public leaderboards and cannot be used to log in.");
        if (discordLinkError) ImGui.TextColored(PokemonOrange, "Couldn't refresh Discord verification.");
        var right = ImGui.GetCursorScreenPos().X + ImGui.GetContentRegionAvail().X;
        ImGui.BeginDisabled(busy);
        if (link is null)
        {
            if (!discordLinkError) ImGui.TextDisabled("Checking Discord link...");
        }
        else if (link.Linked)
        {
            ImGui.TextWrapped($"Verified as @{link.Username} ({link.DiscordId})");
            if (DrawAccentSmallButton("Unlink Discord", CompanionMuted)) ImGui.OpenPopup(unlink);
            SameLineIfFits("Refresh", right);
        }
        else if (!pending)
        {
            if (link.RequestId is not null) ImGui.TextDisabled("Your code expired.");
            if (DrawAccentSmallButton("Link Discord", CompanionAccent))
                Run(() => ChangeDiscordLink(null, "start"), "Creating a one-time code...");
            SameLineIfFits("Refresh", right);
        }
        else if (link.DiscordId is not null)
        {
            ImGui.TextWrapped($"Link @{link.Username} ({link.DiscordId}) to trainer {trainer!.User.TrainerId}?");
            ImGui.TextColored(PokemonYellow, "Only confirm if this is your own Discord account.");
            if (DrawAccentSmallButton("Decline", CompanionMuted))
                Run(() => ChangeDiscordLink(link, "cancel"), "Declining Discord link...");
            SameLineIfFits("Confirm link", right);
            if (DrawAccentSmallButton("Confirm link", CompanionAccent))
                Run(() => ChangeDiscordLink(link, "confirm"), "Confirming Discord link...");
            SameLineIfFits("Refresh", right);
        }
        else
        {
            if (link.Code is { } code)
            {
                ImGui.TextWrapped("Copy the code and paste it into /verify in Magitek Industries. Return here to confirm. Never share the code with anyone.");
                if (DrawAccentSmallButton("Copy code", CompanionAccent))
                {
                    ImGui.SetClipboardText(code);
                    SetStatus("Verification code copied.");
                }
                SameLineIfFits("Cancel", right);
            }
            else ImGui.TextWrapped("Waiting for /verify. If you lost the code, cancel and start again.");
            if (DrawAccentSmallButton("Cancel", CompanionMuted))
                Run(() => ChangeDiscordLink(link, "cancel"), "Cancelling verification...");
            SameLineIfFits("Refresh", right);
        }
        ImGui.BeginDisabled(refreshDelayed);
        if (DrawAccentSmallButton("Refresh##Discord", CompanionMuted)) RefreshDiscord();
        ImGui.EndDisabled();
        ImGui.EndDisabled();
        if (link?.ExpiresAt is { } expires && expires > now)
            ImGui.TextDisabled($"Expires in {(expires - now):m\\:ss}");
        if (link?.Linked == true && ImGui.IsPopupOpen(unlink) && BeginConfirmationModal(unlink))
        {
            ImGui.TextWrapped($"Remove @{link.Username} from this trainer? Your game progress and leaderboard scores will stay the same.");
            if (DrawConfirmationActions("Unlink", PokemonOrange, busy))
            {
                ImGui.CloseCurrentPopup();
                Run(() => ChangeDiscordLink(link, "unlink"), "Unlinking Discord...");
            }
            EndConfirmationModal();
        }
        DrawConfirmationActions(null, CompanionMuted, cancelLabel: "Close");
        EndConfirmationModal();

        void RefreshDiscord() => Run(async () =>
        {
            try { ApplyDiscordLink(await InSession(plugin.Api.GetDiscordLink(disposeCancellation.Token))); }
            catch (ApiException ex) when (ex.StatusCode == 429)
            {
                ExtendRetry(ref discordBackoff, ApiRetry.BackgroundRetryAt(DateTimeOffset.UtcNow, ex, 10));
                throw;
            }
        }, "Checking Discord link...");
    }

    private async Task ChangeDiscordLink(DiscordLinkDto? previous, string action)
    {
        try
        {
            var next = previous is null
                ? await InSession(plugin.Api.StartDiscordLink())
                : await InSession(plugin.Api.RespondDiscordLink(action, previous.RequestId!, previous.DiscordId));
            ApplyDiscordLink(next);
            SetStatus(action switch
            {
                "confirm" => "Discord verified.",
                "cancel" => "Verification cancelled.",
                "unlink" => "Discord link removed.",
                _ => "Code ready."
            });
        }
        catch (Services.StaleSessionException) { throw; }
        catch
        {
            discordRefreshAt = default;
            throw;
        }
    }
}
