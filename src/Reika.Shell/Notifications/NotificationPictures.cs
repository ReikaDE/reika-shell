// SPDX-FileCopyrightText: 2026 ReikaDE contributors
// SPDX-License-Identifier: GPL-3.0-or-later

using Avalonia;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Reika.Services.Notifications;

namespace Reika.Shell.Notifications;

/// <summary>
/// What a notification's tile shows, in the specification's order: a
/// picture it sent, a picture's path, its icon, then its program's icon.
/// Paths and <c>file://</c> URIs are files; anything else is an icon name.
/// </summary>
static class NotificationPictures
{
    /// <summary>The largest side a sent picture is kept at.</summary>
    const int MaxSide = 128;

    public static Bitmap? For(Notification n, int size, int scale, Color tint)
    {
        if (n.Image is { } image && FromData(image) is { } sent)
            return sent;
        foreach (var name in Names(n))
        {
            if (ShellHost.Icons.Get(name, size, scale, tint) is { } bitmap)
                return bitmap;
        }
        return null;
    }

    /// <summary>The names and paths to try, after a sent picture.</summary>
    internal static IEnumerable<string> Names(Notification n)
    {
        if (Name(n.ImagePath) is { } path)
            yield return path;
        if (Name(n.AppIcon) is { } icon)
            yield return icon;
        if (n.DesktopEntry.Length > 0)
        {
            if (ShellHost.Apps.ForAppId(n.DesktopEntry) is { Icon.Length: > 0 } entry)
                yield return entry.Icon;
            yield return n.DesktopEntry;
        }
    }

    /// <summary>A path from a URI, or the name as it is; null for nothing usable.</summary>
    internal static string? Name(string value)
    {
        if (value.Length == 0)
            return null;
        if (value.StartsWith("file://", StringComparison.Ordinal))
            return Uri.TryCreate(value, UriKind.Absolute, out var uri) && uri.IsFile ? uri.LocalPath : null;
        // Other URIs (http) are never fetched.
        if (value.Contains("://", StringComparison.Ordinal))
            return null;
        return value;
    }

    /// <summary>
    /// A sent picture as a bitmap, at most <see cref="MaxSide"/> on its
    /// longer side (nearest pixels: it is shown at 32 or less).
    /// </summary>
    internal static unsafe Bitmap? FromData(NotificationImage image)
    {
        var step = Math.Max(1, (int)Math.Ceiling(Math.Max(image.Width, image.Height) / (double)MaxSide));
        int width = Math.Max(1, image.Width / step), height = Math.Max(1, image.Height / step);
        var pixels = new byte[width * height * 4];
        var channels = image.Channels;
        for (var y = 0; y < height; y++)
        {
            var row = y * step * image.RowStride;
            for (var x = 0; x < width; x++)
            {
                var from = row + x * step * channels;
                var to = (y * width + x) * 4;
                // RGBA to BGRA.
                pixels[to] = image.Data[from + 2];
                pixels[to + 1] = image.Data[from + 1];
                pixels[to + 2] = image.Data[from];
                pixels[to + 3] = image.HasAlpha ? image.Data[from + 3] : (byte)255;
            }
        }
        fixed (byte* data = pixels)
        {
            return new Bitmap(PixelFormat.Bgra8888, AlphaFormat.Unpremul, (nint)data,
                new PixelSize(width, height), new Vector(96, 96), width * 4);
        }
    }
}
