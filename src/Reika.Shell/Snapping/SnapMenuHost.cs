// SPDX-FileCopyrightText: 2026 ReikaDE contributors
// SPDX-License-Identifier: GPL-3.0-or-later

using Reika.Shell.Panels;
using Reika.Shell.Surfaces;

namespace Reika.Shell.Snapping;

/// <summary>
/// Shows the menu of snap layouts while the compositor has one open
/// (<see cref="ShellWindows.SnapMenu"/>): the pointer rests on a window's
/// maximize button, or Meta+Z. The compositor closes it and places the
/// window. Use on the UI thread.
/// </summary>
static class SnapMenuHost
{
    static SnapMenuWindow? _window;

    public static void Start()
    {
        ShellWindows.SnapMenuChanged += (_, _) => Update();
        // They take the keyboard, and the overview covers the window.
        ShellHost.LauncherChanged += (_, _) => CancelIf(ShellHost.LauncherOutput is not null);
        Overview.OverviewHost.Changed += (_, _) => CancelIf(Overview.OverviewHost.Output is not null);
        Clipboard.ClipboardHost.Changed += (_, _) => CancelIf(Clipboard.ClipboardHost.Output is not null);
        ShellWindows.ShowSnapMenu();
    }

    static void CancelIf(bool covered)
    {
        if (covered && _window is not null && ShellWindows.SnapMenu is { } menu)
            ShellWindows.Cancel(menu);
    }

    static void Update()
    {
        if (_window is { } open)
        {
            _window = null;
            open.Close();
            TaskFocus.Hold(false);
        }
        if (ShellWindows.SnapMenu is not { } menu)
            return;
        if (ShellOutputs.Current.All(o => o.Name != menu.Output))
        {
            ShellWindows.Cancel(menu);
            return;
        }
        if (menu.ByKey)
        {
            // The compositor marks no window active while the menu has the
            // keyboard; the one that was stays shown as active.
            TaskFocus.Hold(true);
        }
        var window = new SnapMenuWindow(menu);
        _window = window;
        window.Closed += (_, _) =>
        {
            if (_window != window)
                return;
            // Closed by the compositor (its screen went).
            _window = null;
            TaskFocus.Hold(false);
            ShellWindows.Cancel(menu);
        };
        window.Show();
    }
}
