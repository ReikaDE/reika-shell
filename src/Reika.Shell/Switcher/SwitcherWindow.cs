// SPDX-FileCopyrightText: 2026 ReikaDE contributors
// SPDX-License-Identifier: GPL-3.0-or-later

using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.VisualTree;
using Reika.Shell.Surfaces;

namespace Reika.Shell.Switcher;

/// <summary>
/// The window switcher on one screen: a clear surface over the whole
/// screen, with the switcher's frame in the middle. It never has the
/// keyboard. Pointing at a window selects it, a click switches to it, and
/// a click beside the frame cancels.
/// </summary>
sealed class SwitcherWindow : ShellWindow
{
    readonly WindowSwitcher _switcher;
    ShellSwitch _state;
    Point? _pointer;

    public SwitcherWindow(ShellSwitch state)
        : base(new ShellSurfaceOptions
        {
            Layer = ShellLayer.Overlay,
            Edges = ShellEdges.Top | ShellEdges.Bottom | ShellEdges.Left | ShellEdges.Right,
            ExclusiveZone = -1,
            Keyboard = ShellKeyboard.None,
            Namespace = "reika-switcher",
            Output = state.Output,
        })
    {
        _state = state;
        TransparencyLevelHint = [WindowTransparencyLevel.Transparent];
        Background = Brushes.Transparent;
        _switcher = new WindowSwitcher(ShellHost.Settings.Switcher)
        {
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
        };
        _switcher.Logged += (_, what) => Write(what);
        var root = new Panel { Background = Brushes.Transparent, Children = { _switcher } };
        root.SizeChanged += (_, e) => _switcher.Fit(e.NewSize);
        root.PointerMoved += (_, e) => OnPointer(e.GetPosition(root));
        root.PointerEntered += (_, e) => OnPointer(e.GetPosition(root));
        root.PointerPressed += (_, e) =>
        {
            e.Handled = true;
            if (e.Source == root)
            {
                Write("canceled by a click beside it");
                ShellWindows.Cancel(_state);
            }
            else if (e.GetCurrentPoint(root).Properties.IsLeftButtonPressed && EntryAt(e.GetPosition(root)) is { } entry)
            {
                Write($"chose {entry.Window.Id}");
                ShellWindows.Choose(_state, entry.Window.Identifier);
            }
        };
        Content = root;
        Opened += (_, _) =>
        {
            Write(FormattableString.Invariant($"opened, scale {RenderScaling}"));
            LogLayout();
        };
        Closed += (_, _) => Write("closed");
    }

    public uint Serial => _state.Serial;

    /// <summary>Shows a state of the switcher.</summary>
    public void Show(ShellSwitch state)
    {
        _state = state;
        _switcher.Show(state);
    }

    /// <summary>
    /// Selects the window the pointer moved to. One that only lies under
    /// the pointer, because the switcher opened there or scrolled, is not
    /// meant.
    /// </summary>
    void OnPointer(Point at)
    {
        var moved = _pointer is { } before && before != at;
        _pointer = at;
        if (moved && EntryAt(at) is { } entry && entry.Window.Identifier != _state.Selected)
            ShellWindows.Select(_state, entry.Window.Identifier);
    }

    SwitcherEntry? EntryAt(Point at) =>
        (this.InputHitTest(at) as Visual)?.FindAncestorOfType<SwitcherEntry>(includeSelf: true);

    /// <summary>Logs where the frame is, for scripts.</summary>
    void LogLayout() => Avalonia.Threading.Dispatcher.UIThread.Post(() =>
    {
        var at = _switcher.TranslatePoint(default, this) ?? default;
        Write(FormattableString.Invariant($"frame {at.X:F0},{at.Y:F0} {_switcher.Bounds.Width:F0}x{_switcher.Bounds.Height:F0}"));
    }, Avalonia.Threading.DispatcherPriority.Background);

    void Write(string what) => Log.Write($"switcher: {what} ({_state.Output})");
}
