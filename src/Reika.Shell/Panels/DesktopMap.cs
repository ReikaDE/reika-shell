// SPDX-FileCopyrightText: 2026 ReikaDE contributors
// SPDX-License-Identifier: GPL-3.0-or-later

using Avalonia;
using Reika.Shell.Surfaces;

namespace Reika.Shell.Panels;

/// <summary>Where windows go in a miniature of a desktop on one screen.</summary>
static class DesktopMap
{
    // Without places (an older compositor), windows are drawn cascaded, in
    // parts of the miniature.
    static readonly (double X, double Y)[] Cascade = [(0.12, 0.16), (0.3, 0.3), (0.2, 0.44), (0.42, 0.22)];
    const double CascadeSize = 0.46, Least = 4;

    /// <summary>
    /// The windows to draw, the ones on top last, in whole pixels of a
    /// miniature of this size. The list has no stacking: the active window
    /// is on top, and smaller ones are over larger ones.
    /// </summary>
    public static IEnumerable<(ShellToplevel Window, Rect Place)> Of(IReadOnlyList<ShellToplevel> windows, string output, Size size)
    {
        if (windows.All(w => w.Place is null))
        {
            return windows.TakeLast(Cascade.Length).Zip(Cascade, (w, at) => (w, new Rect(Math.Round(size.Width * at.X),
                Math.Round(size.Height * at.Y), Math.Round(size.Width * CascadeSize), Math.Round(size.Height * CascadeSize))));
        }
        return windows.Where(w => w.Place is { } p && p.Output == output && p.Screen is { Width: > 0, Height: > 0 })
            .OrderBy(TaskFocus.IsActive).ThenByDescending(w => w.Place!.Frame.Width * w.Place.Frame.Height)
            .Select(w => (w, Scaled(w.Place!, size)));
    }

    /// <summary>The edges are rounded, so windows side by side touch and never overlap.</summary>
    static Rect Scaled(ShellPlace place, Size size)
    {
        double x = size.Width / place.Screen.Width, y = size.Height / place.Screen.Height;
        var left = Math.Round(place.Frame.Left * x);
        var top = Math.Round(place.Frame.Top * y);
        return new Rect(left, top, Math.Max(Least, Math.Round(place.Frame.Right * x) - left), Math.Max(Least, Math.Round(place.Frame.Bottom * y) - top));
    }
}
