// SPDX-FileCopyrightText: 2026 ReikaDE contributors
// SPDX-License-Identifier: GPL-3.0-or-later

using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using Reika.Services.Notifications;
using Reika.Shell.Settings;
using Reika.Shell.Surfaces;

namespace Reika.Shell.Notifications;

/// <summary>
/// The cards on screen: on the screen with the pointer when the first
/// came, in the corner where the panel ends, 8 px from both edges, the
/// newest nearest the panel; three at most. Each goes when its time runs
/// out, which waits while the pointer is over the cards; critical ones and
/// those whose program asked for no limit stay until dismissed. It takes no
/// keyboard. Once the last card goes, it says so, and is closed.
/// </summary>
sealed class NotificationStack : ShellWindow
{
    readonly StackPanel _cards = new() { Spacing = 8, Margin = new Thickness(8) };
    readonly Dictionary<uint, (NotificationCard Card, DispatcherTimer? Timer)> _shown = [];
    readonly bool _newestFirst;

    public NotificationStack()
        : base(SurfaceOptions(ShellHost.Settings.Edge))
    {
        var edge = ShellHost.Settings.Edge;
        // Nearest the panel: at the top under a top panel, else at the bottom.
        _newestFirst = edge == PanelEdge.Top;
        TransparencyLevelHint = [WindowTransparencyLevel.Transparent];
        Background = Brushes.Transparent;
        Width = NotificationCard.CardWidth + 16;
        SizeToContent = SizeToContent.Height;
        Content = _cards;
        PointerEntered += (_, _) =>
        {
            foreach (var (_, timer) in _shown.Values)
                timer?.Stop();
        };
        PointerExited += (_, _) =>
        {
            foreach (var (_, timer) in _shown.Values)
                timer?.Start();
        };
        Closed += (_, _) =>
        {
            IsOpen = false;
            foreach (var (_, timer) in _shown.Values)
                timer?.Stop();
            Log.Write("notifications: cards closed");
            // Closed by the compositor (its screen went): the rest expire.
            foreach (var id in _shown.Keys.ToList())
                NotificationCenter.Expire(id);
            _shown.Clear();
        };
        Opened += (_, _) => Log.Write($"notifications: cards opened, scale {RenderScaling}");
        IsOpen = true;
        Show();
    }

    /// <summary>
    /// Closes without expiring the cards: they stay open in the history.
    /// </summary>
    public void Withdraw()
    {
        foreach (var (_, timer) in _shown.Values)
            timer?.Stop();
        _shown.Clear();
        Close();
    }

    /// <summary>Until it closes.</summary>
    public bool IsOpen { get; private set; }

    /// <summary>The last card went.</summary>
    public event EventHandler? Emptied;

    /// <summary>What is shown, oldest first.</summary>
    public IReadOnlyList<Notification> Shown =>
        [.. _shown.Values.Select(s => s.Card.Notification).OrderBy(n => n.Received).ThenBy(n => n.Id)];

    public bool Has(uint id) => _shown.ContainsKey(id);

    /// <summary>Shows a notification, or puts it in place of the one with its number.</summary>
    public void Show(Notification notification)
    {
        Remove(notification.Id, silently: true);
        var card = new NotificationCard(notification, history: false);
        card.Dismissed += (_, _) => NotificationCenter.Dismiss(notification.Id);
        card.Activated += (_, _) => NotificationCenter.Invoke(notification.Id, "default");
        var time = TimeOf(notification);
        DispatcherTimer? timer = null;
        if (time is { } t)
        {
            timer = new DispatcherTimer { Interval = t };
            timer.Tick += (_, _) =>
            {
                Log.Write($"notifications: {notification.Id} expired");
                Remove(notification.Id);
                NotificationCenter.Expire(notification.Id);
            };
            if (!IsPointerOver)
                timer.Start();
        }
        _shown[notification.Id] = (card, timer);
        if (_newestFirst)
            _cards.Children.Insert(0, card);
        else
            _cards.Children.Add(card);
        // Too many: the oldest that may go, goes; critical ones stay longest.
        while (_shown.Count > NotificationCenter.MaxCards)
        {
            var oldest = _shown.Values.Select(s => s.Card.Notification)
                .OrderBy(n => n.Urgency == NotificationUrgency.Critical)
                .ThenBy(n => n.Received).ThenBy(n => n.Id)
                .First();
            Log.Write($"notifications: {oldest.Id} made room");
            Remove(oldest.Id);
            NotificationCenter.Expire(oldest.Id);
        }
        Log.Write($"notifications: showing {string.Join(", ", Shown.Select(n => n.Id))}");
    }

    /// <summary>How long it stays: its program's limit, the default, or until dismissed.</summary>
    internal static TimeSpan? TimeOf(Notification n) =>
        n.Urgency == NotificationUrgency.Critical ? null
            : n.ExpireTimeout is { } t ? t == TimeSpan.Zero ? null : t
            : NotificationCenter.DefaultTime;

    /// <summary>Takes a card off the screen; its program is not told here.</summary>
    public void Remove(uint id) => Remove(id, silently: false);

    void Remove(uint id, bool silently)
    {
        if (!_shown.Remove(id, out var shown))
            return;
        shown.Timer?.Stop();
        _cards.Children.Remove(shown.Card);
        if (!silently && _shown.Count == 0)
            Emptied?.Invoke(this, EventArgs.Empty);
    }

    static ShellSurfaceOptions SurfaceOptions(PanelEdge edge) => new()
    {
        Layer = ShellLayer.Overlay,
        // The panel's far end: right on a horizontal panel, the bottom on a vertical one.
        Edges = edge switch
        {
            PanelEdge.Top => ShellEdges.Top | ShellEdges.Right,
            PanelEdge.Left => ShellEdges.Bottom | ShellEdges.Left,
            _ => ShellEdges.Bottom | ShellEdges.Right,
        },
        Width = NotificationCard.CardWidth + 16,
        Height = 100,
        Keyboard = ShellKeyboard.None,
        Namespace = "reika-notifications",
        // The compositor puts it on the screen with the pointer.
        Output = null,
    };
}
