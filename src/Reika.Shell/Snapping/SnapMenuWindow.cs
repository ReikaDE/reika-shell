// SPDX-FileCopyrightText: 2026 ReikaDE contributors
// SPDX-License-Identifier: GPL-3.0-or-later

using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Reika.Shell.Surfaces;

namespace Reika.Shell.Snapping;

/// <summary>
/// The menu of snap layouts below a window's maximize button, or above it
/// where the screen ends. The surface is only as large as the menu: the
/// compositor closes the menu when the pointer leaves it. It has the
/// keyboard only when a key opened it.
/// </summary>
sealed class SnapMenuWindow : ShellWindow
{
    /// <summary>The space between the button and the menu, and the least between it and the screen's edges.</summary>
    const double Gap = 4;

    readonly ShellSnapMenu _menu;
    readonly SnapLayouts _layouts;

    public SnapMenuWindow(ShellSnapMenu menu)
        : base(new ShellSurfaceOptions
        {
            Layer = ShellLayer.Overlay,
            Edges = ShellEdges.Top | ShellEdges.Left,
            Width = SnapLayouts.MenuWidth,
            Height = SnapLayouts.MenuHeight,
            ExclusiveZone = -1,
            Keyboard = menu.ByKey ? ShellKeyboard.Exclusive : ShellKeyboard.None,
            Namespace = "reika-snap-menu",
            Output = menu.Output,
        })
    {
        _menu = menu;
        _layouts = new SnapLayouts(menu.ByKey);
        Width = SnapLayouts.MenuWidth;
        Height = SnapLayouts.MenuHeight;
        this.Res(BackgroundProperty, Ui.Brush("surface-100"));
        Content = _layouts;
        var at = Place(menu.Button, Screens.All.FirstOrDefault(s => s.DisplayName == menu.Output)?.Bounds.Size.ToSize(1));
        SetMargin(new Thickness(at.X, at.Y, 0, 0));

        _layouts.Chosen += (_, zone) =>
        {
            Write($"chose {zone.Left} {zone.Top} {zone.Right} {zone.Bottom}");
            ShellWindows.Choose(_menu, zone);
        };
        AddHandler(KeyDownEvent, OnKey, RoutingStrategies.Tunnel);
        Activated += (_, _) => FocusFirst();
        Opened += (_, _) =>
        {
            Write(FormattableString.Invariant($"opened at {at.X:F0},{at.Y:F0}, scale {RenderScaling}"));
            FocusFirst();
        };
        Closed += (_, _) => Write("closed");
    }

    /// <summary>
    /// The menu's top left corner: its right edge at the button's, but
    /// within the screen.
    /// </summary>
    internal static Point Place(Rect button, Size? screen)
    {
        var x = button.Right - SnapLayouts.MenuWidth;
        var y = button.Bottom + Gap;
        if (screen is { } size)
        {
            x = Math.Min(x, size.Width - SnapLayouts.MenuWidth - Gap);
            var above = button.Top - Gap - SnapLayouts.MenuHeight;
            if (y + SnapLayouts.MenuHeight > size.Height && above >= 0)
                y = above;
        }
        return new Point(Math.Max(x, Gap), Math.Max(y, 0));
    }

    void FocusFirst()
    {
        if (_menu.ByKey)
            _layouts.FocusFirst();
    }

    void OnKey(object? sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape)
        {
            e.Handled = true;
            Write("canceled");
            ShellWindows.Cancel(_menu);
        }
        else if (e.KeyModifiers == KeyModifiers.None && _layouts.Move(e.Key))
        {
            e.Handled = true;
        }
    }

    void Write(string what) => Log.Write($"snap menu: {what} ({_menu.Output})");
}
