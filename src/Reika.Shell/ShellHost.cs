// SPDX-FileCopyrightText: 2026 ReikaDE contributors
// SPDX-License-Identifier: GPL-3.0-or-later

using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Threading;
using Reika.Config;
using Reika.Desktop;
using Reika.Shell.Panels;
using Reika.Shell.Settings;
using Reika.Shell.Surfaces;
using Reika.UI.Theme;

namespace Reika.Shell;

/// <summary>
/// What every panel shares: the settings, the programs and their icons,
/// the order of the task buttons; and the panels themselves, one for each
/// screen that should have one.
/// </summary>
static class ShellHost
{
    static readonly Dictionary<string, PanelWindow> Panels = new(StringComparer.Ordinal);
    static readonly Dictionary<string, Desktop.DesktopWindow> Desktops = new(StringComparer.Ordinal);
    static ConfigWatcher? _watcher;
    // Kept, or the handlers go with them.
    static PosixSignalRegistration[] _signals = [];

    /// <summary>The settings as they are now.</summary>
    public static ShellSettings Settings { get; private set; } = new();

    /// <summary>Raised on the UI thread after the settings changed.</summary>
    public static event EventHandler? SettingsChanged;

    /// <summary>The installed programs, for names and icons.</summary>
    public static Applications Apps { get; private set; } = null!;

    /// <summary>Icons of the configured theme, light or dark as the appearance.</summary>
    public static Icons Icons { get; private set; } = null!;

    /// <summary>File types, for the desktop's icons.</summary>
    public static Desktop.Mime Mime { get; private set; } = null!;

    // Kept for the shell's life.
    static ApplicationsWatcher? _applications;

    /// <summary>Raised after <see cref="Icons"/> was replaced.</summary>
    public static event EventHandler? IconsChanged;

    /// <summary>The order of the task buttons, shared by every panel.</summary>
    public static TaskOrder Order { get; } = new();

    /// <summary>Other programs' status items.</summary>
    public static Tray.ShellTray Tray { get; private set; } = null!;

    /// <summary>
    /// Saves an item's visibility in the user's settings, and applies it at
    /// once (the watcher reads the file again a little later).
    /// </summary>
    public static void SetTrayVisibility(string id, TrayVisibility visibility)
    {
        if (Settings.TrayVisibilityOf(id) == visibility)
            return;
        var map = new Dictionary<string, TrayVisibility>(Settings.TrayVisibility, StringComparer.Ordinal) { [id] = visibility };
        Settings = Settings with { TrayVisibility = map };
        Log.Write($"settings: tray item {id} {TrayVisibilityFile.Name(visibility)}");
        try
        {
            TrayVisibilityFile.Save(ShellSettings.Layers, id, visibility);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ConfigException)
        {
            Log.Write($"settings: saving: {e.Message}");
        }
        SettingsChanged?.Invoke(null, EventArgs.Empty);
    }

    /// <summary>
    /// Saves the launcher's favorites in the user's settings, and applies
    /// them at once.
    /// </summary>
    public static void SetFavorites(IReadOnlyList<string> favorites)
    {
        if (Settings.Favorites.SequenceEqual(favorites, StringComparer.Ordinal))
            return;
        Settings = Settings with { Favorites = favorites };
        Log.Write($"settings: favorites {string.Join(", ", favorites)}");
        Save("launcher", "favorites", ConfigEditor.Array(favorites));
    }

    /// <summary>Keeps what is copied, or stops and forgets it, now and in the user's <c>shell.toml</c>.</summary>
    public static void SetClipboardHistory(bool keep)
    {
        if (Settings.ClipboardHistory == keep)
            return;
        Settings = Settings with { ClipboardHistory = keep };
        Log.Write($"settings: clipboard history {(keep ? "on" : "off")}");
        Save("clipboard", "history", ConfigEditor.Bool(keep));
    }

    static void Save(string section, string key, string value)
    {
        try
        {
            SettingsFile.Save(ShellSettings.Layers, section, key, value);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ConfigException)
        {
            Log.Write($"settings: saving: {e.Message}");
        }
        SettingsChanged?.Invoke(null, EventArgs.Empty);
    }

    static Launcher.LauncherWindow? _launcher;

    /// <summary>The screen the launcher is open on; null while it is closed.</summary>
    public static string? LauncherOutput => _launcher?.OutputName;

    /// <summary>Raised when the launcher opens or closes.</summary>
    public static event EventHandler? LauncherChanged;

    /// <summary>
    /// Opens the launcher on this screen, or closes it when it is open
    /// there; open on another screen, it moves.
    /// </summary>
    public static void ToggleLauncher(string output)
    {
        var wasHere = _launcher?.OutputName == output;
        CloseLauncher();
        if (wasHere || ShellOutputs.Current.All(o => o.Name != output))
            return;
        Clipboard.ClipboardHost.Close();
        var window = new Launcher.LauncherWindow(output);
        _launcher = window;
        window.Closed += (_, _) =>
        {
            // Closed by the compositor (the screen went away) too.
            if (_launcher != window)
                return;
            _launcher = null;
            LauncherChanged?.Invoke(null, EventArgs.Empty);
        };
        window.Show();
        LauncherChanged?.Invoke(null, EventArgs.Empty);
    }

    /// <summary>Closes the launcher, if it is open.</summary>
    public static void CloseLauncher()
    {
        if (_launcher is not { } window)
            return;
        _launcher = null;
        window.Close();
        LauncherChanged?.Invoke(null, EventArgs.Empty);
    }

    /// <summary>A screen's wallpaper once more, sharing the desktop's image; null without a desktop there.</summary>
    public static Avalonia.Controls.Control? WallpaperOf(string output) =>
        Desktops.TryGetValue(output, out var desktop) ? desktop.WallpaperCopy() : null;

    /// <summary>The panels by output name.</summary>
    public static IReadOnlyDictionary<string, PanelWindow> All => Panels;

    public static async Task StartAsync(string[] args)
    {
        Settings = LoadSettings();
        Tray = Shell.Tray.ShellTray.Start(args);
        Notifications.NotificationCenter.Start(args);
        var environment = XdgEnvironment.FromProcess();
        Apps = Applications.Load(environment);
        Mime = Desktop.Mime.Load(environment.AllDataDirs);
        Icons = new Icons(new IconLookup(environment, Settings.IconTheme, Appearance.Current.Dark));
        // Programs installed or removed while the shell runs: the launcher
        // reads Apps each time it opens. Their icons may be new too.
        _applications = new ApplicationsWatcher(environment, () =>
        {
            // Read here, off the UI thread; swapped there.
            var apps = Applications.Load(environment);
            var mime = Desktop.Mime.Load(environment.AllDataDirs);
            Dispatcher.UIThread.Post(() =>
            {
                Apps = apps;
                Mime = mime;
                Log.Write($"applications: read again, {apps.All.Count}");
                ReplaceIcons();
            });
        });
        // The theme can change while the shell runs; the event comes on the
        // watcher's thread.
        Appearance.Changed += (_, theme) => Dispatcher.UIThread.Post(() =>
        {
            Log.Write($"theme: {theme.Id}");
            ReplaceIcons();
        });
        Appearance.Follow();
        ThemeExport.Start(args);

        _watcher = new ConfigWatcher(ShellSettings.Layers);
        _watcher.Changed += (_, _) => Dispatcher.UIThread.Post(Reload);

        if (!ShellWindow.IsSupported)
        {
            Log.Write("shell: the compositor offers no layer shell");
            Exit(1);
            return;
        }
        ShellWindows.Lost += (_, _) =>
        {
            Log.Write("shell: the compositor went away");
            Exit(0);
        };
        // systemd stops the shell with SIGTERM at logout, and a stop is no
        // failure: the shell ends as it does when the compositor goes,
        // with status 0, rather than the runtime's 143.
        _signals = [EndOn(PosixSignal.SIGTERM), EndOn(PosixSignal.SIGINT)];
        await Task.WhenAll(ShellOutputs.WhenKnownAsync(), ShellWindows.WhenKnownAsync());
        Log.Write($"shell: window list {(ShellWindows.HasWindowList ? "yes" : "no")}, "
            + $"desktops {(ShellWindows.HasDesktops ? "yes" : "no")}, primary {ShellWindows.PrimaryOutput ?? "(none)"}");
        Order.Update(ShellWindows.Windows);
        TaskFocus.Update(ShellWindows.Windows);
        // Before the task bars: they read both.
        ShellWindows.WindowsChanged += (_, _) =>
        {
            Order.Update(ShellWindows.Windows);
            TaskFocus.Update(ShellWindows.Windows);
        };
        ShellOutputs.Changed += (_, _) => Reconcile();
        // After the desktops are known: the first list shows no OSD.
        SettingsApp.Start(args);
        Audio.ShellAudio.Start(args);
        Power.ShellPower.Start(args);
        ShellTime.Start(args);
        Network.ShellNetwork.Start(args);
        // After the network, whose radio switch it uses.
        Bluetooth.ShellBluetooth.Start(args);
        Power.PowerHost.Start(args);
        Auth.AuthHost.Start(args, Power.PowerHost.Logins);
        Osd.OsdHost.Start(args);
        // Meta, on the screen under the pointer.
        ShellWindows.LauncherRequested += (_, output) => ToggleLauncher(output);
        Switcher.SwitcherHost.Start();
        Overview.OverviewHost.Start();
        Snapping.SnapMenuHost.Start();
        Clipboard.ClipboardHost.Start();
        ShellWindows.PrimaryOutputChanged += (_, _) => Reconcile();
        Reconcile();
    }

    static ShellSettings LoadSettings()
    {
        try
        {
            return ShellSettings.Load(ShellSettings.Layers, p => Log.Write($"settings: {p}"));
        }
        catch (ConfigException e)
        {
            Log.Write($"settings: {e.Message}");
            return new ShellSettings();
        }
    }

    static void Reload()
    {
        var next = LoadSettings();
        if (next.Equals(Settings))
            return;
        var theme = next.IconTheme != Settings.IconTheme;
        Settings = next;
        Log.Write("settings: changed");
        if (theme)
            ReplaceIcons();
        SettingsChanged?.Invoke(null, EventArgs.Empty);
        Reconcile();
    }

    static void ReplaceIcons()
    {
        Icons = new Icons(new IconLookup(Apps.Environment, Settings.IconTheme, Appearance.Current.Dark));
        IconsChanged?.Invoke(null, EventArgs.Empty);
    }

    /// <summary>The output the full panel is on: the compositor's primary, else the first.</summary>
    public static string? Primary
    {
        get
        {
            var outputs = ShellOutputs.Current;
            if (ShellWindows.PrimaryOutput is { } p && outputs.Any(o => o.Name == p))
                return p;
            return outputs.Count > 0 ? outputs[0].Name : null;
        }
    }

    /// <summary>
    /// Makes, changes, and closes desktops and panels so each output has
    /// the ones it should.
    /// </summary>
    static void Reconcile()
    {
        var primary = Primary;
        ReconcileDesktops(primary);
        var wanted = new Dictionary<string, PanelRole>(StringComparer.Ordinal);
        foreach (var output in ShellOutputs.Current)
        {
            PanelRole? role = output.Name == primary ? PanelRole.Primary : Settings.OtherScreens switch
            {
                OtherScreens.Tasks => PanelRole.Tasks,
                OtherScreens.Full => PanelRole.Full,
                _ => null,
            };
            if (role is { } r)
                wanted[output.Name] = r;
        }
        foreach (var (name, panel) in Panels.ToList())
        {
            if (!wanted.TryGetValue(name, out var role) || role != panel.Role
                || panel.Edge != Settings.Edge || panel.Thickness != Settings.Thickness
                || panel.AutoHide != Settings.AutoHide)
            {
                Panels.Remove(name);
                panel.Close();
            }
        }
        foreach (var (name, role) in wanted)
        {
            if (Panels.ContainsKey(name))
                continue;
            var panel = new PanelWindow(name, role);
            Panels[name] = panel;
            panel.Closed += (_, _) =>
            {
                if (Panels.TryGetValue(name, out var p) && p == panel)
                {
                    // Closed by the compositor while it should be there: again.
                    Panels.Remove(name);
                    Dispatcher.UIThread.Post(Reconcile);
                }
            };
            panel.Show();
            Log.Write($"panel {name}: {role.ToString().ToLowerInvariant()}");
        }
    }

    /// <summary>A desktop on every output; the primary one has the icons.</summary>
    static void ReconcileDesktops(string? primary)
    {
        if (Program.Options.Contains("--no-desktop"))
            return;
        var outputs = ShellOutputs.Current.Select(o => o.Name).ToHashSet(StringComparer.Ordinal);
        foreach (var (name, desktop) in Desktops.ToList())
        {
            if (!outputs.Contains(name) || desktop.Primary != (name == primary)
                || desktop.HasIcons != (name == primary && Settings.DesktopIcons))
            {
                Desktops.Remove(name);
                desktop.Close();
            }
        }
        foreach (var name in outputs)
        {
            if (Desktops.ContainsKey(name))
                continue;
            var desktop = new Desktop.DesktopWindow(name, name == primary, name == primary && Settings.DesktopIcons);
            Desktops[name] = desktop;
            desktop.Closed += (_, _) =>
            {
                if (Desktops.TryGetValue(name, out var d) && d == desktop)
                {
                    Desktops.Remove(name);
                    Dispatcher.UIThread.Post(Reconcile);
                }
            };
            desktop.Show();
        }
    }

    static PosixSignalRegistration EndOn(PosixSignal signal) => PosixSignalRegistration.Create(signal, context =>
    {
        context.Cancel = true;
        Dispatcher.UIThread.Post(() =>
        {
            Log.Write($"shell: ending on {context.Signal}");
            Exit(0);
        });
    });

    static void Exit(int code)
    {
        Auth.AuthHost.Stop();
        Osd.OsdHost.Stop();
        Audio.ShellAudio.Stop();
        Power.ShellPower.Stop();
        ShellTime.Stop();
        Bluetooth.ShellBluetooth.Stop();
        Network.ShellNetwork.Stop();
        Notifications.NotificationCenter.Stop();
        if (Application.Current?.ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
            desktop.Shutdown(code);
    }
}
