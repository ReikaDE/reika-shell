// SPDX-FileCopyrightText: 2026 ReikaDE contributors
// SPDX-License-Identifier: GPL-3.0-or-later

using Reika.Shell.Surfaces;

namespace Reika.Shell.Clipboard;

/// <summary>
/// Opens and closes the popup with what was copied lately: Meta+V
/// (<see cref="ShellWindows.ClipboardRequested"/>). One at a time, on one
/// screen. What it shows never goes to the log. Use on the UI thread.
/// </summary>
static class ClipboardHost
{
    static ClipboardWindow? _window;

    /// <summary>The screen it is open on; null while it is closed.</summary>
    public static string? Output => _window?.OutputName;

    /// <summary>Whether this is the one that is open.</summary>
    public static bool IsWindow(ClipboardWindow window) => _window == window;

    /// <summary>Raised when it opens or closes.</summary>
    public static event EventHandler? Changed;

    public static async void Start()
    {
        ShellWindows.ClipboardRequested += (_, output) => Toggle(output);
        ShellClipboard.Changed += (_, _) => ClipboardPictures.Keep(ShellClipboard.Entries);
        ShellHost.SettingsChanged += (_, _) =>
        {
            if (ShellClipboard.IsEnabled != ShellHost.Settings.ClipboardHistory)
                ShellClipboard.SetEnabled(ShellHost.Settings.ClipboardHistory);
        };
        await ShellClipboard.WhenKnownAsync(ShellHost.Settings.ClipboardHistory);
        Log.Write($"clipboard: history {(!ShellClipboard.IsAvailable ? "not available" : ShellClipboard.IsEnabled ? "on" : "off")}");
    }

    /// <summary>
    /// Opens it on this screen, or closes it when it is open there; open on
    /// another screen, it moves.
    /// </summary>
    public static void Toggle(string output)
    {
        var wasHere = Output == output;
        Close();
        if (wasHere || !ShellClipboard.IsAvailable || ShellOutputs.Current.All(o => o.Name != output))
            return;
        ShellHost.CloseLauncher();
        Overview.OverviewHost.Close();
        var window = new ClipboardWindow(output);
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

    static void Closed(ClipboardWindow window)
    {
        if (_window != window)
            return;
        _window = null;
        Changed?.Invoke(null, EventArgs.Empty);
    }
}
