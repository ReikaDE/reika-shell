// SPDX-FileCopyrightText: 2026 ReikaDE contributors
// SPDX-License-Identifier: GPL-3.0-or-later

using Reika.Services.Fingerprints;

namespace Reika.Lock;

/// <summary>What one wait for a finger came to.</summary>
enum FingerResult
{
    /// <summary>One of the user's fingers: unlock.</summary>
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

/// <summary>
/// The finger through PAM's service <c>reika-lock-fingerprint</c>
/// (pam_fprintd), apart from the password's. fprintd itself is only asked
/// whether there is anything to wait for; what it says never unlocks.
/// </summary>
/// <param name="systemBus">Another system bus to ask fprintd on (tests).</param>
/// <param name="confDir">For tests only, as <see cref="PamAuthenticator"/>'s.</param>
sealed class PamFingerReader(string? systemBus, string? confDir = null) : IFingerReader
{
    public const string Service = "reika-lock-fingerprint";

    readonly PamAuthenticator _pam = new(confDir, Service);
    FingerprintService? _known;
    string? _lastDiagnostic;

    public async Task<bool> KnowsAsync()
    {
        if (_known is null)
        {
            var known = new FingerprintService(systemBus, SynchronizationContext.Current);
            // The same again and again while someone is here is no news.
            known.Diagnostic += (_, what) =>
            {
                if (what != _lastDiagnostic)
                    Log.Write($"finger: {what}");
                _lastDiagnostic = what;
            };
            if (!await known.StartAsync())
            {
                await known.DisposeAsync();
                return false;
            }
            _known = known;
        }
        else
        {
            await _known.ReadAsync();
        }
        return _known.State is { HasReader: true, Fingers.Count: > 0 };
    }

    public (FingerResult, string?) Check(string user, Action<bool> heard)
    {
        // No password: a module that asks for one fails.
        var ready = false;
        var outcome = _pam.Authenticate(user, default, problem =>
        {
            ready |= !problem;
            heard(problem);
        });
        return (outcome.Result switch
        {
            // Nobody has to do anything for this check to run, so a service
            // that lets everybody in would open the lock by itself: PAM
            // takes "other" for a file without rules. pam_fprintd always
            // says first that it waits for a finger.
            AuthResult.Success when !ready => FingerResult.Nothing,
            AuthResult.Success => FingerResult.Match,
            AuthResult.TooManyTries => FingerResult.Miss,
            _ => FingerResult.Nothing,
        }, outcome.Detail ?? (ready ? null : $"{Service} allows it without a finger"));
    }
}
