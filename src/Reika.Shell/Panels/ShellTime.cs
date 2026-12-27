// SPDX-FileCopyrightText: 2026 ReikaDE contributors
// SPDX-License-Identifier: GPL-3.0-or-later

using Avalonia.Threading;
using Reika.Services.Time;
using Tmds.DBus.Protocol;

namespace Reika.Shell.Panels;

/// <summary>
/// Follows the computer's time zone, from systemd's timedated on the system
/// bus (<c>--power-bus</c> names another): .NET reads the zone only once,
/// so the clock would stay in the old one until the next login. It also
/// says when the computer woke from sleep, from logind on the same bus:
/// timers stand still during sleep. Use on the UI thread.
/// </summary>
static class ShellTime
{
    static TimeService? s_service;
    static DBusConnection? s_logind;

    /// <summary>The time zone changed, and is in effect.</summary>
    public static event EventHandler? ZoneChanged;

    /// <summary>The computer woke from sleep: what shows the time is behind.</summary>
    public static event EventHandler? Woke;

    public static void Start(string[] args)
    {
        var service = new TimeService(Program.Option(args, "--power-bus"), SynchronizationContext.Current);
        service.Diagnostic += (_, what) => Log.Write($"time: {what}");
        var zone = "";
        service.Changed += (_, _) =>
        {
            var before = zone;
            zone = service.State.Zone;
            if (zone == before)
                return;
            // The first answer only says which one it is.
            if (before.Length > 0)
                Log.Write("time: the time zone changed");
            ZoneChanged?.Invoke(null, EventArgs.Empty);
        };
        s_service = service;
        Log.Run(service.StartAsync(), "time");
        Log.Run(WatchSleepAsync(Program.Option(args, "--power-bus")), "time");
    }

    static async Task WatchSleepAsync(string? address)
    {
        var connection = new DBusConnection(address ?? DBusAddress.System ?? "unix:path=/run/dbus/system_bus_socket");
        s_logind = connection;
        try
        {
            await connection.ConnectAsync();
            await connection.AddMatchAsync(
                new MatchRule
                {
                    Type = MessageType.Signal,
                    Sender = "org.freedesktop.login1",
                    Path = "/org/freedesktop/login1",
                    Interface = "org.freedesktop.login1.Manager",
                    Member = "PrepareForSleep",
                },
                static (Message m, object? _) => m.GetBodyReader().ReadBool(),
                n =>
                {
                    // True before sleep, false after it.
                    if (n.HasValue && !n.Value)
                        Dispatcher.UIThread.Post(() =>
                        {
                            Log.Write("time: woke from sleep");
                            Woke?.Invoke(null, EventArgs.Empty);
                        });
                },
                emitOnCapturedContext: false, ObserverFlags.None, null);
            Log.Write("time: watching for sleep");
        }
        catch (Exception e)
        {
            Log.Write($"time: cannot watch for sleep: {e.Message}");
        }
    }

    public static void Stop()
    {
        if (s_service is { } service)
            _ = service.DisposeAsync();
        s_service = null;
        s_logind?.Dispose();
        s_logind = null;
    }
}
