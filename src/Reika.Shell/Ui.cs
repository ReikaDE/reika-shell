// SPDX-FileCopyrightText: 2026 ReikaDE contributors
// SPDX-License-Identifier: GPL-3.0-or-later

using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;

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

    /// <summary>A theme resource's current value.</summary>
    public static T? Find<T>(this Control control, string key)
        => control.TryFindResource(key, out var value) && value is T t ? t : default;

    /// <summary>A brush token's current brush.</summary>
    public static IBrush? BrushOf(this Control control, string token) => control.Find<IBrush>(Brush(token));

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

    static string Pascal(string token)
        => string.Concat(token.Split('-').Select(p => char.ToUpperInvariant(p[0]) + p[1..]));
}
