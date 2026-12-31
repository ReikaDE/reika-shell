// SPDX-FileCopyrightText: 2026 ReikaDE contributors
// SPDX-License-Identifier: GPL-3.0-or-later

namespace Reika.Shell.Auth;

/// <summary>What the lock screen and the password prompt show of the fingerprint reader.</summary>
enum FingerState
{
    /// <summary>Nothing: no reader, no finger known, or it has not been ready yet.</summary>
    None,
    /// <summary>It waits for a finger.</summary>
    Ready,
    /// <summary>It could not read the finger; it waits for another try.</summary>
    Again,
    /// <summary>Not the user's finger; it waits for another try.</summary>
    Missed,
    /// <summary>It rests, as nobody has been here for a while.</summary>
    Resting,
    /// <summary>It was ready before, and cannot be used now.</summary>
    Unavailable,
    /// <summary>Too many wrong fingers: only the password from now on.</summary>
    Off,
}

/// <summary>
/// A finger beside the password, which never waits for it: on the lock
/// screen, and in the prompt for polkit's requests.
/// The reader works only while someone is here (<see cref="Here"/>), as
/// libfprint stops many readers after three minutes for their heat. After
/// <see cref="Allowed"/> wrong fingers it stays off. What goes wrong with
/// the reader is tried again, ever more seldom. Use on one context.
/// </summary>
sealed class FingerUnlock(IFingerReader reader, string user, Func<bool> mayUnlock, TimeProvider time)
{
    public const int Allowed = 5;
    /// <summary>How long after the last sign of a person a new wait begins.</summary>
    public static readonly TimeSpan Presence = TimeSpan.FromMinutes(1);
    /// <summary>A wait that ends sooner than this without a finger is a failure.</summary>
    static readonly TimeSpan Short = TimeSpan.FromSeconds(3);
    static readonly TimeSpan LongestPause = TimeSpan.FromMinutes(1);

    DateTimeOffset _here, _notBefore = DateTimeOffset.MinValue;
    TaskCompletionSource _woken = New();
    int _failures;
    string? _lastFailure;
    // Whether the reader has to be asked for before the next wait.
    bool _ask = true;
    bool _stopped;

    public FingerState State { get; private set; }

    /// <summary>Wrong fingers left before only the password works.</summary>
    public int Left { get; private set; } = Allowed;

    public event EventHandler? Changed;

    /// <summary>A finger of the user.</summary>
    public event EventHandler? Matched;

    static TaskCompletionSource New() => new(TaskCreationOptions.RunContinuationsAsynchronously);

    /// <summary>Someone pressed a key or moved the pointer.</summary>
    public void Here()
    {
        _here = time.GetUtcNow();
        if (State == FingerState.Resting)
            Wake();
    }

    /// <summary>The computer slept: the reader may be back, and someone is here.</summary>
    public void Resumed()
    {
        _here = time.GetUtcNow();
        _notBefore = DateTimeOffset.MinValue;
        _failures = 0;
        _ask = true;
        Wake();
    }

    /// <summary>Call every second: a pause may be over.</summary>
    public void Wake() => _woken.TrySetResult();

    public void Stop()
    {
        _stopped = true;
        Wake();
    }

    /// <summary>Ends with a match, after too many wrong fingers, or with <see cref="Stop"/>.</summary>
    public async Task RunAsync()
    {
        _here = time.GetUtcNow();
        while (!_stopped)
        {
            var now = time.GetUtcNow();
            if (now < _notBefore || !mayUnlock() || now - _here > Presence)
            {
                if (now >= _notBefore && State != FingerState.None)
                    Set(mayUnlock() ? FingerState.Resting : FingerState.Unavailable);
                _woken = New();
                await _woken.Task;
                continue;
            }
            if (_ask)
            {
                bool knows;
                try
                {
                    knows = await reader.KnowsAsync();
                }
                catch (Exception e)
                {
                    Log.Write($"finger: {e.GetType().Name}: {e.Message}");
                    knows = false;
                }
                if (!knows)
                {
                    Failed("no reader that knows a finger");
                    continue;
                }
                _ask = false;
            }
            if (await WaitForFingerAsync())
                return;
        }
    }

    /// <summary>One wait; true when no other is to follow.</summary>
    async Task<bool> WaitForFingerAsync()
    {
        var began = time.GetTimestamp();
        var over = false;
        var context = SynchronizationContext.Current;
        void Heard(bool problem)
        {
            void Show()
            {
                // The last wait's wrong finger stays shown until something else happens.
                if (over || _stopped)
                    return;
                if (problem)
                    Set(FingerState.Again);
                else if (State is not (FingerState.Again or FingerState.Missed))
                    Set(FingerState.Ready);
            }
            if (context is null)
                Show();
            else
                context.Post(_ => Show(), null);
        }
        FingerResult result;
        string? detail;
        try
        {
            (result, detail) = await Task.Factory.StartNew(() => reader.Check(user, Heard),
                CancellationToken.None, TaskCreationOptions.LongRunning, TaskScheduler.Default);
        }
        catch (Exception e)
        {
            (result, detail) = (FingerResult.Nothing, $"{e.GetType().Name}: {e.Message}");
        }
        over = true;
        if (_stopped)
            return true;
        switch (result)
        {
            case FingerResult.Match when mayUnlock():
                Log.Write("finger: it is the user's");
                Matched?.Invoke(this, EventArgs.Empty);
                return true;
            case FingerResult.Miss:
                _failures = 0;
                _here = time.GetUtcNow();
                Left--;
                Log.Write($"finger: not the user's; {Left} tries left");
                Set(Left > 0 ? FingerState.Missed : FingerState.Off, always: true);
                return Left <= 0;
            default:
                if (time.GetElapsedTime(began) < Short)
                {
                    Failed(detail ?? "not checked");
                    return false;
                }
                _failures = 0;
                _lastFailure = null;
                Set(State == FingerState.None ? FingerState.None : FingerState.Ready);
                return false;
        }
    }

    /// <summary>The reader cannot be used: a pause, longer each time.</summary>
    void Failed(string why)
    {
        var pause = TimeSpan.FromSeconds(Math.Min(LongestPause.TotalSeconds, 2 * Math.Pow(2, Math.Min(_failures++, 10))));
        _notBefore = time.GetUtcNow() + pause;
        _ask = true;
        if (why != _lastFailure)
            Log.Write($"finger: cannot be used: {why}");
        _lastFailure = why;
        if (State != FingerState.None)
            Set(FingerState.Unavailable);
    }

    void Set(FingerState state, bool always = false)
    {
        if (state == State && !always)
            return;
        State = state;
        Changed?.Invoke(this, EventArgs.Empty);
    }
}
