// SPDX-FileCopyrightText: 2026 ReikaDE contributors
// SPDX-License-Identifier: GPL-3.0-or-later

using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.LogicalTree;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Reika.Shell.Settings;
using Reika.Shell.Surfaces;
using Reika.UI.Controls;

namespace Reika.Shell.Panels;

/// <summary>What a panel holds.</summary>
enum PanelRole
{
    /// <summary>Everything: the primary screen's panel.</summary>
    Primary,

    /// <summary>The tasks on its screen and a clock (<c>other-screens = "tasks"</c>).</summary>
    Tasks,

    /// <summary>Everything, with the tasks on its screen (<c>other-screens = "full"</c>).</summary>
    Full,
}

/// <summary>
/// A panel on one screen's edge: the launcher button first, the tasks
/// filling the middle, then the pager, the tray, and the clock; a line on
/// the side toward the desktop. With auto-hide, it slides off its edge
/// (a negative margin, no exclusive zone) but for a thin strip, shows
/// again when the pointer reaches the strip, and hides 400 ms after the
/// pointer leaves, unless something of it is open.
/// </summary>
sealed class PanelWindow : ShellWindow
{
    /// <summary>How much of a hidden panel stays on the screen.</summary>
    public const int Strip = 2;

    /// <summary>How long after the pointer leaves the panel hides.</summary>
    public static readonly TimeSpan HideDelay = TimeSpan.FromMilliseconds(400);

    readonly DockPanel _row;
    readonly DispatcherTimer? _hideTimer;

    public PanelWindow(string output, PanelRole role)
        : base(SurfaceOptions(output, ShellHost.Settings))
    {
        OutputName = output;
        Role = role;
        Edge = ShellHost.Settings.Edge;
        Thickness = ShellHost.Settings.Thickness;
        AutoHide = ShellHost.Settings.AutoHide;
        this.Res(BackgroundProperty, Ui.Brush("surface-100"));

        var vertical = ShellHost.Settings.Vertical;
        var line = new PixelLine { [DockPanel.DockProperty] = Inward(Edge) };
        line.Res(PixelLine.BrushProperty, Ui.Brush("line"));
        if (vertical)
            line.Orientation = Orientation.Vertical;

        var start = vertical ? Dock.Top : Dock.Left;
        var end = vertical ? Dock.Bottom : Dock.Right;
        _row = new DockPanel { LastChildFill = true };
        if (role != PanelRole.Tasks)
        {
            LaunchButton = new LauncherButton(this) { [DockPanel.DockProperty] = start };
            _row.Children.Add(LaunchButton);
            // From the far end inward: the clock, the tray, the pager.
            Clock = new ClockButton(this) { [DockPanel.DockProperty] = end };
            _row.Children.Add(Clock);
            // Reika's own items after other programs': the network, Bluetooth,
            // volume, power, the bell.
            var own = vertical ? new Thickness(0, 0, 0, 2) : new Thickness(0, 0, 2, 0);
            Bell = new Notifications.BellButton(this) { [DockPanel.DockProperty] = end, Margin = own };
            _row.Children.Add(Bell);
            Battery = new Power.BatteryButton(this, Power.ShellPower.Service, Power.ShellPower.Backlight) { [DockPanel.DockProperty] = end, Margin = own };
            _row.Children.Add(Battery);
            if (Audio.ShellAudio.Mixer is { } mixer)
            {
                Volume = new Audio.VolumeButton(this, mixer) { [DockPanel.DockProperty] = end, Margin = own };
                _row.Children.Add(Volume);
            }
            if (Shell.Bluetooth.ShellBluetooth.Service is { } bluetooth)
            {
                Bluetooth = new Shell.Bluetooth.BluetoothButton(this, bluetooth) { [DockPanel.DockProperty] = end, Margin = own };
                _row.Children.Add(Bluetooth);
            }
            if (Shell.Network.ShellNetwork.Service is { } network)
            {
                Network = new Shell.Network.NetworkButton(this, network, Shell.Network.ShellNetwork.Radios) { [DockPanel.DockProperty] = end, Margin = own };
                _row.Children.Add(Network);
            }
            TrayStrip = new Tray.TrayStrip(this, ShellHost.Tray) { [DockPanel.DockProperty] = end };
            _row.Children.Add(TrayStrip);
            OverviewButton = new OverviewButton(this) { [DockPanel.DockProperty] = end };
            _row.Children.Add(OverviewButton);
            Pager = new Pager(this) { [DockPanel.DockProperty] = end };
            _row.Children.Add(Pager);
        }
        else
        {
            // The slim panel: that screen's windows and a clock.
            Clock = new ClockButton(this) { [DockPanel.DockProperty] = end };
            _row.Children.Add(Clock);
        }
        Tasks = new TaskBar(this);
        _row.Children.Add(Tasks);

        Content = new DockPanel { LastChildFill = true, Children = { line, _row } };
        Opened += (_, _) => Log($"opened, scale {RenderScaling}");
        AddHandler(KeyDownEvent, PassKey, Avalonia.Interactivity.RoutingStrategies.Tunnel);
        AddHandler(KeyUpEvent, PassKey, Avalonia.Interactivity.RoutingStrategies.Tunnel);
        PointerReleased += OnReleased;
        Closed += (_, _) => Log("closed");
        LayoutUpdated += (_, _) => LogLayout();
        if (AutoHide)
        {
            Hidden = true;
            _hideTimer = new DispatcherTimer { Interval = HideDelay };
            _hideTimer.Tick += (_, _) =>
            {
                _hideTimer.Stop();
                if (_held == 0 && !IsPointerOver)
                    SetHidden(true);
            };
            PointerEntered += (_, _) =>
            {
                _hideTimer.Stop();
                SetHidden(false);
            };
            PointerExited += (_, _) => HideLater();
            Closed += (_, _) => _hideTimer.Stop();
        }
    }

    /// <summary>Whether it hides when not in use.</summary>
    public bool AutoHide { get; }

    /// <summary>Whether it is hidden now (only with <see cref="AutoHide"/>).</summary>
    public bool Hidden { get; private set; }

    int _held;

    /// <summary>
    /// Keeps the panel shown while something of it is open (true), until
    /// as many calls say it closed (false); then it hides once the pointer
    /// is away.
    /// </summary>
    public void KeepShown(bool keep)
    {
        if (keep)
        {
            _held++;
            _hideTimer?.Stop();
            SetHidden(false);
        }
        else if (_held > 0 && --_held == 0)
        {
            HideLater();
        }
    }

    void HideLater()
    {
        if (_hideTimer is null || _held > 0)
            return;
        _hideTimer.Stop();
        _hideTimer.Start();
    }

    void SetHidden(bool hidden)
    {
        if (!AutoHide || hidden == Hidden)
            return;
        Hidden = hidden;
        SetMargin(Margins(Edge, hidden ? -(Thickness - Strip) : 0));
        Log(hidden ? "hidden" : "shown");
    }

    /// <summary>
    /// Where a control of the panel is on the whole desktop, in logical
    /// pixels: its middle, on the panel's side toward the desktop. For
    /// programs that place something of their own there. Wayland does not
    /// tell a surface where it is, but the panel fills its screen's edge.
    /// </summary>
    public PixelPoint PlaceOf(Control control)
    {
        var screen = Screens.All.FirstOrDefault(s => s.DisplayName == OutputName)?.Bounds ?? default;
        var middle = control.TranslatePoint(new Point(control.Bounds.Width / 2, control.Bounds.Height / 2), this) ?? default;
        return PlaceOn(screen, Edge, Thickness, middle);
    }

    internal static PixelPoint PlaceOn(PixelRect screen, PanelEdge edge, int thickness, Point middle)
    {
        var (x, y) = ((int)Math.Round(middle.X), (int)Math.Round(middle.Y));
        return screen.Position + edge switch
        {
            PanelEdge.Top => new PixelPoint(x, thickness),
            PanelEdge.Left => new PixelPoint(thickness, y),
            PanelEdge.Right => new PixelPoint(screen.Width - thickness, y),
            _ => new PixelPoint(x, screen.Height - thickness),
        };
    }

    /// <summary>A margin of this size on the panel's edge.</summary>
    static Thickness Margins(PanelEdge edge, double size) => edge switch
    {
        PanelEdge.Top => new Thickness(0, size, 0, 0),
        PanelEdge.Left => new Thickness(size, 0, 0, 0),
        PanelEdge.Right => new Thickness(0, 0, size, 0),
        _ => new Thickness(0, 0, 0, size),
    };

    public string OutputName { get; }

    public PanelRole Role { get; }

    public PanelEdge Edge { get; }

    public int Thickness { get; }

    public bool Vertical => Edge is PanelEdge.Left or PanelEdge.Right;

    public LauncherButton? LaunchButton { get; }

    public TaskBar Tasks { get; }

    public ClockButton? Clock { get; }

    public Tray.TrayStrip? TrayStrip { get; }

    public Notifications.BellButton? Bell { get; }

    public Power.BatteryButton? Battery { get; }

    public Audio.VolumeButton? Volume { get; }

    public Network.NetworkButton? Network { get; }

    public Bluetooth.BluetoothButton? Bluetooth { get; }

    public Pager? Pager { get; }

    public OverviewButton? OverviewButton { get; }

    /// <summary>Which tasks this panel shows: every screen's, or only its own.</summary>
    public string? TaskOutput
        => Role == PanelRole.Primary && ShellHost.Settings.PrimaryTasks == PrimaryTasks.All ? null : OutputName;

    int _popups;
    InputElement? _keysTo;
    bool _passing;

    /// <summary>
    /// Passes the keys the panel gets on to a popup (null: none). The
    /// compositor gives the keyboard to the panel's surface, and Avalonia
    /// keeps them in the panel's own focus scope; a popup has its own.
    /// </summary>
    public void KeysTo(InputElement? popup) => _keysTo = popup;

    /// <summary>A right click where the panel has no button: its settings.</summary>
    void OnReleased(object? sender, PointerReleasedEventArgs e)
    {
        if (e.Handled || e.InitialPressMouseButton != MouseButton.Right
            || e.Source is not Visual source || source.FindAncestorOfType<Button>(includeSelf: true) is not null
            || SettingsApp.Menu(("PanelSettings", "panel", Strings.ShellPanelSettings, "panel")) is not { } menu)
            return;
        e.Handled = true;
        PopupOpened();
        menu.Opened += (_, _) =>
        {
            KeysTo(Ui.FocusMenu(menu));
            Ui.CloseWithWindow(menu);
            Log("panel menu opened");
        };
        menu.Closed += (_, _) =>
        {
            PopupClosed();
            Log("panel menu closed");
        };
        menu.ShowAt(_row, showAtPointer: true);
    }

    void PassKey(object? sender, KeyEventArgs e)
    {
        // Popup events come back through the window that hosts them.
        if (_keysTo is not { } popup || _passing)
            return;
        // The focused element when it is in the popup, or in one that the
        // popup opened (a list, a submenu). The panel takes the focus back
        // when it gets the keyboard; then the popup gets it first, so that
        // Tab moves through the popup, not the panel behind it.
        var focused = FocusManager?.GetFocusedElement() as InputElement;
        var target = focused is not null && (focused == popup
            || (popup is Visual p && focused is Visual v && p.IsVisualAncestorOf(v))
            || (popup is ILogical parent && focused is ILogical child && parent.IsLogicalAncestorOf(child))) ? focused : popup;
        if (target != focused)
            popup.Focus();
        var copy = new KeyEventArgs
        {
            RoutedEvent = e.RoutedEvent,
            Key = e.Key,
            KeyModifiers = e.KeyModifiers,
            PhysicalKey = e.PhysicalKey,
            KeySymbol = e.KeySymbol,
            KeyDeviceType = e.KeyDeviceType,
        };
        _passing = true;
        try
        {
            target.RaiseEvent(copy);
        }
        finally
        {
            _passing = false;
        }
        e.Handled = true;
    }

    /// <summary>
    /// A popup or menu of the panel opened: the panel holds the keyboard
    /// while it is open, so Escape and the arrows go to it.
    /// </summary>
    public void PopupOpened()
    {
        if (_popups++ == 0)
        {
            // It lies over the panel's popups, and has the keyboard.
            Overview.OverviewHost.Close();
            KeepShown(true);
            TaskFocus.Hold(true);
            SetKeyboard(ShellKeyboard.Exclusive);
        }
    }

    /// <summary>
    /// It closed: once none is open, the panel gives the keyboard up, and
    /// the compositor gives it back to the window that had it.
    /// </summary>
    public void PopupClosed()
    {
        if (_popups > 0 && --_popups == 0)
        {
            _keysTo = null;
            SetKeyboard(ShellKeyboard.None);
            TaskFocus.Hold(false);
            KeepShown(false);
        }
    }

    /// <summary>
    /// Opens a control's tooltip away from the panel's edge, beside the
    /// control: under the pointer it would take the next click.
    /// </summary>
    public void PlaceTip(Control control)
    {
        ToolTip.SetPlacement(control, Edge switch
        {
            PanelEdge.Top => Avalonia.Controls.PlacementMode.Bottom,
            PanelEdge.Left => Avalonia.Controls.PlacementMode.Right,
            PanelEdge.Right => Avalonia.Controls.PlacementMode.Left,
            _ => Avalonia.Controls.PlacementMode.Top,
        });
        ToolTip.SetVerticalOffset(control, Edge switch { PanelEdge.Top => 8, PanelEdge.Bottom => -8, _ => 0 });
        ToolTip.SetHorizontalOffset(control, Edge switch { PanelEdge.Left => 8, PanelEdge.Right => -8, _ => 0 });
    }

    string _layout = "";

    /// <summary>Logs where the panel's buttons are, when that changes: what scripts click.</summary>
    void LogLayout()
    {
        var parts = new List<string>();
        foreach (var b in this.GetVisualDescendants().OfType<Button>())
        {
            if (string.IsNullOrEmpty(b.Name) || !b.IsEffectivelyVisible || b.Bounds.Width <= 0 || b.Name.StartsWith("Task-", StringComparison.Ordinal))
                continue;
            var at = b.TranslatePoint(new Point(b.Bounds.Width / 2, b.Bounds.Height / 2), this) ?? default;
            parts.Add(FormattableString.Invariant($"{b.Name} {at.X:F0},{at.Y:F0}"));
        }
        var line = string.Join(", ", parts);
        if (line == _layout)
            return;
        _layout = line;
        Log($"layout: {line}");
    }

    public void Log(string what) => Shell.Log.Write($"panel {OutputName}: {what}");

    static ShellSurfaceOptions SurfaceOptions(string output, ShellSettings settings)
    {
        var edges = settings.Edge switch
        {
            PanelEdge.Top => ShellEdges.Top | ShellEdges.Left | ShellEdges.Right,
            PanelEdge.Left => ShellEdges.Left | ShellEdges.Top | ShellEdges.Bottom,
            PanelEdge.Right => ShellEdges.Right | ShellEdges.Top | ShellEdges.Bottom,
            _ => ShellEdges.Bottom | ShellEdges.Left | ShellEdges.Right,
        };
        return new ShellSurfaceOptions
        {
            Layer = ShellLayer.Top,
            Edges = edges,
            Width = settings.Vertical ? settings.Thickness : 0,
            Height = settings.Vertical ? 0 : settings.Thickness,
            ExclusiveZone = settings.AutoHide ? 0 : settings.Thickness,
            Margin = Margins(settings.Edge, settings.AutoHide ? -(settings.Thickness - Strip) : 0),
            Keyboard = ShellKeyboard.None,
            Namespace = "reika-panel",
            Output = output,
        };
    }

    /// <summary>The side of the panel that faces the desktop.</summary>
    static Dock Inward(PanelEdge edge) => edge switch
    {
        PanelEdge.Top => Dock.Bottom,
        PanelEdge.Left => Dock.Right,
        PanelEdge.Right => Dock.Left,
        _ => Dock.Top,
    };
}
