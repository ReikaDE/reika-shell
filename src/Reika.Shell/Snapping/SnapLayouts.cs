// SPDX-FileCopyrightText: 2026 ReikaDE contributors
// SPDX-License-Identifier: GPL-3.0-or-later

using Avalonia;
using Avalonia.Automation;
using Avalonia.Automation.Peers;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Input;
using Avalonia.VisualTree;
using Reika.Shell.Surfaces;
using L = Reika.Localization.Localization;

namespace Reika.Shell.Snapping;

/// <summary>
/// The menu's content (the design's <c>SnapLayouts</c>): six small screens,
/// each divided into zones. A click on a zone, or Enter, chooses it.
/// </summary>
sealed class SnapLayouts : UserControl
{
    public const double MenuWidth = 228, MenuHeight = 2 * Around + LabelHeight + 2 * LayoutHeight + 2 * Gap;

    const double Around = 10, Gap = 8, LabelHeight = 16, LayoutHeight = 42;
    const int Columns = 3, Whole = ShellZone.Whole, Half = Whole / 2, Third = Whole / 3, Main = Whole / 5 * 3;

    readonly List<Button> _zones = [];
    readonly bool _keys;
    Point? _pointer;

    /// <param name="keys">
    /// Whether the menu has the keyboard. Then the zone with the keyboard is
    /// the only one that looks chosen, and the pointer takes it along.
    /// </param>
    public SnapLayouts(bool keys)
    {
        _keys = keys;
        var grid = new Grid
        {
            ColumnDefinitions = new ColumnDefinitions("*,*,*"),
            RowDefinitions = new RowDefinitions("*,*"),
            ColumnSpacing = Gap,
            RowSpacing = Gap,
            Height = 2 * LayoutHeight + Gap,
        };
        foreach (var (name, zones) in Layouts())
        {
            var layout = Layout(name, zones);
            Grid.SetColumn(layout, grid.Children.Count % Columns);
            Grid.SetRow(layout, grid.Children.Count / Columns);
            grid.Children.Add(layout);
        }
        var frame = new Border
        {
            Name = "SnapMenu",
            BorderThickness = new Thickness(1),
            Padding = new Thickness(Around - 1),
            Child = new StackPanel
            {
                Spacing = Gap,
                Children =
                {
                    new TextBlock { Text = Strings.ShellSnapTitle.ToUpper(L.Culture), Classes = { "label" }, Height = LabelHeight },
                    grid,
                },
            },
        };
        frame.Res(Border.BorderBrushProperty, Ui.Brush("line-strong"));
        Content = frame;
        this.Res(TextElement.ForegroundProperty, Ui.Brush("ink"));
        AutomationProperties.SetName(this, Strings.ShellSnapName);
        AutomationProperties.SetControlTypeOverride(this, AutomationControlType.Menu);
    }

    /// <summary>Raised when the user chose a zone.</summary>
    public event EventHandler<ShellZone>? Chosen;

    static (string Name, ShellZone[] Zones)[] Layouts() =>
    [
        (Strings.ShellSnapHalves, [new(0, 0, Half, Whole), new(Half, 0, Whole, Whole)]),
        (Strings.ShellSnapTwoThirds, [new(0, 0, 2 * Third, Whole), new(2 * Third, 0, Whole, Whole)]),
        (Strings.ShellSnapThirds, [new(0, 0, Third, Whole), new(Third, 0, 2 * Third, Whole), new(2 * Third, 0, Whole, Whole)]),
        (Strings.ShellSnapMain, [new(0, 0, Main, Whole), new(Main, 0, Whole, Half), new(Main, Half, Whole, Whole)]),
        (Strings.ShellSnapQuarters,
            [new(0, 0, Half, Half), new(Half, 0, Whole, Half), new(0, Half, Half, Whole), new(Half, Half, Whole, Whole)]),
        (Strings.ShellSnapMaximize, [ShellZone.All]),
    ];

    Border Layout(string name, ShellZone[] zones)
    {
        var panel = new ZonePanel();
        for (var i = 0; i < zones.Length; i++)
        {
            var zone = zones[i];
            var button = new Button { Tag = zone };
            button.Classes.Set("keys", _keys);
            button.Res(ThemeProperty, "Reika.Shell.SnapZone");
            AutomationProperties.SetName(button, zones.Length == 1 ? name : Strings.ShellSnapZone(name, i + 1));
            AutomationProperties.SetControlTypeOverride(button, AutomationControlType.MenuItem);
            button.Click += (_, _) => Chosen?.Invoke(this, zone);
            _zones.Add(button);
            panel.Children.Add(button);
        }
        var layout = new Border { BorderThickness = new Thickness(1), Child = panel };
        layout.Res(Border.BackgroundProperty, Ui.Brush("surface-200"));
        layout.Res(Border.BorderBrushProperty, Ui.Brush("line"));
        ToolTip.SetTip(layout, name);
        return layout;
    }

    protected override void OnPointerEntered(PointerEventArgs e)
    {
        base.OnPointerEntered(e);
        OnPointer(e);
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        OnPointer(e);
    }

    /// <summary>
    /// Puts the keyboard on the zone the pointer moved to. One that only
    /// lies under the pointer, because the menu opened there, is not meant.
    /// </summary>
    void OnPointer(PointerEventArgs e)
    {
        var at = e.GetPosition(this);
        var moved = _pointer is { } before && before != at;
        _pointer = at;
        if (_keys && moved && _zones.Find(z => z.IsPointerOver) is { IsFocused: false } zone)
            zone.Focus(NavigationMethod.Directional);
    }

    /// <summary>Puts the keyboard on the first zone, unless it is on one.</summary>
    public void FocusFirst()
    {
        if (!_zones.Any(z => z.IsFocused))
            _zones[0].Focus(NavigationMethod.Directional);
    }

    /// <summary>
    /// Moves the keyboard to the next zone in an arrow's direction, or to
    /// the first or last for Home and End.
    /// </summary>
    /// <returns>Whether the key is one of these.</returns>
    public bool Move(Key key)
    {
        if (key is not (Key.Left or Key.Right or Key.Up or Key.Down or Key.Home or Key.End))
            return false;
        var from = _zones.Find(z => z.IsFocused);
        var to = key switch
        {
            Key.Home => _zones[0],
            Key.End => _zones[^1],
            _ when from is null => _zones[0],
            _ => Next(from, key),
        };
        to?.Focus(NavigationMethod.Directional);
        return true;
    }

    /// <summary>The zone nearest in a direction; null where there is none.</summary>
    Button? Next(Button from, Key key)
    {
        var a = BoundsOf(from);
        Button? best = null;
        var least = double.PositiveInfinity;
        foreach (var zone in _zones)
        {
            var b = BoundsOf(zone);
            var (away, aside) = key switch
            {
                Key.Left => (a.Left - b.Right, Aside(a.Top, a.Bottom, b.Top, b.Bottom)),
                Key.Right => (b.Left - a.Right, Aside(a.Top, a.Bottom, b.Top, b.Bottom)),
                Key.Up => (a.Top - b.Bottom, Aside(a.Left, a.Right, b.Left, b.Right)),
                _ => (b.Top - a.Bottom, Aside(a.Left, a.Right, b.Left, b.Right)),
            };
            // Zones meet, with a rounding error.
            if (zone == from || away < -1 || aside is null)
                continue;
            var distance = Math.Max(0, away) * 1000 + aside.Value;
            if (distance < least)
                (best, least) = (zone, distance);
        }
        return best;
    }

    /// <summary>How far apart the centers of two ranges are; null when the ranges do not overlap.</summary>
    static double? Aside(double from, double to, double otherFrom, double otherTo) =>
        Math.Min(to, otherTo) - Math.Max(from, otherFrom) > 1 ? Math.Abs(from + to - otherFrom - otherTo) / 2 : null;

    Rect BoundsOf(Button zone) => new(zone.TranslatePoint(default, this) ?? default, zone.Bounds.Size);

    /// <summary>Places the zones as the screen would be divided, on whole pixels.</summary>
    sealed class ZonePanel : Panel
    {
        protected override Size MeasureOverride(Size availableSize)
        {
            foreach (var child in Children)
                child.Measure(availableSize);
            return default;
        }

        protected override Size ArrangeOverride(Size finalSize)
        {
            var scale = TopLevel.GetTopLevel(this)?.RenderScaling ?? 1;
            double At(int edge, double length) => Math.Round(length * edge / Whole * scale) / scale;
            foreach (var child in Children)
            {
                if (child.Tag is ShellZone zone)
                {
                    child.Arrange(new Rect(
                        new Point(At(zone.Left, finalSize.Width), At(zone.Top, finalSize.Height)),
                        new Point(At(zone.Right, finalSize.Width), At(zone.Bottom, finalSize.Height))));
                }
            }
            return finalSize;
        }
    }
}
