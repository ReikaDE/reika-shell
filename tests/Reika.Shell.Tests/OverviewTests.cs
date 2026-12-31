// SPDX-FileCopyrightText: 2026 ReikaDE contributors
// SPDX-License-Identifier: GPL-3.0-or-later

using System.Globalization;
using System.Reflection;
using Avalonia;
using Avalonia.Input;
using Reika.Services.Tests;
using Reika.Shell.Launcher;
using Reika.Shell.Overview;
using Reika.UI.Tests;
using SkiaSharp;
using Tmds.DBus.Protocol;
using Lines = Reika.Shell.Tests.PanelTests.Lines;

namespace Reika.Shell.Tests;

/// <summary>
/// The overview in the headless compositor, with the toolkit's gallery's
/// windows. Skipped without a <c>reika-comp</c> build (see
/// <see cref="HeadlessCompositor"/>).
/// </summary>
public sealed class OverviewTests
{
    static string Shell => Path.GetFullPath(typeof(OverviewTests).Assembly.GetCustomAttributes<AssemblyMetadataAttribute>()
        .Single(a => a.Key == "Shell").Value!);

    static string Settings => $"""
        version = 1

        [desktops]
        count = 3

        [bindings]
        "F11" = "fullscreen"

        [privileged]
        "{PanelTests.Resolved(Shell)}" = ["windows"]
        """;

    static readonly string[] Arguments = ["--no-tray", "--no-audio", "--no-theme-export", "--language", "en-US"];

    const string Open = """
        key meta down
        key 17
        key meta up
        """;

    /// <summary>Two rows of three and a centered one of two: 240 x 180, 16 apart.</summary>
    static readonly Rect[] Cards =
    [
        new(0, 0, 240, 180), new(256, 0, 240, 180), new(512, 0, 240, 180),
        new(0, 196, 240, 180), new(256, 196, 240, 180), new(512, 196, 240, 180),
        new(128, 392, 240, 180), new(384, 392, 240, 180),
    ];

    [Theory]
    [InlineData(Key.Right, -1, 0)]
    [InlineData(Key.End, -1, 7)]
    [InlineData(Key.Right, 2, 3)]
    [InlineData(Key.Right, 7, 7)]
    [InlineData(Key.Left, 0, 0)]
    [InlineData(Key.Down, 2, 5)]
    [InlineData(Key.Down, 5, 7)]
    [InlineData(Key.Down, 6, 6)]
    [InlineData(Key.Up, 7, 4)]
    [InlineData(Key.Up, 1, 1)]
    [InlineData(Key.Home, 6, 0)]
    public void ArrowsGoToTheNearestWindow(Key key, int from, int to) =>
        Assert.Equal(to, OverviewView.Next(key, from, Cards));

    /// <summary>
    /// Opens with the pictures of the windows; arrows and Enter go to one,
    /// a click shows a desktop, a click beside the windows closes it.
    /// </summary>
    [Fact]
    public async Task ItShowsTheDesktopsAndTheirWindows()
    {
        var program = HeadlessCompositor.Program;
        Assert.SkipWhen(program is null, "No reika-comp: set REIKA_COMP, or build the reika-comp checkout beside this one.");
        var folder = Directory.CreateTempSubdirectory("reika-overview-").FullName;
        try
        {
            string Shot(string name) => Path.Combine(folder, name + ".png");
            using var comp = await HeadlessCompositor.StartAsync(program!, outputs: ["1280x800"], settings: Settings,
                script: $"""
                    wait-windows 2 60000
                    wait 3000
                    {Open}
                    wait 2000
                    screenshot {Shot("open")}
                    wait 300
                    key left
                    wait 300
                    key enter
                    wait 1000
                    {Open}
                    wait 1500
                    click 640 60
                    wait 1200
                    screenshot {Shot("empty")}
                    wait 300
                    click 200 500
                    wait 1000
                    {Open}
                    wait 1500
                    {Open}
                    wait 1000
                    screenshot {Shot("end")}
                    wait 60000
                    """);
            using var shell = new Lines(comp.Start(Shell, [.. Arguments, "--no-notifications"]));
            await shell.WaitFor(l => l.StartsWith("panel HEADLESS-1: layout: Launcher ", StringComparison.Ordinal));
            // A red window of 360 x 180, and the gallery's own.
            using var gallery = new Lines(comp.Start(HeadlessCompositor.Gallery, ["--previews"]));
            for (var i = 0; !File.Exists(Shot("end")) && i < 600; i++)
                await Task.Delay(100, TestContext.Current.CancellationToken);
            await Task.Delay(500, TestContext.Current.CancellationToken);

            const string prefix = "overview HEADLESS-1: ";
            var log = shell.All.Where(l => l.StartsWith(prefix, StringComparison.Ordinal)).Select(l => l[prefix.Length..]).ToList();
            var output = string.Join('\n', log);
            const string with = "layout: Desktop-1 422,62, Desktop-2 610,62, Desktop-3 798,62, Remove-2 686,126, Remove-3 874,126, AddDesktop 922,62, OverviewSearch 640,172, Window-";
            const string without = "layout: Desktop-1 422,62, Desktop-2 610,62, Desktop-3 798,62, Remove-2 686,126, Remove-3 874,126, AddDesktop 922,62, OverviewSearch 640,172";
            string[] expected =
            [
                "opened, scale 1", with, "window ", "chose ", "closed",
                "opened, scale 1", with, without, "closing: a click beside the windows", "closed",
                "opened, scale 1", without, "closed",
            ];
            Assert.True(log.Count == expected.Length, output);
            for (var i = 0; i < expected.Length; i++)
                Assert.True(expected[i] == without ? log[i] == without : log[i].StartsWith(expected[i], StringComparison.Ordinal), $"{expected[i]}\n\n{output}");
            Assert.Equal(log[2]["window ".Length..], log[3]["chose ".Length..]);
            Assert.Contains("panel HEADLESS-1: layout: ", shell.All.First(l => l.Contains("Overview ", StringComparison.Ordinal)), StringComparison.Ordinal);
            // The overview shows which desktop it is: no other display of it.
            Assert.DoesNotContain(shell.All, l => l.StartsWith("osd: text", StringComparison.Ordinal));

            // The red window's picture: 226 x 113, less what the buttons on it cover.
            Assert.InRange(Red(Shot("open")), 226 * 107, 226 * 114);
            Assert.Equal(0, Red(Shot("empty")));
        }
        finally
        {
            Keep(folder);
        }
    }

    /// <summary>
    /// One window is selected, for the pointer and the keys: the active one,
    /// also with the pointer resting on another, then the one the pointer
    /// moves to, and then the one an arrow goes to from there.
    /// </summary>
    [Fact]
    public async Task ThePointerAndTheArrowsShareOneSelection()
    {
        var program = HeadlessCompositor.Program;
        Assert.SkipWhen(program is null, "No reika-comp: set REIKA_COMP, or build the reika-comp checkout beside this one.");
        var folder = Directory.CreateTempSubdirectory("reika-overview-").FullName;
        try
        {
            string Shot(string name) => Path.Combine(folder, name + ".png");
            using var comp = await HeadlessCompositor.StartAsync(program!, outputs: ["1280x800"], settings: Settings,
                script: $"""
                    wait-windows 2 60000
                    wait 3000
                    move 512 300
                    {Open}
                    wait 1500
                    screenshot {Shot("selected-first")}
                    wait 500
                    move 514 302
                    wait 300
                    screenshot {Shot("selected-pointed")}
                    wait 500
                    key right
                    wait 300
                    screenshot {Shot("selected-arrow")}
                    wait 500
                    move 516 304
                    wait 300
                    key enter
                    wait 1000
                    screenshot {Shot("selected-end")}
                    wait 60000
                    """);
            using var shell = new Lines(comp.Start(Shell, [.. Arguments, "--no-notifications"]));
            await shell.WaitFor(l => l.StartsWith("panel HEADLESS-1: layout: Launcher ", StringComparison.Ordinal));
            using var gallery = new Lines(comp.Start(HeadlessCompositor.Gallery, ["--previews"]));
            for (var i = 0; !File.Exists(Shot("selected-end")) && i < 600; i++)
                await Task.Delay(100, TestContext.Current.CancellationToken);
            await Task.Delay(500, TestContext.Current.CancellationToken);

            Assert.Equal("right", Selected(Shot("selected-first")));
            Assert.Equal("left", Selected(Shot("selected-pointed")));
            Assert.Equal("right", Selected(Shot("selected-arrow")));
            const string prefix = "overview HEADLESS-1: ";
            var log = shell.All.Where(l => l.StartsWith(prefix, StringComparison.Ordinal)).Select(l => l[prefix.Length..]).ToList();
            var right = log.Single(l => l.StartsWith("window ", StringComparison.Ordinal))["window ".Length..];
            var chosen = log.Single(l => l.StartsWith("chose ", StringComparison.Ordinal))["chose ".Length..];
            Assert.NotEqual(right, chosen);
        }
        finally
        {
            Keep(folder);
        }

        // By the line around the cards, which are 240 wide and 16 apart.
        static string Selected(string shot)
        {
            using var picture = SKBitmap.Decode(shot);
            var lit = new[] { ("left", 392), ("right", 648) }
                .Where(c => picture.GetPixel(c.Item2, 300) is { Red: < 80, Green: > 180, Blue: > 180 }).Select(c => c.Item1);
            return string.Join(" and ", lit);
        }
    }

    /// <summary>
    /// Typing searches every desktop's windows, and Escape first ends the
    /// search. A window goes to another desktop by dragging and by its
    /// button; a drag that ends beside the desktops, or with Escape, does
    /// nothing.
    /// </summary>
    [Fact]
    public async Task ItFindsAndMovesWindows()
    {
        var program = HeadlessCompositor.Program;
        Assert.SkipWhen(program is null, "No reika-comp: set REIKA_COMP, or build the reika-comp checkout beside this one.");
        var folder = Directory.CreateTempSubdirectory("reika-overview-").FullName;
        try
        {
            string Shot(string name) => Path.Combine(folder, name + ".png");
            // Two windows: 512 and 768 are their middles, 296 the pictures'.
            using var comp = await HeadlessCompositor.StartAsync(program!, outputs: ["1280x800"], settings: Settings,
                script: $"""
                    wait-windows 2 60000
                    wait 3000
                    {Open}
                    wait 1500
                    move 768 300
                    down
                    move 760 320
                    move 700 500
                    wait 300
                    up
                    wait 500
                    move 768 300
                    down
                    move 760 280
                    move 610 70
                    wait 300
                    key esc
                    wait 300
                    up
                    wait 500
                    move 768 300
                    down
                    move 760 280
                    move 610 70
                    wait 500
                    screenshot {Shot("dragging")}
                    wait 300
                    up
                    wait 1200
                    screenshot {Shot("moved")}
                    wait 300
                    key 19
                    key 18
                    key 32
                    wait 1200
                    screenshot {Shot("found")}
                    wait 300
                    key esc
                    wait 800
                    move 640 300
                    wait 300
                    click 733 226
                    wait 1200
                    key 19
                    key 18
                    key 32
                    wait 1000
                    key enter
                    wait 1200
                    screenshot {Shot("end")}
                    wait 60000
                    """);
            using var shell = new Lines(comp.Start(Shell, [.. Arguments, "--no-notifications"]));
            await shell.WaitFor(l => l.StartsWith("panel HEADLESS-1: layout: Launcher ", StringComparison.Ordinal));
            using var gallery = new Lines(comp.Start(HeadlessCompositor.Gallery, ["--previews"]));
            for (var i = 0; !File.Exists(Shot("end")) && i < 600; i++)
                await Task.Delay(100, TestContext.Current.CancellationToken);
            await Task.Delay(500, TestContext.Current.CancellationToken);

            const string prefix = "overview HEADLESS-1: ";
            var log = shell.All.Where(l => l.StartsWith(prefix, StringComparison.Ordinal)).Select(l => l[prefix.Length..])
                .Where(l => !l.StartsWith("layout: ", StringComparison.Ordinal)).ToList();
            var output = string.Join('\n', shell.All);
            var dragged = log.Where(l => l.StartsWith("dragging ", StringComparison.Ordinal) && l != "dragging ended").ToList();
            Assert.True(dragged.Count == 3, output);
            var red = dragged[0]["dragging ".Length..];
            Assert.All(dragged, d => Assert.Equal("dragging " + red, d));
            var moves = log.Where(l => l.StartsWith("moving ", StringComparison.Ordinal)).ToList();
            Assert.True(moves.Count == 2 && moves[0] == $"moving {red} to desktop 2" && moves[1].EndsWith(" to desktop 3", StringComparison.Ordinal)
                && !moves[1].Contains($" {red} ", StringComparison.Ordinal), output);
            Assert.Equal(2, log.Count(l => l.StartsWith("search: 1 windows, ", StringComparison.Ordinal)));
            Assert.Equal("search: none", log.First(l => l == "search: none"));
            Assert.Equal([$"chose {red}", "closed"], log.TakeLast(2));

            // The small picture beside the pointer: 120 x 60 more.
            Assert.InRange(Red(Shot("dragging")), 226 * 107 + 120 * 58, 226 * 114 + 120 * 62);
            Assert.Equal(0, Red(Shot("moved")));
            Assert.InRange(Red(Shot("found")), 226 * 107, 226 * 114);
            Assert.InRange(Red(Shot("end")), 360 * 178, 360 * 180);
        }
        finally
        {
            Keep(folder);
        }
    }

    /// <summary>
    /// Added and removed desktops are written into the compositor's settings
    /// and stay after it read them; the names of the others stay theirs. With
    /// a mistake in the file it is left as it is.
    /// </summary>
    [Fact]
    public async Task AddedAndRemovedDesktopsAreKept()
    {
        var program = HeadlessCompositor.Program;
        Assert.SkipWhen(program is null, "No reika-comp: set REIKA_COMP, or build the reika-comp checkout beside this one.");
        var folder = Directory.CreateTempSubdirectory("reika-overview-").FullName;
        try
        {
            string Kept(string name) => Path.Combine(folder, name + ".toml");
            const string file = "\"$XDG_CONFIG_HOME/reika/comp/config.toml\"";
            // Two quick ones, then the second desktop's "x": five are 176 wide with 12 between, and the "+".
            using var comp = await HeadlessCompositor.StartAsync(program!, outputs: ["1280x800"],
                settings: Settings.Replace("count = 3", "# Mine.\ncount = 3\nnames = [\"Main\", \"Web\", \"Mail\"]", StringComparison.Ordinal),
                script: $"""
                    wait-windows 2 60000
                    wait 3000
                    {Open}
                    wait 1500
                    click 922 62
                    wait 300
                    click 1016 62
                    wait 2500
                    exec cp {file} {Kept("added")}
                    wait 500
                    click 498 126
                    wait 2500
                    exec cp {file} {Kept("removed")}
                    wait 500
                    exec echo "count = " >> {file}
                    wait 1000
                    click 1016 62
                    wait 2000
                    exec cp {file} {Kept("mistake")}
                    wait 60000
                    """);
            using var shell = new Lines(comp.Start(Shell, [.. Arguments, "--no-notifications"]));
            await shell.WaitFor(l => l.StartsWith("panel HEADLESS-1: layout: Launcher ", StringComparison.Ordinal));
            using var gallery = new Lines(comp.Start(HeadlessCompositor.Gallery, ["--previews"]));
            for (var i = 0; !File.Exists(Kept("mistake")) && i < 600; i++)
                await Task.Delay(100, TestContext.Current.CancellationToken);
            await Task.Delay(500, TestContext.Current.CancellationToken);

            var output = string.Join('\n', shell.All);
            var log = shell.All.Where(l => l.StartsWith("desktops: ", StringComparison.Ordinal)).ToList();
            Assert.True(log.Count == 3, output);
            Assert.Equal(["desktops: 5, saved", "desktops: 4, saved"], log.Take(2));
            Assert.StartsWith("desktops: 5, for this session only: ", log[2], StringComparison.Ordinal);
            var added = File.ReadAllText(Kept("added"));
            Assert.Contains("# Mine.\ncount = 5\nnames = [\"Main\", \"Web\", \"Mail\"]\n", added, StringComparison.Ordinal);
            var removed = File.ReadAllText(Kept("removed"));
            Assert.Equal(added.Replace("count = 5", "count = 4", StringComparison.Ordinal).Replace("\"Web\", ", "", StringComparison.Ordinal), removed);
            Assert.StartsWith(removed, File.ReadAllText(Kept("mistake")), StringComparison.Ordinal);
            // The compositor has them still, after reading each.
            var last = shell.All.Last(l => l.Contains(": layout: Desktop-1", StringComparison.Ordinal));
            Assert.Contains("Desktop-5 ", last, StringComparison.Ordinal);
            Assert.DoesNotContain("Desktop-6 ", last, StringComparison.Ordinal);
        }
        finally
        {
            Keep(folder);
        }
    }

    [Theory]
    [InlineData("mozilla fire", true)]
    [InlineData("fire mail", false)]
    [InlineData("てすと", true)]
    [InlineData("ＦＩＲＥ", true)]
    [InlineData("org web", true)]
    public void EveryWordIsFoundInTheTitleOrTheProgram(string query, bool found) =>
        Assert.Equal(found, LauncherModel.Matches(query, "テスト - Mozilla Firefox", "Web Browser (org)"));

    /// <summary>
    /// Over a fullscreen window it covers the panel's place too, and the
    /// panel is back on a desktop without one. The launcher closes it, a
    /// click on the panel's button opens it, and Alt+Tab closes it.
    /// </summary>
    [Fact]
    public async Task ItGivesWayAndCoversFullscreenWindows()
    {
        var program = HeadlessCompositor.Program;
        Assert.SkipWhen(program is null, "No reika-comp: set REIKA_COMP, or build the reika-comp checkout beside this one.");
        var folder = Directory.CreateTempSubdirectory("reika-overview-").FullName;
        try
        {
            string Shot(string name) => Path.Combine(folder, name + ".png");
            using var comp = await HeadlessCompositor.StartAsync(program!, outputs: ["1280x800", "1024x768"], settings: Settings,
                script: $"""
                    wait-windows 2 60000
                    wait 3000
                    move 640 400
                    {Open}
                    wait 1500
                    screenshot {Shot("panel")}
                    wait 500
                    key meta
                    wait 1500
                    key meta
                    wait 800
                    {Open}
                    wait 1500
                    key alt down
                    key tab
                    wait 1500
                    key esc
                    key alt up
                    wait 800
                    {Open}
                    wait 1500
                    move 1800 300
                    {Open}
                    wait 1500
                    key esc
                    wait 800
                    move 640 400
                    key f11
                    wait 1200
                    {Open}
                    wait 1500
                    screenshot {Shot("fullscreen")}
                    wait 300
                    key ctrl down
                    key alt down
                    key right
                    key alt up
                    key ctrl up
                    wait 1200
                    screenshot {Shot("next")}
                    wait 60000
                    """);
            using var shell = new Lines(comp.Start(Shell, [.. Arguments, "--no-notifications"]));
            await shell.WaitFor(l => l.StartsWith("panel HEADLESS-1: layout: Launcher ", StringComparison.Ordinal));
            using var gallery = new Lines(comp.Start(HeadlessCompositor.Gallery, ["--previews"]));
            for (var i = 0; !File.Exists(Shot("next")) && i < 600; i++)
                await Task.Delay(100, TestContext.Current.CancellationToken);
            await Task.Delay(500, TestContext.Current.CancellationToken);

            var log = shell.All.Where(l => (l.StartsWith("overview ", StringComparison.Ordinal) && !l.Contains("layout:", StringComparison.Ordinal))
                || l.StartsWith("launcher: opened", StringComparison.Ordinal) || l.StartsWith("switcher: opened", StringComparison.Ordinal)).ToList();
            string[] expected =
            [
                "overview HEADLESS-1: opened", "overview HEADLESS-1: closed", "launcher: opened",
                "overview HEADLESS-1: opened", "overview HEADLESS-1: closed", "switcher: opened",
                "overview HEADLESS-1: opened", "overview HEADLESS-1: closed",
                "overview HEADLESS-2: opened", "overview HEADLESS-2: closing: Escape", "overview HEADLESS-2: closed",
                "overview HEADLESS-1: opened",
            ];
            // What it closes for may take the keyboard first; and which of the two is logged first is open.
            log.RemoveAll(l => l.EndsWith("closing: something else has the keyboard", StringComparison.Ordinal));
            Assert.True(log.Count == expected.Length, string.Join('\n', log));
            for (var i = 0; i < expected.Length; i += 3)
            {
                Assert.Equal(expected[i..Math.Min(i + 3, expected.Length)].Order(StringComparer.Ordinal),
                    log.Skip(i).Take(3).Select(l => expected.First(x => l.StartsWith(x, StringComparison.Ordinal))).Order(StringComparer.Ordinal));
            }
            // A row of the panel, by its clock's text: there, not there, there.
            int[] panel = [.. new[] { "panel", "fullscreen", "next" }.Select(n => Panel(Shot(n)))];
            Assert.True(panel[0] > 50 && panel[1] == 0 && panel[2] > 50, string.Join(' ', panel.Select(p => p.ToString(CultureInfo.InvariantCulture))));
        }
        finally
        {
            Keep(folder);
        }
    }

    /// <summary>Notifications wait until it is closed.</summary>
    [Fact]
    public async Task NotificationsWaitForIt()
    {
        var program = HeadlessCompositor.Program;
        Assert.SkipWhen(program is null, "No reika-comp: set REIKA_COMP, or build the reika-comp checkout beside this one.");
        Assert.SkipWhen(PrivateBus.Daemon is null, "No dbus-daemon.");
        await using var bus = await PrivateBus.StartAsync();
        using var comp = await HeadlessCompositor.StartAsync(program!, outputs: ["1280x800"], settings: Settings,
            script: $"""
                wait-windows 2 60000
                wait 1500
                {Open}
                wait 5000
                key esc
                wait 60000
                """);
        using var shell = new Lines(comp.Start(Shell, [.. Arguments, "--notifications-bus", bus.Address]));
        await shell.WaitFor(l => l == "notifications: the server: this one");
        using var gallery = new Lines(comp.Start(HeadlessCompositor.Gallery, ["--previews"]));
        await shell.WaitFor(l => l.StartsWith("overview HEADLESS-1: opened", StringComparison.Ordinal));
        using var connection = new DBusConnection(bus.Address);
        await connection.ConnectAsync();
        var id = await NotificationTests.NotifyAsync(connection, "Mail", 0, "Ada", "Hello", urgency: 2);
        await shell.WaitFor(l => l == $"notifications: {id} waits for the overview");
        await shell.WaitFor(l => l == "overview HEADLESS-1: closed");
        await shell.WaitFor(l => l == $"notifications: showing {id}");
    }

    static int Red(string shot)
    {
        using var picture = SKBitmap.Decode(shot);
        return picture.Pixels.Count(p => p == new SKColor(255, 0, 0));
    }

    /// <summary>How many bright pixels the first screen has where the panel's clock is.</summary>
    static int Panel(string shot)
    {
        using var picture = SKBitmap.Decode(shot);
        var bright = 0;
        for (var y = 764; y < 796; y++)
        {
            for (var x = 1180; x < 1276; x++)
                bright += picture.GetPixel(x, y) is { Red: > 200, Green: > 200, Blue: > 200 } ? 1 : 0;
        }
        return bright;
    }

    static void Keep(string folder)
    {
        if (Environment.GetEnvironmentVariable("REIKA_SHOTS") is { Length: > 0 } keep)
        {
            foreach (var shot in Directory.GetFiles(folder, "*.png"))
                File.Copy(shot, Path.Combine(keep, "overview-" + Path.GetFileName(shot)), overwrite: true);
        }
        Directory.Delete(folder, recursive: true);
    }
}
