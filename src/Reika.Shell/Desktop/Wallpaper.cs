// SPDX-FileCopyrightText: 2026 ReikaDE contributors
// SPDX-License-Identifier: GPL-3.0-or-later

using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Threading;
using Reika.UI.Theme;

namespace Reika.Shell.Desktop;

/// <summary>
/// Reika's own wallpaper: a rain-wet skyline under smog, amber window
/// lights, a magenta katakana sign, and cyan neon bars, in the theme's
/// colors. It is drawn on a 1280 × 720 canvas that covers the control,
/// keeping its bottom (the street) in view, and is the same every time.
/// </summary>
sealed class Wallpaper : Control
{
    const double CanvasWidth = 1280, CanvasHeight = 720, Street = 560;

    static readonly City Town = City.Build();

    /// <summary>
    /// The user's wallpaper when it can be read, else Reika's own: for the
    /// lock screen and the power prompt, which cover the desktop.
    /// </summary>
    /// <param name="path">The image's path; empty for Reika's own.</param>
    /// <param name="log">Told why the image is not shown.</param>
    public static Control Of(string path, Action<string> log)
    {
        if (path.Length > 0)
        {
            try
            {
                return new Image { Source = new Avalonia.Media.Imaging.Bitmap(path), Stretch = Stretch.UniformToFill };
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException or InvalidOperationException)
            {
                log($"wallpaper {path} cannot be shown ({e.Message}); Reika's own instead");
            }
        }
        return new Wallpaper();
    }

    public Wallpaper()
    {
        ClipToBounds = true;
        AttachedToVisualTree += (_, _) => Appearance.Changed += OnAppearance;
        DetachedFromVisualTree += (_, _) => Appearance.Changed -= OnAppearance;
    }

    void OnAppearance(object? sender, ThemeData theme) => Dispatcher.UIThread.Post(InvalidateVisual);

    // Without the shell's helpers: reika-lock draws it too.
    Color Token(string token, Color fallback)
        => this.TryFindResource("Reika.Brush." + string.Concat(token.Split('-').Select(p => char.ToUpperInvariant(p[0]) + p[1..])), out var value)
            && value is ISolidColorBrush b ? b.Color : fallback;

    public override void Render(DrawingContext context)
    {
        var size = Bounds.Size;
        if (size.Width <= 0 || size.Height <= 0)
            return;
        var surface = Token("surface-000", Colors.Black);
        context.FillRectangle(new SolidColorBrush(surface), new Rect(size));

        // As an SVG with preserveAspectRatio="xMidYMax slice".
        var scale = Math.Max(size.Width / CanvasWidth, size.Height / CanvasHeight);
        var dx = (size.Width - CanvasWidth * scale) / 2;
        var dy = size.Height - CanvasHeight * scale;
        using var _ = context.PushTransform(Matrix.CreateScale(scale, scale) * Matrix.CreateTranslation(dx, dy));

        var skyTop = Token("sky-top", surface);
        var skyMid = Token("sky-mid", surface);
        var skyHaze = Token("sky-haze", surface);
        var street = Token("street", surface);
        var lamp = Token("lamp", Colors.Orange);
        var cityFar = Token("city-far", surface);
        var cityNear = Token("city-near", surface);
        var cyan = Token("cyan", Colors.Cyan);
        var magenta = Token("magenta", Colors.Magenta);
        var amber = Token("amber", Colors.Orange);
        var line = Token("line", Colors.Gray);
        var inkMuted = Token("ink-muted", Colors.Gray);

        var canvas = new Rect(0, 0, CanvasWidth, CanvasHeight);
        context.FillRectangle(new LinearGradientBrush
        {
            StartPoint = new RelativePoint(0, 0, RelativeUnit.Relative),
            EndPoint = new RelativePoint(0, 1, RelativeUnit.Relative),
            GradientStops =
            {
                new GradientStop(skyTop, 0),
                new GradientStop(skyMid, 0.55),
                new GradientStop(skyHaze, 0.78),
                new GradientStop(street, 1),
            },
        }, canvas);
        context.FillRectangle(new RadialGradientBrush
        {
            Center = new RelativePoint(0.72, 0.78, RelativeUnit.Relative),
            GradientOrigin = new RelativePoint(0.72, 0.78, RelativeUnit.Relative),
            RadiusX = new RelativeScalar(0.5, RelativeUnit.Relative),
            RadiusY = new RelativeScalar(0.5, RelativeUnit.Relative),
            GradientStops =
            {
                new GradientStop(WithAlpha(lamp, 0.28), 0),
                new GradientStop(WithAlpha(lamp, 0), 1),
            },
        }, canvas);

        var far = new SolidColorBrush(cityFar, 0.85);
        foreach (var b in Town.Back)
            context.FillRectangle(far, new Rect(b.X, Street - b.H, b.W, b.H + 200));
        var near = new SolidColorBrush(cityNear);
        foreach (var b in Town.Front)
            context.FillRectangle(near, new Rect(b.X, Street - b.H, b.W, b.H + 200));
        foreach (var w in Town.Windows)
        {
            var color = w.Kind switch { Light.Cyan => cyan, Light.Magenta => magenta, _ => lamp };
            context.FillRectangle(new SolidColorBrush(color, w.Opacity), new Rect(w.X, w.Y, 3, 4));
        }

        // The sign, and the neon bars.
        context.DrawRectangle(null, new Pen(new SolidColorBrush(magenta, 0.9), 2), new Rect(1004, 214, 34, 150));
        var signFace = new Typeface(FontFamily.Default, FontStyle.Normal, FontWeight.Bold);
        var signBrush = new SolidColorBrush(magenta);
        string[] sign = ["レ", "イ", "カ"];
        for (var i = 0; i < sign.Length; i++)
        {
            var text = new FormattedText(sign[i], CultureInfo.GetCultureInfo("ja-JP"), FlowDirection.LeftToRight, signFace, 26, signBrush);
            // SVG text sits on its baseline, centered at x.
            context.DrawText(text, new Point(1021 - text.Width / 2, 250 + i * 38 - text.Baseline));
        }
        context.FillRectangle(new SolidColorBrush(cyan, 0.85), new Rect(820, 300, 120, 3));
        context.FillRectangle(new SolidColorBrush(cyan, 0.5), new Rect(820, 309, 72, 3));
        context.FillRectangle(new SolidColorBrush(amber, 0.7), new Rect(230, 330, 3, 90));

        // The wet street, with the sign and the bars reflected.
        context.FillRectangle(new SolidColorBrush(street), new Rect(0, Street, CanvasWidth, 160));
        context.FillRectangle(new SolidColorBrush(magenta, 0.16), new Rect(1006, 572, 30, 60));
        context.FillRectangle(new SolidColorBrush(cyan, 0.3), new Rect(820, 576, 120, 2));
        context.FillRectangle(new SolidColorBrush(line), new Rect(0, Street, CanvasWidth, 1));

        var rain = new Pen(new SolidColorBrush(inkMuted, 0.18), 1);
        foreach (var d in Town.Rain)
            context.DrawLine(rain, new Point(d.X, d.Y), new Point(d.X - d.L * 0.25, d.Y + d.L));
    }

    static Color WithAlpha(Color c, double alpha) => Color.FromArgb((byte)Math.Round(alpha * 255), c.R, c.G, c.B);

    enum Light
    {
        Lamp,
        Cyan,
        Magenta,
    }

    readonly record struct Block(double X, double W, double H);

    readonly record struct Lit(double X, double Y, Light Kind, double Opacity);

    readonly record struct Drop(double X, double Y, double L);

    /// <summary>The skyline, from a fixed seed.</summary>
    sealed record City(List<Block> Back, List<Block> Front, List<Lit> Windows, List<Drop> Rain)
    {
        public static City Build()
        {
            // The Park–Miller generator, seed 84.
            long s = 84;
            double R()
            {
                s = s * 16807 % 2147483647;
                return (s - 1) / 2147483646.0;
            }
            var city = new City([], [], [], []);
            double x = -20;
            while (x < 1300)
            {
                var w = 40 + R() * 70;
                var h = 180 + R() * 260;
                city.Back.Add(new Block(x, w, h));
                x += w + 4 + R() * 10;
            }
            x = -10;
            while (x < 1300)
            {
                var fw = 60 + R() * 110;
                var fh = 120 + R() * 320;
                city.Front.Add(new Block(x, fw, fh));
                for (var wy = Street - fh + 14; wy < 548; wy += 9)
                {
                    for (var wx = x + 6; wx < x + fw - 8; wx += 7)
                    {
                        var t = R();
                        if (t < 0.11)
                            city.Windows.Add(new Lit(wx, wy, t < 0.016 ? Light.Cyan : t < 0.03 ? Light.Magenta : Light.Lamp, 0.35 + R() * 0.5));
                    }
                }
                x += fw + 6 + R() * 26;
            }
            for (var i = 0; i < 90; i++)
                city.Rain.Add(new Drop(R() * 1400 - 60, R() * 720, 18 + R() * 30));
            return city;
        }
    }
}
