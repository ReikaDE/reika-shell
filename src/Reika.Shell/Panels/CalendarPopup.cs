// SPDX-FileCopyrightText: 2026 ReikaDE contributors
// SPDX-License-Identifier: GPL-3.0-or-later

using Reika.UI;
using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Reika.Shell.Settings;
using Reika.UI.Controls;
using L = Reika.Localization.Localization;

namespace Reika.Shell.Panels;

/// <summary>
/// The calendar the clock opens: the time and the full date, a month grid
/// (weeks start as the settings or the language have it; today outlined in cyan, the chosen
/// day filled cyan, weekends muted), and the world clocks of the settings.
/// No events: there is no calendar to read them from yet.
/// </summary>
sealed class CalendarPopup
{
    readonly PanelWindow _panel;
    readonly Popup _popup;
    readonly AppletPopup _applet;
    DateTime _month;
    DateTime _selected;
    DateTime _today;

    public CalendarPopup(PanelWindow panel, Control at)
    {
        _panel = panel;
        var today = ClockButton.Now().Date;
        _month = new DateTime(today.Year, today.Month, 1);
        _selected = _today = today;
        _applet = new AppletPopup { Name = "Calendar", Icon = "clock", Width = 380, Focusable = true };
        _applet.Bind(HeaderedContentControl.HeaderProperty, L.Observe(() => Strings.ShellCalendar));
        _applet.CloseRequested += (_, _) => Close();
        _applet.KeyDown += (_, e) =>
        {
            if (e.Key == Key.Escape)
            {
                Close();
                e.Handled = true;
            }
        };
        _popup = new Popup
        {
            Child = _applet,
            PlacementTarget = at,
            Placement = panel.Edge switch
            {
                PanelEdge.Top => PlacementMode.BottomEdgeAlignedRight,
                PanelEdge.Left => PlacementMode.RightEdgeAlignedBottom,
                PanelEdge.Right => PlacementMode.LeftEdgeAlignedBottom,
                _ => PlacementMode.TopEdgeAlignedRight,
            },
            HorizontalOffset = panel.Edge switch { PanelEdge.Left => 8, PanelEdge.Right => -8, _ => 0 },
            VerticalOffset = panel.Edge switch { PanelEdge.Top => 8, PanelEdge.Bottom => -8, _ => 0 },
            IsLightDismissEnabled = true,
        };
        _popup.Opened += (_, _) =>
        {
            _applet.Focus();
            panel.KeysTo(_applet);
            Ui.CloseWithWindow(_popup);
            panel.Log("calendar opened");
        };
        _popup.Closed += (_, _) =>
        {
            panel.PopupClosed();
            ((ISetLogicalParent)_popup).SetParent(null);
            panel.Log("calendar closed");
            Closed?.Invoke(this, EventArgs.Empty);
        };
        Refresh();
    }

    public event EventHandler? Closed;

    public void Open()
    {
        _panel.PopupOpened();
        ((ISetLogicalParent)_popup).SetParent(_panel);
        _popup.IsOpen = true;
    }

    public void Close() => _popup.IsOpen = false;

    /// <summary>Shows the time, the month, and the clocks as they are now.</summary>
    public void Refresh()
    {
        var culture = L.Culture;
        var now = ClockButton.Now();
        if (now.Date != _today)
        {
            // Midnight, or another time zone: today stays chosen, in view.
            if (_selected == _today)
            {
                if (_month.Year == _today.Year && _month.Month == _today.Month)
                    _month = new DateTime(now.Year, now.Month, 1);
                _selected = now.Date;
            }
            _today = now.Date;
        }
        var body = new StackPanel { Spacing = 8 };

        // The time and the date.
        var time = new TextBlock { Text = now.ToString(ShellHost.Settings.Clock24 ? Strings.ShellClockTime24 : Strings.ShellClockTime12, culture), FontSize = 32, LineHeight = 36, FontWeight = FontWeight.Medium, VerticalAlignment = VerticalAlignment.Center };
        time.Classes.Add("mono");
        // The culture's own names (as the weekday headers and the month below).
        var day = new TextBlock { Text = now.ToString("dddd", culture), FontWeight = FontWeight.Bold }.AsData();
        var date = new TextBlock { Text = now.ToString(Strings.ShellCalendarDate, culture), Classes = { "muted" } };
        var head = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 12, Children = { time, new StackPanel { VerticalAlignment = VerticalAlignment.Center, Children = { day, date } } } };
        body.Children.Add(head);
        var rule = new PixelLine();
        rule.Res(PixelLine.BrushProperty, Ui.Brush("line"));
        body.Children.Add(rule);

        // The month, with buttons for the one before and after.
        var title = new TextBlock { Text = _month.ToString(culture.DateTimeFormat.YearMonthPattern, culture), FontWeight = FontWeight.SemiBold, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center }.AsData();
        var prev = MonthButton("CalendarPrevious", "prev", Strings.ShellCalendarPrevious, -1);
        var next = MonthButton("CalendarNext", "next", Strings.ShellCalendarNext, 1);
        DockPanel.SetDock(prev, Dock.Left);
        DockPanel.SetDock(next, Dock.Right);
        body.Children.Add(new DockPanel { Children = { prev, next, title } });
        body.Children.Add(Grid(culture));

        // The world clocks.
        var zones = ShellHost.Settings.WorldClocks.Select(Zone).OfType<(string, TimeZoneInfo)>().ToList();
        if (zones.Count > 0)
        {
            body.Children.Add(new TextBlock { Classes = { "label" }, Text = Strings.ShellCalendarWorldClocks.ToUpper(culture), Margin = new Thickness(0, 8, 0, 0) });
            var utc = now.ToUniversalTime();
            foreach (var (name, zone) in zones)
            {
                var there = TimeZoneInfo.ConvertTimeFromUtc(utc, zone);
                var days = (there.Date - now.Date).Days;
                var when = there.ToString(ShellHost.Settings.Clock24 ? Strings.ShellClockTime24 : Strings.ShellClockTime12, culture);
                var right = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6, HorizontalAlignment = HorizontalAlignment.Right };
                right.Children.Add(new TextBlock { Text = when, Classes = { "mono" } });
                if (days != 0)
                    right.Children.Add(new TextBlock { Text = Strings.ShellCalendarDays(days), Classes = { "muted" }, FontSize = 11, VerticalAlignment = VerticalAlignment.Center });
                DockPanel.SetDock(right, Dock.Right);
                body.Children.Add(new DockPanel { Margin = new Thickness(0, 3), Children = { right, new TextBlock { Text = name }.AsData() } });
            }
        }
        _applet.Content = body;
    }

    Button MonthButton(string name, string glyph, string tip, int step)
    {
        var button = new Button { Name = name, Content = new Icon { Glyph = glyph, Size = 12 } };
        button.Res(StyledElement.ThemeProperty, "Reika.HeaderButton");
        ToolTip.SetTip(button, tip);
        Avalonia.Automation.AutomationProperties.SetName(button, tip);
        button.Click += (_, _) =>
        {
            _month = _month.AddMonths(step);
            Refresh();
        };
        return button;
    }

    Control Grid(CultureInfo culture)
    {
        var first = ShellHost.Settings.FirstDayIn(culture);
        var grid = new UniformGrid { Columns = 7, Name = "CalendarDays" };
        for (var i = 0; i < 7; i++)
        {
            var dow = (DayOfWeek)(((int)first + i) % 7);
            grid.Children.Add(new TextBlock
            {
                Text = culture.DateTimeFormat.GetShortestDayName(dow).ToUpper(culture),
                FontSize = 10,
                LineHeight = 20,
                FontWeight = FontWeight.SemiBold,
                Classes = { "muted" },
                HorizontalAlignment = HorizontalAlignment.Center,
            }.AsData());
        }
        var lead = ((int)_month.DayOfWeek - (int)first + 7) % 7;
        for (var i = 0; i < lead; i++)
            grid.Children.Add(new Panel());
        var today = ClockButton.Now().Date;
        for (var d = _month; d.Month == _month.Month; d = d.AddDays(1))
        {
            var date = d;
            var button = new Button
            {
                Name = $"Day-{d.Day}",
                Height = 34,
                Margin = new Thickness(1),
                HorizontalAlignment = HorizontalAlignment.Stretch,
                Content = d.Day.ToString(culture),
                Classes = { "mono" },
            };
            button.Classes.Add("day");
            button.Res(StyledElement.ThemeProperty, "Reika.Shell.PanelButton");
            button.Classes.Set("weekend", d.DayOfWeek is DayOfWeek.Saturday or DayOfWeek.Sunday);
            button.Classes.Set("today", d == today);
            button.Classes.Set("selected", d == _selected);
            Avalonia.Automation.AutomationProperties.SetName(button, d.ToString(Strings.ShellCalendarDate, culture));
            button.Click += (_, _) =>
            {
                _selected = date;
                Refresh();
            };
            grid.Children.Add(button);
        }
        return grid;
    }

    /// <summary>A setting's time zone and the name shown: the place in its ID, as "Los Angeles".</summary>
    (string, TimeZoneInfo)? Zone(string id)
    {
        try
        {
            var zone = TimeZoneInfo.FindSystemTimeZoneById(id);
            var place = id.Contains('/', StringComparison.Ordinal) ? id[(id.LastIndexOf('/') + 1)..] : id;
            return (place.Replace('_', ' '), zone);
        }
        catch (Exception e) when (e is TimeZoneNotFoundException or InvalidTimeZoneException)
        {
            _panel.Log($"calendar: no time zone {id}");
            return null;
        }
    }
}
