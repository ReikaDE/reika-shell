// SPDX-FileCopyrightText: 2026 ReikaDE contributors
// SPDX-License-Identifier: GPL-3.0-or-later

using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Layout;
using Reika.Shell.Panels;
using Reika.Shell.Settings;
using Reika.UI.Controls;
using L = Reika.Localization.Localization;

namespace Reika.Shell.Notifications;

/// <summary>
/// The history, opened from the bell (the design's
/// <c>NotificationsApplet</c>): Do not disturb, then every notification
/// since the history was last cleared, newest first, each with ×, and
/// Clear all in the header; "No new notifications" when there are none. A
/// row whose program still listens runs its default action when clicked.
/// </summary>
sealed class NotificationsApplet : ShellApplet
{
    readonly ToggleSwitch _dnd = new() { Name = "DoNotDisturb" };
    readonly StackPanel _list = new() { Spacing = 8, Margin = new Thickness(0, 8, 0, 0) };
    readonly Button _clear = new() { Name = "ClearAll" };
    bool _refreshing;

    public NotificationsApplet(PanelWindow panel, Control at)
        : base(panel, at, "NotificationsApplet", "bell", 360, () => Strings.ShellNotifications, "notifications")
    {
        _clear.Classes.Add("ghost");
        _clear.Classes.Add("small");
        _clear.Bind(ContentControl.ContentProperty, L.Observe(() => Strings.ShellNotificationsClearAll));
        _clear.Click += (_, _) => NotificationCenter.ClearAll();
        Applet.Actions = _clear;
        _dnd.Bind(ContentControl.ContentProperty, L.Observe(() => Strings.ShellNotificationsDnd));
        _dnd.IsCheckedChanged += (_, _) =>
        {
            if (!_refreshing)
                NotificationCenter.SetDoNotDisturb(_dnd.IsChecked == true);
        };
        Applet.Content = new StackPanel { Children = { _dnd, _list } };
        NotificationCenter.Changed += OnChanged;
        Refresh();
    }

    protected override void OnOpened() => NotificationCenter.MarkRead();

    protected override void OnClosed() => NotificationCenter.Changed -= OnChanged;

    void OnChanged(object? sender, EventArgs e)
    {
        // New ones are read while it is open.
        if (IsOpen)
            NotificationCenter.MarkRead();
        Refresh();
    }

    void Refresh()
    {
        _refreshing = true;
        _dnd.IsChecked = NotificationCenter.DoNotDisturb;
        _refreshing = false;
        var history = NotificationCenter.History;
        _clear.IsVisible = history.Count > 0;
        _list.Children.Clear();
        if (history.Count == 0)
        {
            var bell = new Icon { Glyph = "bell", Size = 22, HorizontalAlignment = HorizontalAlignment.Center };
            bell.Res(Icon.ForegroundProperty, Ui.Brush("ink-muted"));
            var empty = new TextBlock { Name = "NoNotifications", HorizontalAlignment = HorizontalAlignment.Center, Classes = { "muted" } };
            empty.Bind(TextBlock.TextProperty, L.Observe(() => Strings.ShellNotificationsEmpty));
            _list.Children.Add(new StackPanel { Spacing = 6, Margin = new Thickness(0, 24), Children = { bell, empty } });
            return;
        }
        foreach (var n in history)
        {
            var row = new NotificationCard(n, history: true);
            var id = n.Id;
            row.Dismissed += (_, _) => NotificationCenter.Dismiss(id);
            if (NotificationCenter.IsOpen(id))
                row.Activated += (_, _) =>
                {
                    NotificationCenter.Invoke(id, "default");
                    Close();
                };
            _list.Children.Add(row);
        }
    }
}
