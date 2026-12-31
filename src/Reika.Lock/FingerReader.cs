// SPDX-FileCopyrightText: 2026 ReikaDE contributors
// SPDX-License-Identifier: GPL-3.0-or-later

namespace Reika.Lock;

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
    readonly KnownFingers _known = new(systemBus);

    public Task<bool> KnowsAsync() => _known.AskAsync();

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
