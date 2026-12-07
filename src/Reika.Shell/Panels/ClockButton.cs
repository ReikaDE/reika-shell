// SPDX-FileCopyrightText: 2026 ReikaDE contributors
// SPDX-License-Identifier: GPL-3.0-or-later

using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Threading;
using L = Reika.Localization.Localization;

namespace Reika.Shell.Panels;

/// <summary>
/// The time over the date, at the panel's far end; on a vertical panel the
/// hours over the minutes, with no date. It opens the calendar.
/// </summary>
sealed class ClockButton : Button
{
    readonly PanelWindow _panel;
    readonly TextBlock _time = new() { Classes = { "clock-time" } };
    readonly TextBlock _date = new() { Classes = { "clock-date" } };
    readonly DispatcherTimer _timer = new();

    public ClockButton(PanelWindow panel)
    {
        _panel = panel;
        Name = "Clock";
        this.Res(ThemeProperty, "Reika.Shell.PanelButton");
        var stack = new StackPanel { VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center };
        stack.Children.Add(_time);
        if (panel.Vertical)
        {
            _time.Classes.Add("vertical");
            Padding = new(0, 8);
        }
        else
        {
            stack.Children.Add(_date);
            Padding = new(12, 0);
        }
        Content = stack;
        panel.PlaceTip(this);
        _timer.Tick += (_, _) => Update();
        Click += (_, _) => Toggle();
        L.LanguageChanged += OnLanguage;
        ShellHost.SettingsChanged += OnLanguage;
        panel.Closed += (_, _) =>
        {
            _timer.Stop();
            L.LanguageChanged -= OnLanguage;
            ShellHost.SettingsChanged -= OnLanguage;
        };
        Update();
    }

    /// <summary>The time the clock shows; tests set it.</summary>
    internal static Func<DateTime> Now { get; set; } = () => DateTime.Now;

    CalendarPopup? _calendar;

    void Toggle()
    {
        if (_calendar is { } open)
        {
            open.Close();
            return;
        }
        var calendar = new CalendarPopup(_panel, this);
        _calendar = calendar;
        Classes.Add("open");
        calendar.Closed += (_, _) =>
        {
            _calendar = null;
            Classes.Remove("open");
        };
        calendar.Open();
    }

    void OnLanguage(object? sender, EventArgs e) => Update();

    void Update()
    {
        var now = Now();
        var culture = L.Culture;
        var time = now.ToString(ShellHost.Settings.Clock24 ? Strings.ShellClockTime24 : Strings.ShellClockTime12, culture);
        _time.Text = _panel.Vertical ? time.Replace(":", "\n", StringComparison.Ordinal) : time;
        _date.Text = now.ToString(Strings.ShellClockDate, culture).ToUpper(culture);
        ToolTip.SetTip(this, now.ToString(Strings.ShellClockFullDate, culture));
        _calendar?.Refresh();
        // Again at the start of the next minute.
        _timer.Interval = TimeSpan.FromSeconds(60 - now.Second) - TimeSpan.FromMilliseconds(now.Millisecond) + TimeSpan.FromMilliseconds(20);
        _timer.Start();
    }
}
