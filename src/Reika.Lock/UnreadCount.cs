// SPDX-FileCopyrightText: 2026 ReikaDE contributors
// SPDX-License-Identifier: GPL-3.0-or-later

using Avalonia.Threading;
using Tmds.DBus.Protocol;

namespace Reika.Lock;

/// <summary>
/// How many notifications the shell has unread, from its
/// <c>org.reika.Shell.Notifications</c> (<c>GetUnread</c> and
/// <c>UnreadChanged</c>): only the count, never what they say. Null while
/// the shell is not on the bus. Events come on the UI thread.
/// </summary>
sealed class UnreadCount : IDisposable
{
    public const string Name = "org.reika.Shell";
    public const string Path = "/org/reika/Shell";
    public const string Interface = "org.reika.Shell.Notifications";

    readonly List<IDisposable> _subscriptions = [];
    DBusConnection? _connection;

    /// <summary>The count; null without the shell.</summary>
    public int? Count { get; private set; }

    public event EventHandler? Changed;

    public async Task StartAsync(DBusConnection connection)
    {
        try
        {
            _subscriptions.Add(await connection.AddMatchAsync(
                new MatchRule { Type = MessageType.Signal, Sender = Name, Path = Path, Interface = Interface, Member = "UnreadChanged" },
                static (Message m, object? _) => m.GetBodyReader().ReadUInt32(),
                n =>
                {
                    if (n.HasValue)
                        Dispatcher.UIThread.Post(() => Set((int)Math.Min(n.Value, int.MaxValue)));
                },
                emitOnCapturedContext: false, ObserverFlags.None, null));
            _subscriptions.Add(await connection.AddMatchAsync(
                new MatchRule
                {
                    Type = MessageType.Signal,
                    Sender = "org.freedesktop.DBus",
                    Interface = "org.freedesktop.DBus",
                    Member = "NameOwnerChanged",
                    Arg0 = Name,
                },
                static (Message m, object? _) => true,
                _ => Dispatcher.UIThread.Post(() => Log.Run(ReadAsync(), "notifications")),
                emitOnCapturedContext: false, ObserverFlags.None, null));
        }
        catch (Exception e)
        {
            Log.Write($"notifications: cannot watch the shell: {e.Message}");
            return;
        }
        _connection = connection;
        await ReadAsync();
    }

    async Task ReadAsync()
    {
        if (_connection is not { } connection)
            return;
        MessageBuffer message;
        using (var writer = connection.GetMessageWriter())
        {
            writer.WriteMethodCallHeader(Name, Path, Interface, "GetUnread");
            message = writer.CreateMessage();
        }
        try
        {
            var count = await connection.CallMethodAsync(message, static (Message m, object? _) => m.GetBodyReader().ReadUInt32(), null);
            Set((int)Math.Min(count, int.MaxValue));
        }
        catch (DBusErrorReplyException)
        {
            // The shell is not running (or is older).
            Set(null);
        }
    }

    void Set(int? count)
    {
        if (count == Count)
            return;
        Count = count;
        Log.Write(count is { } c ? $"notifications: {c} unread" : "notifications: no shell");
        Changed?.Invoke(this, EventArgs.Empty);
    }

    public void Dispose()
    {
        foreach (var s in _subscriptions)
            s.Dispose();
        _subscriptions.Clear();
        _connection = null;
    }
}
