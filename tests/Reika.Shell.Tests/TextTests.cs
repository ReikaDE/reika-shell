// SPDX-FileCopyrightText: 2026 ReikaDE contributors
// SPDX-License-Identifier: GPL-3.0-or-later

using System.Diagnostics;
using System.Reflection;
using Reika.Services.Tests;
using Reika.UI.Tests;
using Tmds.DBus.Protocol;

namespace Reika.Shell.Tests;

/// <summary>
/// The shell's surfaces in the pseudo-locale, with the toolkit's text check
/// (<c>REIKA_TEXT_AUDIT</c>): every text shown comes from the catalog or is
/// marked as data, and none is cut off. The panel, the launcher, the
/// calendar, the notification center, the desktop's and the panel's menus,
/// a notification card, and the power prompt, on a private bus. Set
/// <c>REIKA_SHOTS</c> to a folder to keep the list of texts, and
/// <c>REIKA_SHOTS_LANGUAGE</c> to check another language.
/// </summary>
public sealed class TextTests
{
    static readonly TimeSpan Patience = TimeSpan.FromSeconds(60);

    // The panel's middle at 1280x800, and its items' middles (the shell's
    // "layout:" line): the clock's point is on both languages' clocks; the
    // bell moves with the clock's width.
    const int Y = 778, Launcher = 22, Clock = 1235;

    static int Bell => Language == "ja-JP" ? 1168 : 1136;

    /// <summary>The pseudo-locale, or another language (cut-off text only) for its list of texts.</summary>
    internal static string Language =>
        Environment.GetEnvironmentVariable("REIKA_SHOTS_LANGUAGE") is { Length: > 0 } other ? other : "qps-ploc";

    static string Shell => Path.GetFullPath(typeof(TextTests).Assembly.GetCustomAttributes<AssemblyMetadataAttribute>()
        .Single(a => a.Key == "Shell").Value!);

    [Fact]
    public async Task EveryTextIsTranslatedAndFits()
    {
        var program = HeadlessCompositor.Program;
        Assert.SkipWhen(program is null, "No reika-comp: set REIKA_COMP, or build the reika-comp checkout beside this one.");
        Assert.SkipWhen(PrivateBus.Daemon is null, "No dbus-daemon.");

        await using var bus = await PrivateBus.StartAsync();
        var folder = Directory.CreateTempSubdirectory("reika-text-").FullName;
        try
        {
            // The session's stand-in, for the power prompt: does nothing.
            var session = Path.Combine(folder, "session");
            File.WriteAllText(session, "#!/bin/sh\n");
            File.SetUnixFileMode(session, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);

            using var comp = await HeadlessCompositor.StartAsync(program!, outputs: ["1280x800"],
                settings: $"""
                    version = 1

                    [privileged]
                    "{Path.GetFullPath(Shell)}" = ["windows"]
                    """,
                script: $"""
                    wait 8000
                    click {Launcher} {Y}
                    wait 2000
                    key esc
                    wait 1000
                    click {Bell} {Y}
                    wait 2000
                    key esc
                    wait 1000
                    click {Clock} {Y}
                    wait 2000
                    key esc
                    wait 1000
                    right-click 640 300
                    wait 2000
                    key esc
                    wait 1000
                    right-click 600 {Y}
                    wait 2000
                    key esc
                    wait 120000
                    """);
            var output = new List<string>();
            var shell = comp.Start(Shell, ["--no-tray", "--no-audio", "--no-polkit", "--no-power-key", "--language", Language,
                    "--notifications-bus", bus.Address, "--power-bus", bus.Address, "--session-command", session],
                new Dictionary<string, string> { ["REIKA_TEXT_AUDIT"] = "1" });
            shell.OutputDataReceived += (_, e) =>
            {
                if (e.Data is { } line)
                    lock (output)
                        output.Add(line);
            };
            shell.BeginOutputReadLine();
            try
            {
                await WaitFor(output, shell, l => l == "notifications: the server: this one");
                using (var connection = new DBusConnection(bus.Address))
                {
                    await connection.ConnectAsync();
                    // A program's own words are its data; the card's are the shell's.
                    await NotificationTests.NotifyAsync(connection, "Backup", 0, "Backup failed", "The disk is full.", urgency: 2);
                }
                // The script's menus and popups, then the power prompt.
                await Task.Delay(TimeSpan.FromSeconds(20), TestContext.Current.CancellationToken);
                Assert.Equal(0, PowerTests.PowerKey(bus.Address));
                await WaitFor(output, shell, l => l.StartsWith("power: open on", StringComparison.Ordinal));
                await Task.Delay(TimeSpan.FromSeconds(3), TestContext.Current.CancellationToken);

                string[] texts;
                lock (output)
                    texts = [.. output.Where(l => l.StartsWith("text: ", StringComparison.Ordinal))];
                if (Environment.GetEnvironmentVariable("REIKA_SHOTS") is { Length: > 0 } keep)
                    File.WriteAllLines(Path.Combine(keep, "shell-texts.txt"), texts);
                Assert.True(texts.Length > 40, string.Join('\n', texts));
                Assert.DoesNotContain(texts, l => l.StartsWith("text: cut ", StringComparison.Ordinal));
                if (Language == "qps-ploc")
                    Assert.DoesNotContain(texts, l => l.StartsWith("text: plain ", StringComparison.Ordinal));
                // The surfaces were seen: the card and the notification
                // center both show the summary; the popups are there.
                Assert.Equal(2, texts.Count(l => l.StartsWith("text: data ", StringComparison.Ordinal) && l.EndsWith(": Backup failed", StringComparison.Ordinal)));
                Assert.Contains(texts, l => l.Contains(" popup: ", StringComparison.Ordinal));
            }
            finally
            {
                if (!shell.HasExited)
                    shell.Kill();
                shell.WaitForExit();
                shell.Dispose();
            }
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    static async Task WaitFor(List<string> output, Process process, Func<string, bool> match)
    {
        var deadline = Stopwatch.StartNew();
        while (true)
        {
            lock (output)
            {
                if (output.Any(match))
                    return;
            }
            if (process.HasExited || deadline.Elapsed > Patience)
            {
                lock (output)
                    Assert.Fail($"Not seen. The shell said:\n{string.Join('\n', output)}");
            }
            await Task.Delay(100);
        }
    }
}
