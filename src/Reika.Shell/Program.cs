// SPDX-FileCopyrightText: 2026 ReikaDE contributors
// SPDX-License-Identifier: GPL-3.0-or-later

using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Reika.UI;
using Reika.UI.Theme;
using L = Reika.Localization.Localization;

// A Wayland shell: Linux only.
[assembly: System.Runtime.Versioning.SupportedOSPlatform("linux")]

namespace Reika.Shell;

/// <summary>
/// Reika's shell: the panel on every screen that should have one, the
/// launcher, and the desktop. <c>--theme ID</c> and
/// <c>--language TAG</c> override the settings; <c>--tray-bus ADDRESS</c>
/// hosts the tray of another bus than the session's; <c>--no-tray</c>
/// hosts none; <c>--no-desktop</c> draws no desktops. It exits with status 0 when the compositor goes away,
/// and on SIGTERM or SIGINT. <c>--power-key</c> only tells the running
/// shell that the power key was pressed, and ends. <c>--no-polkit</c>
/// starts no polkit agent, and <c>--no-power-key</c> leaves the power key
/// to logind. <c>--settings PROGRAM</c> is the settings app that its links
/// open (<c>reika-settings</c>). <c>--no-network</c> leaves the network
/// item out, and <c>--no-bluetooth</c> the Bluetooth item.
/// </summary>
public static class Program
{
    /// <summary>Starts the shell.</summary>
    [STAThread]
    public static int Main(string[] args)
    {
        if (args.Contains("--power-key"))
            return Power.PowerKey.Send(Option(args, "--session-bus"));
        // Before the options, so their problems are reported.
        Appearance.Problem += (_, p) => Log.Write($"theme: {p}");
        L.Problem += (_, p) => Log.Write($"localization: {p.Description}");
        if (Option(args, "--language") is { } language)
            L.SetLanguage(language);
        if (Option(args, "--theme") is { } theme)
            Appearance.Override(theme);
        Options = args;
        return BuildAvaloniaApp().StartWithClassicDesktopLifetime(args, ShutdownMode.OnExplicitShutdown);
    }

    /// <summary>The command line.</summary>
    internal static string[] Options { get; private set; } = [];

    /// <summary>Also used by Avalonia's designer.</summary>
    public static AppBuilder BuildAvaloniaApp() =>
        AppBuilder.Configure<App>().UseReika("org.reika.Shell").LogToTrace();

    internal static string? Option(string[] args, string name)
    {
        var at = Array.IndexOf(args, name);
        return at >= 0 && at + 1 < args.Length ? args[at + 1] : null;
    }
}

sealed class App : Application
{
    public override void Initialize()
    {
        Styles.Add(new ReikaTheme());
        Styles.Add(new ShellStyles());
    }

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime)
            _ = ShellHost.StartAsync(Program.Options);
        base.OnFrameworkInitializationCompleted();
    }
}
