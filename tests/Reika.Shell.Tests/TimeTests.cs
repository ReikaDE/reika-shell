// SPDX-FileCopyrightText: 2026 ReikaDE contributors
// SPDX-License-Identifier: GPL-3.0-or-later

using System.Diagnostics;
using System.Globalization;
using System.Reflection;
using Reika.Services.Tests;
using Reika.UI.Tests;
using Tmds.DBus.Protocol;

namespace Reika.Shell.Tests;

/// <summary>
/// The panel's clock and the open calendar follow the time zone at once,
/// with a stand-in for timedated on a private bus, and a file of the test's
/// for the shell's <c>/etc/localtime</c>.
/// </summary>
public sealed class TimeTests
{
    static string Shell => Path.GetFullPath(typeof(TimeTests).Assembly.GetCustomAttributes<AssemblyMetadataAttribute>()
        .Single(a => a.Key == "Shell").Value!);

    /// <summary>
    /// After sleep the clock shows the right time at once. Its timer stands
    /// still during sleep, so until its end the old time stayed. Here the
    /// shell's own clock jumps an hour ahead in place of a sleep.
    /// </summary>
    [Fact]
    public async Task TheClockIsRightAtOnceAfterSleep()
    {
        var program = HeadlessCompositor.Program;
        Assert.SkipWhen(program is null, "No reika-comp: set REIKA_COMP, or build the reika-comp checkout beside this one.");
        Assert.SkipWhen(PrivateBus.Daemon is null, "No dbus-daemon.");
        var folder = Directory.CreateTempSubdirectory("reika-sleep-").FullName;
        try
        {
            var jump = Path.Combine(folder, "jump");
            var library = await BuildJumpAsync(folder);
            Assert.SkipWhen(library is null, "No C compiler (cc).");
            await using var bus = await PrivateBus.StartAsync();
            using var logind = new DBusConnection(bus.Address);
            await logind.ConnectAsync();
            await logind.RequestNameAsync("org.freedesktop.login1");
            using var comp = await HeadlessCompositor.StartAsync(program!, outputs: ["1280x800"], script: "wait 120000");
            var said = new List<string>();
            using var shell = comp.Start(Shell, ["--no-tray", "--no-audio", "--no-polkit", "--no-power-key", "--no-theme-export", "--no-notifications",
                "--language", "en-US", "--power-bus", bus.Address], new Dictionary<string, string>
                {
                    ["TZ"] = "UTC",
                    ["REIKA_TEXT_AUDIT"] = "1",
                    ["LD_PRELOAD"] = library!,
                    ["REIKA_TEST_JUMP"] = jump,
                });
            void Heard(object sender, DataReceivedEventArgs e)
            {
                if (e.Data is { } line)
                    lock (said)
                        said.Add(line);
            }
            shell.OutputDataReceived += Heard;
            shell.ErrorDataReceived += Heard;
            shell.BeginOutputReadLine();
            shell.BeginErrorReadLine();
            async Task<bool> Seen(Func<string, bool> match, TimeSpan patience)
            {
                var waited = Stopwatch.StartNew();
                while (waited.Elapsed < patience && !shell.HasExited)
                {
                    lock (said)
                        if (said.Any(match))
                            return true;
                    await Task.Delay(100, TestContext.Current.CancellationToken);
                }
                return false;
            }
            string All()
            {
                lock (said)
                    return string.Join('\n', said);
            }
            void Sleep(bool starts)
            {
                var writer = logind.GetMessageWriter();
                writer.WriteSignalHeader(null, "/org/freedesktop/login1", "org.freedesktop.login1.Manager", "PrepareForSleep", "b");
                writer.WriteBool(starts);
                logind.TrySendMessage(writer.CreateMessage());
                writer.Dispose();
            }
            static Func<string, bool> Clock(DateTime time) =>
                l => l.StartsWith("text: ", StringComparison.Ordinal) && l.EndsWith(time.ToString("HH:mm", CultureInfo.InvariantCulture), StringComparison.Ordinal);
            try
            {
                Assert.True(await Seen(l => l == "time: watching for sleep", TimeSpan.FromSeconds(40)), All());
                Assert.True(await Seen(l => l.StartsWith("text: ", StringComparison.Ordinal), TimeSpan.FromSeconds(20)), All());
                // Far from the turn of a minute, when the timer would update it.
                if (DateTime.UtcNow.Second > 40)
                    await Task.Delay(TimeSpan.FromSeconds(62 - DateTime.UtcNow.Second), TestContext.Current.CancellationToken);
                var later = DateTime.UtcNow.AddHours(1);
                Sleep(true);
                await File.WriteAllTextAsync(jump, "", TestContext.Current.CancellationToken);
                // The old time is still there: only waking updates it.
                Assert.False(await Seen(Clock(later), TimeSpan.FromSeconds(2)), All());
                Sleep(false);
                Assert.True(await Seen(Clock(later), TimeSpan.FromSeconds(5)), All());
            }
            finally
            {
                if (!shell.HasExited)
                    shell.Kill();
                shell.WaitForExit();
            }
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    /// <summary>A library that puts the time of day an hour ahead once a file is there; null without a compiler.</summary>
    static async Task<string?> BuildJumpAsync(string folder)
    {
        var source = Path.Combine(folder, "jump.c");
        var library = Path.Combine(folder, "jump.so");
        await File.WriteAllTextAsync(source, """
            #define _GNU_SOURCE
            #include <stdlib.h>
            #include <sys/syscall.h>
            #include <time.h>
            #include <unistd.h>

            int clock_gettime(clockid_t clock, struct timespec *now)
            {
                int result = syscall(SYS_clock_gettime, clock, now);
                const char *file = getenv("REIKA_TEST_JUMP");
                if (result == 0 && clock == CLOCK_REALTIME && file && access(file, F_OK) == 0)
                    now->tv_sec += 3600;
                return result;
            }
            """);
        try
        {
            using var cc = Process.Start("cc", ["-shared", "-fPIC", "-O1", "-o", library, source]);
            await cc.WaitForExitAsync();
            Assert.Equal(0, cc.ExitCode);
            return library;
        }
        catch (System.ComponentModel.Win32Exception)
        {
            return null;
        }
    }

    [Fact]
    public async Task TheClockAndTheCalendarFollowTheTimeZone()
    {
        var program = HeadlessCompositor.Program;
        Assert.SkipWhen(program is null, "No reika-comp: set REIKA_COMP, or build the reika-comp checkout beside this one.");
        Assert.SkipWhen(PrivateBus.Daemon is null, "No dbus-daemon.");
        var folder = Directory.CreateTempSubdirectory("reika-time-").FullName;
        var shots = Environment.GetEnvironmentVariable("REIKA_SHOTS") is { Length: > 0 } keep ? keep : folder;
        await using var bus = await PrivateBus.StartAsync();
        using var connection = new DBusConnection(bus.Address);
        await connection.ConnectAsync();
        var time = new TimeStandIn(connection);
        connection.AddMethodHandler(time);
        await connection.RequestNameAsync(TimeStandIn.Name);
        // A day apart, always: the calendar's date changes too.
        var local = Path.Combine(folder, "localtime");
        File.CreateSymbolicLink(local, "/usr/share/zoneinfo/Pacific/Pago_Pago");
        time.Zone = "Pacific/Pago_Pago";
        using var comp = await HeadlessCompositor.StartAsync(program!, outputs: ["1280x800"], script: $"""
            wait 6000
            click 1235 778
            wait 2000
            screenshot {Path.Combine(shots, "zone-before.png")}
            wait 9000
            screenshot {Path.Combine(shots, "zone-after.png")}
            wait 60000
            """);
        var said = new List<string>();
        using var shell = comp.Start(Shell, ["--no-tray", "--no-audio", "--no-polkit", "--no-power-key", "--no-theme-export", "--no-notifications",
            "--language", "en-US", "--power-bus", bus.Address], new Dictionary<string, string> { ["TZ"] = local, ["REIKA_TEXT_AUDIT"] = "1" });
        void Heard(object sender, DataReceivedEventArgs e)
        {
            if (e.Data is { } line)
                lock (said)
                    said.Add(line);
        }
        shell.OutputDataReceived += Heard;
        shell.ErrorDataReceived += Heard;
        shell.BeginOutputReadLine();
        shell.BeginErrorReadLine();
        async Task Until(string what, Func<string, bool> match)
        {
            var waited = Stopwatch.StartNew();
            while (true)
            {
                lock (said)
                {
                    if (said.Any(match))
                        return;
                    if (shell.HasExited || waited.Elapsed > TimeSpan.FromSeconds(40))
                        Assert.Fail($"Not seen: {what}. The shell said:\n{string.Join('\n', said)}");
                }
                await Task.Delay(100, TestContext.Current.CancellationToken);
            }
        }
        static string At(double hours, string format) => DateTime.UtcNow.AddHours(hours).ToString(format, CultureInfo.GetCultureInfo("en-US"));
        try
        {
            // The calendar, open, with its date there.
            var before = At(-11, "MMMM d, yyyy");
            await Until("the calendar", l => l.StartsWith("text: ", StringComparison.Ordinal) && l.EndsWith(before, StringComparison.Ordinal));
            await Task.Delay(1500, TestContext.Current.CancellationToken);

            // Not at the turn of a minute: the clock follows at once, not with its timer.
            if (DateTime.UtcNow.Second > 50)
                await Task.Delay(TimeSpan.FromSeconds(61 - DateTime.UtcNow.Second), TestContext.Current.CancellationToken);
            File.Delete(local);
            File.CreateSymbolicLink(local, "/usr/share/zoneinfo/Pacific/Chatham");
            time.Zone = "Pacific/Chatham";
            time.Changed();
            var zone = TimeZoneInfo.FindSystemTimeZoneById("Pacific/Chatham").GetUtcOffset(DateTime.UtcNow).TotalHours;
            var (clock, date) = (At(zone, "HH:mm"), At(zone, "MMMM d, yyyy"));
            await Until("the change", l => l == "time: the time zone changed");
            await Until("the clock", l => l.StartsWith("text: ", StringComparison.Ordinal) && l.EndsWith(clock, StringComparison.Ordinal));
            await Until("the calendar's date", l => l.StartsWith("text: ", StringComparison.Ordinal) && l.EndsWith(date, StringComparison.Ordinal));
            Assert.Equal(clock, At(zone, "HH:mm"));
            if (shots != folder)
                await Task.Delay(10000, TestContext.Current.CancellationToken);
        }
        finally
        {
            if (!shell.HasExited)
                shell.Kill();
            shell.WaitForExit();
            Directory.Delete(folder, recursive: true);
        }
    }
}
