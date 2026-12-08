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
sealed class NotificationsApplet
{
    readonly PanelWindow _panel;
    readonly Popup _popup;
    readonly AppletPopup _applet;
    readonly ToggleSwitch _dnd = new() { Name = "DoNotDisturb" };
    readonly StackPanel _list = new() { Spacing = 8, Margin = new Thickness(0, 8, 0, 0) };
    readonly Button _clear = new() { Name = "ClearAll" };
    bool _refreshing;

    public NotificationsApplet(PanelWindow panel, Control at)
    {
        _panel = panel;
        _applet = new AppletPopup { Name = "NotificationsApplet", Icon = "bell", Width = 360, Focusable = true };
        _applet.Bind(HeaderedContentControl.HeaderProperty, L.Observe(() => Strings.ShellNotifications));
        _applet.CloseRequested += (_, _) => Close();
        _applet.KeyDown += (_, e) =>
        {
            if (e.Key == Key.Escape)
            {
                Close();
                e.Handled = true;
            }
        };
        _clear.Classes.Add("ghost");
        _clear.Classes.Add("small");
        _clear.Bind(ContentControl.ContentProperty, L.Observe(() => Strings.ShellNotificationsClearAll));
        _clear.Click += (_, _) => NotificationCenter.ClearAll();
        _applet.Actions = _clear;
        _dnd.Bind(ContentControl.ContentProperty, L.Observe(() => Strings.ShellNotificationsDnd));
        _dnd.IsCheckedChanged += (_, _) =>
        {
            if (!_refreshing)
                NotificationCenter.SetDoNotDisturb(_dnd.IsChecked == true);
        };
        _applet.Content = new StackPanel { Children = { _dnd, _list } };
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
            NotificationCenter.MarkRead();
            panel.Log("notifications opened");
        };
        _popup.Closed += (_, _) =>
        {
            NotificationCenter.Changed -= OnChanged;
            panel.PopupClosed();
            ((ISetLogicalParent)_popup).SetParent(null);
            panel.Log("notifications closed");
            Closed?.Invoke(this, EventArgs.Empty);
        };
        NotificationCenter.Changed += OnChanged;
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

    void OnChanged(object? sender, EventArgs e)
    {
        // New ones are read while it is open.
        if (_popup.IsOpen)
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
