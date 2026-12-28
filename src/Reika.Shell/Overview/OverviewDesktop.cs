// SPDX-FileCopyrightText: 2026 ReikaDE contributors
// SPDX-License-Identifier: GPL-3.0-or-later

using System.Globalization;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Shapes;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using Reika.Shell.Panels;
using Reika.Shell.Surfaces;
using Reika.UI;
using Reika.UI.Controls;
using Reika.UI.Theme;

namespace Reika.Shell.Overview;

/// <summary>A desktop in the overview: a miniature over its number, its name, and how many windows it has. A click shows it; an empty one can be removed.</summary>
sealed class OverviewDesktop : StackPanel
{
    static readonly Size Miniature = new(176, 93);

    readonly DesktopMiniature _miniature = new() { Width = Miniature.Width, Height = Miniature.Height };
    readonly Border _glow = new();
    readonly Rectangle _drop = new() { StrokeThickness = 2, StrokeDashArray = [3, 2], Margin = new Thickness(-5), IsHitTestVisible = false, IsVisible = false };
    readonly Button _remove = new() { Classes = { "tray" }, Width = 20, Height = 18, Content = new Icon { Glyph = "close", Size = 12 } };
    readonly TextBlock _number = Data("mono", "muted");
    readonly TextBlock _name = Data();
    readonly TextBlock _count = Data("muted");

    public OverviewDesktop(int number)
    {
        Width = Miniature.Width;
        Spacing = 6;
        _glow.Child = _miniature;
        Button = new Button { Name = $"Desktop-{number}", Width = Miniature.Width, Height = Miniature.Height, Content = _glow };
        Button.Classes.Add("desk");
        Button.Res(ThemeProperty, "Reika.Shell.PanelButton");
        _drop.Res(Shape.StrokeProperty, Ui.Brush("cyan"));
        _remove.Name = $"Remove-{number}";
        _remove.Res(ThemeProperty, "Reika.Shell.PanelButton");
        _name.TextTrimming = TextTrimming.CharacterEllipsis;
        Children.Add(new Panel { Children = { Button, _drop } });
        Children.Add(new Border
        {
            Padding = new Thickness(6, 2, 2, 2),
            Height = 22,
            HorizontalAlignment = HorizontalAlignment.Stretch,
            Child = new DockPanel
            {
                Children =
                {
                    _remove.Docked(Dock.Right),
                    new DockPanel
                    {
                        HorizontalAlignment = HorizontalAlignment.Left,
                        HorizontalSpacing = 6,
                        Children = { _number.Docked(Dock.Left), _count.Docked(Dock.Right), _name },
                    },
                },
            },
        }.Res(Border.BackgroundProperty, Ui.Brush("plate")));
    }

    public Button Button { get; }

    public Button Remove => _remove;

    /// <summary>The desktop, as last shown.</summary>
    public ShellDesktop? Desk { get; private set; }

    /// <summary>Whether a window being dragged would go there.</summary>
    public bool IsTarget
    {
        get => _drop.IsVisible;
        set => _drop.IsVisible = value;
    }

    /// <summary>Shows the desktop with its windows; <paramref name="canRemove"/> when it is not the only one.</summary>
    public void Update(ShellDesktop desk, IReadOnlyList<ShellToplevel> windows, string output, bool canRemove)
    {
        Desk = desk;
        _remove.IsVisible = canRemove && windows.Count == 0;
        var remove = Strings.ShellOverviewRemove(desk.Number);
        AutomationProperties.SetName(_remove, remove);
        ToolTip.SetTip(_remove, remove);
        var named = Pager.Named(desk);
        _number.Text = desk.Number.ToString(CultureInfo.InvariantCulture);
        _number.IsVisible = named;
        _name.Text = named ? desk.Name : Strings.ShellTaskDesktopNumber(desk.Number);
        _count.Text = FormattableString.Invariant($"· {windows.Count}");
        AutomationProperties.SetName(Button, named
            ? Strings.ShellPagerDesktop(desk.Number, desk.Name, windows.Count)
            : Strings.ShellPagerDesktopNumber(desk.Number, windows.Count));
        _miniature.Show(DesktopMap.Of(windows.Where(w => !w.IsMinimized).ToList(), output, Miniature)
            .Select(m => (m.Place, TaskFocus.IsActive(m.Window))).ToList(), desk.Active);
        if (desk.Active)
            _glow.Res(Border.BoxShadowProperty, "Reika.Shadow.FieldGlow");
        else
            _glow.BoxShadow = default;
    }

    static TextBlock Data(params string[] classes)
    {
        var text = new TextBlock { FontSize = 12, LineHeight = 16, VerticalAlignment = VerticalAlignment.Center };
        text.Classes.AddRange(classes);
        return text.AsData();
    }
}

/// <summary>A small picture of a desktop: a sky and a street, and its windows' frames where they are.</summary>
sealed class DesktopMiniature : Control
{
    IReadOnlyList<(Rect Place, bool Active)> _windows = [];
    bool _current;

    public DesktopMiniature()
    {
        ClipToBounds = true;
        AttachedToVisualTree += (_, _) => Appearance.Changed += OnAppearance;
        DetachedFromVisualTree += (_, _) => Appearance.Changed -= OnAppearance;
    }

    public void Show(IReadOnlyList<(Rect Place, bool Active)> windows, bool current)
    {
        if (_current == current && _windows.SequenceEqual(windows))
            return;
        _windows = windows;
        _current = current;
        InvalidateVisual();
    }

    void OnAppearance(object? sender, ThemeData theme) => Dispatcher.UIThread.Post(InvalidateVisual);

    public override void Render(DrawingContext context)
    {
        var size = Bounds.Size;
        Color Of(string token) => this.BrushOf(token) is ISolidColorBrush b ? b.Color : default;
        context.FillRectangle(new LinearGradientBrush
        {
            StartPoint = new RelativePoint(0, 0, RelativeUnit.Relative),
            EndPoint = new RelativePoint(0, 1, RelativeUnit.Relative),
            GradientStops =
            {
                new GradientStop(Of("sky-top"), 0),
                new GradientStop(Of("sky-haze"), 0.74),
                new GradientStop(Of("street"), 0.74),
                new GradientStop(Of("street"), 1),
            },
        }, new Rect(size));
        // On whole device pixels.
        var scale = TopLevel.GetTopLevel(this)?.RenderScaling ?? 1;
        var line = Math.Max(1, Math.Round(scale)) / scale;
        double Snap(double at) => Math.Round(at * scale) / scale;
        foreach (var (place, active) in _windows)
        {
            var left = Snap(place.Left);
            var top = Snap(place.Top);
            var frame = new Rect(left, top, Snap(place.Right) - left, Snap(place.Bottom) - top);
            context.FillRectangle(this.BrushOf("surface-200") ?? Brushes.Black, frame);
            Edge(context, frame, line, active ? "cyan" : "line-strong");
        }
        Edge(context, new Rect(size), _current ? 2 * line : line, _current ? "cyan" : "line-strong");
    }

    void Edge(DrawingContext context, Rect rect, double line, string token)
    {
        if (this.BrushOf(token) is { } brush)
            context.DrawRectangle(new Pen(brush, line), rect.Deflate(line / 2));
    }
}
