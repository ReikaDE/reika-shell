// SPDX-FileCopyrightText: 2026 ReikaDE contributors
// SPDX-License-Identifier: GPL-3.0-or-later

using System.Globalization;
using System.Reflection;
using Reika.Services.Tests;
using Reika.UI.Tests;
using SkiaSharp;
using Tmds.DBus.Protocol;
using Lines = Reika.Shell.Tests.PanelTests.Lines;

namespace Reika.Shell.Tests;

/// <summary>
/// The window switcher in the headless compositor, with the toolkit's
/// gallery's windows. Skipped without a <c>reika-comp</c> build (see
/// <see cref="HeadlessCompositor"/>). What the keys do is tested there.
/// </summary>
public sealed class SwitcherTests
{
    static string Shell => Path.GetFullPath(typeof(SwitcherTests).Assembly.GetCustomAttributes<AssemblyMetadataAttribute>()
        .Single(a => a.Key == "Shell").Value!);

    static string Settings => $"""
        version = 1

        [privileged]
        "{PanelTests.Resolved(Shell)}" = ["windows"]
        """;

    static bool Is(string line, string what) => line.StartsWith("switcher: " + what, StringComparison.Ordinal);

    /// <summary>
    /// A quick switch shows nothing. Held, the windows show with their
    /// pictures; pointing at one selects it, a click switches to it, and a
    /// click beside the frame cancels. The launcher closes for it.
    /// </summary>
    [Fact]
    public async Task HoldingTheKeysShowsTheWindows()
    {
        var program = HeadlessCompositor.Program;
        Assert.SkipWhen(program is null, "No reika-comp: set REIKA_COMP, or build the reika-comp checkout beside this one.");
        var folder = Directory.CreateTempSubdirectory("reika-switcher-").FullName;
        try
        {
            string Shot(string name) => Path.Combine(folder, name + ".png");
            // Four cards of 200 px in a row, in the middle: the third one is
            // around x 744, y 390.
            using var comp = await HeadlessCompositor.StartAsync(program!, outputs: ["1280x800"], settings: Settings,
                script: $"""
                    wait-windows 4 60000
                    wait 4000
                    move 744 390
                    key alt down
                    key tab
                    key alt up
                    wait 1500
                    key alt down
                    key tab
                    wait 1500
                    screenshot {Shot("open")}
                    wait 300
                    key tab
                    wait 500
                    key esc
                    key alt up
                    wait 800
                    key alt down
                    key tab
                    wait 1500
                    move 743 390
                    move 745 390
                    wait 500
                    click 745 390
                    wait 800
                    key alt up
                    wait 500
                    key meta
                    wait 1500
                    key alt down
                    key tab
                    wait 1500
                    click 20 20
                    wait 800
                    key alt up
                    wait 500
                    screenshot {Shot("end")}
                    wait 60000
                    """);
            using var shell = new Lines(comp.Start(Shell, ["--no-tray", "--no-notifications", "--no-theme-export", "--language", "en-US"]));
            await shell.WaitFor(l => l.StartsWith("panel HEADLESS-1: layout: Launcher ", StringComparison.Ordinal));
            // Each has a red window of 360 x 180, and the gallery's own.
            using var first = new Lines(comp.Start(HeadlessCompositor.Gallery, ["--previews"]));
            using var second = new Lines(comp.Start(HeadlessCompositor.Gallery, ["--previews"]));
            for (var i = 0; !File.Exists(Shot("end")) && i < 600; i++)
                await Task.Delay(100, TestContext.Current.CancellationToken);
            await Task.Delay(500, TestContext.Current.CancellationToken);

            var log = shell.All.Where(l => Is(l, "") || l.StartsWith("launcher: opened", StringComparison.Ordinal)
                || l.StartsWith("launcher: closed", StringComparison.Ordinal)).ToList();
            var output = string.Join('\n', log);
            string Window(string line) => line.Split(' ')[2].TrimEnd(',');
            string[] expected =
            [
                "switcher: window *, 2 / 4", "switcher: opened", "switcher: frame", "switcher: window *, 3 / 4", "switcher: closed",
                "switcher: window *, 2 / 4", "switcher: opened", "switcher: frame", "switcher: window *, 3 / 4", "switcher: chose *", "switcher: closed",
                "launcher: opened", "launcher: closed",
                "switcher: window *, 2 / 4", "switcher: opened", "switcher: frame", "switcher: canceled", "switcher: closed",
            ];
            Assert.True(log.Count == expected.Length, output);
            for (var i = 0; i < expected.Length; i++)
            {
                var parts = expected[i].Split('*');
                Assert.True(log[i].StartsWith(parts[0], StringComparison.Ordinal) && (parts.Length == 1 || log[i].Contains(parts[1], StringComparison.Ordinal)),
                    $"{expected[i]}\n\n{output}");
            }
            // Canceling left the order alone, and the pointer chose the card it was on.
            Assert.Equal(Window(log[0]), Window(log[5]));
            Assert.Equal(Window(log[3]), Window(log[8]));
            Assert.Equal(Window(log[8]), Window(log[9]));

            // Two red pictures in the frame: 186 x 93 each.
            var frame = log[2].Split(' ')[2..4];
            var at = Array.ConvertAll(frame[0].Split(','), v => int.Parse(v, CultureInfo.InvariantCulture));
            var size = Array.ConvertAll(frame[1].Split('x'), v => int.Parse(v, CultureInfo.InvariantCulture));
            using var picture = SKBitmap.Decode(Shot("open"));
            var red = 0;
            for (var y = at[1]; y < at[1] + size[1]; y++)
            {
                for (var x = at[0]; x < at[0] + size[0]; x++)
                    red += picture.GetPixel(x, y) == new SKColor(255, 0, 0) ? 1 : 0;
            }
            Assert.InRange(red, 2 * 186 * 92, 2 * 186 * 94);
        }
        finally
        {
            if (Environment.GetEnvironmentVariable("REIKA_SHOTS") is { Length: > 0 } keep)
            {
                foreach (var shot in Directory.GetFiles(folder, "*.png"))
                    File.Copy(shot, Path.Combine(keep, "switcher-" + Path.GetFileName(shot)), overwrite: true);
            }
            Directory.Delete(folder, recursive: true);
        }
    }

    /// <summary>Notifications leave the screen while it is open, and come after it.</summary>
    [Fact]
    public async Task NotificationsWaitForIt()
    {
        var program = HeadlessCompositor.Program;
        Assert.SkipWhen(program is null, "No reika-comp: set REIKA_COMP, or build the reika-comp checkout beside this one.");
        Assert.SkipWhen(PrivateBus.Daemon is null, "No dbus-daemon.");
        await using var bus = await PrivateBus.StartAsync();
        using var comp = await HeadlessCompositor.StartAsync(program!, outputs: ["1280x800"], settings: Settings,
            script: """
                wait-windows 4 60000
                wait 2000
                key alt down
                key tab
                wait 5000
                key alt up
                wait 60000
                """);
        using var shell = new Lines(comp.Start(Shell, ["--no-tray", "--no-audio", "--no-theme-export", "--language", "en-US", "--notifications-bus", bus.Address]));
        await shell.WaitFor(l => l == "notifications: the server: this one");
        using var first = new Lines(comp.Start(HeadlessCompositor.Gallery, ["--previews"]));
        using var connection = new DBusConnection(bus.Address);
        await connection.ConnectAsync();
        // Critical ones have no time limit.
        var before = await NotificationTests.NotifyAsync(connection, "Backup", 0, "Backup failed", "The disk is full.", urgency: 2);
        await shell.WaitFor(l => l == $"notifications: showing {before}");
        using var second = new Lines(comp.Start(HeadlessCompositor.Gallery, ["--previews"]));
        await shell.WaitFor(l => Is(l, "opened"));
        await shell.WaitFor(l => l == "notifications: cards closed");
        var meanwhile = await NotificationTests.NotifyAsync(connection, "Mail", 0, "Ada", "Hello", urgency: 2);
        await shell.WaitFor(l => l == $"notifications: {meanwhile} waits for the window switcher");
        await shell.WaitFor(l => l == $"notifications: showing {before}, {meanwhile}");
        var log = shell.All.ToList();
        Assert.True(log.IndexOf($"notifications: showing {before}, {meanwhile}") > log.FindIndex(l => Is(l, "opened")), string.Join('\n', log));
    }
}
