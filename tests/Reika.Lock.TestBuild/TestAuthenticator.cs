// SPDX-FileCopyrightText: 2026 ReikaDE contributors
// SPDX-License-Identifier: GPL-3.0-or-later

using System.Text;

namespace Reika.Lock;

/// <summary>
/// The test build's stand-in for PAM: <see cref="Password"/> unlocks after a
/// short wait, as a real check takes a moment; <see cref="Broken"/> is a
/// PAM error with a module's message; anything else is wrong. It exists
/// only in <c>reika-lock-test</c>.
/// </summary>
sealed class TestAuthenticator : IAuthenticator
{
    public const string Password = "rain on the street";
    public const string Broken = "broken";

    public AuthOutcome Authenticate(string user, ReadOnlySpan<byte> password)
    {
        Thread.Sleep(300);
        if (password.SequenceEqual(Encoding.UTF8.GetBytes(Password)))
            return new AuthOutcome(AuthResult.Success, []);
        if (password.SequenceEqual(Encoding.UTF8.GetBytes(Broken)))
            return new AuthOutcome(AuthResult.Error, ["The test module is broken."], "pam_authenticate: test");
        return new AuthOutcome(AuthResult.Failed, [], "pam_authenticate: Authentication failure");
    }
}
