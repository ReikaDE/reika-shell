// SPDX-FileCopyrightText: 2026 ReikaDE contributors
// SPDX-License-Identifier: GPL-3.0-or-later

using System.Runtime.InteropServices;
using System.Security.Cryptography;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Threading;
using Reika.Services.Power;
using Reika.Services.Time;
using Reika.Shell.Settings;
using Reika.Shell.Surfaces;
using Reika.UI;
using Tmds.DBus.Protocol;

namespace Reika.Lock;

/// <summary>
/// The lock: it asks the compositor to lock, puts a lock on every screen
/// (and on screens plugged in later), shows the password panel on the
/// screen that has the keyboard (the compositor gives it to the one under
/// the pointer) and moves it with the pointer, clearing a half-typed
/// password. Only a right password or the user's finger unlocks. Ending any other way (a
/// signal, a crash, the compositor refusing) leaves the session locked:
/// the compositor keeps it so and starts its locker again.
/// </summary>
static class LockHost
{
    static readonly List<LockView> Views = [];
    static readonly Attempts Tries = new(TimeProvider.System);
    static ShellLock? _lock;
    static LockModel _model = null!;
    static IAuthenticator _authenticator = null!;
    static LockView? _prompt;
    static bool _busy, _failed, _error, _unlocking;
    static string? _moduleMessage;
    // pam_faillock's record of the account; null where it does not count.
    static string? _faillockConf;
    static FaillockState? _faillock;
    static NowPlaying? _media;
    static UnreadCount? _unread;
    static PowerService? _power;
    static TimeService? _time;
    static DBusConnection? _bus;
    // Kept, or the handlers go with them.
    static PosixSignalRegistration[] _signals = [];
    static readonly TimeSpan Confirmation = TimeSpan.FromSeconds(10);
    static Timer? _watchdog;
    static bool _confirmed;
    static Logins? _logins;
    static FingerUnlock? _finger;
    static (DateTimeOffset Wall, long Ran)? _lastTick;
    static string? _systemBus;
    static string _session = "reika-session";

    public static async Task StartAsync(string[] args)
    {
        Log.Write($"lock: started, pid {Environment.ProcessId}");
        _signals = [EndOn(PosixSignal.SIGTERM), EndOn(PosixSignal.SIGINT), EndOn(PosixSignal.SIGHUP)];
        _authenticator = Authenticators.Make();
        if (!ShellLock.IsSupported)
        {
            Log.Write("lock: the compositor offers no session lock (or not to this program)");
            Exit(1);
            return;
        }
        _systemBus = Program.Option(args, "--power-bus");
        _session = Program.Option(args, "--session-command") ?? "reika-session";
        var settings = LoadSettings();
        var account = Account.Current();
        _media = new NowPlaying();
        _model = new LockModel(account, Environment.MachineName, settings.Wallpaper, settings.Clock24, _media);
        // Locked already (the lock started again after wrong passwords)?
        _faillockConf = Authenticators.FaillockConf(args);
        ReadFaillock();
        _model.Ticked += (_, _) =>
        {
            Tick();
            _prompt?.Power?.SetBar(_model.Battery, _model.Now);
        };

        // A refused lock's surfaces are never configured, and the toolkit
        // waits for that on the UI thread, which then never hears that the
        // lock was refused: without the compositor's word in time, the
        // program ends. The session stays as it is either way.
        _watchdog = new Timer(_ =>
        {
            if (Volatile.Read(ref _confirmed))
                return;
            Log.Write($"lock: not confirmed in {Confirmation.TotalSeconds:0} s (refused, or the compositor is stuck); ending");
            ProcessEnd.Now(1);
        }, null, Confirmation, Timeout.InfiniteTimeSpan);
        _lock = await ShellLock.LockAsync(output => View(output.Name));
        _lock.Locked += (_, _) =>
        {
            Volatile.Write(ref _confirmed, true);
            Log.Write($"lock: locked ({string.Join(", ", _lock.Windows.Keys.Order(StringComparer.Ordinal))})");
            StartFinger(args);
        };
        _lock.Finished += (_, _) =>
        {
            if (_unlocking)
                return;
            Log.Write("lock: the compositor ended the lock, or another program holds it");
            Exit(1);
        };
        Log.Write($"lock: asked, for {account.Login}");

        // What the bottom bar and now playing need; none of it is needed to unlock.
        StartPower(args);
        StartTime(args);
        Log.Run(StartSessionBusAsync(Program.Option(args, "--session-bus") ?? DBusAddress.Session), "lock: session bus");
    }

    static ShellSettings LoadSettings()
    {
        try
        {
            return ShellSettings.Load(ShellSettings.Layers, p => Log.Write($"settings: {p}"));
        }
        catch (Reika.Config.ConfigException e)
        {
            Log.Write($"settings: {e.Message}");
            return new ShellSettings();
        }
    }

    static LockView View(string output)
    {
        var view = new LockView(output, _model);
        view.Activated += (_, _) => MovePrompt(view);
        view.PowerRequested += (_, _) => OpenPower(view);
        view.Field.Submitted += (_, _) => Submit(view);
        view.Field.Edited += (_, _) =>
        {
            _failed = _error = false;
            _moduleMessage = null;
            UpdateStatus();
        };
        view.UsedByPerson += (_, _) => _finger?.Here();
        view.Field.CapsLockChanged += (_, _) => UpdateStatus();
        view.AttachedToVisualTree += (_, _) =>
        {
            Views.Add(view);
            if (_finger is { } finger)
                view.SetFinger(finger.State, finger.Left);
            if (TopLevel.GetTopLevel(view) is WindowBase window)
                window.Activated += (_, _) => MovePrompt(view);
            Log.Write($"lock: screen {output}");
            if (_prompt is null)
                MovePrompt(view);
            else
                view.SetPrompt(false);
        };
        view.DetachedFromVisualTree += (_, _) =>
        {
            Views.Remove(view);
            Log.Write($"lock: screen {output} gone");
            if (_prompt == view)
            {
                _prompt = null;
                if (Views.Count > 0)
                    MovePrompt(Views[0]);
            }
        };
        return view;
    }

    /// <summary>The password panel goes to this screen; the other one's half-typed password is cleared.</summary>
    static void MovePrompt(LockView view)
    {
        if (!Views.Contains(view))
            return;
        // The window has the keyboard now: the field (or the power prompt) takes it.
        if (_prompt == view)
        {
            if (view.Power is { } power)
                power.FocusSelected();
            else
                view.Field.Focus();
            return;
        }
        // The power prompt stays on its screen: moving away closes it.
        if (_prompt?.Power is not null)
        {
            _prompt.HidePower();
            Log.Write($"lock: power prompt on {_prompt.OutputName} closed (the prompt moved)");
        }
        _prompt?.SetPrompt(false);
        _prompt = view;
        view.SetPrompt(true);
        _failed = _error = false;
        _moduleMessage = null;
        UpdateStatus();
        view.Field.Focus();
        Log.Write($"lock: prompt on {view.OutputName}");
    }

    /// <summary>
    /// The bar's power button: the power prompt on this screen, with Sleep,
    /// Restart, and Shut down, and no countdown (anyone at the keyboard can
    /// press it). Locking and logging out are not offered here.
    /// </summary>
    static async void OpenPower(LockView view)
    {
        MovePrompt(view);
        if (_prompt != view || view.Power is not null || _unlocking)
            return;
        var facts = LoginFacts.None;
        try
        {
            facts = await Logins.ReadAsync().WaitAsync(TimeSpan.FromSeconds(2));
        }
        catch (Exception e)
        {
            Log.Write($"lock: logind does not say who is signed in: {e.Message}");
        }
        if (_prompt != view || view.Power is not null || _unlocking)
            return;
        var prompt = new PowerPrompt(new PowerPromptOptions(
            [PowerAction.Sleep, PowerAction.Restart, PowerAction.Shutdown],
            PowerAction.Sleep,
            Countdown: 0,
            _model.Account,
            _model.Host,
            facts,
            _model.Clock24));
        prompt.Chose += (_, a) => Log.Write($"lock: power: chose {a}");
        prompt.Canceled += (_, _) => ClosePower(view, "canceled");
        prompt.Confirmed += (_, a) => RunPower(view, prompt, a);
        prompt.SetBar(_model.Battery, _model.Now);
        view.ShowPower(prompt);
        Dispatcher.UIThread.Post(prompt.FocusSelected, DispatcherPriority.Loaded);
        Log.Write($"lock: power prompt on {view.OutputName}, {facts.Others.Count} other logins");
    }

    static Logins Logins => _logins ??= new Logins(_systemBus);

    static void ClosePower(LockView view, string why)
    {
        if (view.Power is null)
            return;
        view.HidePower();
        Log.Write($"lock: power prompt closed ({why})");
        if (_prompt == view)
            view.Field.Focus();
    }

    static async void RunPower(LockView view, PowerPrompt prompt, PowerAction action)
    {
        Log.Write($"lock: power: {action}");
        try
        {
            await PowerActions.RunAsync(action, Logins, _session);
        }
        catch (Exception e)
        {
            Log.Write($"lock: power: {action} failed: {e.Message}");
            if (view.Power == prompt)
                prompt.Failed(e.Message);
            return;
        }
        await Task.Delay(TimeSpan.FromMilliseconds(600));
        if (view.Power == prompt)
            ClosePower(view, $"{action} started");
    }

    static void Submit(LockView view)
    {
        if (view != _prompt || _busy || _unlocking || Wait > TimeSpan.Zero || view.Field.Length == 0)
            return;
        var password = view.Field.Take();
        _busy = true;
        _failed = _error = false;
        _moduleMessage = null;
        UpdateStatus();
        Log.Write("lock: checking the password");
        Log.Run(CheckAsync(password), "lock");
    }

    static async Task CheckAsync(byte[] password)
    {
        AuthOutcome outcome;
        try
        {
            outcome = await Task.Run(() => _authenticator.Authenticate(_model.Account.Login, password));
        }
        catch (Exception e)
        {
            outcome = new AuthOutcome(AuthResult.Error, [], e.Message);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(password);
        }
        _busy = false;
        switch (outcome.Result)
        {
            case AuthResult.Success:
                if (outcome.Detail is { } detail)
                    Log.Write($"lock: {detail}");
                Unlock();
                return;
            case AuthResult.Failed or AuthResult.TooManyTries:
                Tries.Failed();
                _failed = true;
                _moduleMessage = outcome.Messages.LastOrDefault();
                Log.Write($"lock: wrong password ({outcome.Detail}); {Tries.Left} tries left");
                ReadFaillock();
                _prompt?.Shake();
                break;
            default:
                _error = true;
                _moduleMessage = outcome.Messages.LastOrDefault();
                Log.Write($"lock: the password cannot be checked: {outcome.Detail}");
                break;
        }
        UpdateStatus();
        _prompt?.Field.Focus();
    }

    /// <summary>The status line of the screen with the prompt, in the design's order.</summary>
    static void UpdateStatus()
    {
        if (_prompt is not { } view)
            return;
        var own = Tries.Remaining;
        var locked = FaillockRemaining;
        if (_busy)
            view.SetStatus(Strings.LockVerifying, StatusTone.Busy, enabled: false);
        else if (locked > TimeSpan.Zero && locked >= own)
            view.SetStatus(Strings.LockLockedOut((int)Math.Ceiling(locked.TotalMinutes)), StatusTone.Error, enabled: false);
        else if (own > TimeSpan.Zero)
            view.SetStatus(Strings.LockWait((int)Math.Ceiling(own.TotalSeconds)), StatusTone.Error, enabled: false);
        else if (_faillock?.Forever == true)
            // Tries stay possible: an administrator may unlock it meanwhile.
            view.SetStatus(Strings.LockLockedOutForever, StatusTone.Error, enabled: true);
        else if (_failed)
            view.SetStatus(_moduleMessage ?? WrongText(), StatusTone.Error, enabled: true);
        else if (_error)
            view.SetStatus(_moduleMessage ?? Strings.LockError, StatusTone.Error, enabled: true);
        else if (view.Field.CapsLock == true)
            view.SetStatus(Strings.LockCapsLock, StatusTone.Warning, enabled: true);
        else
            view.SetStatus(Strings.LockPrompt, StatusTone.Prompt, enabled: true);
    }

    /// <summary>How long until a try is allowed: the lock's own wait, or pam_faillock's lock.</summary>
    static TimeSpan Wait => FaillockRemaining > Tries.Remaining ? FaillockRemaining : Tries.Remaining;

    static TimeSpan FaillockRemaining
        => _faillock?.LockedUntil is { } until && until > DateTimeOffset.Now ? until - DateTimeOffset.Now : TimeSpan.Zero;

    /// <summary>A wrong password: the tries left before whichever wait comes first.</summary>
    static string WrongText()
    {
        if (_faillock is { Left: var left } state && left <= Tries.Left)
        {
            return state.UnlockTime == TimeSpan.Zero
                ? Strings.LockWrongFaillockForever(left)
                : Strings.LockWrongFaillock(left, (int)Math.Ceiling(state.UnlockTime.TotalMinutes));
        }
        return Strings.LockWrong(Tries.Left);
    }

    static void ReadFaillock()
    {
        if (_faillockConf is null)
            return;
        var before = _faillock;
        _faillock = Faillock.Read(_model.Account.Login, _faillockConf, DateTimeOffset.Now);
        if (_faillock == before)
            return;
        if (_faillock is { Forever: true })
            Log.Write("lock: faillock: the account is locked until an administrator unlocks it");
        else if (_faillock?.LockedUntil is { } until)
            Log.Write($"lock: faillock: the account is locked for {Math.Ceiling((until - DateTimeOffset.Now).TotalMinutes):0} min");
        else if (_faillock is { } state)
            Log.Write($"lock: faillock: {state.Left} tries left");
    }

    /// <summary>
    /// Waits for a finger beside the password. While pam_faillock locks the
    /// account, a finger does not unlock either, as at a login.
    /// </summary>
    static void StartFinger(string[] args)
    {
        if (_finger is not null)
            return;
        var finger = new FingerUnlock(Authenticators.MakeFinger(args), _model.Account.Login,
            () => _faillock?.Forever != true && FaillockRemaining == TimeSpan.Zero, TimeProvider.System);
        finger.Changed += (_, _) =>
        {
            foreach (var view in Views)
                view.SetFinger(finger.State, finger.Left);
        };
        finger.Matched += (_, _) => Unlock();
        _finger = finger;
        Log.Run(finger.RunAsync(), "finger");
    }

    /// <summary>
    /// Whether the computer slept since the last call: the wall clock went on
    /// and the monotonic one did not.
    /// </summary>
    static bool Slept()
    {
        var (wall, ran) = (DateTimeOffset.UtcNow, System.Diagnostics.Stopwatch.GetTimestamp());
        var slept = _lastTick is { } last && wall - last.Wall - System.Diagnostics.Stopwatch.GetElapsedTime(last.Ran, ran) > TimeSpan.FromSeconds(2);
        _lastTick = (wall, ran);
        return slept;
    }

    static bool _waiting;

    /// <summary>Every second: the wait's countdown, and the field again when it ends.</summary>
    static void Tick()
    {
        if (Slept())
            _finger?.Resumed();
        else
            _finger?.Wake();
        var waiting = Wait > TimeSpan.Zero;
        if (waiting || _waiting)
        {
            if (_waiting && !waiting)
            {
                // pam_faillock's lock is over by time.
                ReadFaillock();
                _failed = false;
                Log.Write("lock: the wait is over");
            }
            UpdateStatus();
            if (!waiting)
                _prompt?.Field.Focus();
        }
        _waiting = waiting;
    }

    static void Unlock()
    {
        if (_lock is not { } shellLock || _unlocking)
            return;
        _unlocking = true;
        _finger?.Stop();
        Log.Write("lock: unlocking");
        shellLock.Unlock();
        // Time for the request to reach the compositor before the
        // connection closes; it would stay locked otherwise, which is safe.
        DispatcherTimer.RunOnce(() =>
        {
            Log.Write("lock: unlocked");
            Exit(0);
        }, TimeSpan.FromMilliseconds(250));
    }

    static void StartPower(string[] args)
    {
        if (args.Contains("--no-power"))
            return;
        var power = new PowerService(Program.Option(args, "--power-bus"), SynchronizationContext.Current);
        power.Changed += (_, _) => _model.SetBattery(power.State.Battery?.Percent);
        _power = power;
        Log.Run(StartedPower(power), "power");
    }

    /// <summary>The clock follows the computer's time zone, which .NET reads only once.</summary>
    static void StartTime(string[] args)
    {
        var zone = "";
        var time = new TimeService(Program.Option(args, "--power-bus"), SynchronizationContext.Current);
        time.Diagnostic += (_, what) => Log.Write($"time: {what}");
        time.Changed += (_, _) =>
        {
            if (zone.Length > 0 && time.State.Zone != zone)
                Log.Write("time: the time zone changed");
            zone = time.State.Zone;
        };
        _time = time;
        Log.Run(time.StartAsync(), "time");
    }

    static async Task StartedPower(PowerService power)
    {
        if (!await power.StartAsync())
            Log.Write("power: not started");
        _model.SetBattery(power.State.Battery?.Percent);
    }

    /// <summary>Now playing, and the shell's unread count, on the session bus.</summary>
    static async Task StartSessionBusAsync(string? address)
    {
        if (address is null)
        {
            Log.Write("lock: no session bus");
            return;
        }
        var bus = new DBusConnection(address);
        try
        {
            await bus.ConnectAsync();
        }
        catch (Exception e)
        {
            Log.Write($"lock: cannot reach the session bus: {e.Message}");
            bus.Dispose();
            return;
        }
        _bus = bus;
        _unread = new UnreadCount();
        _unread.Changed += (_, _) => _model.SetNotifications(_unread.Count);
        await _media!.StartAsync(bus);
        await _unread.StartAsync(bus);
    }

    static PosixSignalRegistration EndOn(PosixSignal signal) => PosixSignalRegistration.Create(signal, context =>
    {
        context.Cancel = true;
        Dispatcher.UIThread.Post(() =>
        {
            Log.Write($"lock: ending on {context.Signal}; the session stays locked");
            Exit(0);
        });
    });

    static void Exit(int code)
    {
        _media?.Dispose();
        _unread?.Dispose();
        _bus?.Dispose();
        _logins?.Dispose();
        if (_power is { } power)
            _ = power.DisposeAsync();
        if (_time is { } time)
            _ = time.DisposeAsync();
        if (Application.Current?.ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
            desktop.Shutdown(code);
        else
            ProcessEnd.Now(code);
    }
}

/// <summary>How the password and the finger are checked: PAM; stand-ins only in the test build.</summary>
static partial class Authenticators
{
#if REIKA_LOCK_TEST
    public static IAuthenticator Make() => new TestAuthenticator();

    public static IFingerReader MakeFinger(string[] args) => new TestFingerReader(Program.Option(args, "--finger-file"));

    /// <summary>The test build reads a faillock.conf only when a test names one.</summary>
    public static string? FaillockConf(string[] args) => Program.Option(args, "--faillock-conf");
#else
    public static IAuthenticator Make() => new PamAuthenticator();

    public static IFingerReader MakeFinger(string[] args) => new PamFingerReader(Program.Option(args, "--power-bus"));

    public static string? FaillockConf(string[] args) => Faillock.Conf;
#endif
}
