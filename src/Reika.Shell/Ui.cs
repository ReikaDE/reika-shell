// SPDX-FileCopyrightText: 2026 ReikaDE contributors
// SPDX-License-Identifier: GPL-3.0-or-later

using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Threading;
using Reika.UI.Controls;
using L = Reika.Localization.Localization;

namespace Reika.Shell;

/// <summary>Small helpers for controls built in code.</summary>
static class Ui
{
    /// <summary>Binds a property to a theme resource, so it follows theme switches.</summary>
    public static T Res<T>(this T control, AvaloniaProperty property, string key) where T : Control
    {
        control.Bind(property, control.GetResourceObservable(key));
        return control;
    }

    /// <summary>A brush resource by its token name (<c>surface-100</c>).</summary>
    public static string Brush(string token) => "Reika.Brush." + Pascal(token);

    /// <summary>Sets where a control goes in a <see cref="DockPanel"/>.</summary>
    public static T Docked<T>(this T control, Dock dock) where T : Control
    {
        DockPanel.SetDock(control, dock);
        return control;
    }

    /// <summary>A theme resource's current value.</summary>
    public static T? Find<T>(this Control control, string key)
        => control.TryFindResource(key, out var value) && value is T t ? t : default;

    /// <summary>A brush token's current brush.</summary>
    public static IBrush? BrushOf(this Control control, string token) => control.Find<IBrush>(Brush(token));

    /// <summary>A small button for a popup's header: a glyph, with its name as tooltip.</summary>
    public static Button HeaderButton(string name, string glyph, Func<string> tip)
    {
        var button = new Button { Name = name, Content = new Icon { Glyph = glyph, Size = 14 } };
        button.Res(StyledElement.ThemeProperty, "Reika.HeaderButton");
        button.Bind(ToolTip.TipProperty, L.Observe(tip));
        button.Bind(Avalonia.Automation.AutomationProperties.NameProperty, L.Observe(tip));
        return button;
    }

    /// <summary>
    /// Puts the keyboard focus in an open menu, so Escape and the arrows
    /// reach it once the panel passes them on (<see cref="Panels.PanelWindow.KeysTo"/>).
    /// </summary>
    /// <returns>The menu's presenter, where the keys go.</returns>
    public static InputElement? FocusMenu(MenuFlyout menu)
    {
        if (menu.Items.OfType<MenuItem>().FirstOrDefault()?.Parent is not InputElement presenter)
            return null;
        presenter.Focusable = true;
        presenter.Focus();
        return presenter;
    }

    /// <summary>
    /// Closes an open popup when its window closes under it. The compositor
    /// dismisses a panel's popup on a click outside the shell (a window),
    /// where the panel gets no focus-leave, and Avalonia's popup does not
    /// hear of it: it would stay open, and the panel keep the keyboard.
    /// </summary>
    public static void CloseWithWindow(Popup popup)
    {
        if (popup.Child is { } child)
            CloseWithWindow(child, () => popup.IsOpen, () => popup.IsOpen = false);
    }

    /// <inheritdoc cref="CloseWithWindow(Popup)"/>
    public static void CloseWithWindow(MenuFlyout menu)
    {
        if (menu.Items.OfType<Control>().FirstOrDefault() is { } item)
            CloseWithWindow(item, () => menu.IsOpen, menu.Hide);
    }

    static void CloseWithWindow(Visual inside, Func<bool> isOpen, Action close)
    {
        if (TopLevel.GetTopLevel(inside) is not PopupRoot root)
            return;
        void OnClosed(object? sender, EventArgs e)
        {
            root.Closed -= OnClosed;
            // Not while the window is closing; and not if it opened again.
            Dispatcher.UIThread.Post(() =>
            {
                if (isOpen() && TopLevel.GetTopLevel(inside) is null or PopupRoot { PlatformImpl: null })
                    close();
            });
        }
        root.Closed += OnClosed;
    }

    static string Pascal(string token)
        => string.Concat(token.Split('-').Select(p => char.ToUpperInvariant(p[0]) + p[1..]));
}
