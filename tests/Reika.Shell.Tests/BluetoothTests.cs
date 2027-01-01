// SPDX-FileCopyrightText: 2026 ReikaDE contributors
// SPDX-License-Identifier: GPL-3.0-or-later

using System.Diagnostics;
using System.Globalization;
using System.Reflection;
using Reika.Services.Bluetooth;
using Reika.Services.Tests;
using Reika.Shell.Bluetooth;
using Reika.UI.Tests;
using Tmds.DBus.Protocol;

namespace Reika.Shell.Tests;

/// <summary>
/// The Bluetooth applet in the headless compositor, with a stand-in for
/// BlueZ on a private bus. Never the machine's. Set <c>REIKA_SHOTS</c> to a
/// folder to keep screenshots, in <c>REIKA_SHOTS_LANGUAGE</c>,
/// <c>REIKA_SHOTS_THEME</c>, and <c>REIKA_SHOTS_SCALE</c>.
/// </summary>
public sealed class BluetoothTests
{
    static readonly TimeSpan Patience = TimeSpan.FromSeconds(60);

    const string LongName = "A device with a name that is longer than the applet is wide";

    // The panel's middle at 1280x800.
    const int Y = 778;

    static CancellationToken Token => TestContext.Current.CancellationToken;

    static string Shell => Path.GetFullPath(typeof(BluetoothTests).Assembly.GetCustomAttributes<AssemblyMetadataAttribute>()
        .Single(a => a.Key == "Shell").Value!);

    static string? Set(string name) => Environment.GetEnvironmentVariable(name) is { Length: > 0 } value ? value : null;

    static string Language => Set("REIKA_SHOTS_LANGUAGE") ?? "en-US";

    // The Bluetooth button's middle (the shell's "layout:" line): beside the
    // bell, which moves with the clock's width.
    static int Button(string language) => language switch { "ja-JP" => 1138, "qps-ploc" => 1106, _ => 1144 };

    /// <summary>The panel has this item in its place; where that is depends on how long today's date is.</summary>
    static bool Placed(string line, string item) => line.Contains("layout: ", StringComparison.Ordinal)
        && line.Contains($" {item} ", StringComparison.Ordinal) && !line.Contains($" {item} 0,", StringComparison.Ordinal);

    static string Keys(string key, int times = 1) => string.Concat(Enumerable.Repeat($"key {key}\nwait 60\n", times));

    static string OpenIt(string language) => $"""
        wait 7000
        click {Button(language)} {Y}
        wait 1500
        """;

    // The gear, Close, the two toggles, then the first device; and down from there.
    static string ToDevice(int number) => Keys("tab", 5) + Keys("down", number);

    [Fact]
    public async Task PairsAPhoneByComparingCodes()
    {
        await using var run = await Run.StartAsync("compare", Language, $"""
            {OpenIt(Language)}
            screenshot SHOTS/bt-list.png
            {ToDevice(4)}
            key enter
            wait 500
            screenshot SHOTS/bt-open.png
            wait 500
            key tab
            key enter
            wait 800
            screenshot SHOTS/bt-compare.png
            wait 500
            key tab
            key enter
            wait 1200
            screenshot SHOTS/bt-paired.png
            wait 500
            key esc
            wait 60000
            """);
        await run.UntilAsync(l => l.EndsWith("bluetooth: pair Done", StringComparison.Ordinal));
        await run.UntilAsync(l => l.EndsWith("bluetooth closed", StringComparison.Ordinal));
        Assert.Equal("yes", run.BlueZ.Answer);
        await run.CalledAsync("StopDiscovery");
        // Neither names nor addresses nor codes are in the log.
        Assert.DoesNotContain(run.Said(), l => l.Contains("Case", StringComparison.Ordinal) || l.Contains("02_00", StringComparison.Ordinal)
            || l.Contains("02:00", StringComparison.Ordinal) || l.Contains("000042", StringComparison.Ordinal));
    }

    [Fact]
    public async Task APairingGoesOnWhileThePopupIsClosed()
    {
        await using var run = await Run.StartAsync("type", Language, $"""
            {OpenIt(Language)}
            {ToDevice(5)}
            key enter
            wait 300
            key tab
            key enter
            wait 1000
            screenshot SHOTS/bt-type.png
            wait 500
            key esc
            wait 700
            screenshot SHOTS/bt-waits.png
            wait 60000
            """, bluez => bluez.TypeEvery = TimeSpan.FromMilliseconds(500));
        await run.UntilAsync(l => l.EndsWith("bluetooth closed", StringComparison.Ordinal));
        Assert.DoesNotContain(run.Said(), l => l.EndsWith("bluetooth: pair Done", StringComparison.Ordinal));
        await run.UntilAsync(l => l.EndsWith("bluetooth: pair Done", StringComparison.Ordinal));
    }

    [Fact]
    public async Task AFailedPairingSaysSoAndTriesAgain()
    {
        await using var run = await Run.StartAsync("fail", Language, $"""
            {OpenIt(Language)}
            {ToDevice(6)}
            key enter
            wait 300
            key tab
            key enter
            wait 1000
            screenshot SHOTS/bt-failed.png
            wait 1500
            key tab
            key enter
            wait 60000
            """, bluez => bluez.PairError = ("ConnectionAttemptFailed", "Page Timeout"));
        await run.UntilAsync(l => l.EndsWith("bluetooth: pair NoAnswer", StringComparison.Ordinal));
        run.BlueZ.PairError = null;
        await run.UntilAsync(l => l.EndsWith("bluetooth: pair Done", StringComparison.Ordinal));
    }

    [Fact]
    public async Task DisconnectsForgetsAndTurnsOffAndOn()
    {
        await using var run = await Run.StartAsync("manage", Language, $"""
            {OpenIt(Language)}
            {Keys("tab", 4)}
            key enter
            wait 600
            screenshot SHOTS/bt-visible.png
            wait 500
            key tab
            key enter
            wait 300
            screenshot SHOTS/bt-connected-open.png
            wait 500
            key tab
            key enter
            wait 1000
            key enter
            wait 300
            {Keys("tab", 2)}
            key enter
            wait 1000
            {Keys("tab", 3)}
            key enter
            wait 1500
            screenshot SHOTS/bt-off.png
            {Keys("tab", 4)}
            key enter
            wait 2000
            screenshot SHOTS/bt-on-again.png
            {Keys("tab", 4)}
            key enter
            wait 600
            key esc
            wait 60000
            """);
        await run.UntilAsync(l => l.EndsWith("bluetooth: disconnect done", StringComparison.Ordinal));
        await run.UntilAsync(l => l.EndsWith("bluetooth: forget done", StringComparison.Ordinal));
        await run.UntilAsync(l => l.EndsWith("bluetooth: turn off: done", StringComparison.Ordinal));
        await run.UntilAsync(l => l.EndsWith("bluetooth: turn on: done", StringComparison.Ordinal));
        await run.UntilAsync(l => l.EndsWith("bluetooth closed", StringComparison.Ordinal));
        // Visible was turned on twice, and ends with the popup.
        for (var i = 0; i < 100 && Visible(run).Length < 3; i++)
            await Task.Delay(50, Token);
        Assert.Equal(["True", "True", "False"], Visible(run));
        // It searched once when it opened, and once when it was on again.
        Assert.Equal(2, run.BlueZ.Calls().Count(c => c == "StartDiscovery"));

        static string[] Visible(Run run) => [.. run.BlueZ.Calls().Where(c => c.StartsWith("Discoverable=", StringComparison.Ordinal))
            .Select(c => c.Contains("true", StringComparison.OrdinalIgnoreCase) ? "True" : "False")];
    }

    [Fact]
    public async Task DevicesMayAskWhileThePopupIsOpen()
    {
        await using var run = await Run.StartAsync("asked", Language, $"""
            {OpenIt(Language)}
            wait 2500
            screenshot SHOTS/bt-asked.png
            wait 500
            key esc
            wait 60000
            """);
        await run.UntilAsync(l => l.Contains("layout: ", StringComparison.Ordinal) && l.Contains("Bluetooth ", StringComparison.Ordinal));
        // Closed: refused at once, and nothing appears.
        Assert.Equal("org.bluez.Error.Rejected", await run.BlueZ.AskAsync(run.Phone, PairWith.Compare).WaitAsync(Patience, Token));
        await run.UntilAsync(l => l.EndsWith("bluetooth opened", StringComparison.Ordinal));
        await run.CalledAsync("RequestDefaultAgent");
        var asking = run.BlueZ.AskAsync(run.Phone, PairWith.Compare, 482913);
        await run.UntilAsync(l => l == "bluetooth: asked to pair: CompareCode, by the device");
        Assert.False(asking.IsCompleted);
        // Closing the popup is a no.
        Assert.Equal("org.bluez.Error.Rejected", await asking.WaitAsync(Patience, Token));
        await run.UntilAsync(l => l.EndsWith("bluetooth closed", StringComparison.Ordinal));
    }

    [Fact]
    public async Task TheIconComesAndGoesWithBlueZ()
    {
        await using var run = await Run.StartAsync("absent", "en-US", "wait 60000", present: false);
        await run.UntilAsync(l => Placed(l, "Bell"));
        await Task.Delay(1000, Token);
        Assert.DoesNotContain(run.Said(), l => l.Contains("Bluetooth ", StringComparison.Ordinal) && l.Contains("layout: ", StringComparison.Ordinal));
        await run.AppearAsync();
        await run.UntilAsync(l => Placed(l, "Bluetooth"));
    }

    [Theory]
    [InlineData("qps-ploc")]
    [InlineData("en-US")]
    [InlineData("ja-JP")]
    public async Task EveryTextIsTranslatedAndFits(string language)
    {
        // A code to compare, then its failure; a code to type; a PIN; a
        // connection that fails; and off.
        await using var run = await Run.StartAsync("text-" + language, language, $"""
            {OpenIt(language)}
            screenshot SHOTS/bt-text-{language}-1.png
            {ToDevice(4)}
            key enter
            wait 300
            key tab
            key enter
            wait 800
            screenshot SHOTS/bt-text-{language}-2.png
            wait 500
            key tab
            key enter
            wait 1000
            {Keys("down")}
            key enter
            wait 300
            key tab
            key enter
            wait 600
            screenshot SHOTS/bt-text-{language}-3.png
            wait 1500
            {Keys("down", 2)}
            key enter
            wait 300
            key tab
            key enter
            wait 1000
            screenshot SHOTS/bt-text-{language}-4.png
            {Keys("up", 5)}
            key enter
            wait 300
            key tab
            key enter
            wait 1000
            screenshot SHOTS/bt-text-{language}-5.png
            wait 500
            key esc
            wait 1000
            click {Button(language)} {Y}
            wait 1000
            {Keys("tab", 3)}
            key enter
            wait 1000
            screenshot SHOTS/bt-text-{language}-6.png
            wait 500
            key esc
            wait 60000
            """, bluez =>
        {
            bluez.AddNearby(LongName, "phone", PairWith.Pin);
            bluez.PairError = ("AuthenticationFailed", "");
            bluez.ConnectError = ("Failed", "br-connection-key-missing");
        }, audit: true);
        await run.UntilAsync(_ => run.Said().Count(l => l.EndsWith("bluetooth closed", StringComparison.Ordinal)) == 2);
        string[] ended = [.. run.Said().Where(l => l.Contains("bluetooth: pair ", StringComparison.Ordinal) && l.StartsWith("panel", StringComparison.Ordinal)
            || l.Contains("bluetooth: turn", StringComparison.Ordinal) || l.Contains("bluetooth: connect ", StringComparison.Ordinal) && l.StartsWith("panel", StringComparison.Ordinal))
            .Select(l => l[(l.LastIndexOf(' ') + 1)..])];
        Assert.Equal(["Refused", "Refused", "NotSupported", "Forgotten", "done"], ended);
        string[] texts = [.. run.Said().Where(l => l.StartsWith("text: ", StringComparison.Ordinal))];
        // Only the name that is too long, which ends in an ellipsis.
        Assert.All(texts.Where(l => l.StartsWith("text: cut ", StringComparison.Ordinal)), l => Assert.EndsWith(": " + LongName, l, StringComparison.Ordinal));
        if (language == "qps-ploc")
            Assert.DoesNotContain(texts, l => l.StartsWith("text: plain ", StringComparison.Ordinal));
    }

    [Fact]
    public async Task TheGearOpensTheSettings()
    {
        await using var run = await Run.StartAsync("gear", Language, $"""
            {OpenIt(Language)}
            key tab
            wait 200
            screenshot SHOTS/bt-gear.png
            wait 500
            key enter
            wait 60000
            """);
        await run.UntilAsync(l => l.EndsWith("bluetooth closed", StringComparison.Ordinal));
        for (var i = 0; i < 100 && run.SettingsAsked.Length == 0; i++)
            await Task.Delay(50, Token);
        Assert.Equal("--page bluetooth\n", run.SettingsAsked);
    }

    // ---- The icon ----

    [Fact]
    public void TheIconSaysWhatIsConnected()
    {
        static BluetoothDevice Device(string id, bool connected) => new(id, "Device", BluetoothDeviceKind.Mouse, true, connected, null, BluetoothWork.None);
        var on = new BluetoothState { Available = true, On = true };
        var (glyph, dot, tip) = BluetoothButton.Look(on with { Devices = [Device("1", true), Device("2", true), Device("3", false)] }, false);
        Assert.Equal(("bluetooth", false), (glyph, dot));
        Assert.Contains("2", tip, StringComparison.Ordinal);
        Assert.Equal("bluetooth-off", BluetoothButton.Look(on with { On = false }, false).Glyph);
        // A question behind the closed popup has the dot.
        var asks = on with { Request = new PairingRequest("1", "Device", BluetoothDeviceKind.Mouse, PairingStep.Allow, "", 0, false) };
        Assert.True(BluetoothButton.Look(asks, false).Dot);
        Assert.False(BluetoothButton.Look(asks, true).Dot);
    }

    /// <summary>The shell in a compositor, with the stand-in.</summary>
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
            BlueZ = new BlueZStandIn(_standIns);
        }

        public BlueZStandIn BlueZ { get; }

        /// <summary>A phone nearby.</summary>
        public string Phone { get; private set; } = "";

        public static async Task<Run> StartAsync(string name, string language, string script, Action<BlueZStandIn>? prepare = null,
            bool present = true, bool audit = false)
        {
            var program = HeadlessCompositor.Program;
            Assert.SkipWhen(program is null, "No reika-comp: set REIKA_COMP, or build the reika-comp checkout beside this one.");
            Assert.SkipWhen(PrivateBus.Daemon is null, "No dbus-daemon.");
            var run = new Run(Directory.CreateTempSubdirectory($"reika-bluetooth-{name}-").FullName, await PrivateBus.StartAsync());
            try
            {
                await run._standIns.ConnectAsync();
                var bluez = run.BlueZ;
                // In the order of the applet: connected, paired, nearby.
                bluez.AddPaired("Hosaka mouse", "input-mouse", connected: true, battery: 38);
                bluez.AddPaired("Ono-Sendai deck", "input-keyboard", connected: true, battery: 12);
                bluez.AddPaired("Molly's phone", "phone");
                bluez.AddPaired("Sense/Net buds", "audio-headset");
                run.Phone = bluez.AddNearby("Case's phone", "phone", PairWith.Compare);
                bluez.AddNearby("Braun keyboard", "input-keyboard", PairWith.Type);
                bluez.AddNearby("Villa Straylight speaker", "audio-card");
                bluez.AddNearby(null);
                bluez.AddNearby(null);
                prepare?.Invoke(bluez);
                if (present)
                    await run.AppearAsync();

                // For the gear.
                var settings = Path.Combine(run._folder, "reika-settings");
                File.WriteAllText(settings, "#!/bin/sh\necho \"$*\" >> \"$(dirname \"$0\")/settings-asked\"\n");
                File.SetUnixFileMode(settings, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);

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
                var environment = new Dictionary<string, string> { ["XDG_STATE_HOME"] = Path.Combine(run._folder, "state") };
                if (audit)
                    environment["REIKA_TEXT_AUDIT"] = "1";
                string[] theme = Set("REIKA_SHOTS_THEME") is { } id ? ["--theme", id] : [];
                // Without the network there is no radio switch: never the machine's.
                run._shell = run._compositor.Start(Shell, ["--no-tray", "--no-audio", "--no-polkit", "--no-power-key", "--no-theme-export", "--no-network",
                    "--language", language, .. theme, "--notifications-bus", run._bus.Address, "--power-bus", run._bus.Address,
                    "--bluetooth-bus", run._bus.Address, "--settings", settings], environment);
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

        /// <summary>What the settings app was started with.</summary>
        public string SettingsAsked => Path.Combine(_folder, "settings-asked") is var file && File.Exists(file) ? File.ReadAllText(file) : "";

        /// <summary>BlueZ starts.</summary>
        public async Task AppearAsync()
        {
            _standIns.AddMethodHandler(BlueZ);
            await _standIns.RequestNameAsync(BlueZStandIn.Name);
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

        public Task UntilAsync(Func<string, bool> match) => UntilAsync(() => Said().Any(match));

        /// <summary>BlueZ was called.</summary>
        public Task CalledAsync(string member) => UntilAsync(() => BlueZ.Calls().Contains(member));

        async Task UntilAsync(Func<bool> done)
        {
            var waited = Stopwatch.StartNew();
            while (!done())
            {
                if (_shell!.HasExited || waited.Elapsed > Patience)
                    Assert.Fail($"Not seen. BlueZ: {string.Join(", ", BlueZ.Calls())}. The shell said:\n{string.Join('\n', Said())}");
                await Task.Delay(50, Token);
            }
        }

        public async ValueTask DisposeAsync()
        {
            if (_shell is { HasExited: false })
                _shell.Kill();
            _shell?.WaitForExit();
            _shell?.Dispose();
            _compositor?.Dispose();
            _standIns.Dispose();
            await _bus.DisposeAsync();
            Directory.Delete(_folder, recursive: true);
        }
    }
}
