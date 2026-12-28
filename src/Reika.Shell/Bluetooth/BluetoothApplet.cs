// SPDX-FileCopyrightText: 2026 ReikaDE contributors
// SPDX-License-Identifier: GPL-3.0-or-later

using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using Reika.Services.Bluetooth;
using Reika.Shell.Network;
using Reika.Shell.Panels;
using Reika.UI.Controls;
using L = Reika.Localization.Localization;

namespace Reika.Shell.Bluetooth;

/// <summary>
/// The tray's Bluetooth popup (the design's <c>BluetoothApplet</c>):
/// toggles for Bluetooth and for being visible, then the devices that are
/// connected, paired, and nearby. While it is open it searches once, and
/// devices may ask to be paired. A pairing goes on when it closes.
/// </summary>
sealed class BluetoothApplet : ShellApplet
{
    readonly BluetoothService _bluetooth;
    readonly QuickToggle _power = new("Power", "bluetooth");
    readonly QuickToggle _visible = new("Visible", "screens");
    readonly StackPanel _off;
    readonly TextBlock _offTitle = new() { Name = "Off", TextAlignment = TextAlignment.Center, TextWrapping = TextWrapping.Wrap };
    readonly TextBlock _offNote = Note("OffNote");
    readonly Button _turnOn = new() { Name = "TurnOn", Classes = { "secondary" }, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 6, 0, 0) };
    readonly StackPanel _lists = new() { Name = "Devices", Spacing = 8 };
    readonly TextBlock _connectedSection = Section("ConnectedSection");
    readonly StackPanel _connected = new() { Name = "Connected" };
    readonly TextBlock _pairedSection = Section("PairedSection");
    readonly StackPanel _paired = new() { Name = "Paired" };
    readonly TextBlock _nearbySection = Section("NearbySection");
    readonly TextBlock _searching = new() { Name = "Searching", Classes = { "label" }, VerticalAlignment = VerticalAlignment.Bottom };
    readonly Button _again = new() { Name = "SearchAgain", Classes = { "ghost", "small" }, Padding = new Thickness(4, 0), VerticalAlignment = VerticalAlignment.Bottom };
    readonly StackPanel _nearby = new() { Name = "Nearby" };
    readonly TextBlock _nearbyNote = Note("NearbyNote");
    readonly Dictionary<string, BluetoothRow> _rows = [];
    readonly Dictionary<string, BluetoothTrouble> _troubles = [];
    // Turning visible on and off, one after the other.
    Task _turningVisible = Task.CompletedTask;
    string? _open;
    bool _wasOn, _madeVisible, _turning, _turnFailed;

    public BluetoothApplet(PanelWindow panel, Control at, BluetoothService bluetooth)
        : base(panel, at, "BluetoothApplet", "bluetooth", 360, () => Strings.Bluetooth, "bluetooth")
    {
        _bluetooth = bluetooth;
        SettingsGear("BluetoothSettings", "bluetooth", () => Strings.BluetoothSettings);
        _power.Asked += (_, on) => Log.Run(TurnAsync(on), "bluetooth");
        _visible.Asked += (_, on) => SetVisible(on);
        _turnOn.Click += (_, _) => Log.Run(TurnAsync(true), "bluetooth");
        _again.Click += (_, _) =>
        {
            // It hides while searching; the keyboard stays in the popup.
            Applet.Focus();
            Log.Run(_bluetooth.SearchAsync(), "search");
        };
        _searching.Res(TextBlock.ForegroundProperty, Ui.Brush("cyan"));
        var icon = new Icon { Glyph = "bluetooth-off", Size = 22, HorizontalAlignment = HorizontalAlignment.Center };
        icon.Res(Icon.ForegroundProperty, Ui.Brush("ink-muted"));
        _offTitle.Classes.Add("muted");
        _offNote.TextAlignment = TextAlignment.Center;
        _off = new StackPanel { Spacing = 6, Margin = new Thickness(0, 24), Children = { icon, _offTitle, _offNote, _turnOn } };
        Grid.SetColumn(_searching, 1);
        Grid.SetColumn(_again, 1);
        var nearby = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto"), Children = { _nearbySection, _searching, _again } };
        _lists.Children.AddRange([_connectedSection, _connected, _pairedSection, _paired, nearby, _nearby, _nearbyNote]);

        // Up and Down go through the devices, whatever list they are in.
        _lists.AddHandler(InputElement.KeyDownEvent, OnListKey, RoutingStrategies.Bubble);
        // Escape closes what is open in the popup first.
        Applet.AddHandler(InputElement.KeyDownEvent, OnEscape, RoutingStrategies.Tunnel);
        Applet.Content = new StackPanel
        {
            Spacing = 8,
            Children = { new UniformGrid { Rows = 1, ColumnSpacing = 8, Children = { _power, _visible } }, _off, _lists },
        };
        Refresh();
    }

    static TextBlock Section(string name) => new() { Name = name, Classes = { "label" }, Margin = new Thickness(0, 8, 0, 0) };

    static TextBlock Note(string name) => new() { Name = name, Classes = { "muted" }, FontSize = 12, LineHeight = 16, TextWrapping = TextWrapping.Wrap };

    protected override void OnOpened()
    {
        _bluetooth.Changed += OnChanged;
        L.LanguageChanged += OnChanged;
        Log.Run(_bluetooth.AcceptRequestsAsync(true), "bluetooth");
        _wasOn = false;
        Refresh();
    }

    protected override void OnClosed()
    {
        _bluetooth.Changed -= OnChanged;
        L.LanguageChanged -= OnChanged;
        Log.Run(_bluetooth.AcceptRequestsAsync(false), "bluetooth");
        Log.Run(_bluetooth.EndSearchAsync(), "search");
        if (_madeVisible)
            SetVisible(false);
    }

    void OnChanged(object? sender, EventArgs e) => Refresh();

    void Refresh()
    {
        var state = _bluetooth.State;
        // Opened, or turned on while it is open.
        if (state.On && !_wasOn && IsOpen)
            Log.Run(_bluetooth.SearchAsync(), "search");
        if (state.On)
            _turnFailed = false;
        else
        {
            _open = null;
            _troubles.Clear();
            _madeVisible = false;
        }
        _wasOn = state.On && IsOpen;
        var glyph = state.On ? "bluetooth" : "bluetooth-off";
        Applet.Icon = glyph;
        _power.Glyph = glyph;
        _power.IsEnabled = !state.SwitchedOff && !_turning;
        _power.Set(Strings.Bluetooth, state.On, _turning ? Strings.BluetoothTurning : state.On ? Strings.BluetoothOn : Strings.BluetoothOff);
        _visible.IsEnabled = state.On;
        _visible.Set(Strings.BluetoothVisible, state.Visible, state.Visible ? Strings.BluetoothVisibleAs(state.Name) : Strings.BluetoothHidden);

        _off.IsVisible = !state.On;
        _offTitle.Text = state.SwitchedOff ? Strings.BluetoothSwitchedOff : Strings.BluetoothIsOff;
        _offNote.Text = _turnFailed ? Strings.BluetoothTurnFailed : Strings.BluetoothOffNote;
        _offNote.Res(TextBlock.ForegroundProperty, Ui.Brush(_turnFailed ? "danger" : "ink-muted"));
        _turnOn.IsVisible = !state.SwitchedOff;
        _turnOn.IsEnabled = !_turning;
        _turnOn.Content = Strings.BluetoothTurnOn;

        _lists.IsVisible = state.On;
        _connectedSection.Text = Strings.BluetoothConnected;
        _pairedSection.Text = Strings.BluetoothPaired;
        _nearbySection.Text = Strings.BluetoothNearby;
        RefreshDevices(state.On ? state : BluetoothState.None);
        _connectedSection.IsVisible = _connected.IsVisible = _connected.Children.Count > 0;
        _pairedSection.IsVisible = _paired.IsVisible = _paired.Children.Count > 0;
        _nearby.IsVisible = _nearby.Children.Count > 0;
        _searching.Text = Strings.BluetoothSearching;
        _searching.IsVisible = state.Searching;
        _again.Content = Strings.BluetoothSearchAgain;
        // A search would get in the way of a device that is on its way.
        _again.IsVisible = !state.Searching && state.Devices.All(d => d.Work == BluetoothWork.None);
        _nearbyNote.Text = state.Unnamed > 0 ? Strings.BluetoothUnnamed(state.Unnamed) : Strings.BluetoothNothing;
        _nearbyNote.IsVisible = !state.Searching && (state.Unnamed > 0 || !_nearby.IsVisible);
    }

    void RefreshDevices(BluetoothState state)
    {
        foreach (var gone in _rows.Keys.Except(state.Devices.Select(d => d.Id)).ToList())
        {
            (_rows[gone].Parent as Panel)?.Children.Remove(_rows[gone]);
            _rows.Remove(gone);
            _troubles.Remove(gone);
            if (_open == gone)
                _open = null;
        }
        Fill(_connected, state, d => d.Connected);
        Fill(_paired, state, d => d is { Paired: true, Connected: false });
        Fill(_nearby, state, d => !d.Paired);
    }

    void Fill(StackPanel list, BluetoothState state, Func<BluetoothDevice, bool> belongs)
    {
        var at = 0;
        foreach (var device in state.Devices.Where(belongs))
        {
            if (!_rows.TryGetValue(device.Id, out var row))
            {
                row = _rows[device.Id] = new BluetoothRow(device.Id);
                row.Header.Click += (_, _) => Expand(row);
                row.Asked += (_, action) => Log.Run(DoAsync(device.Id, action), "bluetooth");
            }
            if (list.Children.IndexOf(row) != at)
            {
                // Moving a control takes the keyboard from it.
                var focused = row.IsKeyboardFocusWithin;
                (row.Parent as Panel)?.Children.Remove(row);
                list.Children.Insert(at, row);
                if (focused)
                    row.Header.Focus(NavigationMethod.Tab);
            }
            at++;
            var request = state.Request?.Device == device.Id ? state.Request : null;
            if (row.Set(device, request, _troubles.TryGetValue(device.Id, out var trouble) ? trouble : null, _open == device.Id))
                Show(row);
        }
        // What is left belongs to a later list, which takes it from here.
    }

    void Expand(BluetoothRow row)
    {
        if (row.Speaks)
            return;
        _open = _open == row.Id ? null : row.Id;
        Refresh();
        if (_open is not null)
            Show(row);
    }

    /// <summary>Scrolls to all of a row, also to what it has just got.</summary>
    static void Show(BluetoothRow row) => Dispatcher.UIThread.Post(() =>
    {
        row.UpdateLayout();
        row.BringIntoView();
    }, DispatcherPriority.Background);

    async Task TurnAsync(bool on)
    {
        if (_turning)
            return;
        _turning = true;
        _turnFailed = false;
        Refresh();
        var done = false;
        try
        {
            done = await _bluetooth.SetOnAsync(on);
            Panel.Log($"bluetooth: turn {(on ? "on" : "off")}: {(done ? "done" : "failed")}");
        }
        finally
        {
            _turning = false;
            _turnFailed = on && !done;
            Refresh();
            // The button for it is gone.
            if (IsOpen && !Applet.IsKeyboardFocusWithin)
                Applet.Focus();
        }
    }

    void SetVisible(bool on)
    {
        _madeVisible = on;
        _turningVisible = After(_turningVisible);
        Log.Run(_turningVisible, "bluetooth");

        async Task After(Task before)
        {
            await before;
            await _bluetooth.SetVisibleAsync(on);
        }
    }

    async Task DoAsync(string device, BluetoothAction action)
    {
        _troubles.Remove(device);
        switch (action)
        {
            case BluetoothAction.Pair or BluetoothAction.Connect:
                {
                    _open = null;
                    var pairing = action == BluetoothAction.Pair;
                    var result = await (pairing ? _bluetooth.PairAsync(device) : _bluetooth.ConnectAsync(device));
                    Panel.Log($"bluetooth: {(pairing ? "pair" : "connect")} {result}");
                    if (result is not (BluetoothResult.Done or BluetoothResult.Canceled))
                        _troubles[device] = new BluetoothTrouble(result, pairing);
                    break;
                }
            case BluetoothAction.Disconnect:
                _open = null;
                Panel.Log($"bluetooth: disconnect {(await _bluetooth.DisconnectAsync(device) ? "done" : "failed")}");
                break;
            case BluetoothAction.Forget:
                _open = null;
                Panel.Log($"bluetooth: forget {(await _bluetooth.ForgetAsync(device) ? "done" : "failed")}");
                break;
            case BluetoothAction.Accept or BluetoothAction.Cancel when _bluetooth.State.Request is { } request && request.Device == device:
                await _bluetooth.AnswerAsync(request, action == BluetoothAction.Accept);
                break;
            case BluetoothAction.Cancel:
                if (_bluetooth.State.Devices.FirstOrDefault(d => d.Id == device)?.Work == BluetoothWork.Connecting)
                    await _bluetooth.DisconnectAsync(device);
                else
                    await _bluetooth.CancelPairingAsync();
                break;
        }
        Refresh();
    }

    void OnListKey(object? sender, KeyEventArgs e)
    {
        if (e.Key is not (Key.Up or Key.Down) || e.Source is not Button header)
            return;
        var rows = new[] { _connected, _paired, _nearby }.SelectMany(l => l.Children.OfType<BluetoothRow>()).ToList();
        var now = rows.FindIndex(r => r.Header == header);
        if (now < 0)
            return;
        var next = now + (e.Key == Key.Down ? 1 : -1);
        if (next >= 0 && next < rows.Count)
            rows[next].Header.Focus(NavigationMethod.Directional);
        e.Handled = true;
    }

    void OnEscape(object? sender, KeyEventArgs e)
    {
        if (e.Key != Key.Escape || _open is not { } open || !_rows.TryGetValue(open, out var row))
            return;
        e.Handled = true;
        _open = null;
        Refresh();
        row.Header.Focus(NavigationMethod.Tab);
    }
}
