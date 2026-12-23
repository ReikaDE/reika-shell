// SPDX-FileCopyrightText: 2026 ReikaDE contributors
// SPDX-License-Identifier: GPL-3.0-or-later

using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Threading;
using Reika.Services.Network;
using Reika.Shell.Panels;
using Reika.UI;
using L = Reika.Localization.Localization;

namespace Reika.Shell.Network;

/// <summary>
/// The tray's network popup (the design's <c>NetworkApplet</c>): toggles
/// for Wi-Fi, airplane mode, and the VPN (Tailscale); what is connected;
/// and the networks in range, one of which opens to be joined. Joining goes
/// on when the popup closes.
/// </summary>
sealed class NetworkApplet : ShellApplet
{
    static readonly TimeSpan s_scanEvery = TimeSpan.FromSeconds(15);

    // Shown at once the next time it opens, until Tailscale answers.
    static TailscaleState s_vpn;

    readonly NetworkService _network;
    readonly RadioSwitch? _radios;
    readonly Tailscale? _tailscale;
    readonly QuickToggle _wifi = new("Wi-Fi", "wifi");
    readonly QuickToggle _airplane = new("Airplane", "airplane");
    readonly QuickToggle _vpn = new("VPN", "shield");
    readonly UniformGrid _toggles = new() { Rows = 1, ColumnSpacing = 8 };
    readonly CommandNote _note = new() { IsVisible = false };
    readonly StackPanel _cards = new() { Spacing = 8 };
    readonly TextBlock _section = new() { Name = "NetworkSection", Classes = { "label" }, Margin = new Thickness(0, 8, 0, 0) };
    readonly TextBlock _nothing = new() { Name = "NoNetworks", Classes = { "muted" }, TextWrapping = TextWrapping.Wrap };
    readonly StackPanel _list = new() { Name = "Networks" };
    readonly JoinForm _hiddenForm;
    readonly Border _hidden;
    readonly Button _hiddenLink = new() { Name = "HiddenNetwork", Classes = { "ghost", "small" }, HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Left };
    readonly DispatcherTimer _scan;
    readonly Dictionary<string, NetworkRow> _rows = [];
    readonly Dictionary<string, ConnectionCard> _connections = [];
    NetworkRow? _open;
    JoinForm? _joining;
    bool _vpnBusy;

    public NetworkApplet(PanelWindow panel, Control at, NetworkService network, RadioSwitch? radios, Tailscale? tailscale)
        : base(panel, at, "NetworkApplet", "wifi", 340, () => Strings.Network, "network")
    {
        _network = network;
        _radios = radios;
        _tailscale = tailscale;
        SettingsGear("NetworkSettings", "network", () => Strings.NetworkSettings);
        _wifi.Asked += (_, on) => Log.Run(_network.SetWifiAsync(on), "Wi-Fi");
        _airplane.Asked += (_, on) => ShellNetwork.SetAirplane(on);
        _vpn.Asked += (_, on) => Log.Run(SetVpnAsync(on), "tailscale");
        _toggles.Children.AddRange([_wifi, _airplane, _vpn]);

        _hiddenForm = new JoinForm(null, p => _network.IsPassword(null, p)) { AskPassword = true };
        _hiddenForm.Submitted += (_, _) => Log.Run(JoinAsync(_hiddenForm, () => _network.JoinHiddenAsync(_hiddenForm.HiddenName, _hiddenForm.Password)), "join");
        _hiddenForm.Canceled += (_, _) => Log.Run(_network.CancelJoinAsync(), "join");
        _hidden = new Border { Name = "Hidden", Padding = new Thickness(8), IsVisible = false, Child = _hiddenForm };
        _hidden.Res(Border.BackgroundProperty, Ui.Brush("surface-300"));
        _hiddenLink.Click += (_, _) => ShowHidden(!_hidden.IsVisible);

        // Up and Down go through the networks.
        _list.AddHandler(InputElement.KeyDownEvent, OnListKey, RoutingStrategies.Bubble);
        // Escape closes what is open in the popup first.
        Applet.AddHandler(InputElement.KeyDownEvent, OnEscape, RoutingStrategies.Tunnel);
        Applet.Content = new StackPanel { Spacing = 8, Children = { _toggles, _note, _cards, _section, _nothing, _hidden, _list } };
        _scan = new DispatcherTimer(s_scanEvery, DispatcherPriority.Background, (_, _) => Log.Run(_network.ScanAsync(), "scan"));
        _scan.Stop();
        Refresh();
    }

    protected override void OnOpened()
    {
        _network.Changed += OnChanged;
        if (_radios is not null)
            _radios.Changed += OnChanged;
        L.LanguageChanged += OnChanged;
        Refresh();
        Log.Run(_network.ScanAsync(), "scan");
        _scan.Start();
        Log.Run(ReadVpnAsync(), "tailscale");
    }

    protected override void OnClosed()
    {
        _scan.Stop();
        _network.Changed -= OnChanged;
        if (_radios is not null)
            _radios.Changed -= OnChanged;
        L.LanguageChanged -= OnChanged;
        // Nothing typed outlives the popup.
        Expand(null);
        _hiddenForm.Clear();
    }

    void OnChanged(object? sender, EventArgs e) => Refresh();

    void Refresh()
    {
        var state = _network.State;
        var airplane = _radios?.Airplane == true;
        RefreshToggles(state, airplane);
        RefreshConnections(state);
        var on = state is { HasWifi: true, WifiEnabled: true };
        if (!on)
            Expand(null);
        RefreshNetworks(on ? state : NetworkState.None);
        _section.Text = !state.Available ? Strings.NetworkNoService
            : on ? Strings.NetworkAvailable
            : airplane ? Strings.NetworkAirplaneOn
            : !state.HasWifi ? Strings.NetworkNoWifi
            : state.WifiSwitchedOff ? Strings.NetworkWifiSwitch
            : Strings.NetworkWifiIsOff;
        // A cable is enough where there is no adapter.
        _section.IsVisible = state.HasWifi || airplane || state.Connections.Count == 0;
        _nothing.Text = Strings.NetworkNothing;
        _nothing.IsVisible = on && _list.Children.Count == 0;
        _hiddenLink.Content = Strings.NetworkHidden;
        Applet.Footer = on ? _hiddenLink : null;
        if (!on)
            _hidden.IsVisible = false;
        _hiddenForm.Refresh();
        _note.Refresh();
    }

    void RefreshToggles(NetworkState state, bool airplane)
    {
        _wifi.IsVisible = state.HasWifi;
        _wifi.IsEnabled = !state.WifiSwitchedOff;
        _wifi.Set(Strings.NetworkWifi, state.WifiEnabled, state.WifiEnabled ? Strings.NetworkOn : Strings.NetworkOff);
        _airplane.IsVisible = _radios?.Available == true;
        _airplane.Set(Strings.NetworkAirplane, airplane, airplane ? Strings.NetworkOn : Strings.NetworkOff);
        _vpn.IsVisible = s_vpn is not (TailscaleState.Unknown or TailscaleState.Missing);
        _vpn.Set(Strings.NetworkVpn, s_vpn == TailscaleState.On, _vpnBusy || s_vpn == TailscaleState.Starting ? Strings.NetworkChanging : s_vpn switch
        {
            // The name of what is on.
            TailscaleState.On => Strings.NetworkTailscale,
            TailscaleState.NeedsLogin => Strings.NetworkVpnLoggedOut,
            _ => Strings.NetworkOff,
        });
        _toggles.IsVisible = _wifi.IsVisible || _airplane.IsVisible || _vpn.IsVisible;
    }

    void RefreshConnections(NetworkState state)
    {
        // The one that is being joined here shows it in its row.
        var shown = state.Connections.Where(c => !(_joining is not null && c is { Kind: NetworkKind.Wifi, Stage: LinkStage.Connecting })).ToList();
        foreach (var gone in _connections.Keys.Except(shown.Select(c => c.Interface)).ToList())
        {
            _cards.Children.Remove(_connections[gone]);
            _connections.Remove(gone);
        }
        var strength = NetworkButton.Strength(state);
        // The internet is reached through the first one.
        var first = shown.FirstOrDefault(c => c.Stage == LinkStage.Connected);
        foreach (var connection in shown)
        {
            if (!_connections.TryGetValue(connection.Interface, out var card))
            {
                card = new ConnectionCard();
                card.SignIn += (_, _) =>
                {
                    Close();
                    ShellNetwork.SignIn();
                };
                card.Leave += (_, _) => Log.Run(LeaveAsync(), "disconnect");
                _connections[connection.Interface] = card;
                _cards.Children.Add(card);
            }
            card.Set(connection, connection == first ? state.Internet : InternetAccess.Unknown, strength, ShellNetwork.CanSignIn);
        }
        _cards.IsVisible = shown.Count > 0;
    }

    async Task LeaveAsync()
    {
        await _network.CancelJoinAsync();
        await _network.DisconnectWifiAsync();
    }

    void RefreshNetworks(NetworkState state)
    {
        var shown = state.Networks.Where(n => n.Stage == LinkStage.Disconnected
            || (_joining is not null && n.Stage == LinkStage.Connecting)).ToList();
        foreach (var (id, row) in _rows.ToList())
        {
            // One that is open stays while its signal comes and goes, with
            // what was typed.
            if (shown.Exists(n => n.Id == id) || (row == _open && !state.Networks.Any(n => n.Id == id)))
                continue;
            if (row == _open)
                Expand(null);
            _list.Children.Remove(row);
            _rows.Remove(id);
        }
        // Not under the pointer, nor while one is open: a row must not move
        // away from a click.
        var sort = _open is null && !_list.IsPointerOver;
        for (var i = 0; i < shown.Count; i++)
        {
            var network = shown[i];
            if (_rows.TryGetValue(network.Id, out var row))
                row.Set(network);
            else
            {
                row = Row(network);
                _rows[network.Id] = row;
                _list.Children.Add(row);
            }
            if (!sort)
                continue;
            var at = _list.Children.IndexOf(row);
            // Moving a control takes the keyboard from it: only when needed.
            if (at != i && !row.IsKeyboardFocusWithin)
                _list.Children.Move(at, i);
        }
    }

    NetworkRow Row(WifiNetwork network)
    {
        var row = new NetworkRow(network, p => _network.IsPassword(_rows.GetValueOrDefault(network.Id)?.Network ?? network, p));
        row.Header.Click += (_, _) => Expand(row == _open ? null : row);
        row.Form.Submitted += (_, _) => Log.Run(JoinAsync(row.Form, () => _network.JoinAsync(network.Id, row.Form.Password)), "join");
        row.Form.Canceled += (_, _) => Log.Run(_network.CancelJoinAsync(), "join");
        return row;
    }

    void Expand(NetworkRow? row)
    {
        if (_open == row)
            return;
        _open?.Expanded = false;
        _open = row;
        if (row is null)
            return;
        _hidden.IsVisible = false;
        row.Expanded = true;
        row.Form.FocusFirst();
        Dispatcher.UIThread.Post(() => row.BringIntoView(), DispatcherPriority.Background);
        Panel.Log("network: a network opened");
    }

    void ShowHidden(bool show)
    {
        if (show)
            Expand(null);
        _hidden.IsVisible = show;
        if (!show)
        {
            _hiddenForm.Clear();
            return;
        }
        _hiddenForm.FocusFirst();
        Dispatcher.UIThread.Post(() => _hidden.BringIntoView(), DispatcherPriority.Background);
    }

    async Task JoinAsync(JoinForm form, Func<Task<JoinResult>> join)
    {
        _joining = form;
        form.Fail(null);
        // Asked before the form hides the password.
        var joining = join();
        form.Busy = true;
        form.FocusFirst();
        var result = await joining;
        Panel.Log($"network: join {result}");
        form.Busy = false;
        if (_joining == form)
            _joining = null;
        form.Fail(result);
        if (result == JoinResult.Joined)
        {
            if (_open?.Form == form)
                Expand(null);
            if (form == _hiddenForm)
                ShowHidden(false);
        }
        if (!IsOpen)
        {
            form.Clear();
            return;
        }
        Refresh();
        if (result != JoinResult.Joined && form.IsEffectivelyVisible)
            form.FocusFirst();
        else if (result == JoinResult.Joined)
            Applet.Focus();
    }

    async Task ReadVpnAsync()
    {
        if (_tailscale is null)
            return;
        s_vpn = await _tailscale.ReadAsync();
        Refresh();
    }

    async Task SetVpnAsync(bool on)
    {
        if (_tailscale is null || _vpnBusy)
            return;
        _note.IsVisible = false;
        _vpnBusy = true;
        Refresh();
        try
        {
            var result = await _tailscale.SetAsync(on);
            s_vpn = await _tailscale.ReadAsync();
            Panel.Log($"network: vpn {(on ? "on" : "off")}: {result}");
            switch (result)
            {
                case TailscaleResult.NotAllowed:
                    _note.Show(() => Strings.NetworkVpnOperator, $"sudo tailscale set --operator={Environment.UserName}");
                    break;
                case TailscaleResult.NeedsLogin:
                    _note.Show(() => Strings.NetworkVpnLogin, "sudo tailscale login");
                    break;
                case not TailscaleResult.Done when s_vpn == TailscaleState.NoService:
                    _note.Show(() => Strings.NetworkVpnService, "sudo systemctl enable --now tailscaled");
                    break;
                case not TailscaleResult.Done:
                    _note.Show(() => Strings.NetworkVpnFailed, "tailscale status");
                    break;
            }
        }
        finally
        {
            _vpnBusy = false;
            Refresh();
        }
    }

    void OnListKey(object? sender, KeyEventArgs e)
    {
        if (e.Key is not (Key.Up or Key.Down) || e.Source is not Button header)
            return;
        var rows = _list.Children.OfType<NetworkRow>().ToList();
        var next = rows.FindIndex(r => r.Header == header) + (e.Key == Key.Down ? 1 : -1);
        if (next >= 0 && next < rows.Count)
            rows[next].Header.Focus(NavigationMethod.Directional);
        e.Handled = true;
    }

    void OnEscape(object? sender, KeyEventArgs e)
    {
        if (e.Key != Key.Escape)
            return;
        if (_open is { } open)
        {
            e.Handled = true;
            Expand(null);
            open.Header.Focus(NavigationMethod.Tab);
        }
        else if (_hidden.IsVisible)
        {
            e.Handled = true;
            ShowHidden(false);
            _hiddenLink.Focus(NavigationMethod.Tab);
        }
    }
}
