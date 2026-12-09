// SPDX-FileCopyrightText: 2026 ReikaDE contributors
// SPDX-License-Identifier: GPL-3.0-or-later

using Reika.Services.Power;

namespace Reika.Shell.Power;

/// <summary>
/// The shell's power services, shared by the OSD and the battery applet:
/// UPower, power-profiles-daemon, and logind on the system bus, and the
/// screen's backlight in sysfs. <c>--no-power</c> leaves the bus out;
/// <c>--power-bus ADDRESS</c> picks another bus (tests); <c>--backlights
/// ROOT</c> another sysfs folder. Use on the UI thread.
/// </summary>
static class ShellPower
{
    /// <summary>The services on the system bus; null with <c>--no-power</c>.</summary>
    public static PowerService? Service { get; private set; }

    /// <summary>The screen's backlight; its device is null without one.</summary>
    public static BacklightWatcher Backlight { get; private set; } = null!;

    public static void Start(string[] args)
    {
        Backlight = Program.Option(args, "--backlights") is { } root
            ? new BacklightWatcher(SynchronizationContext.Current, root)
            : new BacklightWatcher(SynchronizationContext.Current);
        Log.Write(Backlight.Start() ? $"backlight: {Backlight.Device}, {Backlight.Level} %" : "backlight: none");
        if (args.Contains("--no-power"))
            return;
        var service = new PowerService(Program.Option(args, "--power-bus"), SynchronizationContext.Current);
        service.Diagnostic += (_, what) => Log.Write($"power: {what}");
        Service = service;
        Log.Run(Started(service), "power");
    }

    static async Task Started(PowerService service)
    {
        if (!await service.StartAsync())
            Log.Write("power: not started");
    }

    /// <summary>Sets the screen's brightness in percent, through logind.</summary>
    public static void SetBrightness(int percent)
    {
        if (Service is not { } service || Backlight.Device is not { } device || Backlight.Raw(percent) is not { } raw)
            return;
        Log.Run(service.SetBacklightAsync(device, raw), "brightness");
    }

    public static void Stop()
    {
        if (Service is { } service)
            _ = service.DisposeAsync();
        Service = null;
        Backlight?.Dispose();
    }
}
