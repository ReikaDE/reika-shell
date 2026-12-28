// SPDX-FileCopyrightText: 2026 ReikaDE contributors
// SPDX-License-Identifier: GPL-3.0-or-later

using Avalonia.Threading;
using Reika.Services.Notifications;
using Reika.Shell.Surfaces;

namespace Reika.Shell.Notifications;

/// <summary>
/// The notifications: the server on the session bus (or
/// <c>--notifications-bus ADDRESS</c>; none with <c>--no-notifications</c>),
/// the cards on screen, and the history since it was last cleared, newest
/// first. Do not disturb keeps every card but critical ones off the
/// screen; they still go into the history. While no monitor is connected,
/// the newest wait for one. Use on the UI thread.
/// </summary>
static class NotificationCenter
{
    /// <summary>How long a card stays when its program does not say.</summary>
    public static readonly TimeSpan DefaultTime = TimeSpan.FromSeconds(5);

    /// <summary>The most cards on screen at once.</summary>
    public const int MaxCards = 3;

    /// <summary>The most kept in the history.</summary>
    public const int MaxHistory = 100;

    static NotificationServer? _server;
    static readonly List<Notification> s_history = [];
    static NotificationStack? _stack;
    static bool s_switching;
    static bool s_overview;

    /// <summary>Came while there was no screen, oldest first; <see cref="MaxCards"/> at most.</summary>
    static readonly List<Notification> s_waiting = [];

    /// <summary>The history, newest first.</summary>
    public static IReadOnlyList<Notification> History => s_history;

    /// <summary>The IDs of those in the history that came since it was last opened.</summary>
    static readonly HashSet<uint> s_unread = [];

    /// <summary>How many in the history came since it was last opened.</summary>
    public static int Unread => s_unread.Count;

    /// <summary>Whether only critical notifications show.</summary>
    public static bool DoNotDisturb { get; private set; }

    /// <summary>
    /// The history is open: cards stay off the screen, since the list shows
    /// them already.
    /// </summary>
    public static bool HistoryOpen { get; private set; }

    /// <summary>The history, the unread count, or Do not disturb changed.</summary>
    public static event EventHandler? Changed;

    /// <summary>For tests: what is on screen, oldest first.</summary>
    internal static IReadOnlyList<Notification> OnScreen => _stack?.Shown ?? [];

    public static void Start(string[] args)
    {
        if (args.Contains("--no-notifications"))
            return;
        var address = Program.Option(args, "--notifications-bus") ?? Services.Tray.TrayHost.SessionBusAddress;
        if (address is null)
        {
            Log.Write("notifications: no bus");
            return;
        }
        var server = new NotificationServer(address, SynchronizationContext.Current, version: typeof(NotificationCenter).Assembly.GetName().Version?.ToString(3) ?? "1");
        server.Diagnostic += (_, what) => Log.Write($"notifications: {what}");
        server.Notified += (_, e) => Add(e.Notification, e.Replaces);
        server.Withdrawn += (_, id) => Remove(id, "withdrawn");
        server.OwnInvoked += (id, key) => OwnInvoked?.Invoke(id, key);
        _server = server;
        ShellOutputs.Changed += (_, _) => ShowWaiting();
        Log.Run(Started(server, address), "notifications");
    }

    /// <summary>The user chose a button of one of the shell's own: its ID and the button's key.</summary>
    public static event Action<uint, string>? OwnInvoked;

    /// <summary>Shows one of the shell's own.</summary>
    /// <returns>Its ID; 0 without a server.</returns>
    public static uint Show(Notification notification) => _server?.Show(notification) ?? 0;

    /// <summary>Takes one of the shell's own away, also from the history.</summary>
    public static void Withdraw(uint id) => _server?.Withdraw(id);

    static ShellExport? _export;

    static async Task Started(NotificationServer server, string address)
    {
        if (!await server.StartAsync())
            Log.Write("notifications: not started");
        // The lock screen's count.
        _export = await ShellExport.StartAsync(address, Unread);
        if (_export is not null)
        {
            Changed += (_, _) => _export?.Set(Unread);
            Log.Write("notifications: the count is exported");
        }
    }

    static void Add(Notification notification, bool replaces)
    {
        Log.Write($"notifications: {(replaces ? "replaced" : "new")} {notification.Id} from {Describe(notification)}"
            + $", {notification.Urgency.ToString().ToLowerInvariant()}{(notification.Transient ? ", transient" : "")}");
        var index = s_history.FindIndex(n => n.Id == notification.Id);
        if (index >= 0)
            s_history.RemoveAt(index);
        if (!notification.Transient)
        {
            s_history.Insert(0, notification);
            while (s_history.Count > MaxHistory)
            {
                s_unread.Remove(s_history[^1].Id);
                s_history.RemoveAt(s_history.Count - 1);
            }
            // A replacement (a progress, a volume) is no new message.
            if (!replaces)
                s_unread.Add(notification.Id);
        }
        else
            s_unread.Remove(notification.Id);
        var critical = notification.Urgency == NotificationUrgency.Critical;
        if (DoNotDisturb && !critical)
        {
            // Off the screen at once, so its program hears it went.
            _stack?.Remove(notification.Id);
            Expire(notification.Id);
        }
        else if (ShellOutputs.Current.Count == 0 || Covered)
            Wait(notification);
        else if (!HistoryOpen)
            Stack().Show(notification);
        Changed?.Invoke(null, EventArgs.Empty);
    }

    /// <summary>Keeps it for the next screen, or for when the window switcher or the overview is over, with no time running; the oldest that may go makes room.</summary>
    static void Wait(Notification notification)
    {
        s_waiting.RemoveAll(n => n.Id == notification.Id);
        s_waiting.Add(notification);
        Log.Write($"notifications: {notification.Id} waits for {(s_switching ? "the window switcher" : s_overview ? "the overview" : "a screen")}");
        if (s_waiting.Count > MaxCards)
        {
            var oldest = s_waiting.Find(n => n.Urgency != NotificationUrgency.Critical) ?? s_waiting[0];
            s_waiting.Remove(oldest);
            Expire(oldest.Id);
        }
    }

    static void ShowWaiting()
    {
        if (s_waiting.Count == 0 || Covered || ShellOutputs.Current.Count == 0)
            return;
        var waiting = s_waiting.ToList();
        s_waiting.Clear();
        foreach (var n in waiting)
            Stack().Show(n);
    }

    static NotificationStack Stack()
    {
        if (_stack is { IsOpen: true } open)
            return open;
        var stack = new NotificationStack();
        stack.Emptied += (_, _) =>
        {
            if (_stack == stack)
                _stack = null;
            stack.Close();
        };
        _stack = stack;
        return stack;
    }

    /// <summary>Its program closed it: from the screen and the history.</summary>
    static void Remove(uint id, string why)
    {
        _stack?.Remove(id);
        s_waiting.RemoveAll(n => n.Id == id);
        s_unread.Remove(id);
        if (s_history.RemoveAll(n => n.Id == id) > 0)
            Changed?.Invoke(null, EventArgs.Empty);
        Log.Write($"notifications: {why} {id}");
    }

    /// <summary>A card's time ran out, or it left the screen for newer ones: it stays in the history.</summary>
    public static void Expire(uint id) => _server?.Close(id, NotificationCloseReason.Expired);

    /// <summary>The user dismissed it: from the screen and the history.</summary>
    public static void Dismiss(uint id)
    {
        _server?.Close(id, NotificationCloseReason.Dismissed);
        Remove(id, "dismissed");
    }

    /// <summary>Clears the history.</summary>
    public static void ClearAll()
    {
        foreach (var n in s_history.ToList())
            _server?.Close(n.Id, NotificationCloseReason.Dismissed);
        s_history.Clear();
        s_waiting.Clear();
        s_unread.Clear();
        Log.Write("notifications: cleared");
        Changed?.Invoke(null, EventArgs.Empty);
    }

    /// <summary>
    /// A button, or the card itself (<c>default</c>): its program hears
    /// it, and the card goes unless it is resident.
    /// </summary>
    public static void Invoke(uint id, string key)
    {
        if (_server is not { } server)
            return;
        Log.Write($"notifications: {key} on {id}");
        if (!server.Invoke(id, key))
        {
            _stack?.Remove(id);
            // An action is no dismissal: it stays in the history.
        }
    }

    /// <summary>Whether its program still listens for its buttons.</summary>
    public static bool IsOpen(uint id) => _server?.Open.Contains(id) == true;

    /// <summary>The history was looked at.</summary>
    public static void MarkRead()
    {
        if (Unread == 0)
            return;
        s_unread.Clear();
        Changed?.Invoke(null, EventArgs.Empty);
    }

    /// <summary>
    /// Takes the cards off the screen while the history is open. They stay
    /// open, so their actions still work from the list.
    /// </summary>
    public static void SetHistoryOpen(bool open)
    {
        HistoryOpen = open;
        if (open && _stack is { } stack)
        {
            _stack = null;
            stack.Withdraw();
        }
    }

    /// <summary>
    /// Takes the cards off the screen while the window switcher is open.
    /// They come back after it, with their time starting again.
    /// </summary>
    public static void SetSwitching(bool on)
    {
        if (on == s_switching)
            return;
        s_switching = on;
        OnCovered();
    }

    /// <summary>The same while the overview is open.</summary>
    public static void SetOverview(bool on)
    {
        if (on == s_overview)
            return;
        s_overview = on;
        OnCovered();
    }

    /// <summary>Something that covers the windows is open: the cards wait.</summary>
    static bool Covered => s_switching || s_overview;

    static void OnCovered()
    {
        if (!Covered)
        {
            ShowWaiting();
        }
        else if (_stack is { } stack)
        {
            _stack = null;
            s_waiting.AddRange(stack.Shown);
            stack.Withdraw();
        }
    }

    public static void SetDoNotDisturb(bool on)
    {
        if (on == DoNotDisturb)
            return;
        DoNotDisturb = on;
        Log.Write($"notifications: do not disturb {(on ? "on" : "off")}");
        if (on)
        {
            foreach (var n in s_waiting.Where(n => n.Urgency != NotificationUrgency.Critical).ToList())
            {
                s_waiting.Remove(n);
                Expire(n.Id);
            }
        }
        if (on && _stack is { } stack)
        {
            foreach (var n in stack.Shown.Where(n => n.Urgency != NotificationUrgency.Critical).ToList())
            {
                stack.Remove(n.Id);
                Expire(n.Id);
            }
        }
        Osd.OsdHost.ShowText(on ? "moon" : "bell", on ? Strings.ShellOsdDndOn : Strings.ShellOsdDndOff);
        Changed?.Invoke(null, EventArgs.Empty);
    }

    static string Describe(Notification n) =>
        n.AppName.Length > 0 ? n.AppName : n.DesktopEntry.Length > 0 ? n.DesktopEntry : n.Sender;

    /// <summary>Ends the server: notifications go to whoever takes the name next.</summary>
    public static void Stop()
    {
        _export?.Dispose();
        _export = null;
        if (_server is { } server)
        {
            _server = null;
            _ = server.DisposeAsync();
        }
        Dispatcher.UIThread.VerifyAccess();
    }
}
