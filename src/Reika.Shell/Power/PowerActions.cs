// SPDX-FileCopyrightText: 2026 ReikaDE contributors
// SPDX-License-Identifier: GPL-3.0-or-later

using System.Diagnostics;

namespace Reika.Shell.Power;

/// <summary>
/// What the power prompt's actions do, in the shell and on the lock screen.
/// Lock and Sleep go through logind (the session locks before sleep: the
/// idle policy holds logind's delay). Log out, Restart, and Shut down go
/// through <c>reika-session logout</c>, which asks programs to close,
/// waits for them, and only then ends the session and asks logind.
/// </summary>
static class PowerActions
{
    /// <summary>Starts the action; throws with the reason when it cannot start.</summary>
    /// <param name="action">What to do.</param>
    /// <param name="logins">logind.</param>
    /// <param name="session">The <c>reika-session</c> program (another one in tests).</param>
    public static async Task RunAsync(PowerAction action, Logins logins, string session)
    {
        switch (action)
        {
            case PowerAction.Lock:
                await logins.LockAsync();
                break;
            case PowerAction.Sleep:
                await logins.SuspendAsync();
                break;
            default:
                await SessionAsync(session, action switch
                {
                    PowerAction.Restart => ["logout", "--restart"],
                    PowerAction.Shutdown => ["logout", "--shutdown"],
                    _ => ["logout"],
                });
                break;
        }
    }

    /// <summary>Runs <c>reika-session</c> with the words; fails with what it said when it fails.</summary>
    static async Task SessionAsync(string session, string[] words)
    {
        var start = new ProcessStartInfo(session) { RedirectStandardError = true, RedirectStandardOutput = true };
        foreach (var w in words)
            start.ArgumentList.Add(w);
        using var process = Process.Start(start) ?? throw new InvalidOperationException($"{session} did not start");
        var errors = process.StandardError.ReadToEndAsync();
        var output = process.StandardOutput.ReadToEndAsync();
        await process.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(10));
        await output;
        if (process.ExitCode != 0)
        {
            var said = (await errors).Trim();
            throw new InvalidOperationException(said.Length > 0
                ? said.Replace("reika-session: ", "", StringComparison.Ordinal)
                : $"{session} ended with status {process.ExitCode}");
        }
    }
}
