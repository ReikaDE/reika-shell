// SPDX-FileCopyrightText: 2026 ReikaDE contributors
// SPDX-License-Identifier: GPL-3.0-or-later

using Reika.Services.Time;

namespace Reika.Shell.Panels;

/// <summary>
/// Follows the computer's time zone, from systemd's timedated on the system
/// bus (<c>--power-bus</c> names another): .NET reads the zone only once,
/// so the clock would stay in the old one until the next login. Use on the
/// UI thread.
/// </summary>
static class ShellTime
{
    static TimeService? s_service;

    /// <summary>The time zone changed, and is in effect.</summary>
    public static event EventHandler? ZoneChanged;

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
    }

    public static void Stop()
    {
        if (s_service is { } service)
            _ = service.DisposeAsync();
        s_service = null;
    }
}
