// SPDX-FileCopyrightText: 2026 ReikaDE contributors
// SPDX-License-Identifier: GPL-3.0-or-later

using System.Diagnostics;
using Reika.Config;
using Reika.Desktop;
using Reika.UI.Theme;

namespace Reika.Shell;

/// <summary>
/// Tells other toolkits whether Reika's theme is dark, when the shell
/// starts and on every change of <c>[appearance] theme</c>, through
/// GSettings' <c>org.gnome.desktop.interface</c>:
/// <list type="bullet">
/// <item><c>color-scheme</c>, <c>prefer-dark</c> or <c>prefer-light</c>,
/// which the <c>gtk</c> portal serves as <c>org.freedesktop.appearance
/// color-scheme</c> (GTK 4 and libadwaita, Qt 6 with its portal theme,
/// Chromium and Electron, Firefox);</item>
/// <item><c>gtk-theme</c>, which GTK 3, and GTK 4 without libadwaita, follow
/// (they do not read <c>color-scheme</c>): <c>Adwaita</c> or
/// <c>Adwaita-dark</c>, or a theme the user chose and its own dark variant
/// when both are installed (<c>Breeze</c> and <c>Breeze-Dark</c>). A theme
/// without one stays.</item>
/// </list>
/// It also gives <c>[titlebar] buttons</c> to
/// <c>org.gnome.desktop.wm.preferences button-layout</c> (as
/// <c>:minimize,maximize,close</c>), when the shell starts and when the
/// setting changes: GTK 3 and 4 read it as <c>gtk-decoration-layout</c>,
/// directly or through the portal, and Chromium and Electron take GTK's.
/// And the compositor's <c>[cursor]</c> to <c>cursor-theme</c> and
/// <c>cursor-size</c>, which GTK follows while it runs; reset when the
/// compositor's settings leave the cursor to the session.
/// Only into Reika's own dconf database: the session's <c>DCONF_PROFILE</c>
/// must write to another database than the user's, which other desktops
/// read; otherwise nothing is written.
/// </summary>
/// <remarks>
/// Options: <c>--no-theme-export</c>; for tests, <c>--dconf-profile PATH</c>
/// and <c>--theme-bus ADDRESS</c> (the bus that <c>gsettings</c> reaches
/// dconf on).
/// </remarks>
static class ThemeExport
{
    const string Schema = "org.gnome.desktop.interface";
    const string WindowSchema = "org.gnome.desktop.wm.preferences";

    static readonly SemaphoreSlim Gate = new(1, 1);
    static string? _profile;
    static string? _bus;
    static bool? _exported;
    static string? _buttonsExported;
    static readonly Lock CursorGate = new();
    static CompositorCursor? _cursorExported;
    static ConfigWatcher? _cursorWatcher;

    public static void Start(string[] args)
    {
        if (args.Contains("--no-theme-export"))
            return;
        _profile = Program.Option(args, "--dconf-profile") ?? Environment.GetEnvironmentVariable("DCONF_PROFILE");
        _bus = Program.Option(args, "--theme-bus");
        if (WritableDatabase(_profile) is not { } database)
        {
            Log.Write("theme: not exported: without Reika's dconf profile, GSettings would change the user's own database, which other desktops read");
            return;
        }
        Log.Write($"theme: exported to dconf's {database} database");
        Appearance.Changed += (_, theme) => Export(theme.Dark);
        Export(Appearance.Current.Dark);
        ShellHost.SettingsChanged += (_, _) => ExportButtons(ShellHost.Settings.TitleButtons);
        ExportButtons(ShellHost.Settings.TitleButtons);
        _cursorWatcher = new ConfigWatcher(CompositorCursor.Layers);
        _cursorWatcher.Changed += (_, _) => ExportCursor(CompositorCursor.Read());
        ExportCursor(CompositorCursor.Read());
    }

    static void ExportCursor(CompositorCursor cursor)
    {
        lock (CursorGate)
        {
            if (_cursorExported == cursor)
                return;
            _cursorExported = cursor;
        }
        Log.Run(ExportCursorAsync(cursor), "theme");
    }

    static async Task ExportCursorAsync(CompositorCursor cursor)
    {
        await Gate.WaitAsync();
        try
        {
            var said = new List<string>();
            async Task Key(string key, string? value)
            {
                var current = (await GSettingsAsync("get", Schema, key)).Trim();
                if (value is null)
                {
                    await GSettingsAsync("reset", Schema, key);
                    said.Add($"{key} as the session's");
                }
                else if (Unquote(current) != value)
                {
                    await GSettingsAsync("set", Schema, key, value);
                    said.Add($"{key} {value}");
                }
            }
            await Key("cursor-theme", cursor.Theme);
            await Key("cursor-size", cursor.Size?.ToString(System.Globalization.CultureInfo.InvariantCulture));
            Log.Write($"cursor: {(said.Count == 0 ? "nothing to change" : string.Join(", ", said))}");
        }
        catch (Exception e) when (e is InvalidOperationException or System.ComponentModel.Win32Exception or TimeoutException)
        {
            Log.Write($"cursor: not exported: {e.Message}");
            lock (CursorGate)
                _cursorExported = null;
        }
        finally
        {
            Gate.Release();
        }
    }

    /// <summary>GTK's button layout for these title buttons: all on the right.</summary>
    internal static string ButtonLayout(string buttons) => ":" + buttons;

    static void ExportButtons(string buttons)
    {
        if (_buttonsExported == buttons)
            return;
        _buttonsExported = buttons;
        Log.Run(ExportButtonsAsync(buttons), "theme");
    }

    static async Task ExportButtonsAsync(string buttons)
    {
        await Gate.WaitAsync();
        try
        {
            var layout = ButtonLayout(buttons);
            if (Unquote(await GSettingsAsync("get", WindowSchema, "button-layout")) == layout)
            {
                Log.Write($"title buttons: {layout}: nothing to change");
                return;
            }
            await GSettingsAsync("set", WindowSchema, "button-layout", $"'{layout}'");
            Log.Write($"title buttons: {layout}");
        }
        catch (Exception e) when (e is InvalidOperationException or System.ComponentModel.Win32Exception or TimeoutException)
        {
            Log.Write($"title buttons: not exported: {e.Message}");
            _buttonsExported = null;
        }
        finally
        {
            Gate.Release();
        }
    }

    /// <summary>The database a dconf profile writes to; null for the user's own, or none.</summary>
    internal static string? WritableDatabase(string? profile)
    {
        if (string.IsNullOrEmpty(profile))
            return null;
        // A name, not a path, is /etc/dconf/profile/NAME.
        var path = profile.Contains('/', StringComparison.Ordinal) ? profile : Path.Combine("/etc/dconf/profile", profile);
        string[] lines;
        try
        {
            lines = File.ReadAllLines(path);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return null;
        }
        // The first database is the one written to.
        var first = lines.Select(l => l.Trim()).FirstOrDefault(l => l.Length > 0 && !l.StartsWith('#'));
        if (first is null || !first.StartsWith("user-db:", StringComparison.Ordinal))
            return null;
        var name = first["user-db:".Length..].Trim();
        return name.Length == 0 || name == "user" ? null : name;
    }

    /// <summary>GTK's theme for this choice; null to leave the current one.</summary>
    /// <param name="current">The theme now.</param>
    /// <param name="dark">Whether Reika's theme is dark.</param>
    /// <param name="installed">Whether a theme of this name is installed (Adwaita's are built in).</param>
    internal static string? GtkTheme(string current, bool dark, Func<string, bool> installed)
    {
        string? wanted;
        if (current is "Adwaita" or "Adwaita-dark" or "")
            wanted = dark ? "Adwaita-dark" : "Adwaita";
        else
        {
            // A theme and its dark variant, named NAME and NAME-Dark (or -dark).
            var light = current;
            foreach (var suffix in (string[])["-Dark", "-dark"])
                if (current.EndsWith(suffix, StringComparison.Ordinal) && installed(current[..^suffix.Length]))
                    light = current[..^suffix.Length];
            var darker = new[] { light + "-Dark", light + "-dark" }.FirstOrDefault(installed);
            if (darker is null || !installed(light))
                return null;
            wanted = dark ? darker : light;
        }
        return current == wanted ? null : wanted;
    }

    /// <summary>Whether a GTK theme is installed where GTK looks: ~/.themes, and <c>themes</c> in the data folders.</summary>
    static bool Installed(string name)
    {
        if (name.Length == 0 || name.Contains('/', StringComparison.Ordinal) || name is "." or "..")
            return false;
        var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        var dataHome = Environment.GetEnvironmentVariable("XDG_DATA_HOME") is { Length: > 0 } h ? h : Path.Combine(home, ".local/share");
        var dataDirs = (Environment.GetEnvironmentVariable("XDG_DATA_DIRS") is { Length: > 0 } d ? d : "/usr/local/share:/usr/share")
            .Split(':', StringSplitOptions.RemoveEmptyEntries);
        return new[] { Path.Combine(home, ".themes"), Path.Combine(dataHome, "themes") }
            .Concat(dataDirs.Select(dir => Path.Combine(dir, "themes")))
            .Any(dir => Directory.Exists(Path.Combine(dir, name, "gtk-3.0")) || Directory.Exists(Path.Combine(dir, name, "gtk-4.0")));
    }

    static void Export(bool dark)
    {
        if (_exported == dark)
            return;
        _exported = dark;
        Log.Run(ExportAsync(dark), "theme");
    }

    static async Task ExportAsync(bool dark)
    {
        await Gate.WaitAsync();
        try
        {
            var scheme = dark ? "prefer-dark" : "prefer-light";
            var said = new List<string>();
            if (Unquote(await GSettingsAsync("get", Schema, "color-scheme")) != scheme)
            {
                await GSettingsAsync("set", Schema, "color-scheme", scheme);
                said.Add($"color-scheme {scheme}");
            }
            var current = Unquote(await GSettingsAsync("get", Schema, "gtk-theme"));
            if (GtkTheme(current, dark, Installed) is { } theme)
            {
                await GSettingsAsync("set", Schema, "gtk-theme", theme);
                said.Add($"gtk-theme {theme}");
            }
            else if (current is not ("Adwaita" or "Adwaita-dark" or "") && GtkTheme(current, !dark, Installed) is null)
            {
                said.Add($"gtk-theme {current} kept");
            }
            Log.Write($"theme: {(dark ? "dark" : "light")}: {(said.Count == 0 ? "nothing to change" : string.Join(", ", said))}");
        }
        catch (Exception e) when (e is InvalidOperationException or System.ComponentModel.Win32Exception or TimeoutException)
        {
            Log.Write($"theme: not exported: {e.Message}");
            _exported = null;
        }
        finally
        {
            Gate.Release();
        }
    }

    static string Unquote(string value)
    {
        value = value.Trim();
        return value.Length >= 2 && value[0] == '\'' && value[^1] == '\'' ? value[1..^1] : value;
    }

    /// <summary>Runs <c>gsettings</c> with Reika's profile; what it printed, or an error with what it said.</summary>
    static async Task<string> GSettingsAsync(params string[] words)
    {
        var start = new ProcessStartInfo("gsettings")
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
        };
        foreach (var word in words)
            start.ArgumentList.Add(word);
        start.Environment["DCONF_PROFILE"] = _profile;
        // Never another backend (such as memory) that would hide a failure.
        start.Environment.Remove("GSETTINGS_BACKEND");
        if (_bus is not null)
            start.Environment["DBUS_SESSION_BUS_ADDRESS"] = _bus;
        using var process = Process.Start(start) ?? throw new InvalidOperationException("gsettings did not start");
        var output = process.StandardOutput.ReadToEndAsync();
        var errors = process.StandardError.ReadToEndAsync();
        await process.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(10));
        var said = (await errors).Trim();
        if (process.ExitCode != 0)
            throw new InvalidOperationException($"gsettings {words[0]} {words[^1]}: {(said.Length > 0 ? said : $"status {process.ExitCode}")}");
        // dconf only warns when it cannot write: the change is then lost.
        if (said.Length > 0)
            throw new InvalidOperationException($"gsettings {words[0]} {words[^1]}: {said}");
        return await output;
    }
}
