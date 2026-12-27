// SPDX-FileCopyrightText: 2026 ReikaDE contributors
// SPDX-License-Identifier: GPL-3.0-or-later

using Reika.Services.Bluetooth;
using Reika.Shell.Panels;
using Reika.Shell.Tray;
using L = Reika.Localization.Localization;

namespace Reika.Shell.Bluetooth;

/// <summary>
/// The tray's Bluetooth item: on or off, how many devices are connected in
/// its tooltip, and a dot when a pairing waits for the user behind a closed
/// applet. Hidden on a computer without Bluetooth.
/// </summary>
sealed class BluetoothButton : AppletButton
{
    readonly BluetoothService _bluetooth;

    public BluetoothButton(PanelWindow panel, BluetoothService bluetooth) : base(panel, "Bluetooth", "bluetooth")
    {
        _bluetooth = bluetooth;
        _bluetooth.Changed += OnChanged;
        L.LanguageChanged += OnChanged;
        Refresh();
    }

    protected override ShellApplet CreateApplet() => new BluetoothApplet(Panel, this, _bluetooth);

    protected override void OnAppletOpening() => Refresh();

    protected override void OnAppletClosed() => Refresh();

    protected override void Detach()
    {
        _bluetooth.Changed -= OnChanged;
        L.LanguageChanged -= OnChanged;
    }

    void OnChanged(object? sender, EventArgs e) => Refresh();

    /// <summary>The glyph, the amber dot, and the tooltip for a state.</summary>
    internal static (string Glyph, bool Dot, string Tip) Look(BluetoothState state, bool open)
    {
        if (!state.On)
            return ("bluetooth-off", false, Strings.BluetoothTipOff);
        if (state.Request is not null && !open)
            return ("bluetooth", true, Strings.BluetoothTipAsks);
        return ("bluetooth", false, Strings.BluetoothTip(state.Devices.Count(d => d.Connected)));
    }

    void Refresh()
    {
        IsVisible = _bluetooth.State.Available;
        var (glyph, dot, tip) = Look(_bluetooth.State, Open is not null);
        Glyph.Glyph = glyph;
        Dot.IsVisible = dot;
        Describe(tip);
    }
}
