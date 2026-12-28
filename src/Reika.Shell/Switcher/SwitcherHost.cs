// SPDX-FileCopyrightText: 2026 ReikaDE contributors
// SPDX-License-Identifier: GPL-3.0-or-later

using Reika.Shell.Notifications;
using Reika.Shell.Surfaces;

namespace Reika.Shell.Switcher;

/// <summary>
/// Shows the window switcher while the compositor has one open
/// (<see cref="ShellWindows.Switcher"/>). The compositor has the keys and
/// switches by itself: nothing here can hold a switch up. Use on the UI
/// thread.
/// </summary>
static class SwitcherHost
{
    static SwitcherWindow? _window;

    public static void Start()
    {
        ShellWindows.SwitcherChanged += (_, _) => Update();
        ShellWindows.WindowsChanged += (_, _) => Update();
        ShellHost.SettingsChanged += (_, _) => Update();
        ShellWindows.ShowSwitcher();
    }

    static void Update()
    {
        var state = ShellWindows.Switcher;
        if (_window is { } open && open.Serial != state?.Serial)
        {
            _window = null;
            open.Close();
        }
        if (state is null || ShellOutputs.Current.All(o => o.Name != state.Output))
        {
            NotificationCenter.SetSwitching(false);
            return;
        }
        if (_window is null)
        {
            // It holds the keyboard, and would keep it after the switch.
            ShellHost.CloseLauncher();
            Overview.OverviewHost.Close();
            NotificationCenter.SetSwitching(true);
            var window = new SwitcherWindow(state);
            _window = window;
            // Also when the compositor closes it (its screen went).
            window.Closed += (_, _) =>
            {
                if (_window == window)
                    _window = null;
            };
            window.Show(state);
            window.Show();
        }
        else
        {
            _window.Show(state);
        }
    }
}
