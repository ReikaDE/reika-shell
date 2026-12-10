// SPDX-FileCopyrightText: 2026 ReikaDE contributors
// SPDX-License-Identifier: GPL-3.0-or-later

using Tmds.DBus.Protocol;

namespace Reika.Shell.Power;

/// <summary>What the power prompt says about the logins.</summary>
/// <param name="Since">When this login started; null when logind does not say.</param>
/// <param name="Others">Other users signed in (their login names), sorted.</param>
sealed record LoginFacts(DateTimeOffset? Since, IReadOnlyList<string> Others)
{
    public static LoginFacts None { get; } = new(null, []);
}

/// <summary>
/// logind, for the power prompt: this user's display session (the shell
/// and the lock run in the user's manager, outside it), when it started,
/// who else is signed in, and the session's lock and sleep. One connection
/// to the system bus, made on first use; <c>--power-bus</c> picks another
/// bus (tests).
/// </summary>
sealed class Logins(string? address) : IDisposable
{
    const string Logind = "org.freedesktop.login1";
    const string ManagerPath = "/org/freedesktop/login1";
    const string Manager = "org.freedesktop.login1.Manager";
    const string Properties = "org.freedesktop.DBus.Properties";

    readonly string _address = address ?? DBusAddress.System ?? "unix:path=/run/dbus/system_bus_socket";
    DBusConnection? _connection;

    async Task<DBusConnection> ConnectionAsync()
    {
        if (_connection is { } connection)
            return connection;
        connection = new DBusConnection(_address);
        try
        {
            await connection.ConnectAsync();
        }
        catch
        {
            connection.Dispose();
            throw;
        }
        _connection = connection;
        return connection;
    }

    /// <summary>The user's display session: its id and object path.</summary>
    async Task<(string Id, string Path)> DisplayAsync(DBusConnection connection)
    {
        var display = await GetAsync(connection, "/org/freedesktop/login1/user/self", "org.freedesktop.login1.User", "Display");
        var id = display.GetItem(0).GetString();
        if (id.Length == 0)
            throw new InvalidOperationException("logind: the user has no display session");
        return (id, display.GetItem(1).GetObjectPathAsString());
    }

    static async Task<VariantValue> GetAsync(DBusConnection connection, string path, string iface, string name)
    {
        MessageBuffer message;
        using (var writer = connection.GetMessageWriter())
        {
            writer.WriteMethodCallHeader(Logind, path, Properties, "Get", "ss");
            writer.WriteString(iface);
            writer.WriteString(name);
            message = writer.CreateMessage();
        }
        return await connection.CallMethodAsync(message, static (Message m, object? _) => m.GetBodyReader().ReadVariantValue(), null);
    }

    /// <summary>The id of the user's display session (this login's).</summary>
    public async Task<string> DisplaySessionIdAsync() => (await DisplayAsync(await ConnectionAsync())).Id;

    /// <summary>When this login started, and who else is signed in.</summary>
    public async Task<LoginFacts> ReadAsync()
    {
        var connection = await ConnectionAsync();
        var (_, path) = await DisplayAsync(connection);
        var stamp = (await GetAsync(connection, path, "org.freedesktop.login1.Session", "Timestamp")).GetUInt64();
        DateTimeOffset? since = stamp == 0 ? null : DateTimeOffset.FromUnixTimeMilliseconds((long)(stamp / 1000));

        MessageBuffer message;
        using (var writer = connection.GetMessageWriter())
        {
            writer.WriteMethodCallHeader(Logind, ManagerPath, Manager, "ListSessions");
            message = writer.CreateMessage();
        }
        var sessions = await connection.CallMethodAsync(message, static (Message m, object? _) =>
        {
            var reader = m.GetBodyReader();
            var list = new List<(uint Uid, string User, string Path)>();
            var end = reader.ReadArrayStart(DBusType.Struct);
            while (reader.HasNext(end))
            {
                reader.AlignStruct();
                reader.ReadString();
                var uid = reader.ReadUInt32();
                var user = reader.ReadString();
                reader.ReadString();
                list.Add((uid, user, reader.ReadObjectPathAsString()));
            }
            return list;
        }, null);

        var uidSelf = (await GetAsync(connection, "/org/freedesktop/login1/user/self", "org.freedesktop.login1.User", "UID")).GetUInt32();
        var others = new SortedSet<string>(StringComparer.Ordinal);
        foreach (var session in sessions.Where(s => s.Uid != uidSelf))
        {
            try
            {
                // People's logins, not a greeter's or a service's; not one that is ending.
                var kind = (await GetAsync(connection, session.Path, "org.freedesktop.login1.Session", "Class")).GetString();
                var state = (await GetAsync(connection, session.Path, "org.freedesktop.login1.Session", "State")).GetString();
                if (kind == "user" && state != "closing")
                    others.Add(session.User);
            }
            catch (DBusErrorReplyException)
            {
                // Gone meanwhile.
            }
        }
        return new LoginFacts(since, [.. others]);
    }

    /// <summary>
    /// Takes logind's <c>handle-power-key</c> block inhibitor: logind leaves
    /// the key to the holder until the handle is closed (or the holder ends).
    /// </summary>
    public async Task<Microsoft.Win32.SafeHandles.SafeFileHandle> InhibitPowerKeyAsync(string why)
    {
        var connection = await ConnectionAsync();
        MessageBuffer message;
        using (var writer = connection.GetMessageWriter())
        {
            writer.WriteMethodCallHeader(Logind, ManagerPath, Manager, "Inhibit", "ssss");
            writer.WriteString("handle-power-key");
            writer.WriteString("Reika");
            writer.WriteString(why);
            writer.WriteString("block");
            message = writer.CreateMessage();
        }
        return await connection.CallMethodAsync(message,
            static (Message m, object? _) => m.GetBodyReader().ReadHandle<Microsoft.Win32.SafeHandles.SafeFileHandle>()
                ?? throw new InvalidOperationException("logind gave no handle"), null);
    }

    /// <summary>Locks this login, as <c>loginctl lock-session</c> does: the session's lock program locks.</summary>
    public async Task LockAsync()
    {
        var connection = await ConnectionAsync();
        var (id, _) = await DisplayAsync(connection);
        await CallAsync(connection, "LockSession", "s", w => w.WriteString(id));
    }

    /// <summary>
    /// Sleep. logind's own checks count (block inhibitors, other users),
    /// and the session locks first (<c>reika-session idle</c> holds the delay).
    /// </summary>
    public async Task SuspendAsync() => await CallAsync(await ConnectionAsync(), "Suspend", "b", w => w.WriteBool(true));

    static async Task CallAsync(DBusConnection connection, string member, string signature, Action<MessageWriter> write)
    {
        MessageBuffer message;
        using (var writer = connection.GetMessageWriter())
        {
            writer.WriteMethodCallHeader(Logind, ManagerPath, Manager, member, signature, MessageFlags.AllowInteractiveAuthorization);
            write(writer);
            message = writer.CreateMessage();
        }
        await connection.CallMethodAsync(message);
    }

    public void Dispose()
    {
        _connection?.Dispose();
        _connection = null;
    }
}
