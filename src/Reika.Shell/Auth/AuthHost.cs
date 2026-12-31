// SPDX-FileCopyrightText: 2026 ReikaDE contributors
// SPDX-License-Identifier: GPL-3.0-or-later

using System.Net.Sockets;
using System.Security.Cryptography;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Threading;
using Reika.Shell.Desktop;
using Reika.Shell.Power;
using Reika.Shell.Surfaces;
using Tmds.DBus.Protocol;

namespace Reika.Shell.Auth;

/// <summary>
/// The authentication prompt (the design's <c>AuthPrompt</c>) for polkit's
/// requests: a veil on every screen (the scrim, no scanlines), and the card
/// on the primary one, which holds the keyboard. One request at a time;
/// the next waits. Three wrong passwords, and the program is told no. A
/// lock (the card loses the keyboard) cancels the request, as does polkit.
/// Where polkit's PAM service takes a finger (<see cref="PolkitFinger"/>),
/// the user's finger answers too, while the prompt waits for the password.
/// </summary>
/// <remarks>
/// Options: <c>--no-polkit</c> starts no agent; <c>--power-bus</c> stands
/// in for the system bus and <c>--polkit-helper PATH</c> for the helper's
/// socket, and <c>--polkit-pam FILE</c> for polkit's PAM service (tests).
/// </remarks>
static class AuthHost
{
    const int Tries = 3;

    static readonly Queue<AuthRequest> Waiting = new();
    static PolkitAgent? _agent;
    static string _helper = PolkitHelper.DefaultSocket;
    static string[] _pam = PolkitFinger.Files;
    static string? _systemBus;
    static Shown? _shown;

    /// <summary>The request on screen, and what belongs to it.</summary>
    sealed class Shown(AuthRequest request, AuthPrompt prompt, PerOutput<AuthWindow> windows)
    {
        public AuthRequest Request { get; } = request;
        public AuthPrompt Prompt { get; } = prompt;
        public PerOutput<AuthWindow> Windows { get; } = windows;
        public CancellationTokenSource Ending { get; } = new();
        public int Failures { get; set; }
        public bool Busy { get; set; }
        public bool Wrong { get; set; }
        public string? Message { get; set; }
        /// <summary>A further question from PAM (after the password), waiting for its answer.</summary>
        public TaskCompletionSource<byte[]?>? Asked { get; set; }
        /// <summary>Granted or refused for good; the prompt only says so for a moment.</summary>
        public bool Over { get; set; }
        public PolkitFinger? Finger { get; set; }
        public FingerUnlock? FingerWait { get; set; }
        public DispatcherTimer? Second { get; set; }
    }

    /// <summary>Whether a request is on screen.</summary>
    public static bool IsOpen => _shown is not null;

    public static void Start(string[] args, Logins logins)
    {
        if (args.Contains("--no-polkit"))
            return;
        _helper = Program.Option(args, "--polkit-helper") ?? PolkitHelper.DefaultSocket;
        if (Program.Option(args, "--polkit-pam") is { } pam)
            _pam = [pam];
        _systemBus = Program.Option(args, "--power-bus");
        var address = _systemBus ?? DBusAddress.System ?? "unix:path=/run/dbus/system_bus_socket";
        Log.Run(StartAsync(address, logins), "auth");
    }

    static async Task StartAsync(string address, Logins logins)
    {
        try
        {
            _agent = await PolkitAgent.StartAsync(address, logins);
            _agent.Requested += (_, request) => Enqueue(request);
        }
        catch (Exception e)
        {
            Log.Write($"auth: no polkit agent: {e}");
        }
    }

    public static void Stop()
    {
        if (_shown is { } shown)
            Finish(shown, false, "the shell ends");
        _agent?.Dispose();
        _agent = null;
    }

    static void Enqueue(AuthRequest request)
    {
        request.Canceled.Token.Register(() => Dispatcher.UIThread.Post(() => CanceledByPolkit(request)));
        Waiting.Enqueue(request);
        ShowNext();
    }

    static void ShowNext()
    {
        while (_shown is null && Waiting.TryDequeue(out var request))
        {
            if (!request.Done.Task.IsCompleted && !request.Canceled.IsCancellationRequested)
                Show(request);
        }
    }

    static void Show(AuthRequest request)
    {
        var output = ShellHost.Primary;
        if (output is null)
        {
            request.Done.TrySetResult(false);
            return;
        }
        var prompt = new AuthPrompt(request, Icon(request.IconName));
        var windows = new PerOutput<AuthWindow>(o =>
        {
            var window = new AuthWindow(o.Name, o.Name == output ? prompt : null);
            // On any screen, beside the card too: someone is here.
            void Used(object? sender, RoutedEventArgs e) => _shown?.FingerWait?.Here();
            window.AddHandler(InputElement.PointerMovedEvent, Used, RoutingStrategies.Tunnel, handledEventsToo: true);
            window.AddHandler(InputElement.KeyDownEvent, Used, RoutingStrategies.Tunnel, handledEventsToo: true);
            return window;
        });
        var shown = new Shown(request, prompt, windows);
        _shown = shown;
        windows.Removed += (_, window) =>
        {
            if (window.Prompt is not null && _shown == shown)
                Finish(shown, false, $"its screen {window.OutputName} went");
        };
        prompt.Canceled += (_, _) => Finish(shown, false, "canceled");
        prompt.IdentityChanged += (_, _) =>
        {
            shown.Wrong = false;
            shown.Message = null;
            Update(shown);
        };
        prompt.Field.Edited += (_, _) =>
        {
            if (!shown.Wrong && shown.Message is null)
                return;
            shown.Wrong = false;
            shown.Message = null;
            Update(shown);
        };
        prompt.Field.CapsLockChanged += (_, _) => Update(shown);
        prompt.Field.Submitted += (_, _) => Submit(shown);
        Update(shown);
        Log.Write($"auth: asking on {output}: {request.ActionId}");
        StartFinger(shown);
    }

    /// <summary>Waits for a finger of the user of this login, when they may answer.</summary>
    static void StartFinger(Shown shown)
    {
        if (shown.Request.Identities.FirstOrDefault(i => i.You) is not { } you)
            return;
        var setup = PolkitFinger.Setup(_pam);
        if (setup == PolkitFingerSetup.Unguarded)
            Log.Write("auth: no finger: polkit-1 has pam_fprintd, but not the pam_exec line that has to follow it (see the README)");
        if (setup != PolkitFingerSetup.Ready)
            return;
        var finger = new PolkitFinger(_helper, shown.Request.Cookie, _systemBus);
        var wait = new FingerUnlock(finger, you.Login, () => true, TimeProvider.System);
        (shown.Finger, shown.FingerWait) = (finger, wait);
        wait.Changed += (_, _) => shown.Prompt.SetFinger(wait.State, wait.Left);
        wait.Matched += (_, _) => Granted(shown);
        shown.Second = new DispatcherTimer(TimeSpan.FromSeconds(1), DispatcherPriority.Background, (_, _) => wait.Wake());
        shown.Second.Start();
        Log.Run(wait.RunAsync(), "finger");
    }

    static void StopFinger(Shown shown)
    {
        shown.Second?.Stop();
        shown.FingerWait?.Stop();
        shown.Finger?.Dispose();
    }

    static Control? Icon(string name)
    {
        if (name.Length == 0 || ShellHost.Icons.Get(name, 22, 2, Colors.White) is not { } bitmap)
            return null;
        return new Image
        {
            Source = bitmap,
            Width = 22,
            Height = 22,
            HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Center,
            VerticalAlignment = Avalonia.Layout.VerticalAlignment.Center,
        };
    }

    /// <summary>The status line, in the lock screen's order.</summary>
    static void Update(Shown shown)
    {
        var prompt = shown.Prompt;
        var who = prompt.Identity.Login;
        prompt.Field.Placeholder = shown.Asked is null ? Strings.AuthPassword : prompt.Field.Placeholder;
        Avalonia.Automation.AutomationProperties.SetName(prompt.Field, Strings.AuthPasswordFor(who));
        if (shown.Busy && shown.Asked is null)
            prompt.SetStatus(Strings.AuthVerifying, AuthTone.Busy, enabled: false);
        else if (shown.Wrong)
            prompt.SetStatus(shown.Message ?? Strings.AuthWrong(Tries - shown.Failures), AuthTone.Error, enabled: true);
        else if (shown.Message is { } message)
            prompt.SetStatus(message, AuthTone.Error, enabled: true);
        else if (prompt.Field.CapsLock == true)
            prompt.SetStatus(Strings.AuthCapsLock, AuthTone.Warning, enabled: true);
        else
            prompt.SetStatus(Strings.AuthPrompt(who), AuthTone.Prompt, enabled: true);
    }

    static void Submit(Shown shown)
    {
        if (_shown != shown || shown.Prompt.Field.Length == 0)
            return;
        var answer = shown.Prompt.Field.Take();
        if (shown.Asked is { } asked)
        {
            shown.Asked = null;
            asked.TrySetResult(answer);
            Update(shown);
            return;
        }
        if (shown.Busy)
        {
            CryptographicOperations.ZeroMemory(answer);
            return;
        }
        shown.Busy = true;
        shown.Wrong = false;
        shown.Message = null;
        Update(shown);
        Log.Run(AttemptAsync(shown, answer), "auth");
    }

    /// <summary>One try: the helper, the password for its first prompt, and its answer.</summary>
    static async Task AttemptAsync(Shown shown, byte[] password)
    {
        var request = shown.Request;
        var cancel = shown.Ending.Token;
        var result = HelperSays.Failure;
        var reached = false;
        try
        {
            var identity = shown.Prompt.Identity;
            // One that waited for a finger in vain asks for the password already; it is the user's own.
            var ready = identity.You && shown.Finger is { } finger ? await finger.TakeAsync(cancel) : null;
            var asks = ready is not null;
            using var helper = ready ?? await PolkitHelper.StartAsync(_helper, identity.Login, request.Cookie, cancel);
            reached = true;
            while (true)
            {
                var line = asks ? new HelperLine(HelperSays.Secret, "") : await helper.ReadAsync(cancel);
                asks = false;
                if (line.Kind is HelperSays.Secret or HelperSays.Question)
                {
                    byte[]? answer = password;
                    password = [];
                    if (answer.Length == 0)
                    {
                        // A further question (a second factor, say): the field asks it.
                        var asked = new TaskCompletionSource<byte[]?>(TaskCreationOptions.RunContinuationsAsynchronously);
                        await Dispatcher.UIThread.InvokeAsync(() =>
                        {
                            shown.Asked = asked;
                            shown.Prompt.Field.Placeholder = line.Text.Trim().TrimEnd(':');
                            shown.Prompt.SetStatus(line.Text.Trim(), AuthTone.Prompt, enabled: true);
                            shown.Prompt.Field.Focus();
                        });
                        using (cancel.Register(() => asked.TrySetResult(null)))
                            answer = await asked.Task;
                        if (answer is null)
                            return;
                    }
                    try
                    {
                        await helper.AnswerAsync(answer, cancel);
                    }
                    finally
                    {
                        CryptographicOperations.ZeroMemory(answer);
                    }
                }
                else if (line.Kind == HelperSays.Error)
                {
                    Log.Write($"auth: PAM says: {line.Text}");
                }
                else if (line.Kind == HelperSays.Info)
                {
                    Log.Write($"auth: PAM tells: {line.Text}");
                    // It waits for something else first, a finger most likely, and may do so for long.
                    await Dispatcher.UIThread.InvokeAsync(() =>
                    {
                        if (_shown == shown && !shown.Over)
                            shown.Prompt.SetStatus(line.Text.Trim(), AuthTone.Busy, enabled: false, canCancel: true);
                    });
                }
                else
                {
                    result = line.Kind;
                    if (line.Kind == HelperSays.Failure && line.Text.Length > 0)
                        Log.Write($"auth: {line.Text}");
                    break;
                }
            }
        }
        catch (OperationCanceledException)
        {
            return;
        }
        catch (Exception e) when (e is SocketException or IOException)
        {
            Log.Write($"auth: polkit's helper cannot be reached ({_helper}): {e.Message}");
        }
        finally
        {
            CryptographicOperations.ZeroMemory(password);
        }
        await Dispatcher.UIThread.InvokeAsync(() => Answered(shown, result, reached));
    }

    static async void Answered(Shown shown, HelperSays result, bool reached)
    {
        if (_shown != shown || shown.Over)
            return;
        shown.Busy = false;
        shown.Asked = null;
        if (result == HelperSays.Success)
        {
            Granted(shown);
            return;
        }
        if (!reached)
        {
            // Not a wrong password: nothing could check it.
            shown.Message = Strings.AuthError;
            Update(shown);
            shown.Prompt.Field.Focus();
            return;
        }
        shown.Failures++;
        Log.Write($"auth: {shown.Request.ActionId}: not granted ({shown.Failures} of {Tries})");
        if (shown.Failures >= Tries)
        {
            shown.Over = true;
            StopFinger(shown);
            shown.Prompt.SetStatus(Strings.AuthFailed(shown.Request.ProgramName), AuthTone.Error, enabled: false);
            shown.Prompt.Shake();
            await Task.Delay(1600);
            Finish(shown, false, "three wrong passwords");
            return;
        }
        // PAM's own words (logged above) vary by module; the design's line says what is left.
        shown.Wrong = true;
        shown.Message = null;
        shown.Prompt.Shake();
        Update(shown);
        shown.Prompt.Field.Focus();
    }

    /// <summary>polkit's helper told polkit yes, for the password or a finger.</summary>
    static async void Granted(Shown shown)
    {
        if (_shown != shown || shown.Over)
            return;
        shown.Over = true;
        StopFinger(shown);
        shown.Prompt.Field.Clear();
        Log.Write($"auth: {shown.Request.ActionId}: granted");
        shown.Prompt.SetStatus(Strings.AuthGranted, AuthTone.Busy, enabled: false);
        await Task.Delay(700);
        Finish(shown, true, "granted");
    }

    static void CanceledByPolkit(AuthRequest request)
    {
        if (_shown is { } shown && shown.Request == request)
            Finish(shown, false, "polkit canceled it");
        else
            request.Done.TrySetResult(false);
    }

    /// <summary>The card lost the keyboard: the session locked, most likely.</summary>
    internal static void LostKeyboard()
    {
        if (_shown is { } shown)
            Finish(shown, false, "its screen lost the keyboard (a lock?)");
    }

    static void Finish(Shown shown, bool granted, string why)
    {
        if (_shown != shown)
            return;
        _shown = null;
        StopFinger(shown);
        shown.Ending.Cancel();
        shown.Asked?.TrySetResult(null);
        shown.Prompt.Field.Clear();
        shown.Windows.Dispose();
        shown.Request.Done.TrySetResult(granted);
        shown.Ending.Dispose();
        Log.Write($"auth: closed ({why})");
        Dispatcher.UIThread.Post(ShowNext);
    }
}

/// <summary>
/// One screen of the authentication prompt: over everything, the scrim
/// without scanlines, and on one screen the card, which holds the keyboard.
/// </summary>
sealed class AuthWindow : ShellWindow
{
    bool _hadKeyboard;

    public AuthWindow(string output, AuthPrompt? prompt)
        : base(new ShellSurfaceOptions
        {
            Layer = ShellLayer.Overlay,
            Edges = ShellEdges.Top | ShellEdges.Bottom | ShellEdges.Left | ShellEdges.Right,
            ExclusiveZone = -1,
            Keyboard = prompt is null ? ShellKeyboard.None : ShellKeyboard.Exclusive,
            Namespace = "reika-auth",
            Output = output,
        })
    {
        OutputName = output;
        Prompt = prompt;
        TransparencyLevelHint = [WindowTransparencyLevel.Transparent];
        Background = Brushes.Transparent;
        var root = new Panel { Children = { new Scrim { Scanlines = false } } };
        if (prompt is not null)
            root.Children.Add(prompt);
        Content = root;
        Opened += (_, _) =>
        {
            prompt?.Field.Focus();
            Log.Write($"auth: screen {output}{(prompt is null ? "" : ", with the prompt")}");
        };
        Activated += (_, _) =>
        {
            _hadKeyboard = true;
            prompt?.Field.Focus();
        };
        Deactivated += (_, _) =>
        {
            if (prompt is not null && _hadKeyboard)
                Dispatcher.UIThread.Post(AuthHost.LostKeyboard);
        };
    }

    public string OutputName { get; }

    /// <summary>The card, on the screen that has it.</summary>
    public AuthPrompt? Prompt { get; }
}
