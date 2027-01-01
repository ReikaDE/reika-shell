// SPDX-FileCopyrightText: 2026 ReikaDE contributors
// SPDX-License-Identifier: GPL-3.0-or-later

using System.Diagnostics;
using System.Globalization;
using System.Reflection;
using Reika.Services.Network;
using Reika.Services.Tests;
using Reika.Shell.Network;
using Reika.UI.Tests;
using Tmds.DBus.Protocol;

namespace Reika.Shell.Tests;

/// <summary>
/// The network applet in the headless compositor, with stand-ins for
/// NetworkManager on a private bus, and for the kernel's radio switch, the
/// <c>tailscale</c> program, and <c>xdg-open</c>. Never the machine's. Set
/// <c>REIKA_SHOTS</c> to a folder to keep screenshots, in
/// <c>REIKA_SHOTS_LANGUAGE</c>, <c>REIKA_SHOTS_THEME</c>, and
/// <c>REIKA_SHOTS_SCALE</c>.
/// </summary>
public sealed class NetworkTests
{
    static readonly TimeSpan Patience = TimeSpan.FromSeconds(60);

    // The panel's middle at 1280x800.
    const int Y = 778;

    const string Password = "bbbbbbbb";

    static string Shell => Path.GetFullPath(typeof(NetworkTests).Assembly.GetCustomAttributes<AssemblyMetadataAttribute>()
        .Single(a => a.Key == "Shell").Value!);

    static string? Set(string name) => Environment.GetEnvironmentVariable(name) is { Length: > 0 } value ? value : null;

    static string Language => Set("REIKA_SHOTS_LANGUAGE") ?? "en-US";

    // The network button's middle (the shell's "layout:" line): beside the
    // bell, which moves with the clock's width.
    static int Button(string language) => language switch { "ja-JP" => 1138, "qps-ploc" => 1106, _ => 1144 };

    /// <summary>The panel has this item in its place; where that is depends on how long today's date is.</summary>
    static bool Placed(string line, string item) => line.Contains("layout: ", StringComparison.Ordinal)
        && line.Contains($" {item} ", StringComparison.Ordinal) && !line.Contains($" {item} 0,", StringComparison.Ordinal);

    static string Keys(string key, int times = 1) => string.Concat(Enumerable.Repeat($"key {key}\nwait 60\n", times));

    [Fact]
    public async Task JoinsWithAPassword()
    {
        await using var run = await Run.StartAsync("join", Language, $"""
            wait 7000
            click {Button(Language)} {Y}
            wait 1500
            screenshot SHOTS/network-list.png
            wait 500
            click 1000 543
            wait 800
            {Keys("30", 8)}
            key enter
            wait 2000
            screenshot SHOTS/network-refused.png
            {Keys("48", 8)}
            key enter
            wait 2000
            screenshot SHOTS/network-joined.png
            wait 500
            key esc
            wait 60000
            """);
        await run.UntilAsync(l => l.EndsWith("network closed", StringComparison.Ordinal));
        string[] said = [.. run.Said().Where(l => l.Contains(": network: join ", StringComparison.Ordinal)).Select(l => l[(l.LastIndexOf(' ') + 1)..])];
        Assert.Equal(["PasswordNeeded", "Joined"], said);
        // What did not work is not kept; the password that did is.
        Assert.Equal(["AddAndActivateConnection2", "Delete", "AddAndActivateConnection2"], run.Manager.Calls().Where(c => c != "RequestScan"));
        Assert.Contains(run.Manager.SavedSettings(), s => s.TryGetValue("802-11-wireless-security", out var security)
            && security["psk"].GetString() == Password);
        // Neither passwords nor names are in the log.
        Assert.DoesNotContain(run.Said(), l => l.Contains(Password, StringComparison.Ordinal) || l.Contains("aaaaaaaa", StringComparison.Ordinal)
            || l.Contains("Chiba-Net", StringComparison.Ordinal));
    }

    [Fact]
    public async Task JoinsAHiddenNetworkWithTheKeyboard()
    {
        // The gear, Close, then the footer's link, as Tab goes.
        await using var run = await Run.StartAsync("hidden", Language, $"""
            wait 7000
            click {Button(Language)} {Y}
            wait 1500
            {Keys("tab", 3)}
            screenshot SHOTS/network-focus.png
            wait 500
            key enter
            wait 600
            key 47
            key 23
            key enter
            wait 300
            {Keys("48", 8)}
            screenshot SHOTS/network-hidden.png
            wait 500
            key enter
            wait 60000
            """);
        await run.UntilAsync(l => l.EndsWith("network: join Joined", StringComparison.Ordinal));
        var saved = Assert.Single(run.Manager.SavedSettings(), s => s["802-11-wireless"].ContainsKey("hidden"));
        Assert.Equal("vi"u8.ToArray(), saved["802-11-wireless"]["ssid"].GetArray<byte>());
        Assert.Equal(Password, saved["802-11-wireless-security"]["psk"].GetString());
    }

    [Fact]
    public async Task TheGearOpensTheSettings()
    {
        await using var run = await Run.StartAsync("gear", Language, $"""
            wait 7000
            click {Button(Language)} {Y}
            wait 1500
            key tab
            wait 200
            screenshot SHOTS/network-gear.png
            wait 500
            key enter
            wait 60000
            """);
        await run.UntilFileAsync("settings-asked", "--page network\n");
        await run.UntilAsync(l => l.EndsWith("network closed", StringComparison.Ordinal));
    }

    [Fact]
    public async Task TogglesSayWhatIsAndSignInOpensThePage()
    {
        // The notification's button; then airplane mode and the VPN with the
        // keyboard: the gear, Close, the footer's link, the toggles.
        await using var run = await Run.StartAsync("toggles", Language, $"""
            wait 7000
            screenshot SHOTS/network-sign-in.png
            {string.Concat(Enumerable.Repeat("click 1053 721\nwait 1000\n", 4))}
            wait 1000
            click {Button(Language)} {Y}
            wait 1500
            {Keys("tab", 5)}
            key enter
            wait 1000
            key tab
            key enter
            wait 1500
            screenshot SHOTS/network-vpn.png
            wait 60000
            """, manager =>
        {
            manager.PlugIn();
            manager.Checked = 4;
        });
        // The notification goes away by itself, so it comes shortly before
        // the clicks on it.
        await run.UntilAsync(l => Placed(l, "Network"));
        await Task.Delay(2500, TestContext.Current.CancellationToken);
        run.Manager.SetInternet(2);
        await run.UntilAsync(l => l == "network: a sign-in page is in the way");
        await run.UntilAsync(l => l == "network: open the sign-in page");
        await run.UntilFileAsync("opened", "http://check.example/\n");
        // Checked again by itself, until the internet is there.
        for (var i = 0; i < 200 && !run.Manager.Calls().Contains("CheckConnectivity"); i++)
            await Task.Delay(50, TestContext.Current.CancellationToken);
        Assert.Contains("CheckConnectivity", run.Manager.Calls());

        // What was on is kept for after a restart; the state is the kernel's.
        await run.UntilFileAsync("state/reika/airplane-mode", "Wifi\n");
        Assert.DoesNotContain("network: airplane mode on", run.Said());
        run.Kernel.Write([0, 0, 0, 0, 1, 2, 1, 0]);
        await run.UntilAsync(l => l == "network: airplane mode on");
        await run.UntilAsync(l => l.EndsWith("network: vpn on: NotAllowed", StringComparison.Ordinal));
        await run.UntilFileAsync("tailscale-asked", "up\n");
        Assert.Single(run.Said(), l => l == "network: a sign-in page is in the way");
    }

    [Fact]
    public async Task TheIconComesAndGoesWithNetworkManager()
    {
        await using var run = await Run.StartAsync("absent", "en-US", "wait 60000", present: false);
        await run.UntilAsync(l => Placed(l, "Bell"));
        await Task.Delay(1000, TestContext.Current.CancellationToken);
        Assert.DoesNotContain(run.Said(), l => l.Contains("Network ", StringComparison.Ordinal) && l.Contains("layout: ", StringComparison.Ordinal));
        await run.AppearAsync();
        await run.UntilAsync(l => Placed(l, "Network"));
    }

    [Theory]
    [InlineData("qps-ploc")]
    [InlineData("en-US")]
    [InlineData("ja-JP")]
    public async Task EveryTextIsTranslatedAndFits(string language)
    {
        // The VPN's note; a wrong password; a network that is not supported;
        // a hidden one; and Wi-Fi off.
        await using var run = await Run.StartAsync("text-" + language, language, $"""
            wait 7000
            click {Button(language)} {Y}
            wait 1500
            {Keys("tab", 6)}
            key enter
            wait 1500
            screenshot SHOTS/text-{language}-1.png
            {Keys("tab", 3)}
            key enter
            wait 600
            {Keys("30", 8)}
            key enter
            wait 2000
            screenshot SHOTS/text-{language}-2.png
            wait 500
            key esc
            wait 300
            {Keys("down", 4)}
            key enter
            wait 1000
            screenshot SHOTS/text-{language}-3.png
            wait 500
            key esc
            wait 300
            key esc
            wait 1000
            click {Button(language)} {Y}
            wait 1000
            {Keys("tab", 3)}
            key enter
            wait 1000
            screenshot SHOTS/text-{language}-4.png
            wait 500
            key esc
            wait 300
            key tab
            key enter
            wait 1500
            screenshot SHOTS/text-{language}-5.png
            wait 500
            key esc
            wait 60000
            """, manager =>
        {
            manager.AddPoint("A network with the longest name", 78);
            manager.PlugIn();
            manager.SetInternet(2);
        }, audit: true);
        await run.UntilAsync(_ => run.Manager.Calls().Contains("Set"));
        await run.UntilAsync(_ => run.Said().Count(l => l.EndsWith("network closed", StringComparison.Ordinal)) == 2);
        string[] texts = [.. run.Said().Where(l => l.StartsWith("text: ", StringComparison.Ordinal))];
        Assert.Contains(texts, l => l.EndsWith(": Chiba-Net", StringComparison.Ordinal));
        Assert.Contains(texts, l => l.EndsWith(": sudo tailscale set --operator=" + Environment.UserName, StringComparison.Ordinal));
        Assert.DoesNotContain(texts, l => l.StartsWith("text: cut ", StringComparison.Ordinal));
        if (language == "qps-ploc")
            // The icon's tooltip has the network's name in it.
            Assert.DoesNotContain(texts, l => l.StartsWith("text: plain ", StringComparison.Ordinal)
                && !l.Contains(": [Wired connection 1: [", StringComparison.Ordinal));
        Assert.Contains(run.Said(), l => l.EndsWith("network: join PasswordNeeded", StringComparison.Ordinal));
        Assert.Equal(2, run.Said().Count(l => l.EndsWith("network: a network opened", StringComparison.Ordinal)));
    }

    // ---- The icon ----

    static NetworkState State(InternetAccess internet = InternetAccess.Full, int strength = 100, params NetworkConnection[] connections) => new()
    {
        Available = true,
        HasWifi = true,
        WifiEnabled = true,
        Internet = internet,
        Connections = connections,
        Networks = [new WifiNetwork("1", "Net", WifiSecurity.Password, strength, null,
            connections.Any(c => c.Kind == NetworkKind.Wifi) ? LinkStage.Connected : LinkStage.Disconnected)],
    };

    static NetworkConnection Link(NetworkKind kind, LinkStage stage = LinkStage.Connected) => new() { Kind = kind, Name = "Net", Stage = stage };

    static (string, bool) Icon(NetworkState state, bool airplane = false)
    {
        var (glyph, dot, tip) = NetworkButton.Look(state, airplane);
        Assert.NotEmpty(tip);
        return (glyph, dot);
    }

    [Fact]
    public void TheIconSaysWhatIsConnected()
    {
        var wifi = Link(NetworkKind.Wifi);
        var cable = Link(NetworkKind.Wired);
        foreach (var (strength, glyph) in new[] { (100, "wifi"), (75, "wifi"), (74, "wifi-3"), (50, "wifi-3"), (49, "wifi-2"), (25, "wifi-2"), (24, "wifi-1"), (0, "wifi-1") })
            Assert.Equal((glyph, false), Icon(State(strength: strength, connections: wifi)));
        Assert.Equal(("wired", false), Icon(State(connections: [cable, wifi])));
        // A cable without an address does not hide the Wi-Fi in use.
        Assert.Equal(("wifi", false), Icon(State(connections: [Link(NetworkKind.Wired, LinkStage.Connecting), wifi])));
        // Trouble has the dot; a connection on its way has not.
        Assert.Equal(("wifi", true), Icon(State(InternetAccess.SignIn, connections: wifi)));
        Assert.Equal(("wired", true), Icon(State(InternetAccess.Limited, connections: cable)));
        Assert.Equal(("wifi", false), Icon(State(InternetAccess.Unknown, connections: wifi)));
        Assert.Equal(("wifi", false), Icon(State(InternetAccess.Limited, connections: Link(NetworkKind.Wifi, LinkStage.Connecting))));
    }

    [Fact]
    public void TheIconSaysWhyNothingIs()
    {
        Assert.Equal(("wifi-off", false), Icon(State(InternetAccess.None)));
        Assert.Equal(("wifi-off", false), Icon(State(InternetAccess.None) with { WifiEnabled = false }));
        Assert.Equal(("airplane", false), Icon(State(InternetAccess.None) with { WifiEnabled = false }, airplane: true));
        Assert.Equal(("wired", false), Icon(State(InternetAccess.None) with { HasWifi = false }));
        // A cable works in airplane mode.
        Assert.Equal(("wired", false), Icon(State(connections: Link(NetworkKind.Wired)), airplane: true));
    }

    /// <summary>The shell in a compositor, with the stand-ins.</summary>
    sealed class Run : IAsyncDisposable
    {
        readonly string _folder;
        readonly PrivateBus _bus;
        readonly DBusConnection _standIns;
        readonly List<string> _said = [];
        HeadlessCompositor? _compositor;
        Process? _shell;

        Run(string folder, PrivateBus bus)
        {
            _folder = folder;
            _bus = bus;
            _standIns = new DBusConnection(bus.Address);
            Manager = new NetworkManagerStandIn(_standIns);
            var switches = Path.Combine(folder, "rfkill");
            using (var make = Process.Start("mkfifo", switches))
                make.WaitForExit();
            Kernel = new FileStream(switches, new FileStreamOptions { Mode = FileMode.Open, Access = FileAccess.ReadWrite, Share = FileShare.ReadWrite, BufferSize = 0 });
        }

        public NetworkManagerStandIn Manager { get; }

        /// <summary>The radio switch's other end.</summary>
        public FileStream Kernel { get; }

        public static async Task<Run> StartAsync(string name, string language, string script, Action<NetworkManagerStandIn>? prepare = null,
            bool present = true, bool audit = false)
        {
            var program = HeadlessCompositor.Program;
            Assert.SkipWhen(program is null, "No reika-comp: set REIKA_COMP, or build the reika-comp checkout beside this one.");
            Assert.SkipWhen(PrivateBus.Daemon is null, "No dbus-daemon.");
            var run = new Run(Directory.CreateTempSubdirectory($"reika-network-{name}-").FullName, await PrivateBus.StartAsync());
            try
            {
                await run._standIns.ConnectAsync();
                var manager = run.Manager;
                manager.AddPoint("Chiba-Net", 82);
                manager.AddPoint("Jarre de The", 61);
                manager.AddPoint("Neon Free", 40, rsn: 0, flags: 0);
                // 802.1X.
                manager.AddPoint("Sense/Net", 33, rsn: 0x288);
                manager.AddPoint("ZION-cluster", 12);
                manager.AddSaved("Neon Free", null);
                manager.Passwords["Chiba-Net"] = Password;
                manager.Passwords["A network with the longest name"] = Password;
                prepare?.Invoke(manager);
                if (present)
                    await run.AppearAsync();
                // One radio, Wi-Fi, which is on.
                run.Kernel.Write([0, 0, 0, 0, 1, 0, 0, 0]);
                run.Script("tailscale", """
                    if [ "$1" = status ]; then echo '{"BackendState":"Stopped"}'; exit; fi
                    echo "$1" >> "$(dirname "$0")/tailscale-asked"
                    echo 'Access denied: prefs write access denied' >&2
                    exit 1
                    """);
                run.Script("reika-settings", "echo \"$*\" >> \"$(dirname \"$0\")/settings-asked\"");
                run.Script("xdg-open", "echo \"$@\" >> \"$(dirname \"$0\")/opened\"");

                // The same space on the screen at every scale.
                var scale = double.Parse(Set("REIKA_SHOTS_SCALE") ?? "1", CultureInfo.InvariantCulture);
                run._compositor = await HeadlessCompositor.StartAsync(program!,
                    outputs: [FormattableString.Invariant($"{1280 * scale:F0}x{800 * scale:F0}*{scale}")],
                    settings: $"""
                        version = 1

                        [privileged]
                        "{Shell}" = ["windows"]
                        """,
                    script: script.Replace("SHOTS", Set("REIKA_SHOTS") ?? run._folder, StringComparison.Ordinal));
                var environment = new Dictionary<string, string>
                {
                    ["PATH"] = run._folder + ":" + Environment.GetEnvironmentVariable("PATH"),
                    ["XDG_STATE_HOME"] = Path.Combine(run._folder, "state"),
                };
                if (audit)
                    environment["REIKA_TEXT_AUDIT"] = "1";
                string[] theme = Set("REIKA_SHOTS_THEME") is { } id ? ["--theme", id] : [];
                run._shell = run._compositor.Start(Shell, ["--no-tray", "--no-audio", "--no-polkit", "--no-power-key", "--no-theme-export",
                    "--language", language, .. theme, "--notifications-bus", run._bus.Address, "--power-bus", run._bus.Address,
                    "--network-bus", run._bus.Address, "--rfkill", Path.Combine(run._folder, "rfkill"),
                    "--tailscale", Path.Combine(run._folder, "tailscale"), "--settings", Path.Combine(run._folder, "reika-settings")], environment);
                run._shell.OutputDataReceived += run.Heard;
                run._shell.ErrorDataReceived += run.Heard;
                run._shell.BeginOutputReadLine();
                run._shell.BeginErrorReadLine();
                return run;
            }
            catch
            {
                await run.DisposeAsync();
                throw;
            }
        }

        /// <summary>NetworkManager starts.</summary>
        public async Task AppearAsync()
        {
            _standIns.AddMethodHandler(Manager);
            await _standIns.RequestNameAsync(NetworkManagerStandIn.Name);
        }

        void Script(string name, string text)
        {
            var path = Path.Combine(_folder, name);
            File.WriteAllText(path, "#!/bin/sh\n" + text + "\n");
            File.SetUnixFileMode(path, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        }

        void Heard(object sender, DataReceivedEventArgs e)
        {
            if (e.Data is { } line)
                lock (_said)
                    _said.Add(line);
        }

        public string[] Said()
        {
            lock (_said)
                return [.. _said];
        }

        public async Task UntilAsync(Func<string, bool> match)
        {
            var waited = Stopwatch.StartNew();
            while (!Said().Any(match))
            {
                if (_shell!.HasExited || waited.Elapsed > Patience)
                    Assert.Fail($"Not seen. The shell said:\n{string.Join('\n', Said())}");
                await Task.Delay(100, TestContext.Current.CancellationToken);
            }
        }

        /// <summary>A file of the stand-ins or of the shell's state has this text.</summary>
        public async Task UntilFileAsync(string name, string text)
        {
            var path = Path.Combine(_folder, name);
            var waited = Stopwatch.StartNew();
            while (!File.Exists(path) || await File.ReadAllTextAsync(path, TestContext.Current.CancellationToken) != text)
            {
                Assert.True(waited.Elapsed < Patience, $"{name}: {(File.Exists(path) ? File.ReadAllText(path) : "missing")}\n{string.Join('\n', Said())}");
                await Task.Delay(50, TestContext.Current.CancellationToken);
            }
        }

        public async ValueTask DisposeAsync()
        {
            if (_shell is { HasExited: false })
                _shell.Kill();
            _shell?.WaitForExit();
            _shell?.Dispose();
            _compositor?.Dispose();
            Kernel.Dispose();
            _standIns.Dispose();
            await _bus.DisposeAsync();
            Directory.Delete(_folder, recursive: true);
        }
    }
}
