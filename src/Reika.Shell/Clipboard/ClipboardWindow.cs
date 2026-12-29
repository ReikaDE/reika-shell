// SPDX-FileCopyrightText: 2026 ReikaDE contributors
// SPDX-License-Identifier: GPL-3.0-or-later

using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Threading;
using Reika.Shell.Panels;
using Reika.Shell.Surfaces;

namespace Reika.Shell.Clipboard;

/// <summary>
/// The clipboard's popup on one screen: like the launcher, a clear surface
/// over the whole screen that holds the keyboard, with the frame where the
/// panel starts. A click beside the frame closes it, as do Escape, Meta+V,
/// and the lock screen, which takes the keyboard.
/// </summary>
sealed class ClipboardWindow : ShellWindow
{
    readonly ClipboardView _view;

    public ClipboardWindow(string output)
        : base(new ShellSurfaceOptions
        {
            Layer = ShellLayer.Overlay,
            Edges = ShellEdges.Top | ShellEdges.Bottom | ShellEdges.Left | ShellEdges.Right,
            // Over the panels too: a click on them closes it first.
            ExclusiveZone = -1,
            Keyboard = ShellKeyboard.Exclusive,
            Namespace = "reika-clipboard",
            Output = output,
        })
    {
        OutputName = output;
        TransparencyLevelHint = [WindowTransparencyLevel.Transparent];
        Background = Brushes.Transparent;
        _view = new ClipboardView(this);
        PanelCorner.Place(_view, output);
        var root = new Panel { Background = Brushes.Transparent, Children = { _view } };
        root.PointerPressed += (_, e) =>
        {
            if (e.Source != root)
                return;
            e.Handled = true;
            // After the press is through: a surface closed while its own
            // press is delivered leaves the shell's drawing stalled.
            Dispatcher.UIThread.Post(ClipboardHost.Close);
        };
        Content = root;
        AddHandler(KeyDownEvent, _view.OnKey, RoutingStrategies.Tunnel);
        ShellHost.SettingsChanged += OnSettings;
        Opened += (_, _) =>
        {
            _view.FocusSearch();
            Log($"clipboard: opened, {ShellClipboard.Entries.Count}, scale {RenderScaling}");
            Dispatcher.UIThread.Post(() => Log(_view.Layout(this)), DispatcherPriority.Background);
        };
        // The session locked: what was copied is not there when it unlocks.
        Deactivated += (_, _) => Dispatcher.UIThread.Post(() =>
        {
            if (!IsActive && ClipboardHost.IsWindow(this))
                ClipboardHost.Close();
        });
        Closed += (_, _) =>
        {
            ShellHost.SettingsChanged -= OnSettings;
            Log("clipboard: closed");
        };
    }

    public string OutputName { get; }

    void OnSettings(object? sender, EventArgs e) => PanelCorner.Place(_view, OutputName);

    public void Log(string what) => Shell.Log.Write($"{what} ({OutputName})");
}
