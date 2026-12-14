// SPDX-FileCopyrightText: 2026 ReikaDE contributors
// SPDX-License-Identifier: GPL-3.0-or-later

using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Reika.Services.Power;
using Reika.Shell.Panels;
using Reika.UI.Controls;
using L = Reika.Localization.Localization;

namespace Reika.Shell.Power;

/// <summary>
/// The tray's power popup (the design's <c>BatteryApplet</c>): the charge
/// as a large number with 20 ticks and its state in words, the power
/// profile (an amber note for Performance), the screen's and keyboard's
/// brightness, the switch that blocks sleep, and connected devices'
/// batteries (amber, "low", at 15 % or less). Parts without their service
/// are left out.
/// </summary>
sealed class BatteryApplet : ShellApplet
{
    public const int Low = 15;

    readonly PowerService? _power;
    readonly BacklightWatcher _backlight;
    readonly TextBlock _percent = new() { Name = "Charge", Classes = { "mono" }, FontSize = 44, LineHeight = 48, FontWeight = FontWeight.Medium };
    readonly TextBlock _state = new() { Name = "ChargeState", FontSize = 12 };
    readonly Icon _stateIcon = new() { Glyph = "power", Size = 12, VerticalAlignment = VerticalAlignment.Center };
    readonly TextBlock _time = new() { Name = "ChargeTime", Classes = { "muted" } };
    readonly StackPanel _ticks = new() { Orientation = Orientation.Horizontal, Spacing = 2 };
    readonly Control _main;
    readonly TextBlock _profileSection = Section(() => Strings.ShellPowerProfile);
    readonly Segmented _profiles = new() { Name = "Profiles" };
    readonly Control _performanceNote;
    readonly LevelRow _screen = new("Screen", "brightness", canMute: false, minimum: 5);
    readonly LevelRow _keyboard = new("Keyboard", "keyboard", canMute: false);
    readonly ToggleSwitch _block = new() { Name = "BlockSleep" };
    readonly TextBlock _devicesSection = Section(() => Strings.ShellPowerDevices);
    readonly StackPanel _devices = new() { Name = "Devices" };
    bool _refreshing;

    public BatteryApplet(PanelWindow panel, Control at, PowerService? power, BacklightWatcher backlight)
        : base(panel, at, "BatteryApplet", "battery", 340, () => Strings.ShellPower, "power")
    {
        _power = power;
        _backlight = backlight;
        for (var i = 0; i < 20; i++)
            _ticks.Children.Add(new Border { Width = 6, Height = 10 });
        _stateIcon.Res(Icon.ForegroundProperty, Ui.Brush("phosphor"));
        _state.Res(TextBlock.ForegroundProperty, Ui.Brush("phosphor"));
        var percentSign = new TextBlock { Text = "%", Classes = { "mono", "muted" }, FontSize = 18, VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(0, 0, 0, 8) };
        var info = new StackPanel
        {
            Spacing = 4,
            VerticalAlignment = VerticalAlignment.Center,
            Children = { new StackPanel { Orientation = Orientation.Horizontal, Spacing = 4, Children = { _stateIcon, _state } }, _time, _ticks },
        };
        _main = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 16,
            Children = { new StackPanel { Orientation = Orientation.Horizontal, Children = { _percent, percentSign } }, info },
        };
        _profiles.SelectionChanged += (_, _) =>
        {
            if (!_refreshing && _profiles.SelectedItem is SegmentedItem { Tag: string profile } && _power is { } power)
                Log.Run(power.SetProfileAsync(profile), "profile");
        };
        var noteIcon = new Icon { Glyph = "bell", Size = 12, VerticalAlignment = VerticalAlignment.Center };
        noteIcon.Res(Icon.ForegroundProperty, Ui.Brush("amber"));
        var noteText = new TextBlock { FontSize = 12 };
        noteText.Res(TextBlock.ForegroundProperty, Ui.Brush("amber"));
        noteText.Bind(TextBlock.TextProperty, L.Observe(() => Strings.ShellPowerPerformanceNote));
        _performanceNote = new StackPanel { Name = "PerformanceNote", Orientation = Orientation.Horizontal, Spacing = 6, Margin = new Thickness(0, 4, 0, 0), Children = { noteIcon, noteText } };
        _screen.LevelChanged += (_, level) => ShellPower.SetBrightness(level);
        _keyboard.LevelChanged += (_, level) =>
        {
            if (_power is { } power)
                Log.Run(power.SetKeyboardAsync(level), "keyboard backlight");
        };
        _block.Bind(ContentControl.ContentProperty, L.Observe(() => Strings.ShellPowerBlockSleep));
        _block.IsCheckedChanged += (_, _) =>
        {
            if (!_refreshing && _power is { } power)
                Log.Run(power.SetSleepBlockedAsync(_block.IsChecked == true), "sleep inhibitor");
        };
        Applet.Content = new StackPanel
        {
            Spacing = 4,
            Children =
            {
                _main, _profileSection, _profiles, _performanceNote,
                new Border { Height = 4 }, _screen, _keyboard,
                new Border { Padding = new Thickness(0, 4), Child = _block },
                _devicesSection, _devices,
            },
        };
        SettingsLink("PowerSettings", "power", () => Strings.ShellPowerSettings);
        Refresh();
    }

    static TextBlock Section(Func<string> text)
    {
        var section = new TextBlock { Classes = { "label" }, Margin = new Thickness(0, 8, 0, 2) };
        section.Bind(TextBlock.TextProperty, L.Observe(text));
        return section;
    }

    protected override void OnOpened()
    {
        Osd.OsdHost.BrightnessQuiet++;
        if (_power is not null)
            _power.Changed += OnChanged;
        _backlight.Changed += OnChanged;
        L.LanguageChanged += OnChanged;
        Refresh();
    }

    protected override void OnClosed()
    {
        Osd.OsdHost.BrightnessQuiet--;
        if (_power is not null)
            _power.Changed -= OnChanged;
        _backlight.Changed -= OnChanged;
        L.LanguageChanged -= OnChanged;
    }

    void OnChanged(object? sender, EventArgs e) => Refresh();

    /// <summary>A battery's state in words, with the time when UPower gives one.</summary>
    internal static (string State, string? Time) Words(BatteryStatus battery)
    {
        var state = battery.State switch
        {
            ChargeState.Charging => Strings.ShellPowerCharging,
            ChargeState.Discharging or ChargeState.PendingDischarge => Strings.ShellPowerDischarging,
            ChargeState.Full => Strings.ShellPowerFull,
            ChargeState.Empty => Strings.ShellPowerEmpty,
            _ => Strings.ShellPowerWaiting,
        };
        var time = battery.State switch
        {
            ChargeState.Charging when battery.TimeToFull is { } full => Strings.ShellPowerFullIn(Duration(full)),
            ChargeState.Discharging when battery.TimeToEmpty is { } empty => Strings.ShellPowerLeft(Duration(empty)),
            _ => null,
        };
        return (state, time);
    }

    static string Duration(TimeSpan time)
    {
        var minutes = (int)Math.Round(time.TotalMinutes);
        return minutes >= 60 ? Strings.ShellPowerHours(minutes / 60, minutes % 60) : Strings.ShellPowerMinutes(minutes);
    }

    void Refresh()
    {
        _refreshing = true;
        try
        {
            var state = _power?.State ?? PowerState.None;
            _main.IsVisible = state.Battery is not null;
            if (state.Battery is { } battery)
            {
                _percent.Text = battery.Percent.ToString(L.Culture);
                var (words, time) = Words(battery);
                _state.Text = words;
                _time.Text = time;
                _time.IsVisible = time is not null;
                var lit = (int)Math.Round(battery.Percent / 5.0);
                var low = battery.Percent <= Low && battery.State != ChargeState.Charging;
                for (var i = 0; i < _ticks.Children.Count; i++)
                    ((Border)_ticks.Children[i]).Res(Border.BackgroundProperty, Ui.Brush(i < lit ? low ? "amber" : "cyan" : "surface-400"));
            }
            RefreshProfiles(state);
            _screen.IsVisible = _backlight.Device is not null && _power is not null;
            if (_backlight.Level is { } level)
            {
                _screen.Label = Strings.ShellPowerScreen;
                _screen.Set(level, false);
            }
            _keyboard.IsVisible = state.Keyboard is not null;
            if (state.Keyboard is { } keyboard)
            {
                _keyboard.Label = Strings.ShellPowerKeyboard;
                _keyboard.Set(keyboard, false);
            }
            _block.IsVisible = _power is not null;
            _block.IsChecked = state.SleepBlocked;
            RefreshDevices(state);
        }
        finally
        {
            _refreshing = false;
        }
    }

    void RefreshProfiles(PowerState state)
    {
        var known = new[] { "power-saver", "balanced", "performance" };
        var offered = known.Where(state.Profiles.Contains).ToList();
        _profileSection.IsVisible = _profiles.IsVisible = offered.Count > 1;
        _performanceNote.IsVisible = state.Profile == "performance";
        if (!_profiles.IsVisible)
            return;
        if (!_profiles.Items.OfType<SegmentedItem>().Select(i => i.Tag as string).SequenceEqual(offered)
            || _profiles.Items.OfType<SegmentedItem>().FirstOrDefault()?.Content as string != ProfileName(offered[0]))
        {
            _profiles.Items.Clear();
            foreach (var profile in offered)
                _profiles.Items.Add(new SegmentedItem { Content = ProfileName(profile), Tag = profile, Name = "Profile " + profile });
        }
        _profiles.SelectedItem = _profiles.Items.OfType<SegmentedItem>().FirstOrDefault(i => (string?)i.Tag == state.Profile);
    }

    static string ProfileName(string profile) => profile switch
    {
        "power-saver" => Strings.ShellPowerSaver,
        "performance" => Strings.ShellPowerPerformance,
        _ => Strings.ShellPowerBalanced,
    };

    void RefreshDevices(PowerState state)
    {
        _devicesSection.IsVisible = _devices.IsVisible = state.Devices.Count > 0;
        _devices.Children.Clear();
        foreach (var device in state.Devices)
        {
            var low = device.Percent <= Low;
            var level = new TextBlock
            {
                Text = low ? Strings.ShellPowerLow(device.Percent) : $"{device.Percent}%",
                Classes = { "mono" },
            };
            if (low)
                level.Res(TextBlock.ForegroundProperty, Ui.Brush("amber"));
            var name = new TextBlock { Text = device.Name, TextTrimming = TextTrimming.CharacterEllipsis };
            var row = new Grid { Name = "Device " + device.Name, ColumnDefinitions = new ColumnDefinitions("*,Auto"), Margin = new Thickness(0, 4), Children = { name, level } };
            Grid.SetColumn(level, 1);
            _devices.Children.Add(row);
        }
    }
}
