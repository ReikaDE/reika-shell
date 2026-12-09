// SPDX-FileCopyrightText: 2026 ReikaDE contributors
// SPDX-License-Identifier: GPL-3.0-or-later

using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Reika.Shell.Panels;
using Reika.Shell.Tray;
using L = Reika.Localization.Localization;

namespace Reika.Shell.Notifications;

/// <summary>
/// Reika's own tray item for notifications, after other programs' items:
/// the bell (the moon during Do not disturb), an amber dot for unread
/// ones, the count in its tooltip. Click opens the history; middle click
/// turns Do not disturb on or off.
/// </summary>
sealed class BellButton : AppletButton
{
    public BellButton(PanelWindow panel) : base(panel, "Bell", "bell")
    {
        AddHandler(PointerReleasedEvent, (_, e) =>
        {
            if (e.InitialPressMouseButton == MouseButton.Middle)
                NotificationCenter.SetDoNotDisturb(!NotificationCenter.DoNotDisturb);
        }, RoutingStrategies.Bubble, handledEventsToo: true);
        NotificationCenter.Changed += OnChanged;
        L.LanguageChanged += OnChanged;
        Refresh();
    }

    protected override ShellApplet CreateApplet() => new NotificationsApplet(Panel, this);

    protected override void Detach()
    {
        NotificationCenter.Changed -= OnChanged;
        L.LanguageChanged -= OnChanged;
    }

    protected override void OnAppletOpening() => NotificationCenter.SetHistoryOpen(true);

    protected override void OnAppletClosed() => NotificationCenter.SetHistoryOpen(false);

    void OnChanged(object? sender, EventArgs e) => Refresh();

    void Refresh()
    {
        Glyph.Glyph = NotificationCenter.DoNotDisturb ? "moon" : "bell";
        Dot.IsVisible = NotificationCenter.Unread > 0;
        Describe(NotificationCenter.DoNotDisturb
            ? $"{Strings.ShellNotificationsCount(NotificationCenter.History.Count)}\n{Strings.ShellNotificationsDnd}"
            : Strings.ShellNotificationsCount(NotificationCenter.History.Count));
    }
}
