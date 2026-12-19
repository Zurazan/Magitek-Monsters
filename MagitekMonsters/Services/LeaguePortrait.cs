using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using MagitekMonsters.Models;
using SixLabors.ImageSharp;
using SixLabors.ImageSharp.PixelFormats;

namespace MagitekMonsters.Services;

internal sealed record VictorySprite(LeagueWinnerDto Member, string Path, int PortraitRows, string Item, string Icon);

internal sealed class LeaguePortrait
{
    internal const int Width = 1440, Height = 690;
    private const int White = 0xfffaff, Gold = 0xffda83, Soft = 0xc3cfe8;
    private readonly int[] pixels = new int[Width * Height];
    private readonly List<Caption> labels = [];
    private record Caption(string Text, int X, int Y, int Width, int Size, int Color, int Align, bool Bold);

    internal static byte[] Render(LeagueVictoryDto win, string trainer, string title, string[] badges,
        VictorySprite[] team, bool nicknames, bool items)
    {
        var card = new LeaguePortrait();
        card.Arena();
        card.Text("MAGITEK MONSTERS", 26, 13, 420, 19, Soft, 0);
        card.Text(win.CompletedAt.ToLocalTime().ToString("dd MMM yyyy", CultureInfo.InvariantCulture).ToUpperInvariant(), 990, 13, 425, 19, Soft, 2);
        card.Text("H A L L   O F   F A M E", 400, 48, 640, 24, Gold);
        card.Text(win.RegionName.Length == 0 ? "League Champion" : win.RegionName + " Champion", 70, 87, 1300, 60, 0xffefcb);
        for (var i = 0; i < badges.Length; i++)
            card.Sprite(badges[i], 720 + (2 * i + 1 - badges.Length) * 32, 229, 51);
        using var icons = items && Array.Exists(team, s => s.Item.Length > 0) ? EmeraldAtlas.Load() : null;
        for (var i = 0; i < team.Length; i++)
        {
            var sprite = team[i];
            var p = sprite.Member;
            var x = 720 + (2 * i + 1 - team.Length) * 112;
            card.Ellipse(x, 444, 101, 14, 0x5877ac);
            card.Ellipse(x, 444, 100, 13, 0x283b61);
            card.Ellipse(x, 444, 72, 8, 0x12182c);
            card.Sprite(sprite.Path, x, 445, 178, sprite.PortraitRows);
            var custom = nicknames && p.Nickname.Length > 0 && p.Nickname != p.Name;
            card.Text((p.Shiny ? "★ " : "") + (custom ? p.Nickname : p.Name), x - 106, items ? 474 : 490, 212, 24, p.Shiny ? Gold : White);
            card.Text((custom ? p.Name + "  /  " : "") + $"Lv. {p.Level}", x - 108, items ? 514 : 535, 216, 19, Soft, bold: false);
            if (items && sprite.Item.Length > 0)
            {
                if (icons != null && EmeraldAtlas.Region("item/" + p.HeldItem, 0, out var region))
                    card.Sprite(icons, region, x - 87, 582, 32);
                else
                    card.Sprite(sprite.Icon, x - 87, 582, 32);
                card.Text(sprite.Item, x - 65, 551, 173, 18, White, 0);
            }
            if (i > 0) card.Rule(x - 112, 486, 1, 100, 0x35415b);
        }
        card.Text(trainer, 40, 610, 700, 25, White, 0);
        card.Text(title, 40, 647, 700, 18, Soft, 0);
        card.Text(win.CircuitName.Length == 0 ? "Pokémon League" : win.CircuitName, 780, 610, 620, 22, White, 2);
        card.Text(win.Rematch ? "Champion rematch" : "Standard", 780, 647, 620, 18, Soft, 2);
        return card.Finish();
    }

    private void Arena()
    {
        var rng = new Random(73);
        for (var y = 0; y < Height; y++)
        for (var x = 0; x < Width; x++)
        {
            var h = Math.Exp(-Math.Pow((y - 347) / 135.0, 2));
            if (y >= 425) h *= Math.Exp(-(y - 425) / 33.0);
            var d = Math.Min(x, Width - x);
            var beam = 0.0;
            if (y > 75 && y < 430)
            {
                var t = (y - 75) / 355.0;
                foreach (var slope in Slopes)
                    if (Math.Abs(d - 30 - 270 * t * slope) < 4 + 56 * t) beam += .33 * (1 - t);
            }
            var v = h * (.72 + .28 * d / 720) + beam;
            pixels[y * Width + x] = y > 595 ? 0x101422 :
                ((int)(15 + v * 52) << 16) | ((int)(19 + v * 78) << 8) | (int)(38 + v * 120);
        }
        for (var i = 0; i < 2450; i++)
        {
            var x = rng.Next(8, Width - 10);
            var y = rng.Next(308, 393) + (int)(20 * Math.Sin(Math.PI * x / Width));
            Rule(x, y, rng.Next(1, 4), 2, i % 7 == 0 ? 0xc0ad95 : 0x6382be);
        }
        for (var i = 0; i < 290; i++)
        {
            var x = rng.Next(12, Width - 12);
            var y = rng.Next(22, 355);
            if (x > 375 && x < 1065 && y < 230) continue;
            Rule(x, y, i % 4 == 0 ? 3 : 2, i % 5 == 0 ? 5 : 2, i % 4 == 0 ? Gold : 0x8c9ecd);
        }
        foreach (var x in new[] { 30, Width - 30 })
        {
            Ellipse(x, 75, 12, 4, White);
            Rule(x - 24, 75, 48, 1, White);
        }
        foreach (var inset in new[] { 3, 10 })
        {
            var color = inset == 3 ? Gold : 0x65594d;
            Rule(inset, inset, Width - 2 * inset, 1, color);
            Rule(inset, Height - inset, Width - 2 * inset, 1, color);
            Rule(inset, inset, 1, Height - 2 * inset, color);
            Rule(Width - inset, inset, 1, Height - 2 * inset, color);
        }
        Rule(12, 596, Width - 24, 1, Gold);
        Rule(12, 467, Width - 24, 1, 0x465679);
        Rule(385, 67, 144, 1, Gold);
        Rule(911, 67, 144, 1, Gold);
    }

    private static readonly double[] Slopes = [.4, .8, 1.2];
    private void Rule(int x, int y, int width, int height, int color)
    {
        for (var i = 0; i < height; i++) Array.Fill(pixels, color, (y + i) * Width + x, width);
    }

    private void Ellipse(int x, int y, int rx, int ry, int color)
    {
        for (var i = -ry; i <= ry; i++)
        {
            var dx = (int)(rx * Math.Sqrt(1d - i * i / (double)(ry * ry)));
            Rule(x - dx, y + i, 2 * dx + 1, 1, color);
        }
    }

    private void Sprite(string path, int center, int bottom, int size, int rows = int.MaxValue)
    {
        if (!File.Exists(path)) return;
        using var img = Image.Load<Rgba32>(path);
        Sprite(img, new(0, 0, img.Width, Math.Min(rows, img.Height)), center, bottom, size);
    }

    private void Sprite(Image<Rgba32> img, SpriteRegion region, int center, int bottom, int size)
    {
        int left = img.Width, right = -1, top = img.Height, last = -1;
        for (var y = region.Y; y < region.Y + region.Height; y++)
        for (var x = region.X; x < region.X + region.Width; x++)
        {
            if (img[x, y].A < 16) continue;
            left = Math.Min(left, x); right = Math.Max(right, x);
            top = Math.Min(top, y); last = Math.Max(last, y);
        }
        if (right < left) return;
        var factor = size / (double)Math.Max(right - left + 1, last - top + 1);
        var width = (int)((right - left + 1) * factor);
        var height = (int)((last - top + 1) * factor);
        for (var y = 0; y < height; y++)
        for (var x = 0; x < width; x++)
        {
            var p = img[left + (int)(x / factor), top + (int)(y / factor)];
            if (p.A < 96) continue;
            pixels[(bottom - height + y) * Width + center - width / 2 + x] = (p.R << 16) | (p.G << 8) | p.B;
        }
    }

    private void Text(string text, int x, int y, int width, int size, int color, int align = 1, bool bold = true) =>
        labels.Add(new(text, x, y, width, size, color, align, bold));

    private byte[] Finish()
    {
        var dc = CreateCompatibleDC(0);
        if (dc == 0) throw new InvalidOperationException("Cannot create image context.");
        int[] info = [40, Width, -Height, 1 | (32 << 16), 0, 0, 0, 0, 0, 0, 0];
        var bitmap = CreateDIBSection(dc, info, 0, out var bits, 0, 0);
        var old = SelectObject(dc, bitmap);
        try
        {
            if (bits == 0 || old == 0) throw new InvalidOperationException("Cannot create League portrait.");
            Marshal.Copy(pixels, 0, bits, pixels.Length);
            SetBkMode(dc, 1);
            foreach (var c in labels)
            {
                var font = CreateFontW(-c.Size, 0, 0, 0, c.Bold ? 700 : 400, 0, 0, 0, 1, 0, 0, 4, 0, "Segoe UI");
                var original = SelectObject(dc, font);
                try
                {
                    SetTextColor(dc, ((c.Color & 255) << 16) | (c.Color & 0xff00) | (c.Color >> 16));
                    int[] rect = [c.X, c.Y, c.X + c.Width, c.Y + c.Size * 2];
                    DrawTextW(dc, c.Text, c.Text.Length, rect, c.Align | 0x20 | 0x800 | 0x8000);
                }
                finally { SelectObject(dc, original); DeleteObject(font); }
            }
            GdiFlush();
            Marshal.Copy(bits, pixels, 0, pixels.Length);
        }
        finally { SelectObject(dc, old); DeleteObject(bitmap); DeleteDC(dc); }
        var rgba = new byte[pixels.Length * 4];
        for (int i = 0, j = 0; i < pixels.Length; i++)
        {
            rgba[j++] = (byte)(pixels[i] >> 16); rgba[j++] = (byte)(pixels[i] >> 8);
            rgba[j++] = (byte)pixels[i]; rgba[j++] = 255;
        }
        return rgba;
    }

    internal static string Save(byte[] rgba)
    {
        var directory = Directory.CreateDirectory(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyPictures), "Magitek Monsters"));
        var file = Path.Combine(directory.FullName, $"League-{DateTime.Now:yyyyMMdd-HHmmss-fff}.png");
        using var image = Image.LoadPixelData<Rgba32>(rgba, Width, Height);
        using var output = new FileStream(file, FileMode.CreateNew);
        image.SaveAsPng(output);
        return file;
    }

    [DllImport("gdi32")] private static extern nint CreateCompatibleDC(nint dc);
    [DllImport("gdi32")] private static extern nint CreateDIBSection(nint dc, int[] info, int mode, out nint bits, nint section, int offset);
    [DllImport("gdi32")] private static extern nint SelectObject(nint dc, nint obj);
    [DllImport("gdi32")] private static extern int SetBkMode(nint dc, int mode);
    [DllImport("gdi32")] private static extern int SetTextColor(nint dc, int color);
    [DllImport("gdi32", CharSet = CharSet.Unicode, ExactSpelling = true)]
    private static extern nint CreateFontW(int height, int width, int angle, int orientation, int weight, int italic,
        int underline, int strike, int charset, int precision, int clip, int quality, int pitch, string name);
    [DllImport("user32", CharSet = CharSet.Unicode, ExactSpelling = true)]
    private static extern int DrawTextW(nint dc, string text, int length, int[] rect, int flags);
    [DllImport("gdi32")] private static extern bool DeleteObject(nint obj);
    [DllImport("gdi32")] private static extern bool DeleteDC(nint dc);
    [DllImport("gdi32")] private static extern bool GdiFlush();
}
