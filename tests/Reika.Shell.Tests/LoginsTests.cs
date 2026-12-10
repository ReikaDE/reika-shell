// SPDX-FileCopyrightText: 2026 ReikaDE contributors
// SPDX-License-Identifier: GPL-3.0-or-later

using System.Net.Sockets;
using Reika.Services.Tests;
using Reika.Shell.Power;
using Tmds.DBus.Protocol;

namespace Reika.Shell.Tests;

/// <summary>
/// The shell's logind connection on a private bus with a logind stand-in,
/// never the machine's: Lock's message is one the bus takes (a malformed
/// one made the bus close the connection), and when the bus closes the
/// connection anyway, the next call connects again.
/// </summary>
public sealed class LoginsTests
{
    [Fact]
    public async Task LockWorksAfterTheBusClosedTheConnection()
    {
        Assert.SkipWhen(PrivateBus.Daemon is null, "No dbus-daemon.");
        Assert.SkipWhen(!CoreLimitAllowsOne(), "The core dump limit cannot be 1 here (a package build), so the bus could crash into the machine's crash log.");
        var token = TestContext.Current.CancellationToken;

        await using var bus = await PrivateBus.StartAsync();
        using var service = new DBusConnection(bus.Address);
        await service.ConnectAsync();
        var logind = new LogindStandIn();
        service.AddMethodHandler(logind);
        await service.RequestNameAsync("org.freedesktop.login1");

        using var relay = new Relay(bus.Address);
        using var logins = new Logins(relay.Address);

        await logins.LockAsync();
        Assert.Equal(["2"], logind.Locked);

        // The connection closed from the bus's side.
        relay.Cut();
        await Task.Delay(300, token);

        await logins.LockAsync();
        Assert.Equal(["2", "2"], logind.Locked);
        Assert.Equal(2, relay.Connections);
    }

    /// <summary>
    /// Whether the hard limit for core dumps allows the 1 byte the private
    /// bus runs with (<c>prlimit --core=1:1</c>, which keeps a crash out of
    /// the machine's crash handler; 0 does not). In a package build's
    /// chroot it is 0, and cannot be raised.
    /// </summary>
    static bool CoreLimitAllowsOne()
    {
        foreach (var line in File.ReadLines("/proc/self/limits"))
        {
            if (!line.StartsWith("Max core file size", StringComparison.Ordinal))
                continue;
            var words = line["Max core file size".Length..].Split(' ', StringSplitOptions.RemoveEmptyEntries);
            return words.Length >= 2 && (words[1] == "unlimited" || (long.TryParse(words[1], out var hard) && hard >= 1));
        }
        return false;
    }

    /// <summary>logind's part the lock uses: the user's display session, and LockSession.</summary>
    sealed class LogindStandIn : IPathMethodHandler
    {
        readonly List<string> _locked = [];

        public string[] Locked
        {
            get
            {
                lock (_locked)
                    return [.. _locked];
            }
        }

        public string Path => "/org/freedesktop/login1";

        public bool HandlesChildPaths => true;

        public ValueTask HandleMethodAsync(MethodContext context)
        {
            var request = context.Request;
            if (request.PathAsString == "/org/freedesktop/login1/user/self"
                && request.InterfaceAsString == "org.freedesktop.DBus.Properties" && request.MemberAsString == "Get")
            {
                using var writer = context.CreateReplyWriter("v");
                writer.WriteSignature("(so)");
                writer.WriteStructureStart();
                writer.WriteString("2");
                writer.WriteObjectPath("/org/freedesktop/login1/session/_32");
                context.Reply(writer.CreateMessage());
                return default;
            }
            if (request.PathAsString == "/org/freedesktop/login1"
                && request.InterfaceAsString == "org.freedesktop.login1.Manager" && request.MemberAsString == "LockSession")
            {
                var id = request.GetBodyReader().ReadString();
                lock (_locked)
                    _locked.Add(id);
                using var writer = context.CreateReplyWriter(null);
                context.Reply(writer.CreateMessage());
                return default;
            }
            context.ReplyUnknownMethodError();
            return default;
        }
    }

    /// <summary>A socket that passes each connection on to the bus, and can cut them all.</summary>
    sealed class Relay : IDisposable
    {
        readonly string _folder = Directory.CreateTempSubdirectory("reika-logins-relay-").FullName;
        readonly Socket _listener = new(AddressFamily.Unix, SocketType.Stream, ProtocolType.Unspecified);
        readonly string _bus;
        readonly List<Socket> _open = [];
        int _connections;

        public Relay(string busAddress)
        {
            _bus = busAddress["unix:path=".Length..].Split(',')[0];
            var path = System.IO.Path.Combine(_folder, "bus");
            _listener.Bind(new UnixDomainSocketEndPoint(path));
            _listener.Listen();
            Address = $"unix:path={path}";
            _ = AcceptAsync();
        }

        public string Address { get; }

        public int Connections => Volatile.Read(ref _connections);

        async Task AcceptAsync()
        {
            while (true)
            {
                Socket client;
                try
                {
                    client = await _listener.AcceptAsync();
                }
                catch (Exception e) when (e is SocketException or ObjectDisposedException)
                {
                    return;
                }
                var server = new Socket(AddressFamily.Unix, SocketType.Stream, ProtocolType.Unspecified);
                await server.ConnectAsync(new UnixDomainSocketEndPoint(_bus));
                Interlocked.Increment(ref _connections);
                lock (_open)
                    _open.AddRange([client, server]);
                _ = PumpAsync(client, server);
                _ = PumpAsync(server, client);
            }
        }

        static async Task PumpAsync(Socket from, Socket to)
        {
            var buffer = new byte[16384];
            try
            {
                while (true)
                {
                    var read = await from.ReceiveAsync(buffer, SocketFlags.None);
                    if (read == 0)
                        break;
                    await to.SendAsync(buffer.AsMemory(0, read), SocketFlags.None);
                }
            }
            catch (Exception e) when (e is SocketException or ObjectDisposedException)
            {
            }
            to.Dispose();
            from.Dispose();
        }

        public void Cut()
        {
            lock (_open)
            {
                foreach (var socket in _open)
                    socket.Dispose();
                _open.Clear();
            }
        }

        public void Dispose()
        {
            _listener.Dispose();
            Cut();
            Directory.Delete(_folder, recursive: true);
        }
    }
}
