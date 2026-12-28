// SPDX-FileCopyrightText: 2026 ReikaDE contributors
// SPDX-License-Identifier: GPL-3.0-or-later

using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Reika.Shell.Desktop;
using Reika.Shell.Settings;
using Reika.Shell.Surfaces;

namespace Reika.Shell.Overview;

/// <summary>
/// The overview on one screen: over every window and beside the panel,
/// which stays usable; where a window is fullscreen it covers the panel's
/// place too. It draws the wallpaper itself, so no window has to be hidden
/// for it, and holds the keyboard. It closes when something else takes the
/// keyboard: a prompt, or the lock screen.
/// </summary>
sealed class OverviewWindow : ShellWindow
{
    readonly OverviewView _view;
    readonly Panel _root = new() { ClipToBounds = true };
    Control? _wallpaper;
    bool _covers, _active;
    object? _pressed;

    public OverviewWindow(string output)
        : base(new ShellSurfaceOptions
        {
            Layer = ShellLayer.Overlay,
            Edges = ShellEdges.Top | ShellEdges.Bottom | ShellEdges.Left | ShellEdges.Right,
            ExclusiveZone = Zone(HasFullscreen(output)),
            Keyboard = ShellKeyboard.Exclusive,
            Namespace = "reika-overview",
            Output = output,
        })
    {
        OutputName = output;
        _covers = HasFullscreen(output);
        _view = new OverviewView(output);
        this.Res(BackgroundProperty, Ui.Brush("surface-000"));
        _root.Children.Add(new Scrim { Scanlines = false });
        _root.Children.Add(_view);
        Content = _root;
        ApplyWallpaper();

        AddHandler(KeyDownEvent, OnKey, RoutingStrategies.Tunnel);
        _root.PointerPressed += (_, e) => _pressed = e.GetCurrentPoint(_root).Properties.IsLeftButtonPressed ? Target(e.GetPosition(_root)) : null;
        _root.PointerReleased += OnReleased;
        SizeChanged += (_, _) => PlaceWallpaper();
        Activated += (_, _) => _active = true;
        Deactivated += (_, _) =>
        {
            if (_active)
                CloseSoon("something else has the keyboard");
        };
        ShellWindows.WindowsChanged += OnWindows;
        ShellWindows.PlacesChanged += OnWindows;
        ShellWindows.DesktopsChanged += OnWindows;
        ShellHost.SettingsChanged += OnSettings;
        Opened += (_, _) =>
        {
            Write(FormattableString.Invariant($"opened, scale {RenderScaling}"));
            _view.Reveal();
            LogLayout();
        };
        Closed += (_, _) =>
        {
            ShellWindows.WindowsChanged -= OnWindows;
            ShellWindows.PlacesChanged -= OnWindows;
            ShellWindows.DesktopsChanged -= OnWindows;
            ShellHost.SettingsChanged -= OnSettings;
            Write("closed");
        };
        _view.Update();
        _view.SelectActive();
    }

    public string OutputName { get; }

    static int Zone(bool covers) => covers ? -1 : 0;

    /// <summary>Whether a fullscreen window is shown there: it lies over the panel.</summary>
    static bool HasFullscreen(string output)
    {
        var desk = ShellWindows.Desktops.FirstOrDefault(d => d.Active)?.Number ?? 0;
        return ShellWindows.Windows.Any(w => w.States.HasFlag(ShellWindowStates.Fullscreen) && !w.IsMinimized
            && (desk == 0 || w.Desktop == desk) && w.Outputs.Contains(output));
    }

    void OnWindows(object? sender, EventArgs e)
    {
        _view.Update();
        LogLayout();
        var covers = HasFullscreen(OutputName);
        if (covers == _covers)
            return;
        _covers = covers;
        SetExclusiveZone(Zone(covers));
    }

    void OnSettings(object? sender, EventArgs e) => ApplyWallpaper();

    /// <summary>The desktop's picture, not read a second time when it has one.</summary>
    void ApplyWallpaper()
    {
        if (_wallpaper is { } old)
            _root.Children.Remove(old);
        _wallpaper = ShellHost.WallpaperOf(OutputName) ?? Wallpaper.Of(ShellHost.Settings.Wallpaper, Write);
        _root.Children.Insert(0, _wallpaper);
        PlaceWallpaper();
    }

    /// <summary>It lies where the desktop's does: under the panel too.</summary>
    void PlaceWallpaper()
    {
        if (_wallpaper is null)
            return;
        var screen = Screens.All.FirstOrDefault(s => s.DisplayName == OutputName)?.Bounds.Size ?? default;
        var x = Math.Max(0, screen.Width - ClientSize.Width);
        var y = Math.Max(0, screen.Height - ClientSize.Height);
        _wallpaper.Margin = ShellHost.Settings.Edge switch
        {
            PanelEdge.Top => new Thickness(0, -y, 0, 0),
            PanelEdge.Left => new Thickness(-x, 0, 0, 0),
            PanelEdge.Right => new Thickness(0, 0, -x, 0),
            _ => new Thickness(0, 0, 0, -y),
        };
    }

    /// <summary>What a press at a place means: a window's card, the background, or neither (null).</summary>
    object? Target(Point at)
    {
        var hit = this.InputHitTest(at) as Visual;
        if (hit?.FindAncestorOfType<OverviewCard>(includeSelf: true) is { } card)
            return card;
        return hit is not null && _view.IsBackground(hit) ? _root : null;
    }

    void OnReleased(object? sender, PointerReleasedEventArgs e)
    {
        var pressed = _pressed;
        _pressed = null;
        if (pressed is null || e.InitialPressMouseButton != MouseButton.Left || pressed != Target(e.GetPosition(_root)))
            return;
        e.Handled = true;
        if (pressed is OverviewCard card)
            Choose(card);
        else
            CloseSoon("a click beside the windows");
    }

    void OnKey(object? sender, KeyEventArgs e)
    {
        if (e.KeyModifiers != KeyModifiers.None)
            return;
        switch (e.Key)
        {
            case Key.Escape:
                CloseSoon("Escape");
                break;
            // A desktop that Tab went to takes it itself.
            case Key.Enter when FocusManager?.GetFocusedElement() is not Button:
                if ((_view.Selected ?? _view.First) is { } card)
                    Choose(card);
                break;
            case Key.Left or Key.Right or Key.Up or Key.Down or Key.Home or Key.End:
                _view.Move(e.Key);
                if (_view.Selected is { } selected)
                    Write($"window {selected.Window.Id}");
                break;
            default:
                return;
        }
        e.Handled = true;
    }

    /// <summary>Goes to a window.</summary>
    void Choose(OverviewCard card)
    {
        Write($"chose {card.Window.Id}");
        ShellWindows.Activate(card.Window);
        CloseSoon(null);
    }

    /// <summary>
    /// After the event is through: a surface closed while its own press is
    /// delivered leaves the shell's drawing stalled.
    /// </summary>
    void CloseSoon(string? why)
    {
        if (OverviewHost.Output != OutputName)
            return;
        if (why is not null)
            Write($"closing: {why}");
        Dispatcher.UIThread.Post(() =>
        {
            if (OverviewHost.IsWindow(this))
                OverviewHost.Close();
        });
    }

    string _layout = "";

    /// <summary>Logs where the desktops and the windows are, for scripts.</summary>
    void LogLayout() => Dispatcher.UIThread.Post(() =>
    {
        var line = string.Join(", ", _view.Parts().Select(p =>
        {
            var at = p.TranslatePoint(new Point(p.Bounds.Width / 2, p.Bounds.Height / 2), this) ?? default;
            return FormattableString.Invariant($"{p.Name} {at.X:F0},{at.Y:F0}");
        }));
        if (line == _layout)
            return;
        _layout = line;
        Write($"layout: {line}");
    }, DispatcherPriority.Background);

    void Write(string what) => Log.Write($"overview {OutputName}: {what}");
}
