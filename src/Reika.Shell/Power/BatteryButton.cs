// SPDX-FileCopyrightText: 2026 ReikaDE contributors
// SPDX-License-Identifier: GPL-3.0-or-later

using Reika.Services.Power;
using Reika.Shell.Panels;
using Reika.Shell.Tray;
using L = Reika.Localization.Localization;

namespace Reika.Shell.Power;

/// <summary>
/// Reika's tray item for power: the battery, with an amber dot when it is
/// low and not charging, its charge and state in the tooltip. On a computer
/// without a battery, the power glyph, shown while there is something to
/// set (profiles, a backlight, or devices). Click opens the power applet.
/// </summary>
sealed class BatteryButton : AppletButton
{
    readonly PowerService? _power;
    readonly BacklightWatcher _backlight;

    public BatteryButton(PanelWindow panel, PowerService? power, BacklightWatcher backlight) : base(panel, "Battery", "battery")
    {
        _power = power;
        _backlight = backlight;
        if (_power is not null)
            _power.Changed += OnChanged;
        L.LanguageChanged += OnChanged;
        Refresh();
    }

    protected override ShellApplet CreateApplet() => new BatteryApplet(Panel, this, _power, _backlight);

    protected override void Detach()
    {
        if (_power is not null)
            _power.Changed -= OnChanged;
        L.LanguageChanged -= OnChanged;
    }

    void OnChanged(object? sender, EventArgs e) => Refresh();

    void Refresh()
    {
        var state = _power?.State ?? PowerState.None;
        if (state.Battery is { } battery)
        {
            IsVisible = true;
            Glyph.Glyph = "battery";
            Dot.IsVisible = battery.Percent <= BatteryApplet.Low && battery.State is ChargeState.Discharging or ChargeState.Empty;
            var (words, time) = BatteryApplet.Words(battery);
            Describe(Strings.ShellPowerTip(battery.Percent, words) + (time is null ? "" : "\n" + time));
            return;
        }
        Glyph.Glyph = "power";
        Dot.IsVisible = false;
        IsVisible = _power is not null && (state.Profiles.Count > 1 || state.Devices.Count > 0 || _backlight.Device is not null);
        Describe(Strings.ShellPower);
    }
}
