// SPDX-FileCopyrightText: 2026 ReikaDE contributors
// SPDX-License-Identifier: GPL-3.0-or-later

using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;

namespace Reika.Shell;

/// <summary>
/// Small helpers for controls built in code: the shell's names, in the
/// shell's namespace, so the shell's files linked here build unchanged.
/// </summary>
static class Ui
{
    /// <summary>Binds a property to a theme resource, so it follows theme switches.</summary>
    public static T Res<T>(this T control, AvaloniaProperty property, string key) where T : Control
    {
        control.Bind(property, control.GetResourceObservable(key));
        return control;
    }

    /// <summary>A brush resource by its token name (<c>surface-100</c>).</summary>
    public static string Brush(string token)
        => "Reika.Brush." + string.Concat(token.Split('-').Select(p => char.ToUpperInvariant(p[0]) + p[1..]));

    /// <summary>A brush token's current brush.</summary>
    public static IBrush? BrushOf(this Control control, string token)
        => control.TryFindResource(Brush(token), out var value) && value is IBrush b ? b : null;

    /// <summary>Sets where a control goes in a <see cref="DockPanel"/>.</summary>
    public static T Docked<T>(this T control, Dock dock) where T : Control
    {
        DockPanel.SetDock(control, dock);
        return control;
    }
}
