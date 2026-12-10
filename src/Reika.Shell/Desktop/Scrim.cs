// SPDX-FileCopyrightText: 2026 ReikaDE contributors
// SPDX-License-Identifier: GPL-3.0-or-later

using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;

namespace Reika.Shell.Desktop;

/// <summary>
/// The design's scrim: <c>scrim</c> with a 1 px <c>scanline</c> every 4 px.
/// The lock screen and the power prompt use it; the authentication
/// prompt's veil has no scanlines (they belong to the session screens).
/// </summary>
sealed class Scrim : Control
{
    public Scrim() => IsHitTestVisible = false;

    /// <summary>Whether the scanlines are drawn.</summary>
    public bool Scanlines { get; init; } = true;

    public override void Render(DrawingContext context)
    {
        var bounds = new Rect(Bounds.Size);
        if (this.BrushOf("scrim") is { } scrim)
            context.FillRectangle(scrim, bounds);
        if (!Scanlines || this.BrushOf("scanline") is not { } line)
            return;
        // On whole device pixels, from the bottom as CSS's 0deg gradient.
        var scale = TopLevel.GetTopLevel(this)?.RenderScaling ?? 1;
        var step = 4 / scale * Math.Max(1, Math.Round(scale));
        var thickness = 1 / scale * Math.Max(1, Math.Round(scale));
        for (var y = bounds.Height - thickness; y > -thickness; y -= step)
            context.FillRectangle(line, new Rect(0, y, bounds.Width, thickness));
    }
}
