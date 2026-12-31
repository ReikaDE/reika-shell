// SPDX-FileCopyrightText: 2026 ReikaDE contributors
// SPDX-License-Identifier: GPL-3.0-or-later

using System.Diagnostics;
using System.Net.Sockets;
using System.Reflection;
using System.Text;
using Reika.Services.Tests;
using Reika.Shell.Auth;
using Reika.Shell.Power;
using Reika.UI.Tests;
using Tmds.DBus.Protocol;

namespace Reika.Shell.Tests;

/// <summary>
/// The polkit agent and its prompt, in the headless compositor: a stand-in
/// for polkit's authority and logind on a private bus, and a stand-in for
/// polkit's helper on a socket of its own. Never the machine's polkit or
/// PAM. Set <c>REIKA_SHOTS</c> to a folder to keep screenshots.
/// </summary>
public sealed class AuthTests
{
    static readonly TimeSpan Patience = TimeSpan.FromSeconds(60);

    static string Shell => Path.GetFullPath(typeof(AuthTests).Assembly.GetCustomAttributes<AssemblyMetadataAttribute>()
        .Single(a => a.Key == "Shell").Value!);

    /// <summary>polkit's helper protocol, pinned as polkit 128 speaks it.</summary>
    [Fact]
    public void TheHelpersLinesAreRead()
    {
        Assert.Equal(new HelperLine(HelperSays.Secret, "Password: "), PolkitHelper.Parse("PAM_PROMPT_ECHO_OFF Password: "));
        Assert.Equal(new HelperLine(HelperSays.Question, "Code:"), PolkitHelper.Parse("PAM_PROMPT_ECHO_ON Code:"));
        Assert.Equal(new HelperLine(HelperSays.Error, "Sorry,\ttry \"again\"\n"), PolkitHelper.Parse("PAM_ERROR_MSG Sorry,\\ttry \\\"again\\\"\\n"));
        Assert.Equal(new HelperLine(HelperSays.Info, "パスワード"), PolkitHelper.Parse("PAM_TEXT_INFO \\343\\203\\221\\343\\202\\271\\343\\203\\257\\343\\203\\274\\343\\203\\211"));
        Assert.Equal(HelperSays.Success, PolkitHelper.Parse("SUCCESS").Kind);
        Assert.Equal(HelperSays.Failure, PolkitHelper.Parse("FAILURE").Kind);
        Assert.Equal(HelperSays.Failure, PolkitHelper.Parse("SOMETHING ELSE").Kind);
        Assert.Equal("a\\b", PolkitHelper.Unescape("a\\\\b"));
    }

    [Fact]
    public async Task APromptAsksAndAnswersPolkit()
    {
        var program = HeadlessCompositor.Program;
        Assert.SkipWhen(program is null, "No reika-comp: set REIKA_COMP, or build the reika-comp checkout beside this one.");
        Assert.SkipWhen(PrivateBus.Daemon is null, "No dbus-daemon.");

        await using var bus = await PrivateBus.StartAsync();
        using var standIns = new DBusConnection(bus.Address);
        await standIns.ConnectAsync();
        var authority = new AuthorityStandIn();
        standIns.AddMethodHandler(authority);
        standIns.AddMethodHandler(new UserStandIn());
        await standIns.RequestNameAsync("org.freedesktop.PolicyKit1");
        await standIns.RequestNameAsync("org.freedesktop.login1");

        var folder = Directory.CreateTempSubdirectory("reika-auth-").FullName;
        try
        {
            using var helper = new HelperStandIn(Path.Combine(folder, "helper.socket"), "ok");
            var shots = Environment.GetEnvironmentVariable("REIKA_SHOTS") is { Length: > 0 } keep ? keep : folder;
            // Keys by evdev code: x 45, o 24, k 37. Escape clears the field, and
            // in the empty one, at the end, cancels.
            using var comp = await HeadlessCompositor.StartAsync(program!, outputs: ["1280x800", "1024x768"],
                settings: $"""
                    version = 1

                    [privileged]
                    "{Path.GetFullPath(Shell)}" = ["windows"]
                    """,
                script: $"""
                    wait 10000
                    screenshot {Path.Combine(shots, "auth.png")}
                    key 45
                    key enter
                    wait 1500
                    screenshot {Path.Combine(shots, "auth-wrong.png")}
                    key 45
                    key esc
                    key 24
                    key 37
                    key enter
                    wait 4000
                    key 45
                    key enter
                    wait 1200
                    key 45
                    key enter
                    wait 1200
                    key 45
                    key enter
                    wait 400
                    screenshot {Path.Combine(shots, "auth-failed.png")}
                    wait 6000
                    key esc
                    wait 60000
                    """);
            var output = new List<string>();
            // In the pseudo-locale, with the text check, unless screenshots are wanted in another.
            var language = TextTests.Language;
            var shell = comp.Start(Shell, ["--no-tray", "--no-notifications", "--no-power-key", "--language", language,
                    "--power-bus", bus.Address, "--polkit-helper", helper.Path],
                new Dictionary<string, string> { ["REIKA_TEXT_AUDIT"] = "1" });
            shell.OutputDataReceived += (_, e) =>
            {
                if (e.Data is { } line)
                    lock (output)
                        output.Add(line);
            };
            shell.ErrorDataReceived += (_, e) =>
            {
                if (e.Data is { } line)
                    lock (output)
                        output.Add("stderr: " + line);
            };
            shell.BeginOutputReadLine();
            shell.BeginErrorReadLine();
            try
            {
                await WaitFor(output, shell, l => l == "auth: the polkit agent for session 1");
                Assert.Equal(("1", PolkitAgent.ObjectPath), (authority.Session, authority.AgentPath));
                var you = Account.OfUid(Account.CurrentUid)!.Login;

                // A wrong password, then the right one: polkit is told yes.
                await Begin(standIns, authority.Agent!, "cookie-1");
                Assert.Equal([$"{you} cookie-1 x", $"{you} cookie-1 ok"], helper.Seen);
                await WaitFor(output, shell, l => l == "auth: closed (granted)");

                // Three wrong passwords: polkit is told no.
                var refused = await Assert.ThrowsAsync<DBusErrorReplyException>(() => Begin(standIns, authority.Agent!, "cookie-2"));
                Assert.Equal(PolkitAgent.CancelledError, refused.ErrorName);
                Assert.Equal(5, helper.Seen.Count);
                await WaitFor(output, shell, l => l == "auth: closed (three wrong passwords)");

                // polkit cancels: the prompt goes, and the request is answered.
                // The third prompt: the first two asked on the same screen.
                var third = Begin(standIns, authority.Agent!, "cookie-3");
                await WaitFor(output, shell, l => l == "auth: asking on HEADLESS-1: org.reika.test.act", count: 3);
                await Cancel(standIns, authority.Agent!, "cookie-3");
                var canceled = await Assert.ThrowsAsync<DBusErrorReplyException>(() => third);
                Assert.Equal(PolkitAgent.CancelledError, canceled.ErrorName);
                await WaitFor(output, shell, l => l == "auth: closed (polkit canceled it)");

                // Escape in the empty field cancels.
                var fourth = await Assert.ThrowsAsync<DBusErrorReplyException>(() => Begin(standIns, authority.Agent!, "cookie-4"));
                Assert.Equal(PolkitAgent.CancelledError, fourth.ErrorName);
                await WaitFor(output, shell, l => l == "auth: closed (canceled)");
                Assert.Equal(5, helper.Seen.Count);

                lock (output)
                {
                    // Every text from the catalog or polkit's, and none cut off.
                    var texts = output.Where(l => l.StartsWith("text: ", StringComparison.Ordinal)).ToArray();
                    Assert.True(texts.Length > 3, string.Join('\n', output));
                    File.WriteAllLines(Path.Combine(shots, "auth-texts.txt"), texts);
                    Assert.DoesNotContain(texts, l => l.StartsWith("text: cut ", StringComparison.Ordinal));
                    if (language == "qps-ploc")
                        Assert.DoesNotContain(texts, l => l.StartsWith("text: plain ", StringComparison.Ordinal));

                    // The veil on both screens; nothing typed reaches the log.
                    Assert.Contains("auth: screen HEADLESS-2", output);
                    Assert.DoesNotContain(output, l => l.Contains(" ok", StringComparison.Ordinal) && l.StartsWith("auth:", StringComparison.Ordinal));
                }
            }
            finally
            {
                if (!shell.HasExited)
                    shell.Kill();
                shell.WaitForExit();
                shell.Dispose();
            }
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    static async Task Begin(DBusConnection connection, string agent, string cookie)
    {
        MessageBuffer message;
        using (var writer = connection.GetMessageWriter())
        {
            writer.WriteMethodCallHeader(agent, PolkitAgent.ObjectPath, "org.freedesktop.PolicyKit1.AuthenticationAgent",
                "BeginAuthentication", "sssa{ss}sa(sa{sv})");
            writer.WriteString("org.reika.test.act");
            writer.WriteString("Authentication is needed to run a test");
            writer.WriteString("");
            var details = writer.WriteDictionaryStart();
            writer.WriteDictionaryEntryStart();
            writer.WriteString("polkit.subject-pid");
            writer.WriteString(Environment.ProcessId.ToString(System.Globalization.CultureInfo.InvariantCulture));
            writer.WriteDictionaryEntryStart();
            writer.WriteString("program");
            writer.WriteString("/usr/bin/true");
            writer.WriteDictionaryEntryStart();
            writer.WriteString("command_line");
            writer.WriteString("/usr/bin/true --test");
            writer.WriteDictionaryEnd(details);
            writer.WriteString(cookie);
            var ids = writer.WriteArrayStart(DBusType.Struct);
            foreach (var uid in new[] { Account.CurrentUid, 0u })
            {
                writer.WriteStructureStart();
                writer.WriteString("unix-user");
                var values = writer.WriteDictionaryStart();
                writer.WriteDictionaryEntryStart();
                writer.WriteString("uid");
                writer.WriteVariantUInt32(uid);
                writer.WriteDictionaryEnd(values);
            }
            writer.WriteArrayEnd(ids);
            message = writer.CreateMessage();
        }
        await connection.CallMethodAsync(message);
    }

    static async Task Cancel(DBusConnection connection, string agent, string cookie)
    {
        MessageBuffer message;
        using (var writer = connection.GetMessageWriter())
        {
            writer.WriteMethodCallHeader(agent, PolkitAgent.ObjectPath, "org.freedesktop.PolicyKit1.AuthenticationAgent", "CancelAuthentication", "s");
            writer.WriteString(cookie);
            message = writer.CreateMessage();
        }
        await connection.CallMethodAsync(message);
    }

    /// <summary>Waits until the shell has said a matching line this many times, and returns the last.</summary>
    static async Task<string> WaitFor(List<string> output, Process process, Func<string, bool> match, int count = 1)
    {
        var deadline = Stopwatch.StartNew();
        while (true)
        {
            lock (output)
            {
                var found = output.Where(match).Take(count).ToList();
                if (found.Count == count)
                    return found[^1];
            }
            if (process.HasExited || deadline.Elapsed > Patience)
            {
                lock (output)
                    Assert.Fail($"Not seen. The shell said:\n{string.Join('\n', output)}");
            }
            await Task.Delay(100);
        }
    }

    /// <summary>polkit's authority: takes the agent's registration, and lists one action.</summary>
    sealed class AuthorityStandIn : IPathMethodHandler
    {
        public string Path => "/org/freedesktop/PolicyKit1/Authority";

        public bool HandlesChildPaths => false;

        public string? Agent { get; private set; }

        public string? Session { get; private set; }

        public string? AgentPath { get; private set; }

        public ValueTask HandleMethodAsync(MethodContext context)
        {
            var request = context.Request;
            if (request.MemberAsString == "RegisterAuthenticationAgent")
            {
                var reader = request.GetBodyReader();
                reader.AlignStruct();
                Assert.Equal("unix-session", reader.ReadString());
                var values = reader.ReadDictionaryOfStringToVariantValue();
                reader.ReadString();
                AgentPath = reader.ReadObjectPathAsString();
                Session = values["session-id"].GetString();
                Agent = request.SenderAsString;
                using var writer = context.CreateReplyWriter(null);
                context.Reply(writer.CreateMessage());
            }
            else if (request.MemberAsString == "EnumerateActions")
            {
                using var writer = context.CreateReplyWriter("a(ssssssuuua{ss})");
                var actions = writer.WriteArrayStart(DBusType.Struct);
                writer.WriteStructureStart();
                writer.WriteString("org.reika.test.act");
                writer.WriteString("Run a test");
                writer.WriteString("Authentication is needed to run a test");
                writer.WriteString("ReikaDE");
                writer.WriteString("");
                writer.WriteString("");
                writer.WriteUInt32(2);
                writer.WriteUInt32(2);
                writer.WriteUInt32(2);
                var annotations = writer.WriteDictionaryStart();
                writer.WriteDictionaryEnd(annotations);
                writer.WriteArrayEnd(actions);
                context.Reply(writer.CreateMessage());
            }
            else
            {
                context.ReplyUnknownMethodError();
            }
            return default;
        }
    }

    /// <summary>logind's <c>user/self</c>: the display session is <c>1</c>.</summary>
    sealed class UserStandIn : IPathMethodHandler
    {
        public string Path => "/org/freedesktop/login1/user/self";

        public bool HandlesChildPaths => false;

        public ValueTask HandleMethodAsync(MethodContext context)
        {
            var reader = context.Request.GetBodyReader();
            if (context.Request.MemberAsString == "Get" && reader.ReadString() == "org.freedesktop.login1.User" && reader.ReadString() == "Display")
            {
                using var writer = context.CreateReplyWriter("v");
                writer.WriteSignature("(so)");
                writer.WriteStructureStart();
                writer.WriteString("1");
                writer.WriteObjectPath("/org/freedesktop/login1/session/_31");
                context.Reply(writer.CreateMessage());
            }
            else
            {
                context.ReplyUnknownMethodError();
            }
            return default;
        }
    }

    /// <summary>polkit's helper: one try per connection, as polkit 128 speaks it.</summary>
    sealed class HelperStandIn : IDisposable
    {
        readonly Socket _listener = new(AddressFamily.Unix, SocketType.Stream, ProtocolType.Unspecified);
        readonly CancellationTokenSource _stop = new();
        readonly List<string> _seen = [];
        readonly string _password;

        public HelperStandIn(string path, string password)
        {
            Path = path;
            _password = password;
            _listener.Bind(new UnixDomainSocketEndPoint(path));
            _listener.Listen();
            _ = AcceptAsync();
        }

        public string Path { get; }

        /// <summary>Each try: the user, the cookie, and the answer.</summary>
        public List<string> Seen
        {
            get
            {
                lock (_seen)
                    return [.. _seen];
            }
        }

        async Task AcceptAsync()
        {
            while (!_stop.IsCancellationRequested)
            {
                Socket client;
                try
                {
                    client = await _listener.AcceptAsync(_stop.Token);
                }
                catch (Exception)
                {
                    return;
                }
                _ = ServeAsync(client);
            }
        }

        async Task ServeAsync(Socket client)
        {
            using var stream = new NetworkStream(client, ownsSocket: true);
            using var reader = new StreamReader(stream, Encoding.UTF8);
            var user = await reader.ReadLineAsync();
            var cookie = await reader.ReadLineAsync();
            await stream.WriteAsync(Encoding.UTF8.GetBytes("PAM_PROMPT_ECHO_OFF Password: \n"));
            var answer = await reader.ReadLineAsync();
            lock (_seen)
                _seen.Add($"{user} {cookie} {answer}");
            var reply = answer == _password ? "SUCCESS\n" : "PAM_ERROR_MSG Authentication failure\nFAILURE\n";
            await stream.WriteAsync(Encoding.UTF8.GetBytes(reply));
        }

        public void Dispose()
        {
            _stop.Cancel();
            _listener.Dispose();
        }
    }
}
