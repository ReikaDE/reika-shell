// SPDX-FileCopyrightText: 2026 ReikaDE contributors
// SPDX-License-Identifier: GPL-3.0-or-later

using Reika.Services.Fingerprints;

namespace Reika.Shell.Auth;

/// <summary>What one wait for a finger came to.</summary>
enum FingerResult
{
    /// <summary>One of the user's fingers.</summary>
    Match,
    /// <summary>A finger that is not the user's.</summary>
    Miss,
    /// <summary>No finger came, or the reader cannot be used now.</summary>
    Nothing,
}

/// <summary>Checks the user's finger.</summary>
interface IFingerReader
{
    /// <summary>Whether there is a reader that knows a finger of the user.</summary>
    Task<bool> KnowsAsync();

    /// <summary>
    /// Waits for a finger of <paramref name="user"/>. Blocks, for as long as
    /// the service's file says: call it on a thread of its own.
    /// <paramref name="heard"/> is called on that thread: with false when
    /// the reader is ready, with true when it could not read a finger.
    /// </summary>
    (FingerResult Result, string? Detail) Check(string user, Action<bool> heard);
}

/// <summary>Asks fprintd whether there is a reader that knows a finger of the user; it never unlocks anything.</summary>
/// <param name="systemBus">Another system bus (tests).</param>
sealed class KnownFingers(string? systemBus)
{
    string? _lastDiagnostic;

    public async Task<bool> AskAsync()
    {
        // Not kept: fprintd runs as long as anybody who asked it something is
        // connected, and one that is stuck helps itself only by ending.
        await using var known = new FingerprintService(systemBus, SynchronizationContext.Current);
        // The same again and again while someone is here is no news.
        known.Diagnostic += (_, what) =>
        {
            if (what != _lastDiagnostic)
                Log.Write($"finger: {what}");
            _lastDiagnostic = what;
        };
        return await known.StartAsync() && known.State is { HasReader: true, Fingers.Count: > 0 };
    }
}
