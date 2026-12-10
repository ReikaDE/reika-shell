// SPDX-FileCopyrightText: 2026 ReikaDE contributors
// SPDX-License-Identifier: GPL-3.0-or-later

using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;

namespace Reika.Shell.Auth;

/// <summary>What polkit's helper says, line by line.</summary>
enum HelperSays
{
    /// <summary><c>PAM_PROMPT_ECHO_OFF</c>: a secret (the password).</summary>
    Secret,
    /// <summary><c>PAM_PROMPT_ECHO_ON</c>: an answer that may be shown.</summary>
    Question,
    /// <summary><c>PAM_ERROR_MSG</c>.</summary>
    Error,
    /// <summary><c>PAM_TEXT_INFO</c>.</summary>
    Info,
    /// <summary><c>SUCCESS</c>: polkit was told; the program gets what it asked for.</summary>
    Success,
    /// <summary><c>FAILURE</c>, or the helper went away.</summary>
    Failure,
}

/// <summary>A line from the helper: what it is, and its text (unescaped).</summary>
readonly record struct HelperLine(HelperSays Kind, string Text);

/// <summary>
/// One authentication through <c>polkit-agent-helper-1</c>, over the socket
/// that systemd starts it on (<c>/run/polkit/agent-helper.socket</c>,
/// polkit 126 and later): no setuid program and no libpolkit-agent. The
/// helper learns who asks from the socket (the peer's uid and pidfd), runs
/// PAM for the user, and tells polkit itself; this side only relays the
/// conversation. Its protocol is polkit's own, read from polkit 128:
/// <list type="number">
/// <item>this side writes the user's name and the cookie, a line each;</item>
/// <item>the helper writes <c>PAM_PROMPT_ECHO_OFF text</c>,
/// <c>PAM_PROMPT_ECHO_ON text</c>, <c>PAM_ERROR_MSG text</c>, or
/// <c>PAM_TEXT_INFO text</c>, the text escaped as GLib's
/// <c>g_strescape</c> does, and at last <c>SUCCESS</c> or
/// <c>FAILURE</c>;</item>
/// <item>a prompt is answered with a line, as it is (not escaped).</item>
/// </list>
/// One connection is one try: a wrong password ends it with <c>FAILURE</c>.
/// </summary>
sealed class PolkitHelper : IDisposable
{
    /// <summary>Where systemd listens for the helper.</summary>
    public const string DefaultSocket = "/run/polkit/agent-helper.socket";

    readonly Socket _socket;
    readonly NetworkStream _stream;
    readonly byte[] _line = new byte[8192];
    int _filled;

    PolkitHelper(Socket socket)
    {
        _socket = socket;
        _stream = new NetworkStream(socket, ownsSocket: true);
    }

    /// <summary>Connects, and says for whom and for which request.</summary>
    public static async Task<PolkitHelper> StartAsync(string path, string user, string cookie, CancellationToken cancel)
    {
        if (user.Contains('\n', StringComparison.Ordinal) || cookie.Contains('\n', StringComparison.Ordinal))
            throw new ArgumentException("a line break in the user or the cookie");
        var socket = new Socket(AddressFamily.Unix, SocketType.Stream, ProtocolType.Unspecified);
        try
        {
            await socket.ConnectAsync(new UnixDomainSocketEndPoint(path), cancel);
        }
        catch
        {
            socket.Dispose();
            throw;
        }
        var helper = new PolkitHelper(socket);
        await helper._stream.WriteAsync(Encoding.UTF8.GetBytes($"{user}\n{cookie}\n"), cancel);
        return helper;
    }

    /// <summary>The next line; <see cref="HelperSays.Failure"/> when the helper went away without a word.</summary>
    public async Task<HelperLine> ReadAsync(CancellationToken cancel)
    {
        while (true)
        {
            var end = Array.IndexOf(_line, (byte)'\n', 0, _filled);
            if (end >= 0)
            {
                var text = Encoding.UTF8.GetString(_line, 0, end);
                Array.Copy(_line, end + 1, _line, 0, _filled - end - 1);
                _filled -= end + 1;
                return Parse(text);
            }
            if (_filled == _line.Length)
                return new HelperLine(HelperSays.Failure, "the helper's line is too long");
            var read = await _stream.ReadAsync(_line.AsMemory(_filled), cancel);
            if (read == 0)
                return new HelperLine(HelperSays.Failure, "the helper ended without an answer");
            _filled += read;
        }
    }

    /// <summary>Answers a prompt with the secret and a line break; the copy made here is wiped.</summary>
    public async Task AnswerAsync(byte[] secret, CancellationToken cancel)
    {
        var line = GC.AllocateArray<byte>(secret.Length + 1, pinned: true);
        try
        {
            secret.CopyTo(line, 0);
            line[^1] = (byte)'\n';
            await _stream.WriteAsync(line, cancel);
            await _stream.FlushAsync(cancel);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(line);
        }
    }

    internal static HelperLine Parse(string line)
    {
        static string After(string line, string prefix) => Unescape(line[prefix.Length..]);
        return line switch
        {
            _ when line.StartsWith("PAM_PROMPT_ECHO_OFF ", StringComparison.Ordinal) => new(HelperSays.Secret, After(line, "PAM_PROMPT_ECHO_OFF ")),
            _ when line.StartsWith("PAM_PROMPT_ECHO_ON ", StringComparison.Ordinal) => new(HelperSays.Question, After(line, "PAM_PROMPT_ECHO_ON ")),
            _ when line.StartsWith("PAM_ERROR_MSG ", StringComparison.Ordinal) => new(HelperSays.Error, After(line, "PAM_ERROR_MSG ")),
            _ when line.StartsWith("PAM_TEXT_INFO ", StringComparison.Ordinal) => new(HelperSays.Info, After(line, "PAM_TEXT_INFO ")),
            _ when line.StartsWith("SUCCESS", StringComparison.Ordinal) => new(HelperSays.Success, ""),
            _ when line.StartsWith("FAILURE", StringComparison.Ordinal) => new(HelperSays.Failure, ""),
            _ => new(HelperSays.Failure, "the helper said something unknown"),
        };
    }

    /// <summary>
    /// Undoes <c>g_strescape</c> (as <c>g_strcompress</c>): <c>\b \f \n \r
    /// \t \v \\ \"</c> and up to three octal digits for a byte, which may be
    /// part of a UTF-8 sequence.
    /// </summary>
    internal static string Unescape(string text)
    {
        if (!text.Contains('\\', StringComparison.Ordinal))
            return text;
        var source = Encoding.UTF8.GetBytes(text);
        var bytes = new List<byte>(source.Length);
        for (var i = 0; i < source.Length; i++)
        {
            if (source[i] != '\\' || i + 1 == source.Length)
            {
                bytes.Add(source[i]);
                continue;
            }
            var c = source[++i];
            if (c is >= (byte)'0' and <= (byte)'7')
            {
                var value = 0;
                var digits = 0;
                while (digits < 3 && i < source.Length && source[i] is >= (byte)'0' and <= (byte)'7')
                {
                    value = value * 8 + (source[i] - '0');
                    i++;
                    digits++;
                }
                i--;
                bytes.Add((byte)value);
                continue;
            }
            bytes.Add(c switch
            {
                (byte)'b' => (byte)'\b',
                (byte)'f' => (byte)'\f',
                (byte)'n' => (byte)'\n',
                (byte)'r' => (byte)'\r',
                (byte)'t' => (byte)'\t',
                (byte)'v' => (byte)'\v',
                _ => c,
            });
        }
        return Encoding.UTF8.GetString([.. bytes]);
    }

    public void Dispose() => _stream.Dispose();
}
