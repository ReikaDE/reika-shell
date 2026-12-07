// SPDX-FileCopyrightText: 2026 ReikaDE contributors
// SPDX-License-Identifier: GPL-3.0-or-later

using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Media;
using Reika.UI.Controls;

namespace Reika.Shell.Launcher;

/// <summary>
/// The launcher's category glyphs that are not among the toolkit's
/// functional ones (favorites, network, media, development), drawn the same
/// way: a 24-unit grid, a 1.5-unit stroke, square caps, the text color.
/// </summary>
sealed class CategoryGlyph : Control
{
    static readonly Dictionary<string, string> Paths = new(StringComparer.Ordinal)
    {
        ["star"] = "M12 3l2.6 6 6.4.6-4.8 4.3 1.4 6.3L12 17l-5.6 3.2 1.4-6.3L3 9.6 9.4 9z",
        ["web"] = "M3 12a9 9 0 1 0 18 0a9 9 0 1 0 -18 0z M8 12a4 9 0 1 0 8 0a4 9 0 1 0 -8 0z M3 12h18",
        ["tracks"] = "M9 17.5V5l11-2v12.5 M4 17.5a2.5 2.5 0 1 0 5 0a2.5 2.5 0 1 0 -5 0z M15 15.5a2.5 2.5 0 1 0 5 0a2.5 2.5 0 1 0 -5 0z",
        ["code"] = "M8 7l-5 5 5 5M16 7l5 5-5 5M14 4l-4 16",
    };

    static readonly Dictionary<string, Geometry> Geometries = new(StringComparer.Ordinal);

    public static readonly StyledProperty<IBrush?> ForegroundProperty =
        TextElement.ForegroundProperty.AddOwner<CategoryGlyph>();

    readonly Geometry _geometry;
    readonly double _size;

    CategoryGlyph(Geometry geometry, double size)
    {
        _geometry = geometry;
        _size = size;
    }

    static CategoryGlyph() => AffectsRender<CategoryGlyph>(ForegroundProperty);

    /// <summary>Whether there is a glyph of that name, the toolkit's or one of these.</summary>
    public static bool Has(string name) => Icon.Exists(name) || Paths.ContainsKey(name);

    /// <summary>The toolkit's glyph of that name, or one of these.</summary>
    public static Control Of(string name, double size)
    {
        if (Icon.Exists(name) || !Paths.TryGetValue(name, out var path))
            return new Icon { Glyph = name, Size = size };
        if (!Geometries.TryGetValue(name, out var geometry))
            Geometries[name] = geometry = Geometry.Parse(path);
        return new CategoryGlyph(geometry, size);
    }

    public IBrush? Foreground { get => GetValue(ForegroundProperty); set => SetValue(ForegroundProperty, value); }

    protected override Size MeasureOverride(Size availableSize) => new(_size, _size);

    public override void Render(DrawingContext context)
    {
        if (Foreground is not { } brush)
            return;
        var scale = _size / 24;
        var pen = new Pen(brush, 1.5, lineCap: PenLineCap.Square, lineJoin: PenLineJoin.Miter);
        var offset = new Point((Bounds.Width - _size) / 2, (Bounds.Height - _size) / 2);
        using (context.PushTransform(Matrix.CreateScale(scale, scale) * Matrix.CreateTranslation(offset.X, offset.Y)))
            context.DrawGeometry(null, pen, _geometry);
    }
}
