// SPDX-FileCopyrightText: 2026 ReikaDE contributors
// SPDX-License-Identifier: GPL-3.0-or-later

using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Threading;
using Reika.Shell.Desktop;
using Reika.Shell.Surfaces;

namespace Reika.Shell.Power;

/// <summary>
/// The power prompt in the shell, from the launcher's power row and the
/// power key: an overlay on every screen (the wallpaper under the scrim,
/// over windows and panels), with the prompt on one of them, which holds
/// the keyboard. One at a time.
/// </summary>
/// <remarks>
/// It closes, and its countdown stops, when its screen loses the keyboard:
/// a lock took it (nothing acts behind the lock screen), or the screen
/// went. Lock and Sleep go through logind; Log out, Restart, and Shut down
/// through <c>reika-session logout</c>, which asks programs to close first
/// and waits for them, so the prompt closes once that started.
/// </remarks>
static class PowerHost
{
    /// <summary>How long "Shutting down…" shows before the prompt closes.</summary>
    static readonly TimeSpan Linger = TimeSpan.FromMilliseconds(600);

    static PerOutput<PowerWindow>? _windows;
    static PowerPrompt? _prompt;
    static string? _output;
    static Logins? _logins;
    static string? _powerBus;
    static string _session = "reika-session";
    static bool _running;
    static DispatcherTimer? _clock;
    // Kept open while the shell runs: logind leaves the power key to it.
    static Microsoft.Win32.SafeHandles.SafeFileHandle? _powerKey;

    /// <summary>Whether the prompt is open.</summary>
    public static bool IsOpen => _windows is not null;

    /// <summary>
    /// The options: <c>--power-bus</c> stands in for the system bus, and
    /// <c>--session-command</c> for <c>reika-session</c> (tests).
    /// </summary>
    public static void Start(string[] args)
    {
        _powerBus = Program.Option(args, "--power-bus");
        _session = Program.Option(args, "--session-command") ?? "reika-session";
        if (!args.Contains("--no-power-key"))
            Log.Run(HoldPowerKeyAsync(), "power");
    }

    static async Task HoldPowerKeyAsync()
    {
        try
        {
            _powerKey = await Logins.InhibitPowerKeyAsync("The shell asks what the power key does");
            Log.Write("power: the power key opens the prompt");
        }
        catch (Exception e)
        {
            Log.Write($"power: logind keeps the power key: {e.Message}");
        }
    }

    /// <summary>logind, shared with the polkit agent.</summary>
    internal static Logins Logins => _logins ??= new Logins(_powerBus);

    /// <summary>Opens the prompt with an action selected and its countdown, unless it is open.</summary>
    /// <param name="action">The tile selected, whose countdown runs.</param>
    /// <param name="output">The screen for the prompt; the primary one when null or gone.</param>
    /// <param name="why">For the log: the launcher, the power key.</param>
    public static async void Open(PowerAction action, string? output, string why)
    {
        if (IsOpen)
        {
            Log.Write($"power: already open; {why} changes nothing");
            return;
        }
        output = output is not null && ShellOutputs.Find(output) is not null ? output : ShellHost.Primary;
        if (output is null)
            return;
        _output = output;
        var facts = LoginFacts.None;
        try
        {
            facts = await Logins.ReadAsync().WaitAsync(TimeSpan.FromSeconds(2));
        }
        catch (Exception e)
        {
            Log.Write($"power: logind does not say who is signed in: {e.Message}");
        }
        if (IsOpen)
            return;
        var settings = ShellHost.Settings;
        _prompt = new PowerPrompt(new PowerPromptOptions(
            [PowerAction.Lock, PowerAction.Sleep, PowerAction.Logout, PowerAction.Restart, PowerAction.Shutdown],
            action,
            Countdown: 30,
            Account.Current(),
            Environment.MachineName,
            facts,
            settings.Clock24));
        _prompt.Confirmed += (_, a) => Run(a);
        _prompt.Canceled += (_, _) => Close("canceled");
        _prompt.Chose += (_, a) => Log.Write($"power: chose {a}");
        UpdateBar();
        Log.Write($"power: open on {output} ({why}), {action} in 30 s, {facts.Others.Count} other logins");
        _windows = new PerOutput<PowerWindow>(o => new PowerWindow(o.Name, o.Name == _output ? _prompt : null));
        _windows.Removed += (_, window) =>
        {
            if (window.Prompt is not null && IsOpen)
                Close($"its screen {window.OutputName} went");
        };
        _clock = new DispatcherTimer(TimeSpan.FromSeconds(1), DispatcherPriority.Normal, (_, _) => UpdateBar());
        _clock.Start();
    }

    /// <summary>The bar's battery and time, each second.</summary>
    static void UpdateBar() => _prompt?.SetBar(ShellPower.Service?.State.Battery?.Percent, DateTime.Now);

    /// <summary>Closes the prompt; nothing acts.</summary>
    public static void Close(string why)
    {
        if (_windows is not { } windows)
            return;
        _windows = null;
        _prompt = null;
        _clock?.Stop();
        _clock = null;
        windows.Dispose();
        Log.Write($"power: closed ({why})");
    }

    /// <summary>The prompt's window lost the keyboard: the session locked, most likely.</summary>
    internal static void LostKeyboard()
    {
        if (_prompt is null)
            return;
        _prompt.StopCountdown();
        Close("its screen lost the keyboard (a lock?)");
    }

    static async void Run(PowerAction action)
    {
        Log.Write($"power: {action}");
        var prompt = _prompt;
        try
        {
            await PowerActions.RunAsync(action, Logins, _session);
        }
        catch (Exception e)
        {
            Log.Write($"power: {action} failed: {e.Message}");
            if (_prompt == prompt)
                prompt?.Failed(e.Message);
            return;
        }
        await Task.Delay(Linger);
        if (_prompt == prompt)
            Close($"{action} started");
    }

    /// <summary>The power key, as the settings say (<c>power.key</c>).</summary>
    public static void PowerKeyPressed()
    {
        var key = ShellHost.Settings.PowerKey;
        switch (key)
        {
            case Settings.PowerKey.Prompt:
                Open(PowerAction.Shutdown, null, "the power key");
                break;
            case Settings.PowerKey.Nothing:
                Log.Write("power: the power key does nothing (power.key)");
                break;
            default:
                RunWithoutPrompt(key == Settings.PowerKey.Sleep ? PowerAction.Sleep : PowerAction.Shutdown, "the power key");
                break;
        }
    }

    /// <summary>An action without the prompt; one at a time.</summary>
    static async void RunWithoutPrompt(PowerAction action, string why)
    {
        if (IsOpen || _running)
        {
            Log.Write($"power: busy; {why} changes nothing");
            return;
        }
        _running = true;
        Log.Write($"power: {action} ({why})");
        try
        {
            await PowerActions.RunAsync(action, Logins, _session);
        }
        catch (Exception e)
        {
            Log.Write($"power: {action} failed: {e.Message}");
        }
        finally
        {
            _running = false;
        }
    }

    /// <summary>Locks now, as the launcher's Lock does: no prompt.</summary>
    public static async void Lock(string why)
    {
        try
        {
            await Logins.LockAsync();
            Log.Write($"power: locked ({why})");
        }
        catch (Exception e)
        {
            Log.Write($"power: cannot lock ({why}): {e.Message}");
        }
    }
}

/// <summary>
/// One screen of the power prompt: over everything, panels included, the
/// wallpaper under the scrim, and on one screen the prompt, which holds
/// the keyboard. The other screens take no keys.
/// </summary>
sealed class PowerWindow : ShellWindow
{
    bool _hadKeyboard;

    public PowerWindow(string output, PowerPrompt? prompt)
        : base(new ShellSurfaceOptions
        {
            Layer = ShellLayer.Overlay,
            Edges = ShellEdges.Top | ShellEdges.Bottom | ShellEdges.Left | ShellEdges.Right,
            ExclusiveZone = -1,
            Keyboard = prompt is null ? ShellKeyboard.None : ShellKeyboard.Exclusive,
            Namespace = "reika-power",
            Output = output,
        })
    {
        OutputName = output;
        Prompt = prompt;
        Background = Brushes.Black;
        var root = new Panel
        {
            Children =
            {
                Wallpaper.Of(ShellHost.Settings.Wallpaper, why => Log.Write($"power: {why}")),
                new Scrim(),
            },
        };
        if (prompt is not null)
            root.Children.Add(prompt);
        Content = root;
        Opened += (_, _) =>
        {
            prompt?.FocusSelected();
            Log.Write($"power: screen {output}{(prompt is null ? "" : ", with the prompt")}");
        };
        Activated += (_, _) =>
        {
            _hadKeyboard = true;
            prompt?.FocusSelected();
        };
        Deactivated += (_, _) =>
        {
            if (prompt is not null && _hadKeyboard)
                Dispatcher.UIThread.Post(PowerHost.LostKeyboard);
        };
    }

    public string OutputName { get; }

    /// <summary>The prompt, on the screen that has it.</summary>
    public PowerPrompt? Prompt { get; }
}
