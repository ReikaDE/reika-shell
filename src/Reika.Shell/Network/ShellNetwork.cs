// SPDX-FileCopyrightText: 2026 ReikaDE contributors
// SPDX-License-Identifier: GPL-3.0-or-later

using Avalonia.Threading;
using Reika.Services.Network;
using Reika.Services.Notifications;
using Reika.Shell.Notifications;

namespace Reika.Shell.Network;

/// <summary>
/// The shell's network services: NetworkManager on the system bus, the
/// kernel's radio switch, and Tailscale. <c>--no-network</c> leaves them
/// out; <c>--network-bus ADDRESS</c>, <c>--rfkill FILE</c>, and
/// <c>--tailscale PROGRAM</c> pick others (tests). It also tells of a
/// network that wants the user to sign in, once for each time it is
/// connected. Use on the UI thread.
/// </summary>
static class ShellNetwork
{
    static readonly TimeSpan s_checkEvery = TimeSpan.FromSeconds(5);

    // How long after the page was opened the internet is checked that often.
    static readonly TimeSpan s_signingIn = TimeSpan.FromMinutes(5);

    static DispatcherTimer? s_check;
    static DateTime s_openedAt;
    static uint s_notification;
    // The connection that was told of, so it is told of once.
    static string? s_told;

    /// <summary>NetworkManager; null with <c>--no-network</c>.</summary>
    public static NetworkService? Service { get; private set; }

    /// <summary>Airplane mode; null with <c>--no-network</c>.</summary>
    public static RadioSwitch? Radios { get; private set; }

    /// <summary>Tailscale; null with <c>--no-network</c>.</summary>
    public static Tailscale? Tailscale { get; private set; }

    static string BeforeFile => Path.Combine(
        Environment.GetEnvironmentVariable("XDG_STATE_HOME") is { Length: > 0 } state && Path.IsPathRooted(state)
            ? state : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".local", "state"),
        "reika", "airplane-mode");

    public static void Start(string[] args)
    {
        if (args.Contains("--no-network"))
            return;
        var context = SynchronizationContext.Current;
        var service = new NetworkService(Program.Option(args, "--network-bus"), context);
        service.Diagnostic += (_, what) => Log.Write($"network: {what}");
        service.Changed += (_, _) => OnChanged(service.State);
        Service = service;
        var radios = Program.Option(args, "--rfkill") is { } device ? new RadioSwitch(context, device) : new RadioSwitch(context);
        radios.Diagnostic += (_, what) => Log.Write($"network: {what}");
        radios.Changed += (_, _) => Log.Write($"network: airplane mode {(radios.Airplane ? "on" : "off")}");
        radios.Before = ReadBefore();
        Radios = radios;
        radios.Start();
        Tailscale = new Tailscale(Program.Option(args, "--tailscale"));
        Tailscale.Diagnostic += (_, what) => Log.Write($"tailscale: {what}");
        NotificationCenter.OwnInvoked += OnNotification;
        Log.Run(Started(service), "network");
    }

    static async Task Started(NetworkService service)
    {
        if (!await service.StartAsync())
            Log.Write("network: not started");
    }

    /// <summary>Turns airplane mode on or off, and keeps what was on for after a restart.</summary>
    public static void SetAirplane(bool on)
    {
        if (Radios is not { } radios || !radios.SetAirplane(on) || !on)
            return;
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(BeforeFile)!);
            File.WriteAllLines(BeforeFile, radios.Before.Select(k => k.ToString()));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Log.Write($"network: saving what was on: {e.Message}");
        }
    }

    static List<RadioKind> ReadBefore()
    {
        try
        {
            return [.. File.ReadLines(BeforeFile).Select(l => Enum.TryParse<RadioKind>(l, out var kind) ? kind : 0).Where(k => Enum.IsDefined(k))];
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return [];
        }
    }

    /// <summary>The page to sign in at: the address NetworkManager checks, which the network leads there.</summary>
    static Uri? SignInPage(NetworkState state) =>
        state.Internet == InternetAccess.SignIn && Uri.TryCreate(state.CheckAddress, UriKind.Absolute, out var page)
            && (page.Scheme == Uri.UriSchemeHttp || page.Scheme == Uri.UriSchemeHttps) ? page : null;

    /// <summary>A sign-in page can be opened.</summary>
    public static bool CanSignIn => Service is { } service && SignInPage(service.State) is not null;

    /// <summary>Opens the sign-in page in the browser, and checks the internet often for a while.</summary>
    public static void SignIn()
    {
        if (Service is not { } service || SignInPage(service.State) is not { } page)
            return;
        var ok = new Reika.Desktop.Launcher(ShellHost.Apps.Environment).Run(["xdg-open", page.AbsoluteUri]);
        Log.Write($"network: open the sign-in page{(ok ? "" : " failed")}");
        s_openedAt = DateTime.UtcNow;
        s_check ??= new DispatcherTimer(s_checkEvery, DispatcherPriority.Background, (_, _) =>
        {
            if (Service is { State.Internet: InternetAccess.SignIn } still && DateTime.UtcNow - s_openedAt < s_signingIn)
                Log.Run(still.CheckInternetAsync(), "network check");
            else
                s_check!.Stop();
        });
        s_check.Start();
    }

    static void OnChanged(NetworkState state)
    {
        var connection = state.Connections.FirstOrDefault(c => c.Stage == LinkStage.Connected);
        if (connection is null)
            s_told = null;
        if (connection is not null && SignInPage(state) is not null)
        {
            var key = connection.SavedId ?? connection.Interface;
            if (s_told == key)
                return;
            Withdraw();
            s_told = key;
            Log.Write("network: a sign-in page is in the way");
            s_notification = NotificationCenter.Show(new Notification
            {
                Id = 0,
                AppName = Strings.Network,
                Summary = Strings.NetworkSignInSummary(connection.Name),
                Body = Strings.NetworkSignInBody,
                Actions = [new NotificationAction("sign-in", Strings.NetworkSignInOpen)],
                HasDefaultAction = true,
            });
        }
        else if (connection is null || state.Internet is InternetAccess.Full)
            Withdraw();
    }

    static void Withdraw()
    {
        if (s_notification != 0)
            NotificationCenter.Withdraw(s_notification);
        s_notification = 0;
    }

    static void OnNotification(uint id, string key)
    {
        if (id == s_notification && (key is "sign-in" or "default"))
            SignIn();
    }

    public static void Stop()
    {
        s_check?.Stop();
        if (Service is { } service)
            _ = service.DisposeAsync();
        Service = null;
        Radios?.Dispose();
        Radios = null;
        Tailscale = null;
    }
}
