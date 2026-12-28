// SPDX-FileCopyrightText: 2026 ReikaDE contributors
// SPDX-License-Identifier: GPL-3.0-or-later

using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using Reika.Shell.Surfaces;
using Reika.UI;

namespace Reika.Shell.Panels;

/// <summary>
/// A window in a <see cref="TaskGroupPopup"/>: its icon and title over a
/// live picture of it, or a sketch when the compositor has none.
/// </summary>
sealed class GroupCard : Button
{
    // The picture has 6 px around it, inside the card's line of 1 px.
    const double CardWidth = 150, ViewWidth = CardWidth - 14, ViewHeight = 84;

    // The sketch's lines: widths in percent, as the design draws them.
    static readonly int[][] Sketches = [[70, 40, 85, 55], [50, 90, 30, 65], [80, 60, 45, 75], [40, 75, 90, 35]];

    // A picture comes within a frame or two. Until then the card is empty:
    // a sketch would only flash.
    static readonly TimeSpan SketchDelay = TimeSpan.FromMilliseconds(300);

    readonly AppIcon _icon = new(14);
    readonly TextBlock _title = new TextBlock
    {
        FontSize = 12,
        LineHeight = 16,
        TextTrimming = TextTrimming.CharacterEllipsis,
        VerticalAlignment = VerticalAlignment.Center,
    }.AsData();
    readonly WindowPreview _preview = new() { Name = "Preview" };
    readonly Canvas _sketch;
    bool _waited;

    public GroupCard(PanelWindow panel, ShellToplevel window, int index)
    {
        Window = window;
        Name = $"Card-{window.Id}";
        Width = CardWidth;
        Padding = default;
        HorizontalContentAlignment = HorizontalAlignment.Stretch;
        Classes.Add("card");
        this.Res(ThemeProperty, "Reika.Shell.PanelButton");
        this.Res(BackgroundProperty, Ui.Brush("surface-300"));

        DockPanel.SetDock(_icon, Dock.Left);
        _icon.Margin = new Thickness(0, 0, 6, 0);
        _sketch = Sketch(Sketches[index % Sketches.Length]);
        _sketch.IsVisible = false;
        var view = new Panel { Height = ViewHeight, Margin = new Thickness(6, 0, 6, 6), Children = { _sketch, _preview } };
        view.Res(Panel.BackgroundProperty, Ui.Brush("surface-000"));
        Content = new StackPanel
        {
            Children =
            {
                new DockPanel { Margin = new Thickness(8, 6), Children = { _icon, _title } },
                view,
            },
        };

        _preview.PropertyChanged += (_, e) =>
        {
            if (e.Property != WindowPreview.WindowSizeProperty)
                return;
            ShowSketch();
            panel.Log(_preview.WindowSize is { } size
                ? FormattableString.Invariant($"preview {Window.Id}: {size.Width}x{size.Height}")
                : $"preview {Window.Id}: none");
        };
        Update(window);
        DispatcherTimer.RunOnce(() =>
        {
            _waited = true;
            ShowSketch();
        }, SketchDelay);
    }

    public ShellToplevel Window { get; private set; }

    protected override Type StyleKeyOverride => typeof(Button);

    /// <summary>Shows the window as it is now.</summary>
    public void Update(ShellToplevel window)
    {
        Window = window;
        _icon.Names = AppIcon.For(window.Icon, window.AppId);
        _title.Text = window.Title;
        _preview.Window = window.Identifier;
        Classes.Set("current", TaskFocus.IsActive(window));
        AutomationProperties.SetName(this, window.Title);
        ShowSketch();
    }

    void ShowSketch() => _sketch.IsVisible = _preview.WindowSize is null && (_waited || Window.Identifier.Length == 0);

    static Canvas Sketch(int[] widths)
    {
        var sketch = new Canvas { ClipToBounds = true };
        for (var i = 0; i < widths.Length; i++)
        {
            var line = new Border { Height = 3, Width = (ViewWidth - 8) * widths[i] / 100.0, Opacity = i == 0 ? 0.6 : 1 };
            line.Res(Border.BackgroundProperty, Ui.Brush(i == 0 ? "cyan" : "line"));
            Canvas.SetLeft(line, 8);
            Canvas.SetTop(line, 10 + i * 12);
            sketch.Children.Add(line);
        }
        return sketch;
    }
}
