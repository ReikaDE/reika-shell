// SPDX-FileCopyrightText: 2026 ReikaDE contributors
// SPDX-License-Identifier: GPL-3.0-or-later

using System.Diagnostics;
using System.Reflection;
using Reika.Services.Tests;
using Reika.UI.Tests;

namespace Reika.Shell.Tests;

/// <summary>
/// The power prompt in the headless compositor: the power key (as the
/// compositor's binding runs it) opens it, Enter runs the session's logout
/// (a stand-in script), and Esc closes it. A private bus with no logind:
/// never the machine's. Set <c>REIKA_SHOTS</c> to a folder to keep a screenshot.
/// </summary>
public sealed class PowerTests
{
    static readonly TimeSpan Patience = TimeSpan.FromSeconds(60);

    static string Shell => Path.GetFullPath(typeof(PowerTests).Assembly.GetCustomAttributes<AssemblyMetadataAttribute>()
        .Single(a => a.Key == "Shell").Value!);

    [Fact]
    public async Task ThePowerKeyOpensThePromptWhichActsAndCancels()
    {
        var program = HeadlessCompositor.Program;
        Assert.SkipWhen(program is null, "No reika-comp: set REIKA_COMP, or build the reika-comp checkout beside this one.");
        Assert.SkipWhen(PrivateBus.Daemon is null, "No dbus-daemon.");

        await using var bus = await PrivateBus.StartAsync();
        var folder = Directory.CreateTempSubdirectory("reika-power-").FullName;
        try
        {
            // The session's stand-in: writes what it was asked.
            var said = Path.Combine(folder, "said");
            var session = Path.Combine(folder, "session");
            File.WriteAllText(session, $"#!/bin/sh\necho \"$@\" >> '{said}'\n");
            File.SetUnixFileMode(session, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);

            var shots = Environment.GetEnvironmentVariable("REIKA_SHOTS") is { Length: > 0 } keep ? keep : folder;
            using var comp = await HeadlessCompositor.StartAsync(program!, outputs: ["1280x800"],
                settings: $"""
                    version = 1

                    [privileged]
                    "{Path.GetFullPath(Shell)}" = ["windows"]
                    """,
                script: $"""
                    wait 8000
                    screenshot {Path.Combine(shots, "power-prompt.png")}
                    wait 1000
                    key enter
                    wait 4000
                    key esc
                    wait 60000
                    """);
            var output = new List<string>();
            var shell = comp.Start(Shell, ["--no-tray", "--no-audio", "--no-polkit", "--no-power-key", "--language", "en-US",
                "--notifications-bus", bus.Address, "--power-bus", bus.Address, "--session-command", session]);
            shell.OutputDataReceived += (_, e) =>
            {
                if (e.Data is { } line)
                    lock (output)
                        output.Add(line);
            };
            shell.ErrorDataReceived += (_, e) =>
            {
                if (e.Data is { } line)
                    lock (output)
                        output.Add("stderr: " + line);
            };
            shell.BeginOutputReadLine();
            shell.BeginErrorReadLine();
            try
            {
                await WaitFor(output, shell, l => l == "notifications: the count is exported");

                // The key: the prompt offers to shut down; Enter does it now.
                Assert.Equal(0, PowerKey(bus.Address));
                await WaitFor(output, shell, l => l.StartsWith("power: open on HEADLESS-1 (the power key), Shutdown in 30 s", StringComparison.Ordinal));
                await WaitFor(output, shell, l => l == "power: Shutdown");
                await WaitFor(output, shell, l => l.StartsWith("power: closed (", StringComparison.Ordinal));
                Assert.Equal("logout --shutdown\n", File.ReadAllText(said));

                // Again, and Esc: nothing runs.
                Assert.Equal(0, PowerKey(bus.Address));
                await WaitFor(output, shell, l => l == "power: closed (canceled)");
                Assert.Equal("logout --shutdown\n", File.ReadAllText(said));

                // The key's setting: sleep, at once, through logind.
                var root = (string)typeof(HeadlessCompositor).GetField("_root", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(comp)!;
                var settings = Path.Combine(root, "config", "reika", "shell");
                Directory.CreateDirectory(settings);
                File.WriteAllText(Path.Combine(settings, "shell.toml"), "version = 1\n[power]\nkey = \"sleep\"\n");
                await WaitFor(output, shell, l => l == "settings: changed");
                Assert.Equal(0, PowerKey(bus.Address));
                await WaitFor(output, shell, l => l == "power: Sleep (the power key)");
                await WaitFor(output, shell, l => l.StartsWith("power: Sleep failed: ", StringComparison.Ordinal));
                Assert.DoesNotContain(output, l => l.StartsWith("power: open on", StringComparison.Ordinal) && output.IndexOf(l) > output.IndexOf("settings: changed"));

                // Nothing.
                File.WriteAllText(Path.Combine(settings, "shell.toml"), "version = 1\n[power]\nkey = \"nothing\"\n");
                await WaitFor(output, shell, l => l == "settings: changed" && output.LastIndexOf(l) > output.IndexOf("power: Sleep (the power key)"));
                Assert.Equal(0, PowerKey(bus.Address));
                await WaitFor(output, shell, l => l == "power: the power key does nothing (power.key)");

                // Shut down: logged out first, by the session.
                File.WriteAllText(Path.Combine(settings, "shell.toml"), "version = 1\n[power]\nkey = \"shutdown\"\n");
                await WaitFor(output, shell, l => l == "settings: changed" && output.LastIndexOf(l) > output.IndexOf("power: the power key does nothing (power.key)"));
                Assert.Equal(0, PowerKey(bus.Address));
                await WaitFor(output, shell, l => l == "power: Shutdown (the power key)");
                for (var i = 0; i < 100 && File.ReadAllText(said) == "logout --shutdown\n"; i++)
                    await Task.Delay(50, TestContext.Current.CancellationToken);
                Assert.Equal("logout --shutdown\nlogout --shutdown\n", File.ReadAllText(said));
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

    /// <summary>What the compositor's binding runs for the power key.</summary>
    internal static int PowerKey(string bus)
    {
        var start = new ProcessStartInfo(Shell) { RedirectStandardError = true, RedirectStandardOutput = true };
        foreach (var word in new[] { "--power-key", "--session-bus", bus })
            start.ArgumentList.Add(word);
        using var key = Process.Start(start)!;
        Assert.True(key.WaitForExit(TimeSpan.FromSeconds(20)), "reika-shell --power-key did not end");
        return key.ExitCode;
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
