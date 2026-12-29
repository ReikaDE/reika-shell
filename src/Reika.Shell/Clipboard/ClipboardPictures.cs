// SPDX-FileCopyrightText: 2026 ReikaDE contributors
// SPDX-License-Identifier: GPL-3.0-or-later

using Avalonia.Media.Imaging;
using Reika.Shell.Surfaces;
using SkiaSharp;

namespace Reika.Shell.Clipboard;

/// <summary>
/// Small versions of the copied pictures. They are made off the UI thread,
/// and kept as long as their entry. Use on the UI thread.
/// </summary>
static class ClipboardPictures
{
    /// <summary>Their height, for a scale of 2.</summary>
    const int Height = 112;

    /// <summary>
    /// The most pixels to decode: a small file can say that it is huge, and
    /// would take the memory for it.
    /// </summary>
    const long MostPixels = 64_000_000;

    /// <param name="Image">The small version; null when the picture is too large to decode.</param>
    /// <param name="Width">The picture's own width.</param>
    /// <param name="Height">The picture's own height.</param>
    public sealed record Small(Bitmap? Image, int Width, int Height);

    static readonly Dictionary<long, Task<Small?>> Made = [];
    static readonly SemaphoreSlim Two = new(2);

    /// <summary>An entry's small version; null when it is no picture that can be read.</summary>
    public static Task<Small?> Of(ClipboardEntry entry)
    {
        if (!Made.TryGetValue(entry.Id, out var small))
        {
            Made[entry.Id] = small = Task.Run(async () =>
            {
                // A few at a time: a large one takes much memory for a moment.
                await Two.WaitAsync().ConfigureAwait(false);
                try
                {
                    return Read(entry.Picture);
                }
                finally
                {
                    Two.Release();
                }
            });
        }
        return small;
    }

    /// <summary>Forgets those whose entries are gone.</summary>
    public static void Keep(IReadOnlyList<ClipboardEntry> entries)
    {
        foreach (var id in Made.Keys.Except(entries.Select(e => e.Id)).ToList())
            Made.Remove(id);
    }

    internal static Small? Read(ReadOnlyMemory<byte> picture)
    {
        try
        {
            using var data = SKData.CreateCopy(picture.Span);
            using var codec = SKCodec.Create(data);
            if (codec is null)
                return null;
            var (width, height) = (codec.Info.Width, codec.Info.Height);
            if (width <= 0 || height <= 0)
                return null;
            if ((long)width * height > MostPixels)
                return new Small(null, width, height);
            using var stream = new MemoryStream(picture.ToArray());
            return new Small(height > Height ? Bitmap.DecodeToHeight(stream, Height) : new Bitmap(stream), width, height);
        }
        catch (Exception e)
        {
            // Another program's data; what is wrong with it is not logged.
            Log.Write($"clipboard: a picture cannot be read ({e.GetType().Name})");
            return null;
        }
    }
}
