// SPDX-FileCopyrightText: 2026 ReikaDE contributors
// SPDX-License-Identifier: GPL-3.0-or-later

using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Reika.UI;
using Reika.UI.Theme;
using L = Reika.Localization.Localization;

// A Wayland lock: Linux only.
[assembly: System.Runtime.Versioning.SupportedOSPlatform("linux")]

namespace Reika.Lock;

/// <summary>
/// Reika's lock screen, run by the compositor as its <c>[session] locker</c>
/// (it needs the "lock" group). <c>--theme ID</c> and <c>--language TAG</c>
/// override the settings; <c>--session-bus ADDRESS</c> reads now playing
/// and the shell's count from another bus, and <c>--no-power</c> or
/// <c>--power-bus ADDRESS</c> change where the battery is read (tests).
/// None of them changes how the password or a finger is checked: PAM does. It exits with status
/// 0 once unlocked, and on SIGTERM, SIGINT, or SIGHUP without unlocking.
/// </summary>
public static class Program
{
    /// <summary>Starts the lock.</summary>
    [STAThread]
    public static int Main(string[] args)
    {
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
        AppBuilder.Configure<App>().UseReika("org.reika.Lock").LogToTrace();

    internal static string? Option(string[] args, string name)
    {
        var at = Array.IndexOf(args, name);
        return at >= 0 && at + 1 < args.Length ? args[at + 1] : null;
    }
}

sealed class App : Application
{
    public override void Initialize() => Styles.Add(new ReikaTheme());

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime)
            Log.Run(LockHost.StartAsync(Program.Options), "lock");
        base.OnFrameworkInitializationCompleted();
    }
}
