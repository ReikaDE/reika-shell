// SPDX-FileCopyrightText: 2026 ReikaDE contributors
// SPDX-License-Identifier: GPL-3.0-or-later

using Avalonia;
using Avalonia.Controls;
using Avalonia.Threading;
using Reika.Shell.Surfaces;

namespace Reika.Shell.Panels;

/// <summary>
/// A live picture of a window, or a sketch of one when the compositor has
/// none.
/// </summary>
sealed class WindowPicture : Panel
{
    // The sketch's lines: widths in percent, as the design draws them.
    static readonly int[][] Sketches = [[70, 40, 85, 55], [50, 90, 30, 65], [80, 60, 45, 75], [40, 75, 90, 35]];

    // A picture comes within a frame or two. Until then there is nothing:
    // a sketch would only flash.
    static readonly TimeSpan SketchDelay = TimeSpan.FromMilliseconds(300);

    readonly WindowPreview _preview = new() { Name = "Preview" };
    readonly Canvas _sketch;
    bool _waited;

    /// <param name="width">How wide it is, for the sketch.</param>
    /// <param name="index">Which sketch.</param>
    /// <param name="over">A label on top of the picture.</param>
    public WindowPicture(double width, int index, Control? over = null)
    {
        _sketch = Sketch(Sketches[index % Sketches.Length], width);
        _sketch.IsVisible = false;
        _preview.Child = over;
        Children.Add(_sketch);
        Children.Add(_preview);
        _preview.PropertyChanged += (_, e) =>
        {
            if (e.Property != WindowPreview.WindowSizeProperty)
                return;
            ShowSketch();
            SizeChangedTo?.Invoke(this, _preview.WindowSize is { } size
                ? FormattableString.Invariant($"{size.Width}x{size.Height}")
                : "none");
        };
        DispatcherTimer.RunOnce(() =>
        {
            _waited = true;
            ShowSketch();
        }, SketchDelay);
    }

    /// <summary>What lies over the picture: one control, whose rectangle is left out of it.</summary>
    public Control? Over
    {
        get => _preview.Child;
        set => _preview.Child = value;
    }

    /// <summary>For logs: the window's size once there is a picture, or that there is none.</summary>
    public event EventHandler<string>? SizeChangedTo;

    /// <summary>The window's identifier.</summary>
    public string Window
    {
        get => _preview.Window ?? "";
        set
        {
            _preview.Window = value;
            ShowSketch();
        }
    }

    void ShowSketch() => _sketch.IsVisible = _preview.WindowSize is null && (_waited || Window.Length == 0);

    static Canvas Sketch(int[] widths, double width)
    {
        var sketch = new Canvas { ClipToBounds = true };
        for (var i = 0; i < widths.Length; i++)
        {
            var line = new Border { Height = 3, Width = (width - 8) * widths[i] / 100.0, Opacity = i == 0 ? 0.6 : 1 };
            line.Res(Border.BackgroundProperty, Ui.Brush(i == 0 ? "cyan" : "line"));
            Canvas.SetLeft(line, 8);
            Canvas.SetTop(line, 10 + i * 12);
            sketch.Children.Add(line);
        }
        return sketch;
    }
}
