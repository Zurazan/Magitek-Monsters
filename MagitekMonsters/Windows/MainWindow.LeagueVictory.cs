using System;
using System.Linq;
using System.Numerics;
using System.Threading;
using System.Threading.Tasks;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Textures;
using Dalamud.Interface.Textures.TextureWraps;
using MagitekMonsters.Models;
using MagitekMonsters.Services;

namespace MagitekMonsters.Windows;

public sealed partial class MainWindow
{
    private bool showVictory, victoryNames = true, victoryItems = true, victoryUid, imageOnly;
    private string? savedVictory;
    private Task<(IDalamudTextureWrap Texture, byte[] Pixels)>? victoryRender;

    private void ClearVictory()
    {
        if (victoryRender is { } task)
            _ = task.ContinueWith(t =>
            {
                if (t.IsCompletedSuccessfully) t.Result.Texture.Dispose();
                else _ = t.Exception;
            }, TaskScheduler.Default);
        victoryRender = null;
        savedVictory = null;
    }

    private void StartVictory(LeagueVictoryDto win)
    {
        var player = trainer!;
        var title = TrainerCard.Resolve(player, player.Collection.TrainerCard ?? new(), regionalLeagues).Title.Name;
        var identity = victoryUid ? player.User.TrainerId : player.User.VanityCode ?? "Trainer";
        var circuit = regionalLeagues.FirstOrDefault(r => r.Id == win.RegionId)?.Circuits.FirstOrDefault(c => c.Id == win.CircuitId);
        string[] badges = win.RegionId == "community" && TrainerCard.CommunityRibbon(win.CircuitId + "-champion") is { } ribbon
            ? [plugin.Assets.Achievement(ribbon.Id)]
            : circuit?.MilestoneIds.Take(12).Select(id => plugin.Assets.Achievement("league:" + id)).ToArray() ?? [];
        var members = win.Team.Take(6).Select(p =>
        {
            var appearance = new PokemonDto { Species = p.Species, Form = p.Form }.Appearance;
            var path = plugin.Assets.PokemonFront(appearance, p.Shiny, p.Gender);
            return new VictorySprite(p, path, plugin.Assets.PokemonPortraitRows(path),
                p.HeldItem.Length == 0 ? "" : TradingItemName(p.HeldItem), ItemArtworkPath(p.HeldItem));
        }).ToArray();
        var names = victoryNames;
        var items = victoryItems;
        victoryRender = Task.Run(async () =>
        {
            var pixels = LeaguePortrait.Render(win, identity, title, badges, members, names, items);
            var tex = await Plugin.TextureProvider.CreateFromRawAsync(RawImageSpecification.Rgba32(LeaguePortrait.Width, LeaguePortrait.Height),
                pixels, "Magitek Monsters League portrait", CancellationToken.None).ConfigureAwait(false);
            return (tex, pixels);
        });
    }

    private void DrawLeagueVictory(LeagueVictoryDto win)
    {
        if (!imageOnly)
        {
            if (DrawAccentSmallButton("< Battle results", CompanionAccent)) { showVictory = false; ClearVictory(); return; }
            ImGui.SameLine();
            ImGui.TextColored(PokemonGreen, "Champion defeated!");
        }
        if (victoryRender is null) StartVictory(win);
        var task = victoryRender!;
        var avail = ImGui.GetContentRegionAvail();
        var footer = imageOnly ? 0 : ImGui.GetFrameHeightWithSpacing() * (avail.X < 620 * CompanionScale ? 3 : 2);
        var ratio = Math.Max(.05f, Math.Min(avail.X / LeaguePortrait.Width, (avail.Y - footer) / LeaguePortrait.Height));
        var size = new Vector2(LeaguePortrait.Width, LeaguePortrait.Height) * ratio;
        if (task.IsCompletedSuccessfully)
        {
            ImGui.Image(task.Result.Texture.Handle, size);
            if (imageOnly)
            {
                if (ImGui.IsItemClicked() || ImGui.IsKeyPressed(ImGuiKey.Escape)) imageOnly = false;
                return;
            }
        }
        else
        {
            ImGui.TextUnformatted(task.IsCompleted ? "Could not render this card." : "Preparing your Hall of Fame card...");
            if (task.IsCompleted && ImGui.Button("Retry")) ClearVictory();
            return;
        }
        var changed = ImGui.Checkbox("Nicknames", ref victoryNames);
        ImGui.SameLine(); changed |= ImGui.Checkbox("Held items", ref victoryItems);
        ImGui.SameLine(); changed |= ImGui.Checkbox("Trainer UID", ref victoryUid);
        if (ImGui.IsItemHovered()) ImGui.SetTooltip("Show your permanent UID. When off, the card shows your vanity code or just Trainer.");
        if (changed) { ClearVictory(); return; }
        if (avail.X >= 620 * CompanionScale) ImGui.SameLine();
        if (ImGui.Button("Image only")) imageOnly = true;
        if (ImGui.IsItemHovered()) ImGui.SetTooltip("Click the image to return.");
        ImGui.SameLine();
        if (DrawAccentSmallButton("Save as image", PokemonGreen) && !busy)
        {
            var pixels = task.Result.Pixels;
            Run(async () =>
            {
                var path = await Task.Run(() => LeaguePortrait.Save(pixels));
                if (victoryRender == task) savedVictory = path;
            }, "Saving Hall of Fame card...");
        }
        if (savedVictory is not null) DrawClippedText("Saved to " + savedVictory, avail.X, PokemonGreen);
    }
}
