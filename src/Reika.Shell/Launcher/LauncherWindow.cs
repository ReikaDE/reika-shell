// SPDX-FileCopyrightText: 2026 ReikaDE contributors
// SPDX-License-Identifier: GPL-3.0-or-later

using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Reika.Shell.Panels;
using Reika.Shell.Surfaces;

namespace Reika.Shell.Launcher;

/// <summary>
/// The launcher on one screen: a clear surface over the whole screen,
/// panel included, that holds the keyboard (typed text and input methods
/// reach the search field directly), with the launcher's frame 8 px from
/// the corner where the panel starts. A click beside the frame closes it,
/// as do Escape, Meta, and the launcher button.
/// </summary>
sealed class LauncherWindow : ShellWindow
{
    readonly AppLauncher _launcher;

    public LauncherWindow(string output)
        : base(new ShellSurfaceOptions
        {
            Layer = ShellLayer.Overlay,
            Edges = ShellEdges.Top | ShellEdges.Bottom | ShellEdges.Left | ShellEdges.Right,
            // Over the panels too: a click on them closes the launcher first.
            ExclusiveZone = -1,
            Keyboard = ShellKeyboard.Exclusive,
            Namespace = "reika-launcher",
            Output = output,
        })
    {
        OutputName = output;
        TransparencyLevelHint = [WindowTransparencyLevel.Transparent];
        Background = Brushes.Transparent;
        _launcher = new AppLauncher(this);
        Place();
        var root = new Panel { Background = Brushes.Transparent, Children = { _launcher } };
        root.PointerPressed += (_, e) =>
        {
            if (e.Source != root)
                return;
            Log("launcher: closed by a click beside it");
            e.Handled = true;
            // After the press is through: a surface closed while its own
            // press is delivered leaves the shell's drawing stalled.
            Avalonia.Threading.Dispatcher.UIThread.Post(CloseLauncher);
        };
        Content = root;
        ShellHost.SettingsChanged += OnSettings;
        Opened += (_, _) =>
        {
            _launcher.FocusSearch();
            Log($"launcher: opened, scale {RenderScaling}");
            LogLayout();
        };
        Closed += (_, _) =>
        {
            ShellHost.SettingsChanged -= OnSettings;
            Log("launcher: closed");
        };
    }

    public string OutputName { get; }

    void OnSettings(object? sender, EventArgs e) => Place();

    void Place() => PanelCorner.Place(_launcher, OutputName);

    /// <summary>Closes it through the shell, so the launcher buttons know.</summary>
    public void CloseLauncher() => ShellHost.CloseLauncher();

    /// <summary>Logs where the frame's parts are, for scripts.</summary>
    void LogLayout()
    {
        Avalonia.Threading.Dispatcher.UIThread.Post(() =>
        {
            var at = _launcher.TranslatePoint(default, this) ?? default;
            Log(FormattableString.Invariant($"launcher: frame {at.X:F0},{at.Y:F0} {_launcher.Bounds.Width:F0}x{_launcher.Bounds.Height:F0}"));
        }, Avalonia.Threading.DispatcherPriority.Background);
    }

    public void Log(string what) => Shell.Log.Write($"{what} ({OutputName})");
}
