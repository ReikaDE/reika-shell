// SPDX-FileCopyrightText: 2026 ReikaDE contributors
// SPDX-License-Identifier: GPL-3.0-or-later

using Avalonia;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Reika.Services.Tray;

namespace Reika.Shell.Tray;

/// <summary>
/// A tray item's icon: its symbolic icon from the icon theme, in the tray's
/// color; else its own icon from the theme, unchanged; else the pixels it
/// sent; null when it has none (its name's first letter shows).
/// </summary>
static class TrayIcons
{
    public static Bitmap? For(TrayItem item, int size, double scaling, Color tint)
    {
        var scale = (int)Math.Ceiling(scaling);
        if (item.IconName.Length > 0)
        {
            var symbolic = item.IconName.EndsWith("-symbolic", StringComparison.Ordinal) ? item.IconName : item.IconName + "-symbolic";
            if (ShellHost.Icons.Get(symbolic, size, scale, tint) is { } s)
                return s;
            if (ShellHost.Icons.Get(item.IconName, size, scale, tint) is { } own)
                return own;
        }
        return Pixmap(item, size * scaling);
    }

    /// <summary>The pixmap nearest the size in pixels, as a bitmap.</summary>
    static Bitmap? Pixmap(TrayItem item, double want)
    {
        var best = item.IconPixmaps.OrderBy(p => p.Width >= want ? p.Width - want : (want - p.Width) * 4).FirstOrDefault();
        if (best is null || best.Width <= 0 || best.Height <= 0 || best.Pixels.Length < best.Width * best.Height * 4)
            return null;
        var bitmap = new WriteableBitmap(new PixelSize(best.Width, best.Height), new Vector(96, 96), PixelFormat.Bgra8888, AlphaFormat.Unpremul);
        using var buffer = bitmap.Lock();
        var bgra = new byte[best.Width * best.Height * 4];
        for (var i = 0; i < bgra.Length; i += 4)
        {
            // ARGB in network order to BGRA.
            bgra[i] = best.Pixels[i + 3];
            bgra[i + 1] = best.Pixels[i + 2];
            bgra[i + 2] = best.Pixels[i + 1];
            bgra[i + 3] = best.Pixels[i];
        }
        for (var row = 0; row < best.Height; row++)
            System.Runtime.InteropServices.Marshal.Copy(bgra, row * best.Width * 4, buffer.Address + row * buffer.RowBytes, best.Width * 4);
        return bitmap;
    }
}
