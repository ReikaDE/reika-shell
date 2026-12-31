// SPDX-FileCopyrightText: 2026 ReikaDE contributors
// SPDX-License-Identifier: GPL-3.0-or-later

using System.Collections.Concurrent;
using Reika.Services.Tests;
using Tmds.DBus.Protocol;

namespace Reika.Lock.Tests;

/// <summary>
/// What the lock reads from the session bus, on a private bus of the
/// test's own: now playing from a stand-in MPRIS player, and the unread
/// count from a stand-in for the shell. Never the session's bus.
/// </summary>
public sealed class BusTests
{
    /// <summary>A player that plays one track, and remembers what it was asked.</summary>
    sealed class Player(string status) : IPathMethodHandler
    {
        public ConcurrentQueue<string> Calls { get; } = new();

        public string Path => "/org/mpris/MediaPlayer2";

        public bool HandlesChildPaths => false;

        public ValueTask HandleMethodAsync(MethodContext context)
        {
            var request = context.Request;
            if (request.InterfaceAsString == "org.freedesktop.DBus.Properties" && request.MemberAsString == "GetAll")
            {
                using var writer = context.CreateReplyWriter("a{sv}");
                writer.WriteDictionary(new Dictionary<string, VariantValue>
                {
                    ["PlaybackStatus"] = VariantValue.String(status),
                    ["Metadata"] = new Dict<string, VariantValue>
                    {
                        ["xesam:title"] = VariantValue.String("Night Drive 1984"),
                        ["xesam:artist"] = new Array<string> { "Tracks" }.AsVariantValue(),
                    }.AsVariantValue(),
                    ["CanGoNext"] = VariantValue.Bool(true),
                    ["CanGoPrevious"] = VariantValue.Bool(false),
                    ["CanPlay"] = VariantValue.Bool(true),
                    ["CanPause"] = VariantValue.Bool(true),
                });
                context.Reply(writer.CreateMessage());
            }
            else if (request.InterfaceAsString == "org.mpris.MediaPlayer2.Player")
            {
                Calls.Enqueue(request.MemberAsString ?? "");
                using var writer = context.CreateReplyWriter(null);
                context.Reply(writer.CreateMessage());
            }
            else
            {
                context.ReplyUnknownMethodError();
            }
            return default;
        }
    }

    /// <summary>The shell's count, as reika-shell exports it.</summary>
    sealed class Shell : IPathMethodHandler
    {
        public uint Unread = 3;

        public string Path => "/org/reika/Shell";

        public bool HandlesChildPaths => false;

        public ValueTask HandleMethodAsync(MethodContext context)
        {
            if (context.Request.MemberAsString == "GetUnread")
            {
                using var writer = context.CreateReplyWriter("u");
                writer.WriteUInt32(Unread);
                context.Reply(writer.CreateMessage());
            }
            else
            {
                context.ReplyUnknownMethodError();
            }
            return default;
        }
    }

    [Fact]
    public async Task TheClockFollowsTheTimeZone()
    {
        Assert.SkipWhen(LockRun.SkipReason is not null, LockRun.SkipReason ?? "");
        Assert.SkipWhen(PrivateBus.Daemon is null, "No dbus-daemon.");
        await using var bus = await PrivateBus.StartAsync();
        using var connection = new DBusConnection(bus.Address);
        await connection.ConnectAsync();
        var time = new TimeStandIn(connection);
        connection.AddMethodHandler(time);
        await connection.RequestNameAsync(TimeStandIn.Name);
        var folder = Directory.CreateTempSubdirectory("reika-lock-zone-").FullName;
        try
        {
            var local = Path.Combine(folder, "localtime");
            File.CreateSymbolicLink(local, "/usr/share/zoneinfo/America/New_York");
            using var run = await LockRun.StartAsync($"wait 1500\n{LockRun.LockKeys}\nwait 120000", ["1280x720"],
                $"--power-bus '{bus.Address}'", audit: true, zoneFile: local);
            await run.WaitForLock("lock: locked (HEADLESS-1)");
            // Nepal is 45 minutes off New York's clock.
            // The hours and the minutes are texts of their own.
            static bool Has(LockRun r, DateTime time, string format) => r.LockLines.Contains(
                "text: ok HEADLESS-1: " + time.ToString(format, System.Globalization.CultureInfo.InvariantCulture));
            static bool Shown(LockRun r, int offset) => new[] { 0, -1 }.Select(m => DateTime.UtcNow.AddMinutes(offset + m))
                .Any(t => Has(r, t, "HH") && Has(r, t, "mm"));
            await run.WaitFor("a clock", r => r.LockLines.Any(l => l.StartsWith("text: ", StringComparison.Ordinal)));
            // Until timedated has answered, a change would only be the first news.
            await Task.Delay(1500, TestContext.Current.CancellationToken);
            Assert.False(Shown(run, 345));

            File.Delete(local);
            File.CreateSymbolicLink(local, "/usr/share/zoneinfo/Asia/Kathmandu");
            time.Zone = "Asia/Kathmandu";
            time.Changed();
            await run.WaitForLock("time: the time zone changed");
            await run.WaitFor("Kathmandu's time", r => Shown(r, 345));
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    [Fact]
    public async Task TheLockShowsNowPlayingAndOnlyTheCountOfNotifications()
    {
        Assert.SkipWhen(LockRun.SkipReason is not null, LockRun.SkipReason ?? "");
        Assert.SkipWhen(PrivateBus.Daemon is null, "No dbus-daemon.");
        await using var bus = await PrivateBus.StartAsync();
        using var connection = new DBusConnection(bus.Address);
        await connection.ConnectAsync();
        var player = new Player("Playing");
        var shell = new Shell();
        connection.AddMethodHandler(player);
        connection.AddMethodHandler(shell);
        await connection.RequestNameAsync("org.mpris.MediaPlayer2.test", RequestNameOptions.None);
        await connection.RequestNameAsync("org.reika.Shell", RequestNameOptions.None);

        using var run = await LockRun.StartAsync($"""
            wait 1500
            {LockRun.LockKeys}
            wait 8000
            screenshot {"{shots}"}/media.png
            wait 120000
            """, ["1280x720"], $"--session-bus '{bus.Address}'");
        await run.WaitForLock("lock: locked (HEADLESS-1)");
        await run.WaitForLock("media: playing in org.mpris.MediaPlayer2.test");
        await run.WaitForLock("notifications: 3 unread");

        // The shell's signal: the count follows.
        shell.Unread = 5;
        using (var writer = connection.GetMessageWriter())
        {
            writer.WriteSignalHeader(null, "/org/reika/Shell", "org.reika.Shell.Notifications", "UnreadChanged", "u");
            writer.WriteUInt32(5);
            connection.TrySendMessage(writer.CreateMessage());
        }
        await run.WaitForLock("notifications: 5 unread");

        await run.WaitForComp("screenshot written");

        // The player goes: nothing playing.
        await connection.ReleaseNameAsync("org.mpris.MediaPlayer2.test");
        await run.WaitForLock("media: nothing playing");
        Assert.True(File.Exists(Path.Combine(run.Folder, "media.png")));
    }

    /// <summary>
    /// The lock asks fprintd whether there is anything to wait for, and does
    /// not stay connected: fprintd runs as long as one who asked is there.
    /// </summary>
    [Fact]
    public async Task AskingForFingersLeavesNoConnection()
    {
        Assert.SkipWhen(PrivateBus.Daemon is null, "No dbus-daemon.");
        await using var bus = await PrivateBus.StartAsync();
        using var connection = new DBusConnection(bus.Address);
        await connection.ConnectAsync();
        var standIn = new FingerprintStandIn(connection) { Statuses = [] };
        connection.AddMethodHandler(standIn);
        await connection.RequestNameAsync(FingerprintStandIn.Name);
        var reader = new PamFingerReader(bus.Address);

        // A reader, and no finger yet.
        Assert.False(await reader.KnowsAsync());
        await using (var service = new Reika.Services.Fingerprints.FingerprintService(bus.Address))
        {
            await service.StartAsync();
            var adding = service.EnrollAsync(Reika.Services.Fingerprints.Finger.RightIndex, _ => { }, TestContext.Current.CancellationToken);
            while (!standIn.Running)
                await Task.Delay(10, TestContext.Current.CancellationToken);
            standIn.Say("enroll-completed");
            await adding;
        }
        Assert.True(await reader.KnowsAsync());

        for (var i = 0; i < 200 && await Connections() > 1; i++)
            await Task.Delay(10, TestContext.Current.CancellationToken);
        Assert.Equal(1, await Connections());

        async Task<int> Connections() => (await connection.ListServicesAsync()).Count(n => n.StartsWith(':'));
    }
}
