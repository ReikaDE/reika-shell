// SPDX-FileCopyrightText: 2026 ReikaDE contributors
// SPDX-License-Identifier: GPL-3.0-or-later

using System.Diagnostics;
using System.Reflection;
using Reika.Services.Tests;
using Reika.UI.Tests;
using Tmds.DBus.Protocol;

namespace Reika.Shell.Tests;

/// <summary>
/// The volume and power applets in the headless compositor, with a private
/// PipeWire, stand-ins for UPower, power-profiles-daemon, and logind on a
/// private bus, and a fake backlight. Never the session's audio or the
/// machine's bus. Set <c>REIKA_SHOTS</c> to a folder to keep screenshots,
/// and <c>REIKA_SHOTS_LANGUAGE</c> and <c>REIKA_SHOTS_THEME</c> to see them in another.
/// </summary>
public sealed class AppletTests
{
    static readonly TimeSpan Patience = TimeSpan.FromSeconds(60);

    // At 1280x800 the panel's middle is at y 778. Reika's own items, from
    // the clock inward: the bell, the battery, the volume, 28 px wide; the
    // points fit both the English clock and the wider Japanese one.
    const int Y = 778, Volume = 1117, Battery = 1147, Near = 8;

    // The applets' footer links: 340 px wide popups whose right edge is
    // 4 px left of their button's, 8 px above the panel; a link starts
    // 26 px in, 100 px wide.
    const int LinkY = 735, SoundLink = 860, PowerLink = 890;

    static string Shell => Path.GetFullPath(typeof(AppletTests).Assembly.GetCustomAttributes<AssemblyMetadataAttribute>()
        .Single(a => a.Key == "Shell").Value!);

    [Fact]
    public async Task TheVolumeAndPowerAppletsOpenAndAct()
    {
        var program = HeadlessCompositor.Program;
        Assert.SkipWhen(program is null, "No reika-comp: set REIKA_COMP, or build the reika-comp checkout beside this one.");
        Assert.SkipWhen(PrivateBus.Daemon is null, "No dbus-daemon.");
        Assert.SkipWhen(!PrivateAudio.Available, "No PipeWire, WirePlumber, or pactl.");

        await using var bus = await PrivateBus.StartAsync();
        using var standIns = new DBusConnection(bus.Address);
        await standIns.ConnectAsync();
        await PowerStandIns.LaptopAsync(standIns);

        await using var audio = await PrivateAudio.StartAsync();
        await audio.AddDevicesAsync();
        audio.Pactl("load-module", "module-null-sink", "sink_name=phones", "sink_properties=device.description=Headphones");
        audio.Pactl("set-sink-volume", "test_out", "62%");
        audio.Play("Tracks");

        var sysfs = Directory.CreateTempSubdirectory("reika-backlight-").FullName;
        try
        {
            var device = Directory.CreateDirectory(Path.Combine(sysfs, "intel_backlight")).FullName;
            File.WriteAllText(Path.Combine(device, "type"), "raw\n");
            File.WriteAllText(Path.Combine(device, "max_brightness"), "19200\n");
            File.WriteAllText(Path.Combine(device, "actual_brightness"), "15360\n");

            var shots = Environment.GetEnvironmentVariable("REIKA_SHOTS") is { Length: > 0 } keep ? keep : sysfs;
            using var comp = await HeadlessCompositor.StartAsync(program!, outputs: ["1280x800"],
                settings: $"""
                    version = 1

                    [privileged]
                    "{Resolved(Shell)}" = ["windows"]
                    """,
                script: $"""
                    wait 6000
                    click {Volume} {Y}
                    wait 1500
                    screenshot {Path.Combine(shots, "volume.png")}
                    wait 500
                    key esc
                    wait 800
                    click {Battery} {Y}
                    wait 1500
                    screenshot {Path.Combine(shots, "power.png")}
                    wait 500
                    key esc
                    wait 800
                    middle-click {Volume} {Y}
                    wait 1500
                    click {Volume} {Y}
                    wait 1500
                    screenshot {Path.Combine(shots, "volume-link.png")}
                    wait 500
                    click {SoundLink} {LinkY}
                    wait 1500
                    click {Battery} {Y}
                    wait 1500
                    screenshot {Path.Combine(shots, "power-link.png")}
                    wait 500
                    click {PowerLink} {LinkY}
                    wait 1500
                    right-click 640 {Y}
                    wait 1000
                    screenshot {Path.Combine(shots, "panel-menu.png")}
                    wait 500
                    key down
                    key return
                    wait 1000
                    right-click 900 300
                    wait 1000
                    screenshot {Path.Combine(shots, "desktop-menu.png")}
                    wait 500
                    key down
                    key return
                    wait 1000
                    right-click 900 300
                    wait 1000
                    key down
                    key down
                    key return
                    wait 60000
                    """);
            var output = new List<string>();
            // For screenshots: REIKA_SHOTS_LANGUAGE and REIKA_SHOTS_THEME.
            string[] look = [
                "--language", Environment.GetEnvironmentVariable("REIKA_SHOTS_LANGUAGE") is { Length: > 0 } language ? language : "en-US",
                .. Environment.GetEnvironmentVariable("REIKA_SHOTS_THEME") is { Length: > 0 } theme ? new[] { "--theme", theme } : []];
            // The settings app: a stand-in that notes what it is asked.
            var opened = Path.Combine(sysfs, "opened");
            var settings = Path.Combine(sysfs, "reika-settings");
            File.WriteAllText(settings, $"#!/bin/sh\necho \"$*\" >> '{opened}'\n");
            File.SetUnixFileMode(settings, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
            var shell = comp.Start(Shell, ["--no-tray", "--no-notifications", "--settings", settings, .. look,
                "--audio-server", audio.Server, "--power-bus", bus.Address, "--backlights", sysfs]);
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
                // Where the script clicks.
                var layout = await WaitFor(output, shell, l => l.StartsWith("panel HEADLESS-1: layout: ", StringComparison.Ordinal) && l.Contains("Volume ", StringComparison.Ordinal) && l.Contains("Battery ", StringComparison.Ordinal));
                Assert.True(Within(layout, "Volume", Volume) && Within(layout, "Battery", Battery), $"The buttons moved: {layout}");

                await WaitFor(output, shell, l => l == "panel HEADLESS-1: audio opened");
                await WaitFor(output, shell, l => l == "panel HEADLESS-1: audio closed");
                await WaitFor(output, shell, l => l == "panel HEADLESS-1: power opened");
                await WaitFor(output, shell, l => l == "panel HEADLESS-1: power closed");
                // The middle click mutes the output, and the OSD shows it.
                await WaitFor(output, shell, l => l == "osd: volume 62 muted");
                Assert.Contains("Mute: yes", audio.Pactl("get-sink-mute", "test_out"), StringComparison.Ordinal);

                // The links: the applets' footers, the panel's menu, and the
                // desktop's two items. Each closes its applet or menu.
                foreach (var page in new[] { "sound", "power", "panel", "appearance", "displays" })
                    await WaitFor(output, shell, l => l == $"settings: open {page}");
                await WaitFor(output, shell, l => l == "panel HEADLESS-1: panel menu closed");
                Assert.Equal(
                    ["--page sound", "--page power", "--page panel", "--page appearance", "--page displays"],
                    await Lines(opened, 5));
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
            Directory.Delete(sysfs, recursive: true);
        }
    }

    /// <summary>A button's center in a layout line is within reach of where the script clicks.</summary>
    static bool Within(string layout, string button, int x)
    {
        var at = System.Text.RegularExpressions.Regex.Match(layout, $@"\b{button} (\d+),(\d+)");
        return at.Success && Math.Abs(int.Parse(at.Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture) - x) <= Near;
    }

    static async Task<string> WaitFor(List<string> output, Process process, Func<string, bool> match)
    {
        var deadline = Stopwatch.StartNew();
        while (true)
        {
            lock (output)
                if (output.FirstOrDefault(match) is { } found)
                    return found;
            if (deadline.Elapsed > Patience || process.HasExited)
            {
                lock (output)
                    Assert.Fail($"Not seen in time. Output:\n{string.Join('\n', output)}");
            }
            await Task.Delay(100, TestContext.Current.CancellationToken);
        }
    }

    /// <summary>A file's lines, once it has this many (programs start on their own time).</summary>
    static async Task<string[]> Lines(string path, int count)
    {
        var deadline = Stopwatch.StartNew();
        while (true)
        {
            var lines = File.Exists(path) ? File.ReadAllLines(path) : [];
            if (lines.Length >= count || deadline.Elapsed > Patience)
                return lines;
            await Task.Delay(100, TestContext.Current.CancellationToken);
        }
    }

    static string Resolved(string path)
    {
        var file = new FileInfo(path);
        return file.ResolveLinkTarget(returnFinalTarget: true)?.FullName ?? file.FullName;
    }
}
