// SPDX-FileCopyrightText: 2026 ReikaDE contributors
// SPDX-License-Identifier: GPL-3.0-or-later

using Reika.Services.Tray;
using Reika.Shell.Settings;

namespace Reika.Shell.Tray;

/// <summary>
/// The status items of other programs (StatusNotifierItem), hosted once
/// and shown on every full panel: on the session bus, and on another one
/// with <c>--tray-bus ADDRESS</c>; none with <c>--no-tray</c>.
/// </summary>
sealed class ShellTray
{
    readonly List<TrayHost> _hosts = [];

    /// <summary>The items in the order they came.</summary>
    public List<TrayItem> Items { get; } = [];

    /// <summary>An item came, went, or changed.</summary>
    public event EventHandler? Changed;

    public static ShellTray Start(string[] args)
    {
        var tray = new ShellTray();
        if (args.Contains("--no-tray"))
            return tray;
        if (Program.Option(args, "--tray-bus") is { } address)
            tray.Add("bus", address);
        else
            tray.Add("session", TrayHost.SessionBusAddress);
        return tray;
    }

    /// <summary>The ID its visibility is saved under: the item's own, else its name.</summary>
    public static string KeyOf(TrayItem item) => item.Id.Length > 0 ? item.Id : item.Name;

    /// <summary>Where an item goes, by the settings and its status.</summary>
    public static TrayPlace PlaceOf(TrayItem item)
    {
        var attention = item.Status == TrayItemStatus.NeedsAttention;
        return ShellHost.Settings.TrayVisibilityOf(KeyOf(item)) switch
        {
            TrayVisibility.Disabled => TrayPlace.Nowhere,
            TrayVisibility.Shown => TrayPlace.Panel,
            // An item asking for attention comes into the panel even when hidden.
            TrayVisibility.Hidden => attention ? TrayPlace.Panel : TrayPlace.Overflow,
            _ => item.Status == TrayItemStatus.Passive ? TrayPlace.Overflow : TrayPlace.Panel,
        };
    }

    void Add(string label, string? address)
    {
        if (address is null)
        {
            Log.Write($"tray[{label}]: no bus");
            return;
        }
        var host = new TrayHost(address, context: SynchronizationContext.Current);
        host.Diagnostic += (_, what) => Log.Write($"tray[{label}]: {what}");
        host.ItemAdded += (_, item) =>
        {
            Items.Add(item);
            item.Changed += OnItemChanged;
            Changed?.Invoke(this, EventArgs.Empty);
        };
        host.ItemRemoved += (_, item) =>
        {
            Items.Remove(item);
            item.Changed -= OnItemChanged;
            Changed?.Invoke(this, EventArgs.Empty);
        };
        _hosts.Add(host);
        _ = Started(label, host);
    }

    void OnItemChanged(object? sender, EventArgs e) => Changed?.Invoke(this, EventArgs.Empty);

    static async Task Started(string label, TrayHost host)
    {
        var started = await host.StartAsync();
        Log.Write($"tray[{label}]: {(started ? host.OwnsWatcher ? "started, the watcher" : "started, following the watcher" : "not started")}");
    }
}

/// <summary>Where a tray item shows.</summary>
enum TrayPlace
{
    Panel,
    Overflow,
    Nowhere,
}
