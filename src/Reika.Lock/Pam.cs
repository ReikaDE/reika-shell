// SPDX-FileCopyrightText: 2026 ReikaDE contributors
// SPDX-License-Identifier: GPL-3.0-or-later

using System.Runtime.InteropServices;
using System.Text;

namespace Reika.Lock;

/// <summary>What one try to authenticate came to.</summary>
enum AuthResult
{
    /// <summary>The password is right: unlock.</summary>
    Success,
    /// <summary>A wrong password, or an account that may not log in now.</summary>
    Failed,
    /// <summary>
    /// The module's tries are used up. pam_fprintd says so of a wrong finger,
    /// and of nothing else; for a password it is a failure like any other.
    /// </summary>
    TooManyTries,
    /// <summary>PAM could not be used (no service file, a module error).</summary>
    Error,
}

/// <summary>
/// A try's result, with the messages the modules gave (such as
/// pam_faillock's wait), which are no secret and may be shown.
/// </summary>
sealed record AuthOutcome(AuthResult Result, IReadOnlyList<string> Messages, string? Detail = null);

/// <summary>Checks the user's password.</summary>
interface IAuthenticator
{
    /// <summary>
    /// Checks <paramref name="password"/> (UTF-8, no terminator) for
    /// <paramref name="user"/>. Blocks: call it off the UI thread. The
    /// caller clears the password afterwards.
    /// </summary>
    AuthOutcome Authenticate(string user, ReadOnlySpan<byte> password);
}

/// <summary>
/// PAM, as the service <c>reika-lock</c> (<c>/usr/lib/pam.d/reika-lock</c>,
/// which includes <c>login</c>'s auth lines; one in <c>/etc/pam.d</c>
/// wins) or another one. Without the service's file it is an error: PAM
/// would take the service <c>other</c>, whatever that allows.
/// <c>pam_authenticate</c>, then <c>pam_setcred</c> to refresh
/// credentials (Kerberos tickets), as swaylock does. The password is handed
/// to the modules in memory that PAM frees, and is never in a .NET string.
/// </summary>
sealed unsafe class PamAuthenticator : IAuthenticator
{
    public const string Service = "reika-lock";

    const int PAM_SUCCESS = 0;
    const int PAM_BUF_ERR = 5;
    const int PAM_PERM_DENIED = 6;
    const int PAM_AUTH_ERR = 7;
    const int PAM_CRED_INSUFFICIENT = 8;
    const int PAM_AUTHINFO_UNAVAIL = 9;
    const int PAM_USER_UNKNOWN = 10;
    const int PAM_MAXTRIES = 11;
    const int PAM_ACCT_EXPIRED = 13;
    const int PAM_CONV_ERR = 19;
    const int PAM_REFRESH_CRED = 0x0010;
    const int PAM_PROMPT_ECHO_OFF = 1;
    const int PAM_PROMPT_ECHO_ON = 2;
    const int PAM_ERROR_MSG = 3;
    const int PAM_TEXT_INFO = 4;

    // Linux-PAM's folders for services, in its order.
    static readonly string[] s_folders = ["/etc/pam.d", "/usr/lib/pam.d", "/usr/etc/pam.d"];

    readonly string? _confDir;
    readonly string _service = Service;

    public PamAuthenticator() { }

    /// <summary>
    /// For tests only: the service's file from this folder instead of
    /// PAM's folders. Not reachable from the command line.
    /// </summary>
    internal PamAuthenticator(string? confDir, string service = Service)
    {
        _confDir = confDir;
        _service = service;
    }

    [StructLayout(LayoutKind.Sequential)]
    struct PamMessage
    {
        public int Style;
        public byte* Text;
    }

    [StructLayout(LayoutKind.Sequential)]
    struct PamResponse
    {
        public byte* Text;
        public int RetCode;
    }

    [StructLayout(LayoutKind.Sequential)]
    struct PamConv
    {
        public delegate* unmanaged<int, PamMessage**, PamResponse**, nint, int> Converse;
        public nint AppData;
    }

    [DllImport("libpam.so.0", EntryPoint = "pam_start")]
    static extern int Start(byte* service, byte* user, PamConv* conv, nint* handle);

    [DllImport("libpam.so.0", EntryPoint = "pam_start_confdir")]
    static extern int StartConfDir(byte* service, byte* user, PamConv* conv, byte* confDir, nint* handle);

    [DllImport("libpam.so.0", EntryPoint = "pam_authenticate")]
    static extern int AuthenticateNative(nint handle, int flags);

    [DllImport("libpam.so.0", EntryPoint = "pam_setcred")]
    static extern int SetCred(nint handle, int flags);

    [DllImport("libpam.so.0", EntryPoint = "pam_end")]
    static extern int End(nint handle, int status);

    [DllImport("libpam.so.0", EntryPoint = "pam_strerror")]
    static extern byte* StrError(nint handle, int status);

    /// <summary>What the conversation needs: the password, and the messages it collects.</summary>
    sealed class Conversation
    {
        public byte* Password;
        public int Length;
        public Action<bool>? Heard;
        public readonly List<string> Messages = [];
    }

    /// <summary>Whether PAM finds a file for the service.</summary>
    bool HasService()
    {
        foreach (var folder in _confDir is null ? s_folders : [_confDir])
        {
            try
            {
                File.OpenHandle(Path.Join(folder, _service)).Dispose();
                return true;
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                // The next one.
            }
        }
        return false;
    }

    public AuthOutcome Authenticate(string user, ReadOnlySpan<byte> password) => Authenticate(user, password, null);

    /// <summary>
    /// The same, and <paramref name="heard"/> is called for each message of a
    /// module as it comes, on this thread: true for a problem.
    /// </summary>
    public AuthOutcome Authenticate(string user, ReadOnlySpan<byte> password, Action<bool>? heard)
    {
        if (!HasService())
            return new AuthOutcome(AuthResult.Error, [], $"no PAM service {_service}");
        var conversation = new Conversation { Heard = heard };
        var handle = GCHandle.Alloc(conversation);
        try
        {
            fixed (byte* secret = password)
            {
                conversation.Password = secret;
                conversation.Length = password.Length;
                var conv = new PamConv { Converse = &Converse, AppData = GCHandle.ToIntPtr(handle) };
                var service = Encoding.UTF8.GetBytes(_service + "\0");
                var name = Encoding.UTF8.GetBytes(user + "\0");
                nint pam = 0;
                int status;
                fixed (byte* s = service, u = name)
                {
                    if (_confDir is null)
                    {
                        status = Start(s, u, &conv, &pam);
                    }
                    else
                    {
                        var dir = Encoding.UTF8.GetBytes(_confDir + "\0");
                        fixed (byte* d = dir)
                            status = StartConfDir(s, u, &conv, d, &pam);
                    }
                }
                if (status != PAM_SUCCESS)
                    return new AuthOutcome(AuthResult.Error, conversation.Messages, $"pam_start: {status}");
                try
                {
                    status = AuthenticateNative(pam, 0);
                    var text = Describe(pam, status);
                    if (status == PAM_SUCCESS)
                    {
                        // Failing to refresh credentials does not keep the user out.
                        var refreshed = SetCred(pam, PAM_REFRESH_CRED);
                        return new AuthOutcome(AuthResult.Success, conversation.Messages,
                            refreshed == PAM_SUCCESS ? null : $"pam_setcred: {Describe(pam, refreshed)}");
                    }
                    var result = status == PAM_MAXTRIES ? AuthResult.TooManyTries
                        : status is PAM_AUTH_ERR or PAM_PERM_DENIED or PAM_CRED_INSUFFICIENT or PAM_USER_UNKNOWN
                        or PAM_ACCT_EXPIRED or PAM_AUTHINFO_UNAVAIL
                        ? AuthResult.Failed : AuthResult.Error;
                    return new AuthOutcome(result, conversation.Messages, $"pam_authenticate: {text}");
                }
                finally
                {
                    End(pam, status);
                }
            }
        }
        finally
        {
            conversation.Password = null;
            handle.Free();
        }
    }

    static string Describe(nint pam, int status)
    {
        var text = StrError(pam, status);
        return text is null ? status.ToString(System.Globalization.CultureInfo.InvariantCulture) : Marshal.PtrToStringUTF8((nint)text) ?? "";
    }

    /// <summary>
    /// PAM's conversation: the password for every prompt (with echo or
    /// without, as swaylock answers), and the modules' messages kept. The
    /// answers are allocated with malloc, as PAM frees them.
    /// </summary>
    [UnmanagedCallersOnly]
    static int Converse(int count, PamMessage** messages, PamResponse** responses, nint appData)
    {
        if (count <= 0 || messages is null || responses is null)
            return PAM_CONV_ERR;
        if (GCHandle.FromIntPtr(appData).Target is not Conversation conversation)
            return PAM_CONV_ERR;
        var answers = (PamResponse*)NativeMemory.AllocZeroed((nuint)count, (nuint)sizeof(PamResponse));
        if (answers is null)
            return PAM_BUF_ERR;
        for (var i = 0; i < count; i++)
        {
            // Linux-PAM's layout: an array of pointers.
            var message = messages[i];
            switch (message->Style)
            {
                case PAM_PROMPT_ECHO_OFF:
                case PAM_PROMPT_ECHO_ON:
                    if (conversation.Password is null)
                    {
                        Free(answers, i);
                        return PAM_CONV_ERR;
                    }
                    var copy = (byte*)NativeMemory.Alloc((nuint)conversation.Length + 1);
                    if (copy is null)
                    {
                        Free(answers, i);
                        return PAM_BUF_ERR;
                    }
                    new ReadOnlySpan<byte>(conversation.Password, conversation.Length).CopyTo(new Span<byte>(copy, conversation.Length));
                    copy[conversation.Length] = 0;
                    answers[i].Text = copy;
                    break;
                case PAM_ERROR_MSG:
                case PAM_TEXT_INFO:
                    if (message->Text is not null && Marshal.PtrToStringUTF8((nint)message->Text) is { Length: > 0 } text)
                    {
                        conversation.Messages.Add(text.Trim());
                        conversation.Heard?.Invoke(message->Style == PAM_ERROR_MSG);
                    }
                    break;
                default:
                    Free(answers, i);
                    return PAM_CONV_ERR;
            }
        }
        *responses = answers;
        return PAM_SUCCESS;
    }

    /// <summary>Clears and frees the answers made so far, after a conversation failed.</summary>
    static void Free(PamResponse* answers, int made)
    {
        for (var i = 0; i < made; i++)
        {
            var text = answers[i].Text;
            if (text != null)
            {
                var length = 0;
                while (text[length] != 0)
                    length++;
                new Span<byte>(text, length).Clear();
                NativeMemory.Free(text);
            }
        }
        NativeMemory.Free(answers);
    }
}
