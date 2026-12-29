// SPDX-FileCopyrightText: 2026 ReikaDE contributors
// SPDX-License-Identifier: GPL-3.0-or-later

using Reika.Shell.Notifications;
using Reika.Shell.Panels;
using Reika.Shell.Surfaces;

namespace Reika.Shell.Overview;

/// <summary>
/// Opens and closes the overview of the desktops and their windows: Meta+W
/// (<see cref="ShellWindows.OverviewRequested"/>) and the button beside the
/// pager. One at a time, on one screen. Use on the UI thread.
/// </summary>
static class OverviewHost
{
    static OverviewWindow? _window;

    /// <summary>The screen it is open on; null while it is closed.</summary>
    public static string? Output => _window?.OutputName;

    /// <summary>Whether this is the one that is open.</summary>
    public static bool IsWindow(OverviewWindow window) => _window == window;

    /// <summary>Raised when it opens or closes.</summary>
    public static event EventHandler? Changed;

    public static void Start()
    {
        ShellWindows.OverviewRequested += (_, output) => Toggle(output);
        ShellHost.LauncherChanged += (_, _) =>
        {
            if (ShellHost.LauncherOutput is not null)
                Close();
        };
    }

    /// <summary>
    /// Opens it on this screen, or closes it when it is open there; open on
    /// another screen, it moves.
    /// </summary>
    public static void Toggle(string output)
    {
        var wasHere = Output == output;
        Close();
        if (wasHere || !ShellWindows.HasWindowList || ShellOutputs.Current.All(o => o.Name != output))
            return;
        ShellHost.CloseLauncher();
        Clipboard.ClipboardHost.Close();
        // The compositor marks no window active while this has the
        // keyboard; the one that was stays shown as active.
        TaskFocus.Hold(true);
        NotificationCenter.SetOverview(true);
        var window = new OverviewWindow(output);
        _window = window;
        // Also when the compositor closes it (its screen went).
        window.Closed += (_, _) => Closed(window);
        window.Show();
        Changed?.Invoke(null, EventArgs.Empty);
    }

    /// <summary>Closes it, if it is open.</summary>
    public static void Close()
    {
        if (_window is not { } window)
            return;
        Closed(window);
        window.Close();
    }

    static void Closed(OverviewWindow window)
    {
        if (_window != window)
            return;
        _window = null;
        TaskFocus.Hold(false);
        NotificationCenter.SetOverview(false);
        Changed?.Invoke(null, EventArgs.Empty);
    }
}
