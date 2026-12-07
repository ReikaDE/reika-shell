// SPDX-FileCopyrightText: 2026 ReikaDE contributors
// SPDX-License-Identifier: GPL-3.0-or-later

using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Media.Imaging;

namespace Reika.Shell.Panels;

/// <summary>
/// An icon bitmap, all of it, stretched over the control's bounds (give it
/// a width and height). <see cref="Image"/> crops a bitmap above 96 DPI,
/// as the icons are at fractional and double scales: it asks for the
/// bitmap's logical size as the source rectangle, which Skia takes as
/// pixels.
/// </summary>
sealed class IconView : Control
{
    /// <summary>Defines <see cref="Source"/>.</summary>
    public static readonly StyledProperty<Bitmap?> SourceProperty =
        AvaloniaProperty.Register<IconView, Bitmap?>(nameof(Source));

    static IconView() => AffectsRender<IconView>(SourceProperty);

    /// <summary>The bitmap.</summary>
    public Bitmap? Source
    {
        get => GetValue(SourceProperty);
        set => SetValue(SourceProperty, value);
    }

    /// <inheritdoc />
    public override void Render(DrawingContext context)
    {
        if (Source is not { } bitmap || Bounds.Width <= 0 || Bounds.Height <= 0)
            return;
        var pixels = new Rect(0, 0, bitmap.PixelSize.Width, bitmap.PixelSize.Height);
        context.DrawImage(bitmap, pixels, new Rect(Bounds.Size));
    }
}
