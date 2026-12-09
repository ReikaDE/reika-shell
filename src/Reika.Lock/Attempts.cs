// SPDX-FileCopyrightText: 2026 ReikaDE contributors
// SPDX-License-Identifier: GPL-3.0-or-later

namespace Reika.Lock;

/// <summary>
/// Wrong passwords: after <see cref="Allowed"/> in a row, a wait of
/// <see cref="Wait"/> before the next try. A right one starts again. This
/// is the lock's own pace; PAM's modules (pam_faillock) may add theirs.
/// </summary>
sealed class Attempts(TimeProvider time)
{
    public const int Allowed = 3;
    public static readonly TimeSpan Wait = TimeSpan.FromSeconds(30);

    int _wrong;
    DateTimeOffset? _until;

    /// <summary>Tries left before the wait.</summary>
    public int Left => Allowed - _wrong;

    /// <summary>How long until a try is allowed again; zero when it is.</summary>
    public TimeSpan Remaining
    {
        get
        {
            if (_until is not { } until)
                return TimeSpan.Zero;
            var left = until - time.GetUtcNow();
            if (left > TimeSpan.Zero)
                return left;
            _until = null;
            _wrong = 0;
            return TimeSpan.Zero;
        }
    }

    /// <summary>A wrong password; the wait starts after the last allowed one.</summary>
    public void Failed()
    {
        _wrong++;
        if (_wrong >= Allowed)
            _until = time.GetUtcNow() + Wait;
    }
}
