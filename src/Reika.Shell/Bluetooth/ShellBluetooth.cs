// SPDX-FileCopyrightText: 2026 ReikaDE contributors
// SPDX-License-Identifier: GPL-3.0-or-later

using Reika.Services.Bluetooth;
using Reika.Shell.Network;

namespace Reika.Shell.Bluetooth;

/// <summary>
/// The shell's Bluetooth service: BlueZ on the system bus, with the radio
/// switch of <see cref="ShellNetwork"/>. <c>--no-bluetooth</c> leaves it
/// out; <c>--bluetooth-bus ADDRESS</c> picks another bus (tests). Use on
/// the UI thread.
/// </summary>
static class ShellBluetooth
{
    /// <summary>BlueZ; null with <c>--no-bluetooth</c>.</summary>
    public static BluetoothService? Service { get; private set; }

    public static void Start(string[] args)
    {
        if (args.Contains("--no-bluetooth"))
            return;
        var service = new BluetoothService(Program.Option(args, "--bluetooth-bus"), SynchronizationContext.Current, ShellNetwork.Radios);
        service.Diagnostic += (_, what) => Log.Write($"bluetooth: {what}");
        Service = service;
        Log.Run(Started(service), "bluetooth");
    }

    static async Task Started(BluetoothService service)
    {
        if (!await service.StartAsync())
            Log.Write("bluetooth: not started");
    }

    public static void Stop()
    {
        if (Service is { } service)
            _ = service.DisposeAsync();
        Service = null;
    }
}
