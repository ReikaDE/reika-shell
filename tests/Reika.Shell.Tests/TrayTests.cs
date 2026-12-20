// SPDX-FileCopyrightText: 2026 ReikaDE contributors
// SPDX-License-Identifier: GPL-3.0-or-later

using System.Collections.Concurrent;
using System.Diagnostics;
using System.Globalization;
using System.Reflection;
using System.Text.RegularExpressions;
using Avalonia;
using Reika.Services.Tests;
using Reika.Shell.Panels;
using Reika.Shell.Settings;
using Reika.UI.Tests;
using Tmds.DBus.Protocol;

namespace Reika.Shell.Tests;

/// <summary>
/// Where the shell tells tray programs to open what they show themselves:
/// with <c>0, 0</c>, a game's launcher opened its menu in the top left corner.
/// </summary>
public sealed class TrayTests
{
    static readonly TimeSpan Patience = TimeSpan.FromSeconds(60);

    // How far the buttons' middles are from the panel's end. Across, the
    // clock is as wide as its English text.
    const int OwnHorizontal = 136, ExpanderHorizontal = 166, OwnVertical = 98, ExpanderVertical = 128;

    static string Shell => Path.GetFullPath(typeof(TrayTests).Assembly.GetCustomAttributes<AssemblyMetadataAttribute>()
        .Single(a => a.Key == "Shell").Value!);

    [Theory]
    [InlineData("top", 1100, 244)]
    [InlineData("bottom", 1100, 656)]
    [InlineData("left", 1044, 300)]
    [InlineData("right", 1756, 300)]
    public void APlaceIsOnThePanelsSideTowardTheDesktop(string edge, int x, int y)
        => Assert.Equal(new PixelPoint(x, y), PanelWindow.PlaceOn(new PixelRect(1000, 200, 800, 500),
            Enum.Parse<PanelEdge>(edge, ignoreCase: true), 44, new Point(100, 100.4)));

    /// <summary>
    /// Two screens, the second at 150 %, each with a whole panel: an item
    /// in the panel, and one in the overflow.
    /// </summary>
    [Fact]
    public async Task AnItemIsToldWhereItIs()
    {
        var program = HeadlessCompositor.Program;
        Assert.SkipWhen(program is null, "No reika-comp: set REIKA_COMP, or build the reika-comp checkout beside this one.");
        Assert.SkipWhen(PrivateBus.Daemon is null, "No dbus-daemon.");
        await Task.WhenAll(new[] { "bottom", "top", "left", "right" }.Select(edge => Check(program!, edge)));
    }

    static async Task Check(string program, string edge)
    {
        // The panels' buttons, along the edge: from its end inward the clock,
        // the bell, the item, and the overflow's expander, 28 px wide.
        var vertical = edge is "left" or "right";
        var (own, expander) = vertical ? (OwnVertical, ExpanderVertical) : (OwnHorizontal, ExpanderHorizontal);
        // The hidden item's row in the open overflow, on the second screen.
        (int X, int Y) row = edge switch { "top" => (397, 116), "bottom" => (398, 518), "left" => (135, 448), _ => (509, 448) };
        PixelRect[] screens = [new(0, 0, 1000, 700), new(1000, 0, 800, 600)];
        string At(int screen, int fromEnd)
        {
            var s = screens[screen];
            var (x, y) = edge switch
            {
                "top" => (s.Width - fromEnd, 20),
                "bottom" => (s.Width - fromEnd, s.Height - 20),
                "left" => (20, s.Height - fromEnd),
                _ => (s.Width - 20, s.Height - fromEnd),
            };
            return FormattableString.Invariant($"{s.X + x} {s.Y + y}");
        }

        var folder = Directory.CreateTempSubdirectory("reika-tray-").FullName;
        try
        {
            Directory.CreateDirectory(Path.Combine(folder, "reika", "shell"));
            File.WriteAllText(Path.Combine(folder, "reika", "shell", "shell.toml"), $"""
                [panel]
                edge = "{edge}"
                other-screens = "full"
                """);
            await using var bus = await PrivateBus.StartAsync();
            using var comp = await HeadlessCompositor.StartAsync(program, outputs: ["1000x700", "1200x900*1.5"],
                settings: $"""
                    version = 1

                    [privileged]
                    "{Shell}" = ["windows"]
                    """,
                script: $"""
                    wait 10000
                    right-click {At(0, own)}
                    wait 1000
                    click {At(0, own)}
                    wait 1000
                    middle-click {At(1, own)}
                    wait 1000
                    right-click {At(1, own)}
                    wait 1000
                    click {At(1, expander)}
                    wait 1500
                    right-click {screens[1].X + row.X} {row.Y}
                    wait 60000
                    """);
            using var shell = StartShell(comp, bus.Address, folder, out var lines);
            using var connection = new DBusConnection(bus.Address);
            await connection.ConnectAsync();
            var item = new Item(connection, "/own", "own-menu");
            var hidden = new Item(connection, "/hidden", "hidden-menu");
            await item.RegisterAsync();
            await hidden.RegisterAsync();
            var deadline = Stopwatch.StartNew();
            while ((item.Calls.Count < 4 || hidden.Calls.IsEmpty) && deadline.Elapsed < Patience && !shell.HasExited)
                await Task.Delay(100, TestContext.Current.CancellationToken);

            var seen = $"{edge}. The items: {string.Join(", ", item.Calls.Concat(hidden.Calls))}. Output:\n{string.Join('\n', lines)}";
            // Where the shell says its buttons are, on the whole desktop.
            string Expected(int screen, string button)
            {
                var layout = lines.LastOrDefault(l => l.StartsWith($"panel HEADLESS-{screen + 1}: layout: ", StringComparison.Ordinal)) ?? "";
                var at = Regex.Match(layout, $@"\b{button} (\d+),(\d+)");
                Assert.True(at.Success, $"No {button} on {seen}");
                int Number(int group) => int.Parse(at.Groups[group].Value, CultureInfo.InvariantCulture);
                var s = screens[screen];
                var (x, y) = edge switch
                {
                    "top" => (Number(1), 44),
                    "bottom" => (Number(1), s.Height - 44),
                    "left" => (44, Number(2)),
                    _ => (s.Width - 44, Number(2)),
                };
                return FormattableString.Invariant($"{s.X + x},{s.Y + y}");
            }
            string[] expected =
            [
                "ContextMenu " + Expected(0, @"Tray-\S+"),
                "Activate " + Expected(0, @"Tray-\S+"),
                "SecondaryActivate " + Expected(1, @"Tray-\S+"),
                "ContextMenu " + Expected(1, @"Tray-\S+"),
            ];
            Assert.True(expected.SequenceEqual(item.Calls), $"Expected {string.Join(", ", expected)} on {seen}");
            // The overflow is a popup somewhere: its expander stands for the item.
            Assert.True(hidden.Calls.SequenceEqual(["ContextMenu " + Expected(1, "TrayExpander")]), $"The hidden item, on {seen}");
            shell.Kill();
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    static Process StartShell(HeadlessCompositor comp, string bus, string settings, out ConcurrentQueue<string> output)
    {
        var shell = comp.Start(Shell, ["--no-notifications", "--no-desktop", "--no-theme-export", "--language", "en-US", "--tray-bus", bus, "--power-bus", bus],
            new Dictionary<string, string> { ["XDG_CONFIG_HOME"] = settings, ["DBUS_SYSTEM_BUS_ADDRESS"] = bus });
        var lines = output = new ConcurrentQueue<string>();
        shell.OutputDataReceived += (_, e) => lines.Enqueue(e.Data ?? "");
        shell.ErrorDataReceived += (_, e) => lines.Enqueue("stderr: " + e.Data);
        shell.BeginOutputReadLine();
        shell.BeginErrorReadLine();
        return shell;
    }

    /// <summary>
    /// The Tab key moves through the open overflow (settings, pin, close,
    /// and the items), and around in it; not through the panel behind it.
    /// </summary>
    [Fact]
    public async Task TheKeyboardReachesTheOverflowsItems()
    {
        var program = HeadlessCompositor.Program;
        Assert.SkipWhen(program is null, "No reika-comp: set REIKA_COMP, or build the reika-comp checkout beside this one.");
        Assert.SkipWhen(PrivateBus.Daemon is null, "No dbus-daemon.");
        var folder = Directory.CreateTempSubdirectory("reika-tray-").FullName;
        try
        {
            static string Tabs(int count) => string.Concat(Enumerable.Repeat("key tab\nwait 200\n", count));
            await using var bus = await PrivateBus.StartAsync();
            using var comp = await HeadlessCompositor.StartAsync(program, outputs: ["1000x700"],
                settings: $"""
                    version = 1

                    [privileged]
                    "{Shell}" = ["windows"]
                    """,
                script: $"""
                    wait 10000
                    click {1000 - ExpanderHorizontal} 680
                    wait 1500
                    {Tabs(4)}key return
                    wait 1000
                    {Tabs(5)}key return
                    wait 1000
                    key esc
                    wait 60000
                    """);
            using var shell = StartShell(comp, bus.Address, folder, out var lines);
            using var connection = new DBusConnection(bus.Address);
            await connection.ConnectAsync();
            var hidden = new Item(connection, "/hidden", "hidden-menu");
            var own = new Item(connection, "/own", "own-menu");
            await own.RegisterAsync();
            await hidden.RegisterAsync();
            var deadline = Stopwatch.StartNew();
            while (!lines.Any(l => l.Contains("tray overflow closed", StringComparison.Ordinal)) && deadline.Elapsed < Patience && !shell.HasExited)
                await Task.Delay(100, TestContext.Current.CancellationToken);

            var seen = $"The items: {string.Join(", ", own.Calls.Concat(hidden.Calls))}. Output:\n{string.Join('\n', lines)}";
            Assert.True(hidden.Calls.Count == 2 && hidden.Calls.All(c => c.StartsWith("Activate ", StringComparison.Ordinal)), seen);
            Assert.True(own.Calls.IsEmpty, seen);
            Assert.True(lines.Any(l => l.Contains("tray overflow closed", StringComparison.Ordinal)), "Not closed by Escape. " + seen);
            shell.Kill();
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    /// <summary>A program whose item has no menu for the tray: it shows its own.</summary>
    sealed class Item(DBusConnection connection, string path, string id) : IPathMethodHandler
    {
        /// <summary>What the shell asked for, and where.</summary>
        public ConcurrentQueue<string> Calls { get; } = new();

        public string Path => path;

        public bool HandlesChildPaths => false;

        public async Task RegisterAsync()
        {
            connection.AddMethodHandler(this);
            for (var tries = 0; ; tries++)
            {
                try
                {
                    await connection.CallMethodAsync(Register());
                    return;
                }
                catch (DBusErrorReplyException) when (tries < 200)
                {
                    await Task.Delay(100);
                }
            }
        }

        MessageBuffer Register()
        {
            using var writer = connection.GetMessageWriter();
            writer.WriteMethodCallHeader("org.kde.StatusNotifierWatcher", "/StatusNotifierWatcher",
                "org.kde.StatusNotifierWatcher", "RegisterStatusNotifierItem", "s");
            writer.WriteString(path);
            return writer.CreateMessage();
        }

        public ValueTask HandleMethodAsync(MethodContext context)
        {
            var member = context.Request.MemberAsString;
            if (member == "GetAll")
            {
                using var writer = context.CreateReplyWriter("a{sv}");
                writer.WriteDictionary(new Dictionary<string, VariantValue>
                {
                    ["Id"] = VariantValue.String(id),
                    ["Title"] = VariantValue.String(id),
                    ["Category"] = VariantValue.String("ApplicationStatus"),
                    ["Status"] = VariantValue.String(id == "own-menu" ? "Active" : "Passive"),
                    ["IconName"] = VariantValue.String(""),
                    ["ItemIsMenu"] = VariantValue.Bool(false),
                });
                context.Reply(writer.CreateMessage());
            }
            else if (context.Request.SignatureAsString == "ii")
            {
                var reader = context.Request.GetBodyReader();
                Calls.Enqueue(FormattableString.Invariant($"{member} {reader.ReadInt32()},{reader.ReadInt32()}"));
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
}
