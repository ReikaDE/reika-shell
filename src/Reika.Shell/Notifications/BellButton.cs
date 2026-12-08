// SPDX-FileCopyrightText: 2026 ReikaDE contributors
// SPDX-License-Identifier: GPL-3.0-or-later

using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Reika.Shell.Panels;
using Reika.Shell.Tray;
using Reika.UI.Controls;
using L = Reika.Localization.Localization;

namespace Reika.Shell.Notifications;

/// <summary>
/// Reika's own tray item for notifications, after other programs' items:
/// the bell (the moon during Do not disturb), an amber dot for unread
/// ones, the count in its tooltip. Click opens the history; middle click
/// turns Do not disturb on or off.
/// </summary>
sealed class BellButton : Button
{
    readonly PanelWindow _panel;
    readonly Icon _icon = new() { Glyph = "bell", Size = TrayButton.IconSize, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
    readonly Control _dot;
    readonly Control _underline;
    NotificationsApplet? _applet;

    public BellButton(PanelWindow panel)
    {
        _panel = panel;
        Name = "Bell";
        Classes.Add("tray");
        this.Res(ThemeProperty, "Reika.Shell.PanelButton");
        Width = Height = TrayButton.Size;
        HorizontalContentAlignment = HorizontalAlignment.Stretch;
        VerticalContentAlignment = VerticalAlignment.Stretch;
        VerticalAlignment = VerticalAlignment.Center;
        HorizontalAlignment = HorizontalAlignment.Center;
        Content = TrayButton.Face(panel, new Panel(), _icon, out _dot, out _underline);
        panel.PlaceTip(this);
        Click += (_, _) => Toggle();
        AddHandler(PointerReleasedEvent, (_, e) =>
        {
            if (e.InitialPressMouseButton == MouseButton.Middle)
                NotificationCenter.SetDoNotDisturb(!NotificationCenter.DoNotDisturb);
        }, RoutingStrategies.Bubble, handledEventsToo: true);
        NotificationCenter.Changed += OnChanged;
        L.LanguageChanged += OnChanged;
        panel.Closed += (_, _) =>
        {
            NotificationCenter.Changed -= OnChanged;
            L.LanguageChanged -= OnChanged;
            _applet?.Close();
        };
        Refresh();
    }

    void OnChanged(object? sender, EventArgs e) => Refresh();

    void Refresh()
    {
        _icon.Glyph = NotificationCenter.DoNotDisturb ? "moon" : "bell";
        var unread = NotificationCenter.Unread;
        _dot.IsVisible = unread > 0;
        var tip = NotificationCenter.DoNotDisturb
            ? $"{Strings.ShellNotificationsCount(NotificationCenter.History.Count)}\n{Strings.ShellNotificationsDnd}"
            : Strings.ShellNotificationsCount(NotificationCenter.History.Count);
        ToolTip.SetTip(this, tip);
        Avalonia.Automation.AutomationProperties.SetName(this, tip);
    }

    // When the applet closed. A click on the bell closes it by light dismiss
    // on the press; the click that follows must not open it again.
    long _closedAt = -1000;

    void Toggle()
    {
        if (_applet is { } open)
        {
            open.Close();
            return;
        }
        if (Environment.TickCount64 - _closedAt < 300)
            return;
        var applet = new NotificationsApplet(_panel, this);
        _applet = applet;
        Classes.Add("open");
        _underline.IsVisible = true;
        applet.Closed += (_, _) =>
        {
            _applet = null;
            _closedAt = Environment.TickCount64;
            NotificationCenter.SetHistoryOpen(false);
            Classes.Remove("open");
            _underline.IsVisible = false;
        };
        NotificationCenter.SetHistoryOpen(true);
        applet.Open();
    }
}
