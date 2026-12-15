// SPDX-FileCopyrightText: 2026 ReikaDE contributors
// SPDX-License-Identifier: GPL-3.0-or-later

using System.Diagnostics;
using System.Reflection;
using Reika.Services.Tests;
using Reika.UI.Tests;
using Reika.UI.Theme;

namespace Reika.Shell.Tests;

/// <summary>
/// The theme's export to GSettings: the shell in the headless compositor,
/// with its own dconf-service on a private bus and a dconf profile in the
/// test's folders. Never the session's bus or the user's dconf databases.
/// </summary>
public sealed class ThemeExportTests
{
    static readonly TimeSpan Patience = TimeSpan.FromSeconds(60);

    static string Shell => Path.GetFullPath(typeof(ThemeExportTests).Assembly.GetCustomAttributes<AssemblyMetadataAttribute>()
        .Single(a => a.Key == "Shell").Value!);

    const string DConfService = "/usr/lib/dconf-service";

    [Fact]
    public void OnlyAnotherDatabaseThanTheUsersIsWritten()
    {
        var folder = Directory.CreateTempSubdirectory("reika-dconf-").FullName;
        try
        {
            string Profile(string text)
            {
                var path = Path.Combine(folder, Guid.NewGuid().ToString("n"));
                File.WriteAllText(path, text);
                return path;
            }
            Assert.Equal("reika", ThemeExport.WritableDatabase(Profile("# Reika\n\nuser-db:reika\nuser-db:user\n")));
            Assert.Null(ThemeExport.WritableDatabase(Profile("user-db:user\n")));
            Assert.Null(ThemeExport.WritableDatabase(Profile("system-db:local\nuser-db:reika\n")));
            Assert.Null(ThemeExport.WritableDatabase(Profile("user-db:\n")));
            Assert.Null(ThemeExport.WritableDatabase(Path.Combine(folder, "missing")));
            Assert.Null(ThemeExport.WritableDatabase(null));
            Assert.Null(ThemeExport.WritableDatabase(""));
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    [Fact]
    public void GtksThemeChangesBetweenAThemeAndItsDarkVariant()
    {
        string[] themes = ["Breeze", "Breeze-Dark", "Arc", "Arc-dark", "Lonely", "Orphan-Dark"];
        bool Installed(string name) => themes.Contains(name);

        Assert.Equal("Adwaita-dark", ThemeExport.GtkTheme("Adwaita", dark: true, Installed));
        Assert.Equal("Adwaita", ThemeExport.GtkTheme("Adwaita-dark", dark: false, Installed));
        Assert.Null(ThemeExport.GtkTheme("Adwaita-dark", dark: true, Installed));
        Assert.Equal("Adwaita-dark", ThemeExport.GtkTheme("", dark: true, Installed));

        // A theme the user chose, with its dark variant installed: as Plasma's Breeze.
        Assert.Equal("Breeze-Dark", ThemeExport.GtkTheme("Breeze", dark: true, Installed));
        Assert.Equal("Breeze", ThemeExport.GtkTheme("Breeze-Dark", dark: false, Installed));
        Assert.Null(ThemeExport.GtkTheme("Breeze", dark: false, Installed));
        Assert.Equal("Arc-dark", ThemeExport.GtkTheme("Arc", dark: true, Installed));
        Assert.Equal("Arc", ThemeExport.GtkTheme("Arc-dark", dark: false, Installed));

        // Without a pair, it stays.
        Assert.Null(ThemeExport.GtkTheme("Lonely", dark: true, Installed));
        Assert.Null(ThemeExport.GtkTheme("Orphan-Dark", dark: false, Installed));
        Assert.Null(ThemeExport.GtkTheme("Missing", dark: true, Installed));
    }

    [Fact]
    public async Task TheThemeReachesGSettingsAndFollowsChanges()
    {
        var program = HeadlessCompositor.Program;
        Assert.SkipWhen(program is null, "No reika-comp: set REIKA_COMP, or build the reika-comp checkout beside this one.");
        Assert.SkipWhen(PrivateBus.Daemon is null, "No dbus-daemon.");
        Assert.SkipWhen(!File.Exists(DConfService) || !File.Exists("/usr/bin/gsettings"), "No dconf-service or gsettings.");
        Assert.SkipWhen(!ThemeFiles.SearchPath().Any(d => File.Exists(Path.Combine(d, "smog.toml"))), "No Smog theme installed.");

        await using var bus = await PrivateBus.StartAsync();
        using var comp = await HeadlessCompositor.StartAsync(program!, outputs: ["1024x768"], settings: Settings("night"));
        // The harness's folders: the shell's XDG_CONFIG_HOME and XDG_RUNTIME_DIR.
        var root = (string)typeof(HeadlessCompositor).GetField("_root", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(comp)!;
        var config = Path.Combine(root, "config");
        var run = Path.Combine(root, "run");
        var profile = Path.Combine(root, "dconf-profile");
        File.WriteAllText(profile, "user-db:reika\nuser-db:user\n");

        using var dconf = StartDConf(bus.Address, config, run);
        var output = new List<string>();
        var shell = comp.Start(Shell, ["--no-tray", "--no-notifications", "--no-polkit", "--no-power-key", "--no-audio",
            "--language", "en-US", "--dconf-profile", profile, "--theme-bus", bus.Address]);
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
            await WaitFor(output, shell, l => l == "theme: exported to dconf's reika database");
            await WaitFor(output, shell, l => l == "theme: dark: color-scheme prefer-dark, gtk-theme Adwaita-dark");
            Assert.Equal("'prefer-dark'", GSettings(bus.Address, config, run, profile, "get", "color-scheme"));
            await WaitFor(output, shell, l => l == "title buttons: :minimize,maximize,close");
            Assert.Equal("':minimize,maximize,close'", GSettings(bus.Address, config, run, profile, "get", WindowSchema, "button-layout"));

            // The title buttons follow the shell's file.
            Directory.CreateDirectory(Path.Combine(config, "reika", "shell"));
            File.WriteAllText(Path.Combine(config, "reika", "shell", "shell.toml"), "version = 1\n[titlebar]\nbuttons = \"close\"\n");
            await WaitFor(output, shell, l => l == "title buttons: :close");
            Assert.Equal("':close'", GSettings(bus.Address, config, run, profile, "get", WindowSchema, "button-layout"));

            // A change of the setting while the shell runs.
            File.WriteAllText(Path.Combine(config, "reika", "comp", "config.toml"), Settings("smog"));
            await WaitFor(output, shell, l => l == "theme: light: color-scheme prefer-light, gtk-theme Adwaita");
            Assert.Equal("'prefer-light'", GSettings(bus.Address, config, run, profile, "get", "color-scheme"));
            Assert.Equal("'Adwaita'", GSettings(bus.Address, config, run, profile, "get", "gtk-theme"));

            // A GTK theme of the user's own without a dark variant stays.
            GSettings(bus.Address, config, run, profile, "set", "gtk-theme", "Reika-Test-Without-Variant");
            File.WriteAllText(Path.Combine(config, "reika", "comp", "config.toml"), Settings("night"));
            await WaitFor(output, shell, l => l == "theme: dark: color-scheme prefer-dark, gtk-theme Reika-Test-Without-Variant kept");
            Assert.Equal("'Reika-Test-Without-Variant'", GSettings(bus.Address, config, run, profile, "get", "gtk-theme"));

            // The compositor's cursor: set, then left to the session again.
            await WaitFor(output, shell, l => l == "cursor: cursor-theme as the session's, cursor-size as the session's");
            File.WriteAllText(Path.Combine(config, "reika", "comp", "config.toml"),
                Settings("night") + "\n[cursor]\ntheme = \"Reika-Test-Cursor\"\nsize = 48\n");
            await WaitFor(output, shell, l => l == "cursor: cursor-theme Reika-Test-Cursor, cursor-size 48");
            Assert.Equal("'Reika-Test-Cursor'", GSettings(bus.Address, config, run, profile, "get", "cursor-theme"));
            Assert.Equal("48", GSettings(bus.Address, config, run, profile, "get", "cursor-size"));
            File.WriteAllText(Path.Combine(config, "reika", "comp", "config.toml"), Settings("night"));
            await WaitFor(output, shell, l => l == "cursor: cursor-theme as the session's, cursor-size as the session's"
                && output.Count(o => o == l) == 2);
            Assert.Equal("24", GSettings(bus.Address, config, run, profile, "get", "cursor-size"));

            // Only Reika's database was written.
            Assert.True(File.Exists(Path.Combine(config, "dconf", "reika")));
            Assert.False(File.Exists(Path.Combine(config, "dconf", "user")));
        }
        finally
        {
            if (!shell.HasExited)
                shell.Kill();
            shell.WaitForExit();
            shell.Dispose();
            if (!dconf.HasExited)
                dconf.Kill();
            dconf.WaitForExit();
        }
    }

    static string Settings(string theme) => $"""
        version = 1

        [appearance]
        theme = "{theme}"

        [privileged]
        "{Path.GetFullPath(Shell)}" = ["windows"]
        """;

    /// <summary>dconf's writer on the private bus, with the harness's folders.</summary>
    static Process StartDConf(string bus, string config, string run)
    {
        var start = new ProcessStartInfo("/usr/bin/prlimit") { UseShellExecute = false, RedirectStandardError = true };
        foreach (var word in new[] { "--core=1:1", "--", DConfService })
            start.ArgumentList.Add(word);
        Isolate(start, bus, config, run, null);
        var process = Process.Start(start)!;
        process.ErrorDataReceived += (_, _) => { };
        process.BeginErrorReadLine();
        return process;
    }

    const string WindowSchema = "org.gnome.desktop.wm.preferences";

    /// <summary>gsettings on the private bus: VERB KEY [VALUE] of the interface schema, or VERB SCHEMA KEY of another.</summary>
    static string GSettings(string bus, string config, string run, string profile, params string[] words)
    {
        if (words[1].StartsWith("org.", StringComparison.Ordinal))
            return GSettingsOf(bus, config, run, profile, words[1], [words[0], .. words[2..]]);
        return GSettingsOf(bus, config, run, profile, "org.gnome.desktop.interface", words);
    }

    static string GSettingsOf(string bus, string config, string run, string profile, string schema, string[] words)
    {
        var start = new ProcessStartInfo("/usr/bin/gsettings")
        {
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        };
        start.ArgumentList.Add(words[0]);
        start.ArgumentList.Add(schema);
        foreach (var word in words[1..])
            start.ArgumentList.Add(word);
        Isolate(start, bus, config, run, profile);
        using var process = Process.Start(start)!;
        var said = process.StandardOutput.ReadToEnd();
        var errors = process.StandardError.ReadToEnd();
        process.WaitForExit();
        Assert.True(process.ExitCode == 0 && errors.Length == 0, $"gsettings {string.Join(' ', words)}: {errors}");
        return said.Trim();
    }

    static void Isolate(ProcessStartInfo start, string bus, string config, string run, string? profile)
    {
        start.Environment["DBUS_SESSION_BUS_ADDRESS"] = bus;
        start.Environment["XDG_CONFIG_HOME"] = config;
        start.Environment["XDG_RUNTIME_DIR"] = run;
        start.Environment.Remove("GSETTINGS_BACKEND");
        if (profile is null)
            start.Environment.Remove("DCONF_PROFILE");
        else
            start.Environment["DCONF_PROFILE"] = profile;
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
