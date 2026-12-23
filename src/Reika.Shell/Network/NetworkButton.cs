// SPDX-FileCopyrightText: 2026 ReikaDE contributors
// SPDX-License-Identifier: GPL-3.0-or-later

using Reika.Services.Network;
using Reika.Shell.Panels;
using Reika.Shell.Tray;
using L = Reika.Localization.Localization;

namespace Reika.Shell.Network;

/// <summary>
/// Reika's tray item for networks: the cable, the Wi-Fi signal in four
/// steps, a crossed one without a connection, or the airplane; an amber dot
/// when the internet cannot be reached or wants a sign-in. Click opens the
/// network applet. Hidden without NetworkManager.
/// </summary>
sealed class NetworkButton : AppletButton
{
    readonly NetworkService _network;
    readonly RadioSwitch? _radios;

    public NetworkButton(PanelWindow panel, NetworkService network, RadioSwitch? radios) : base(panel, "Network", "wifi")
    {
        _network = network;
        _radios = radios;
        _network.Changed += OnChanged;
        if (_radios is not null)
            _radios.Changed += OnChanged;
        L.LanguageChanged += OnChanged;
        Refresh();
    }

    protected override ShellApplet CreateApplet() => new NetworkApplet(Panel, this, _network, _radios, ShellNetwork.Tailscale);

    protected override void Detach()
    {
        _network.Changed -= OnChanged;
        if (_radios is not null)
            _radios.Changed -= OnChanged;
        L.LanguageChanged -= OnChanged;
    }

    void OnChanged(object? sender, EventArgs e) => Refresh();

    /// <summary>The bars of a signal, 1 to 4.</summary>
    internal static int Level(int strength) => strength switch { >= 75 => 4, >= 50 => 3, >= 25 => 2, _ => 1 };

    /// <summary>The signal of the network in use; full for one that is not listed (yet).</summary>
    internal static int Strength(NetworkState state) => state.Networks.FirstOrDefault(n => n.Stage != LinkStage.Disconnected)?.Strength ?? 100;

    /// <summary>The glyph, the amber dot, and the tooltip for a state.</summary>
    internal static (string Glyph, bool Dot, string Tip) Look(NetworkState state, bool airplane)
    {
        // Wired first; one that is connected before one on its way.
        var connection = state.Connections.FirstOrDefault(c => c.Stage == LinkStage.Connected) ?? state.Connections.FirstOrDefault();
        if (connection is null)
        {
            if (airplane)
                return ("airplane", false, Strings.NetworkAirplaneOn);
            if (state.HasWifi)
                return ("wifi-off", false, state.WifiEnabled ? Strings.NetworkNotConnected : Strings.NetworkWifiIsOff);
            return ("wired", false, Strings.NetworkNotConnected);
        }
        var strength = Strength(state);
        var glyph = connection.Kind == NetworkKind.Wired ? "wired" : Level(strength) switch { 4 => "wifi", var level => $"wifi-{level}" };
        var connected = connection.Stage == LinkStage.Connected;
        return (glyph, connected && state.Internet is (InternetAccess.SignIn or InternetAccess.Limited), Strings.NetworkTip(connection.Name, Words(connection, state.Internet)));
    }

    /// <summary>A connection's state in words.</summary>
    internal static string Words(NetworkConnection connection, InternetAccess internet) => connection.Stage switch
    {
        LinkStage.Connected => internet switch
        {
            InternetAccess.SignIn => Strings.NetworkSignInNeeded,
            InternetAccess.Limited => Strings.NetworkNoInternet,
            _ => Strings.NetworkConnected,
        },
        _ => Strings.NetworkConnecting,
    };

    void Refresh()
    {
        IsVisible = _network.State.Available;
        var (glyph, dot, tip) = Look(_network.State, _radios?.Airplane == true);
        Glyph.Glyph = glyph;
        Dot.IsVisible = dot;
        Describe(tip);
    }
}
