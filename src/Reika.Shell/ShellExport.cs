// SPDX-FileCopyrightText: 2026 ReikaDE contributors
// SPDX-License-Identifier: GPL-3.0-or-later

using Avalonia.Threading;
using Reika.Shell.Power;
using Tmds.DBus.Protocol;

namespace Reika.Shell;

/// <summary>
/// The shell on the session bus, <c>org.reika.Shell</c> at
/// <c>/org/reika/Shell</c>; Reika's own interfaces, not standards:
/// <list type="bullet">
/// <item><c>org.reika.Shell.Notifications</c>: how many notifications are
/// unread, for the lock screen, which shows the count and never what they
/// say: <c>GetUnread() → u</c> and the signal <c>UnreadChanged(u)</c>.</item>
/// <item><c>org.reika.Shell.Power</c>: <c>PowerKey()</c> opens the power
/// prompt (<c>reika-shell --power-key</c>, which the compositor runs for
/// the power key).</item>
/// </list>
/// </summary>
sealed class ShellExport : IPathMethodHandler, IDisposable
{
    public const string Name = "org.reika.Shell";
    public const string ObjectPath = "/org/reika/Shell";
    public const string Interface = "org.reika.Shell.Notifications";
    public const string PowerInterface = "org.reika.Shell.Power";

    const string Introspection = """
        <!DOCTYPE node PUBLIC "-//freedesktop//DTD D-BUS Object Introspection 1.0//EN"
         "http://www.freedesktop.org/standards/dbus/1.0/introspect.dtd">
        <node>
          <interface name="org.reika.Shell.Notifications">
            <method name="GetUnread"><arg type="u" direction="out"/></method>
            <signal name="UnreadChanged"><arg type="u"/></signal>
          </interface>
          <interface name="org.reika.Shell.Power">
            <method name="PowerKey"/>
          </interface>
        </node>
        """;

    readonly DBusConnection _connection;
    // Read on the bus's thread, written on the UI thread.
    volatile int _unread;

    ShellExport(DBusConnection connection) => _connection = connection;

    public string Path => ObjectPath;

    /// <summary>Connects, serves the count, and takes the name (queued behind another shell).</summary>
    public static async Task<ShellExport?> StartAsync(string address, int unread)
    {
        var connection = new DBusConnection(address);
        try
        {
            await connection.ConnectAsync();
            var export = new ShellExport(connection) { _unread = unread };
            connection.AddMethodHandler(export);
            await connection.RequestNameAsync(Name, RequestNameOptions.None);
            return export;
        }
        catch (Exception e)
        {
            Log.Write($"bus: org.reika.Shell is not exported: {e.Message}");
            connection.Dispose();
            return null;
        }
    }

    /// <summary>The count changed: kept, and the signal sent.</summary>
    public void Set(int unread)
    {
        if (unread == _unread)
            return;
        _unread = unread;
        using var writer = _connection.GetMessageWriter();
        writer.WriteSignalHeader(null, ObjectPath, Interface, "UnreadChanged", "u");
        writer.WriteUInt32((uint)Math.Max(0, unread));
        _connection.TrySendMessage(writer.CreateMessage());
    }

    public bool HandlesChildPaths => false;

    public ValueTask HandleMethodAsync(MethodContext context)
    {
        var request = context.Request;
        if (request.InterfaceAsString == Interface && request.MemberAsString == "GetUnread")
        {
            using var writer = context.CreateReplyWriter("u");
            writer.WriteUInt32((uint)Math.Max(0, _unread));
            context.Reply(writer.CreateMessage());
        }
        else if (request.InterfaceAsString == PowerInterface && request.MemberAsString == "PowerKey")
        {
            Dispatcher.UIThread.Post(() => PowerHost.Open(PowerAction.Shutdown, null, "the power key"));
            using var writer = context.CreateReplyWriter(null);
            context.Reply(writer.CreateMessage());
        }
        else if (request.InterfaceAsString == "org.freedesktop.DBus.Introspectable" && request.MemberAsString == "Introspect")
        {
            using var writer = context.CreateReplyWriter("s");
            writer.WriteString(Introspection);
            context.Reply(writer.CreateMessage());
        }
        else
        {
            context.ReplyUnknownMethodError();
        }
        return default;
    }

    public void Dispose() => _connection.Dispose();
}
