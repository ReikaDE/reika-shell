// SPDX-FileCopyrightText: 2026 ReikaDE contributors
// SPDX-License-Identifier: GPL-3.0-or-later

using System.Net.Sockets;

namespace Reika.Shell.Auth;

/// <summary>Whether polkit's PAM service takes a finger.</summary>
enum PolkitFingerSetup
{
    /// <summary>No: only the password.</summary>
    None,
    /// <summary>Yes, but a prompt that goes away would count as a wrong password.</summary>
    Unguarded,
    /// <summary>Yes.</summary>
    Ready,
}

/// <summary>
/// A finger for one of polkit's requests, beside the password. Each wait is
/// a connection of its own to polkit's helper, whose PAM service first asks
/// pam_fprintd and then for the password. As long as this connection has the
/// reader, pam_fprintd lets another one pass at once, so a typed password
/// does not wait. A connection that got no finger waits for the password
/// then; it is kept for <see cref="TakeAsync"/>, since a new one would wait
/// for a finger first.
/// </summary>
/// <remarks>
/// A connection that is dropped goes on until pam_fprintd is done, and then
/// asks nobody for the password. pam_unix reports that as a failure, and
/// pam_faillock counts it: three such prompts lock the account. So the
/// service needs a line between the two that ends it there (pam_exec, which
/// asks for the password itself), and without it no finger is used.
/// </remarks>
sealed class PolkitFinger(string socket, string cookie, string? systemBus) : IFingerReader, IDisposable
{
    static readonly TimeSpan Connecting = TimeSpan.FromSeconds(2);

    readonly KnownFingers _known = new(systemBus);
    readonly CancellationTokenSource _ending = new();
    readonly Lock _gate = new();
    PolkitHelper? _parked;
    // Done once the running wait has the reader, or is over; null without one.
    TaskCompletionSource? _settled;

    /// <summary>The service's file: the first that is there counts, as for PAM.</summary>
    public static readonly string[] Files = ["/etc/pam.d/polkit-1", "/usr/lib/pam.d/polkit-1"];

    public static PolkitFingerSetup Setup(IEnumerable<string> files)
    {
        foreach (var file in files)
        {
            try
            {
                return Read(File.ReadAllLines(file));
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                // The next one.
            }
        }
        return PolkitFingerSetup.None;
    }

    internal static PolkitFingerSetup Read(string[] lines)
    {
        var auth = lines.Select(l => l.Split('#')[0].Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries))
            .Where(w => w.Length > 2 && w[0].TrimStart('-') == "auth").ToArray();
        var at = Array.FindIndex(auth, w => w.Contains("pam_fprintd.so"));
        if (at < 0)
            return PolkitFingerSetup.None;
        return at + 1 < auth.Length && auth[at + 1] is ["auth", "requisite", "pam_exec.so", .. var options] && options.Contains("expose_authtok")
            ? PolkitFingerSetup.Ready : PolkitFingerSetup.Unguarded;
    }

    public Task<bool> KnowsAsync() => _known.AskAsync();

    public (FingerResult Result, string? Detail) Check(string user, Action<bool> heard)
    {
        var settled = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        lock (_gate)
            _settled = settled;
        try
        {
            return CheckAsync(user, heard, settled).GetAwaiter().GetResult();
        }
        catch (Exception e) when (e is SocketException or IOException or OperationCanceledException or ObjectDisposedException)
        {
            return (FingerResult.Nothing, e.Message);
        }
        finally
        {
            lock (_gate)
                _settled = null;
            settled.TrySetResult();
        }
    }

    async Task<(FingerResult, string?)> CheckAsync(string user, Action<bool> heard, TaskCompletionSource settled)
    {
        var helper = await PolkitHelper.StartAsync(socket, user, cookie, _ending.Token).ConfigureAwait(false);
        var kept = false;
        try
        {
            var wrong = false;
            while (true)
            {
                var line = await helper.ReadAsync(_ending.Token).ConfigureAwait(false);
                switch (line.Kind)
                {
                    case HelperSays.Info or HelperSays.Error:
                        wrong = line.Kind == HelperSays.Error;
                        heard(wrong);
                        settled.TrySetResult();
                        break;
                    case HelperSays.Secret or HelperSays.Question:
                        kept = Park(helper);
                        // pam_fprintd's last word is a problem after a wrong finger, and none after its time ran out.
                        return (wrong ? FingerResult.Miss : FingerResult.Nothing, "no finger");
                    case HelperSays.Success:
                        return (FingerResult.Match, null);
                    default:
                        return (FingerResult.Nothing, line.Text);
                }
            }
        }
        finally
        {
            if (!kept)
                helper.Dispose();
        }
    }

    bool Park(PolkitHelper helper)
    {
        PolkitHelper? old;
        lock (_gate)
        {
            if (_ending.IsCancellationRequested)
                return false;
            (old, _parked) = (_parked, helper);
        }
        old?.Dispose();
        return true;
    }

    /// <summary>
    /// For a typed password: a connection that waits for it already, the
    /// caller's from now on; or null when a new one will not have to wait.
    /// </summary>
    public async Task<PolkitHelper?> TakeAsync(CancellationToken cancel)
    {
        Task? settled;
        lock (_gate)
            settled = _parked is null ? _settled?.Task : null;
        if (settled is not null)
            await settled.WaitAsync(Connecting, cancel).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
        cancel.ThrowIfCancellationRequested();
        lock (_gate)
        {
            var parked = _parked;
            _parked = null;
            return parked;
        }
    }

    public void Dispose()
    {
        PolkitHelper? parked;
        lock (_gate)
        {
            _ending.Cancel();
            (parked, _parked) = (_parked, null);
        }
        parked?.Dispose();
    }
}
