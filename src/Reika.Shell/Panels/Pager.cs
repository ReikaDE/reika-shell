// SPDX-FileCopyrightText: 2026 ReikaDE contributors
// SPDX-License-Identifier: GPL-3.0-or-later

using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Shapes;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using Reika.Shell.Surfaces;
using Reika.UI.Theme;
using L = Reika.Localization.Localization;

namespace Reika.Shell.Panels;

/// <summary>
/// The panel's desktops: one 34 × 22 miniature each, 3 px apart, with its
/// windows drawn as outlines (the active one filled cyan); the current
/// desktop tinted cyan. A click shows a desktop; the wheel steps through
/// them. Hidden with only one desktop.
/// </summary>
sealed class Pager : StackPanel
{
    const double DeskWidth = 34, DeskHeight = 22;

    // Where outlines go, in parts of the miniature: the window list has no
    // geometry, so windows are drawn cascaded, the most recent on top.
    static readonly (double X, double Y)[] Cascade = [(0.12, 0.16), (0.3, 0.3), (0.2, 0.44), (0.42, 0.22)];

    readonly PanelWindow _panel;

    public Pager(PanelWindow panel)
    {
        _panel = panel;
        Name = "Pager";
        Spacing = 3;
        Orientation = panel.Vertical ? Orientation.Vertical : Orientation.Horizontal;
        VerticalAlignment = VerticalAlignment.Center;
        HorizontalAlignment = HorizontalAlignment.Center;
        Margin = panel.Vertical ? new Thickness(0, 6) : new Thickness(6, 0);
        ShellWindows.DesktopsChanged += OnChanged;
        ShellWindows.WindowsChanged += OnChanged;
        L.LanguageChanged += OnChanged;
        Appearance.Changed += OnAppearance;
        panel.Closed += (_, _) =>
        {
            ShellWindows.DesktopsChanged -= OnChanged;
            ShellWindows.WindowsChanged -= OnChanged;
            L.LanguageChanged -= OnChanged;
            Appearance.Changed -= OnAppearance;
        };
        PointerWheelChanged += OnWheel;
        Rebuild();
    }

    void OnChanged(object? sender, EventArgs e) => Rebuild();

    void OnAppearance(object? sender, ThemeData e) => Dispatcher.UIThread.Post(Rebuild);

    void Rebuild()
    {
        Children.Clear();
        var desks = ShellWindows.Desktops.OrderBy(d => d.Number).ToList();
        IsVisible = ShellWindows.HasDesktops && desks.Count > 1;
        foreach (var desk in desks)
            Children.Add(Desk(desk));
    }

    /// <summary>Whether a desktop has a name besides its number.</summary>
    internal static bool Named(ShellDesktop desk)
        => !string.IsNullOrWhiteSpace(desk.Name) && desk.Name.Trim() != desk.Number.ToString(System.Globalization.CultureInfo.InvariantCulture);

    Control Desk(ShellDesktop desk)
    {
        var windows = ShellWindows.Windows.Where(w => w.Desktop == desk.Number && w.Parent is null && !w.IsMinimized).ToList();
        var canvas = new Canvas { Width = DeskWidth, Height = DeskHeight, ClipToBounds = true };
        var shown = windows.TakeLast(Cascade.Length).ToList();
        for (var i = 0; i < shown.Count; i++)
        {
            var w = shown[i];
            var (x, y) = Cascade[i];
            var outline = new Rectangle
            {
                Width = Math.Round(DeskWidth * 0.46),
                Height = Math.Round(DeskHeight * 0.46),
                StrokeThickness = 1,
            };
            outline.Res(Shape.StrokeProperty, Ui.Brush(desk.Active ? "cyan" : "ink-muted"));
            outline.Res(Shape.FillProperty, Ui.Brush(TaskFocus.IsActive(w) ? "cyan" : "surface-400"));
            Canvas.SetLeft(outline, Math.Round(DeskWidth * x));
            Canvas.SetTop(outline, Math.Round(DeskHeight * y));
            canvas.Children.Add(outline);
        }
        var edge = new Border { BorderThickness = new Thickness(1), IsHitTestVisible = false };
        edge.Res(Border.BorderBrushProperty, Ui.Brush(desk.Active ? "cyan" : "line-strong"));
        var button = new Button
        {
            Name = $"Desk-{desk.Number}",
            Width = DeskWidth,
            Height = DeskHeight,
            Padding = default,
            Content = new Panel { Children = { canvas, edge } },
        };
        button.Classes.Add("desk");
        button.Classes.Set("current", desk.Active);
        button.Res(ThemeProperty, "Reika.Shell.PanelButton");
        var tip = Named(desk) ? Strings.ShellPagerDesktop(desk.Number, desk.Name, windows.Count) : Strings.ShellPagerDesktopNumber(desk.Number, windows.Count);
        ToolTip.SetTip(button, tip);
        _panel.PlaceTip(button);
        Avalonia.Automation.AutomationProperties.SetName(button, tip);
        button.Click += (_, _) =>
        {
            _panel.Log($"desktop {desk.Number}");
            ShellWindows.ActivateDesktop(desk);
        };
        return button;
    }

    void OnWheel(object? sender, PointerWheelEventArgs e)
    {
        var desks = ShellWindows.Desktops.OrderBy(d => d.Number).ToList();
        var at = desks.FindIndex(d => d.Active);
        if (at < 0 || e.Delta.Y == 0)
            return;
        // Up (away from you) goes back, as Plasma's pager; no wrapping.
        var next = at + (e.Delta.Y > 0 ? -1 : 1);
        if (next >= 0 && next < desks.Count)
        {
            _panel.Log($"desktop {desks[next].Number}");
            ShellWindows.ActivateDesktop(desks[next]);
        }
        e.Handled = true;
    }
}
