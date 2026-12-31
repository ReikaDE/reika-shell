// SPDX-FileCopyrightText: 2026 ReikaDE contributors
// SPDX-License-Identifier: GPL-3.0-or-later

using System.Collections.Concurrent;

namespace Reika.Lock.Tests;

/// <summary>Unlocking with a finger: when the reader waits, and when it stops, with a stand-in and a clock set by hand.</summary>
public sealed class FingerTests
{
    sealed class Clock : TimeProvider
    {
        long _ticks = TimeSpan.TicksPerDay;

        public void Pass(double seconds) => Interlocked.Add(ref _ticks, TimeSpan.FromSeconds(seconds).Ticks);

        public override DateTimeOffset GetUtcNow() => new(DateTimeOffset.UnixEpoch.Ticks + Interlocked.Read(ref _ticks), TimeSpan.Zero);

        public override long TimestampFrequency => TimeSpan.TicksPerSecond;

        public override long GetTimestamp() => Interlocked.Read(ref _ticks);
    }

    /// <summary>Each check waits for the test to end it.</summary>
    sealed class Reader : IFingerReader
    {
        readonly BlockingCollection<(FingerResult, bool Ready, bool Again)> _next = [];
        public volatile bool Known = true;
        public int Asked, Checks;

        public Task<bool> KnowsAsync()
        {
            Interlocked.Increment(ref Asked);
            return Task.FromResult(Known);
        }

        public void Next(FingerResult result, bool ready = true, bool again = false) => _next.Add((result, ready, again));

        public (FingerResult Result, string? Detail) Check(string user, Action<bool> heard)
        {
            Interlocked.Increment(ref Checks);
            var (result, ready, again) = _next.Take(TestContext.Current.CancellationToken);
            if (ready)
                heard(false);
            if (again)
                heard(true);
            return (result, null);
        }
    }

    readonly Clock _clock = new();
    readonly Reader _reader = new();
    volatile bool _may = true;
    int _matched;

    FingerUnlock Start(out Task run)
    {
        var finger = new FingerUnlock(_reader, "someone", () => _may, _clock);
        finger.Matched += (_, _) => Interlocked.Increment(ref _matched);
        run = finger.RunAsync();
        return finger;
    }

    static async Task Until(Func<bool> done, Action? meanwhile = null)
    {
        for (var i = 0; i < 1000 && !done(); i++)
        {
            meanwhile?.Invoke();
            await Task.Delay(10, TestContext.Current.CancellationToken);
        }
        Assert.True(done(), "not seen in time");
    }

    [Fact]
    public async Task FiveWrongFingersLeaveOnlyThePassword()
    {
        var finger = Start(out var run);
        for (var left = FingerUnlock.Allowed - 1; left >= 0; left--)
        {
            _reader.Next(FingerResult.Miss);
            await Until(() => finger.Left == left);
        }
        await run.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
        Assert.Equal(FingerState.Off, finger.State);
        Assert.Equal(FingerUnlock.Allowed, _reader.Checks);
        // Neither a person nor sleep brings it back.
        finger.Here();
        finger.Resumed();
        await Task.Delay(100, TestContext.Current.CancellationToken);
        Assert.Equal(FingerUnlock.Allowed, _reader.Checks);
        Assert.Equal(0, _matched);
    }

    [Fact]
    public async Task TheUsersFingerUnlocksOnceAlsoAfterAWrongOne()
    {
        var finger = Start(out var run);
        _reader.Next(FingerResult.Miss);
        await Until(() => finger.State == FingerState.Missed);
        _reader.Next(FingerResult.Match);
        await run.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
        Assert.Equal(1, _matched);
    }

    [Fact]
    public async Task AFingerDoesNotUnlockWhileTheAccountIsLocked()
    {
        var finger = Start(out var run);
        await Until(() => _reader.Checks == 1);
        _may = false;
        _reader.Next(FingerResult.Match);
        await Until(() => finger.State == FingerState.Unavailable, finger.Wake);
        Assert.Equal(1, _reader.Checks);
        Assert.Equal(0, _matched);
        Assert.False(run.IsCompleted);
        finger.Stop();
        await run.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task TheReaderRestsUntilSomeoneIsHere()
    {
        var finger = Start(out var run);
        await Until(() => _reader.Checks == 1);
        // A wait that ends for want of a finger, with nobody here since.
        _clock.Pass(FingerUnlock.Presence.TotalSeconds + 5);
        _reader.Next(FingerResult.Nothing);
        await Until(() => finger.State == FingerState.Resting);
        finger.Wake();
        await Task.Delay(100, TestContext.Current.CancellationToken);
        Assert.Equal(1, _reader.Checks);
        finger.Here();
        await Until(() => _reader.Checks == 2);
        finger.Stop();
        _reader.Next(FingerResult.Match);
        await run.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
        // Stopped, as the password unlocked: a late finger does nothing.
        Assert.Equal(0, _matched);
    }

    [Fact]
    public async Task AReaderThatFailsIsTriedEverMoreSeldomAndAtOnceAfterSleep()
    {
        var finger = Start(out var run);
        for (var i = 1; i <= 4; i++)
        {
            _reader.Next(FingerResult.Nothing, ready: false);
            await Until(() => _reader.Checks == i, () =>
            {
                finger.Here();
                _clock.Pass(0.1);
                finger.Wake();
            });
        }
        Assert.Equal(FingerState.None, finger.State);
        // The fourth pause is 16 s.
        await Task.Delay(50, TestContext.Current.CancellationToken);
        _clock.Pass(10);
        finger.Here();
        finger.Wake();
        await Task.Delay(100, TestContext.Current.CancellationToken);
        Assert.Equal(4, _reader.Checks);
        finger.Resumed();
        await Until(() => _reader.Checks == 5);
        finger.Stop();
        _reader.Next(FingerResult.Nothing);
        await run.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task WithoutAKnownFingerPamIsNotAsked()
    {
        _reader.Known = false;
        var finger = Start(out var run);
        await Until(() => _reader.Asked == 1);
        _clock.Pass(3);
        finger.Wake();
        await Until(() => _reader.Asked == 2);
        Assert.Equal(0, _reader.Checks);
        Assert.Equal(FingerState.None, finger.State);
        finger.Stop();
        await run.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
    }
}
