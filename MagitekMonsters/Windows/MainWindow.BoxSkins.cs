using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Numerics;
using System.Text.Json;
using Dalamud.Bindings.ImGui;
using MagitekMonsters.Models;
using MagitekMonsters.Services;

namespace MagitekMonsters.Windows;

public sealed partial class MainWindow
{
    private sealed record BoxSkinInfo(string Id, string Name, string Ground, string Slot, string Accent, string Header, bool Light);

    private sealed class BoxSkinArt(BoxSkinInfo info, int index)
    {
        private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);
        public static readonly IReadOnlyDictionary<string, BoxSkinArt> All = Load();
        public string Name => info.Name;
        public Vector4 Ground { get; } = Color(info.Ground);
        public Vector4 Slot { get; } = Color(info.Slot);
        public Vector4 Accent { get; } = Color(info.Accent);
        public Vector4 Header { get; } = Color(info.Header);
        public Vector4 Selection { get; } = Color(info.Light ? "#37628b" : info.Accent);
        public Vector4 SelectedSlot { get; } = Color(info.Light ? "#c9dbeb" : "#40556d");
        public Vector4 Mark { get; } = Color(info.Light ? "#70480e" : "#ffe097");
        public Vector4 Male { get; } = Color(info.Light ? "#244e78" : "#9bc5ff");
        public Vector4 Female { get; } = Color(info.Light ? "#91315e" : "#ffadcc");

        private static Dictionary<string, BoxSkinArt> Load()
        {
            using var stream = typeof(MainWindow).Assembly.GetManifestResourceStream("MagitekMonsters.BoxSkins.json");
            var skins = stream is null ? [] : JsonSerializer.Deserialize<BoxSkinInfo[]>(stream, JsonOptions) ?? [];
            return skins.Select((skin, position) => KeyValuePair.Create(skin.Id, new BoxSkinArt(skin, position))).ToDictionary();
        }

        private static Vector4 Color(string hex)
        {
            var rgb = int.Parse(hex.AsSpan(1), NumberStyles.HexNumber, CultureInfo.InvariantCulture);
            return new((rgb >> 16) / 255f, (rgb >> 8 & 255) / 255f, (rgb & 255) / 255f, 1);
        }

        public Vector4 SlotColor(bool occupied) => Slot with { W = occupied ? info.Light ? .88f : .80f : .45f };

        public void Draw(ImDrawListPtr draw, Vector2 min, Vector2 max, float rounding)
        {
            draw.AddRectFilled(min, max, ImGui.GetColorU32(Ground), rounding);
            if (Plugin.TextureProvider?.GetFromManifestResource(typeof(MainWindow).Assembly, "MagitekMonsters.BoxSkins.png")
                .GetWrapOrDefault() is { } texture)
            {
                var cell = new Vector2(1f / 6, 1f / 4);
                var start = new Vector2(index % 6, index / 6) * cell;
                var inset = new Vector2(.5f / 2160, .5f / 1248);
                draw.AddImageRounded(texture.Handle, min, max, start + inset, start + cell - inset, uint.MaxValue, rounding);
            }
            draw.AddRect(min, max, ImGui.GetColorU32(Accent with { W = .57f }), rounding);
        }
    }

    private string? previewBoxSkinId;
    private bool returnBoxSkinToExchange;

    private static BoxSkinArt? EquippedBoxSkin(TrainerSnapshotDto owner, int box) =>
        owner.Collection.BoxSkins?.TryGetValue(box, out var id) == true ? BoxSkinArt.All.GetValueOrDefault(id) : null;

    private static bool DrawBoxSkinSwatch(string? id, Vector2 size)
    {
        if (id is null || !BoxSkinArt.All.TryGetValue(id, out var art)) return false;
        var min = ImGui.GetCursorScreenPos();
        art.Draw(ImGui.GetWindowDrawList(), min, min + size, 4 * CompanionScale);
        ImGui.Dummy(size);
        return true;
    }

    private void PreviewBoxSkin(string id, bool fromExchange = false)
    {
        if (trainer?.Collection.BoxSkins is null || ObserveStorageOwner() is null) return;
        StorageView.CancelSwap();
        if (StorageView.Box == 0) StorageView.OpenBox(1);
        previewBoxSkinId = id;
        returnBoxSkinToExchange = fromExchange;
        mainSection = 2;
    }

    private bool OwnsBoxSkin(string id) => id.Length == 0 || (BoxSkins.RequiredTitles.TryGetValue(id, out var title)
        ? trainer?.TitleIds.Contains(title) == true : InventoryCount(id) > 0);

    private static string? BoxSkinTitle(string id) => BoxSkins.RequiredTitles.TryGetValue(id, out var title)
        ? TrainerCard.SpecialTitles.First(entry => entry.Id == title).Name : null;

    private void DrawBoxSkinControls()
    {
        if (trainer?.Collection.BoxSkins is not { } skins || previewBoxSkinId is not { } id) return;
        var box = StorageView.Box;
        var applied = skins.GetValueOrDefault(box, "");
        var width = ImGui.GetContentRegionAvail().X;
        var right = ImGui.GetCursorScreenPos().X + width;
        DrawClippedText("Box appearance", width, CompanionAccent);
        ImGui.SetNextItemWidth(Math.Min(width, 256 * CompanionScale));
        if (ImGui.BeginCombo("##BoxSkin", BoxSkinArt.All.GetValueOrDefault(id)?.Name ?? "Default"))
        {
            var offers = GetMartItems(true, BoxSkins.Category, "");
            DrawOption("", "Default", offers);
            foreach (var (key, art) in BoxSkinArt.All) DrawOption(key, art.Name, offers);
            ImGui.EndCombo();
        }

        var owned = OwnsBoxSkin(id);
        var title = owned ? null : BoxSkinTitle(id);
        var equipped = applied == id;
        if (equipped || title is not null)
        {
            var status = equipped ? "Equipped" : $"Requires {title}";
            DrawClippedText(status, Math.Min(width, ImGui.CalcTextSize(status).X), equipped ? PokemonGreen : CompanionMuted);
        }
        else if (owned || !returnBoxSkinToExchange)
        {
            ImGui.BeginDisabled(busy);
            if (DrawAccentButton(owned ? "Apply skin" : "View in RT Exchange", Vector2.Zero, owned ? PokemonGreen : CompanionAccent))
            {
                if (owned)
                    Run(() => UpdateCollection(plugin.Api.SetBoxSkin(box, id), "Box skin saved."), "Saving box skin...");
                else
                {
                    TokenCatalog.Focus(id, "", BoxSkins.Category);
                    OpenBoxSkinExchange();
                }
            }
            ImGui.EndDisabled();
        }

        var closeLabel = returnBoxSkinToExchange ? "Back to exchange" : equipped ? "Done" : "Cancel";
        SameLineIfFits(closeLabel, right);
        if (DrawAccentButton(closeLabel, Vector2.Zero, CompanionMuted))
        {
            previewBoxSkinId = null;
            if (returnBoxSkinToExchange)
            {
                if (!owned && title is null) TokenCatalog.Focus(id, "", BoxSkins.Category);
                OpenBoxSkinExchange();
            }
        }

        void DrawOption(string key, string name, IReadOnlyList<ShopItemDto> offers)
        {
            var label = name;
            if (key == applied) label += " / Equipped";
            else if (!OwnsBoxSkin(key))
            {
                var requirement = BoxSkinTitle(key);
                var offer = offers.FirstOrDefault(item => item.Id == key);
                label += " / " + (requirement ?? (offer is null ? "Exchange" : $"{offer.Price:N0} RT"));
            }
            var selected = key == id;
            if (ImGui.Selectable(label + "##" + key, selected)) previewBoxSkinId = id = key;
            if (selected) ImGui.SetItemDefaultFocus();
        }
    }

    private void OpenBoxSkinExchange()
    {
        previewBoxSkinId = null;
        requestedShopTab = "Rank Token Exchange";
        mainSection = 5;
    }

    private static void DrawBoxSkinHeader(ImDrawListPtr draw, BoxSkinArt? art, Vector2 origin, float width, float height)
    {
        if (art is not null)
            draw.AddRectFilled(origin, origin + new Vector2(width, height), ImGui.GetColorU32(art.Header with { W = .94f }), 4 * CompanionScale);
    }
}
