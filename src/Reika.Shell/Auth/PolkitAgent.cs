// SPDX-FileCopyrightText: 2026 ReikaDE contributors
// SPDX-License-Identifier: GPL-3.0-or-later

using System.Runtime.InteropServices;
using Avalonia.Threading;
using Reika.Shell.Power;
using Tmds.DBus.Protocol;

namespace Reika.Shell.Auth;

/// <summary>An account that may answer a request.</summary>
/// <param name="Uid">Its uid.</param>
/// <param name="Login">Its login name, which the helper is given.</param>
/// <param name="Name">The name to show.</param>
/// <param name="You">Whether it is the user of this login.</param>
sealed record AuthIdentity(uint Uid, string Login, string Name, bool You);

/// <summary>
/// One request from polkit (<c>BeginAuthentication</c>): what a program
/// asks to do, who may answer, and the answer, which <see cref="Done"/>
/// gives back to polkit.
/// </summary>
sealed class AuthRequest
{
    public required string ActionId { get; init; }

    /// <summary>polkit's message: the prompt's title.</summary>
    public required string Message { get; init; }

    public required string IconName { get; init; }

    public required string Cookie { get; init; }

    public required IReadOnlyList<AuthIdentity> Identities { get; init; }

    /// <summary>The program that asks: its path, or pkexec's program.</summary>
    public required string Program { get; init; }

    /// <summary>The program's name to show.</summary>
    public required string ProgramName { get; init; }

    /// <summary>What pkexec runs, as one line; null for other requests.</summary>
    public string? CommandLine { get; init; }

    public int? Pid { get; init; }

    /// <summary>Who started the process.</summary>
    public string? StartedBy { get; init; }

    /// <summary>The action's vendor, from polkit's list of actions.</summary>
    public string? Vendor { get; set; }

    /// <summary>The answer: true when the helper told polkit yes; false for no or a cancel.</summary>
    public TaskCompletionSource<bool> Done { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

    /// <summary>Canceled by polkit (<c>CancelAuthentication</c>: the program went away).</summary>
    public CancellationTokenSource Canceled { get; } = new();
}

/// <summary>
/// Reika's polkit agent (decision 6): registered with polkit for this
/// login's session (the display session; the shell runs outside it), it
/// takes polkit's requests, and the shell asks for the password
/// (<see cref="AuthHost"/>). The password goes to polkit's helper over its
/// socket (<see cref="PolkitHelper"/>). One request is shown at a time;
/// the others wait.
/// </summary>
sealed class PolkitAgent : IPathMethodHandler, IDisposable
{
    public const string ObjectPath = "/org/reika/PolicyKit1/AuthenticationAgent";
    const string Authority = "org.freedesktop.PolicyKit1";
    const string AuthorityPath = "/org/freedesktop/PolicyKit1/Authority";
    const string AuthorityInterface = "org.freedesktop.PolicyKit1.Authority";
    const string AgentInterface = "org.freedesktop.PolicyKit1.AuthenticationAgent";
    /// <summary>What polkit's own agents answer for a dismissed request.</summary>
    public const string CancelledError = "org.freedesktop.PolicyKit1.Error.Cancelled";

    const string Introspection = """
        <!DOCTYPE node PUBLIC "-//freedesktop//DTD D-BUS Object Introspection 1.0//EN"
         "http://www.freedesktop.org/standards/dbus/1.0/introspect.dtd">
        <node>
          <interface name="org.freedesktop.PolicyKit1.AuthenticationAgent">
            <method name="BeginAuthentication">
              <arg name="action_id" type="s" direction="in"/>
              <arg name="message" type="s" direction="in"/>
              <arg name="icon_name" type="s" direction="in"/>
              <arg name="details" type="a{ss}" direction="in"/>
              <arg name="cookie" type="s" direction="in"/>
              <arg name="identities" type="a(sa{sv})" direction="in"/>
            </method>
            <method name="CancelAuthentication">
              <arg name="cookie" type="s" direction="in"/>
            </method>
          </interface>
        </node>
        """;

    readonly DBusConnection _connection;
    readonly Dictionary<string, AuthRequest> _requests = new(StringComparer.Ordinal);
    readonly Lock _gate = new();

    PolkitAgent(DBusConnection connection) => _connection = connection;

    public string Path => ObjectPath;

    public bool HandlesChildPaths => false;

    /// <summary>A request came (raised on the UI thread).</summary>
    public event EventHandler<AuthRequest>? Requested;

    /// <summary>Connects to the system bus and registers for the user's display session.</summary>
    /// <param name="address">The system bus; another bus in tests.</param>
    /// <param name="logins">logind, for the session's id.</param>
    public static async Task<PolkitAgent> StartAsync(string address, Logins logins)
    {
        var session = await logins.DisplaySessionIdAsync();
        var connection = new DBusConnection(address);
        try
        {
            await connection.ConnectAsync();
            var agent = new PolkitAgent(connection);
            connection.AddMethodHandler(agent);
            MessageBuffer message;
            using (var writer = connection.GetMessageWriter())
            {
                writer.WriteMethodCallHeader(Authority, AuthorityPath, AuthorityInterface, "RegisterAuthenticationAgent", "(sa{sv})ss");
                // The subject, unix-session. Written here: MessageWriter is a struct, and a copy loses its place.
                writer.WriteStructureStart();
                writer.WriteString("unix-session");
                var subject = writer.WriteDictionaryStart();
                writer.WriteDictionaryEntryStart();
                writer.WriteString("session-id");
                writer.WriteVariantString(session);
                writer.WriteDictionaryEnd(subject);
                writer.WriteString(Locale());
                writer.WriteString(ObjectPath);
                message = writer.CreateMessage();
            }
            await connection.CallMethodAsync(message);
            Log.Write($"auth: the polkit agent for session {session}");
            return agent;
        }
        catch
        {
            connection.Dispose();
            throw;
        }
    }

    /// <summary>polkit's locale for its messages: the user's, as <c>ll_CC.UTF-8</c>.</summary>
    static string Locale()
    {
        foreach (var name in new[] { "LC_ALL", "LC_MESSAGES", "LANG" })
        {
            if (Environment.GetEnvironmentVariable(name) is { Length: > 0 } value)
                return value;
        }
        return "C.UTF-8";
    }

    public ValueTask HandleMethodAsync(MethodContext context)
    {
        var request = context.Request;
        if (request.InterfaceAsString == AgentInterface && request.MemberAsString == "BeginAuthentication")
            return Begin(context);
        if (request.InterfaceAsString == AgentInterface && request.MemberAsString == "CancelAuthentication")
        {
            var cookie = request.GetBodyReader().ReadString();
            AuthRequest? found;
            lock (_gate)
                _requests.TryGetValue(cookie, out found);
            Log.Write($"auth: polkit cancels a request{(found is null ? " that is gone" : "")}");
            found?.Canceled.Cancel();
            using var writer = context.CreateReplyWriter(null);
            context.Reply(writer.CreateMessage());
            return default;
        }
        if (request.InterfaceAsString == "org.freedesktop.DBus.Introspectable" && request.MemberAsString == "Introspect")
        {
            using var writer = context.CreateReplyWriter("s");
            writer.WriteString(Introspection);
            context.Reply(writer.CreateMessage());
            return default;
        }
        context.ReplyUnknownMethodError();
        return default;
    }

    ValueTask Begin(MethodContext context)
    {
        var reader = context.Request.GetBodyReader();
        var actionId = reader.ReadString();
        var message = reader.ReadString();
        var icon = reader.ReadString();
        var details = new Dictionary<string, string>(StringComparer.Ordinal);
        var end = reader.ReadDictionaryStart();
        while (reader.HasNext(end))
            details[reader.ReadString()] = reader.ReadString();
        var cookie = reader.ReadString();
        var uids = new List<uint>();
        var idsEnd = reader.ReadArrayStart(DBusType.Struct);
        while (reader.HasNext(idsEnd))
        {
            reader.AlignStruct();
            var kind = reader.ReadString();
            var values = reader.ReadDictionaryOfStringToVariantValue();
            if (kind == "unix-user" && values.TryGetValue("uid", out var uid))
                uids.Add(uid.GetUInt32());
            else if (kind == "unix-group" && values.TryGetValue("gid", out var gid))
                uids.AddRange(Groups.MembersOf(gid.GetUInt32()));
        }

        var request = Describe(actionId, message, icon, details, cookie, uids);
        if (request.Identities.Count == 0)
        {
            Log.Write($"auth: {actionId}: nobody here may answer");
            context.ReplyError(CancelledError, "No account here may authenticate.");
            return default;
        }
        lock (_gate)
            _requests[cookie] = request;
        // Answered later, when the prompt is through; the connection reads on meanwhile.
        context.DisposesAsynchronously = true;
        _ = AnswerAsync(context, request);
        Log.Write($"auth: {actionId} from {request.ProgramName}{(request.Pid is { } pid ? $" ({pid})" : "")}, {request.Identities.Count} accounts may answer");
        Dispatcher.UIThread.Post(() => Requested?.Invoke(this, request));
        Log.Run(VendorAsync(request), "auth");
        return default;
    }

    async Task AnswerAsync(MethodContext context, AuthRequest request)
    {
        using (context)
        {
            var granted = false;
            try
            {
                granted = await request.Done.Task;
            }
            finally
            {
                lock (_gate)
                    _requests.Remove(request.Cookie);
                if (granted)
                {
                    using var writer = context.CreateReplyWriter(null);
                    context.Reply(writer.CreateMessage());
                }
                else
                {
                    context.ReplyError(CancelledError, "The request was dismissed.");
                }
                request.Canceled.Dispose();
            }
        }
    }

    static AuthRequest Describe(string actionId, string message, string icon, Dictionary<string, string> details, string cookie, List<uint> uids)
    {
        var you = Account.CurrentUid;
        var identities = uids.Distinct()
            .Select(uid => (uid, account: Account.OfUid(uid)))
            .Where(u => u.account is not null)
            .Select(u => new AuthIdentity(u.uid, u.account!.Login, u.account.Name, u.uid == you))
            // The user of this login first.
            .OrderByDescending(i => i.You)
            .ToList();
        int? pid = details.TryGetValue("polkit.subject-pid", out var p) && int.TryParse(p, System.Globalization.CultureInfo.InvariantCulture, out var n) ? n : null;
        var program = details.TryGetValue("program", out var pk) && pk.Length > 0 ? pk : pid is { } id ? Executable(id) ?? "" : "";
        string? startedBy = null;
        if (pid is { } owner && OwnerOf(owner) is { } uid && Account.OfUid(uid) is { } account)
            startedBy = account.Login;
        return new AuthRequest
        {
            ActionId = actionId,
            Message = message,
            IconName = icon,
            Cookie = cookie,
            Identities = identities,
            Program = program,
            ProgramName = program.Length > 0 ? System.IO.Path.GetFileName(program) : actionId,
            CommandLine = details.TryGetValue("command_line", out var line) && line.Length > 0 ? line : null,
            Pid = pid,
            StartedBy = startedBy,
        };
    }

    static string? Executable(int pid)
    {
        try
        {
            return new FileInfo($"/proc/{pid}/exe").LinkTarget;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            try
            {
                return File.ReadAllText($"/proc/{pid}/comm").Trim();
            }
            catch (Exception)
            {
                return null;
            }
        }
    }

    static uint? OwnerOf(int pid)
    {
        try
        {
            foreach (var line in File.ReadLines($"/proc/{pid}/status"))
            {
                if (line.StartsWith("Uid:", StringComparison.Ordinal))
                    return uint.Parse(line.Split('\t', StringSplitOptions.RemoveEmptyEntries)[1], System.Globalization.CultureInfo.InvariantCulture);
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or FormatException)
        {
        }
        return null;
    }

    /// <summary>The action's vendor, from polkit's list; for the details, so it may come late.</summary>
    async Task VendorAsync(AuthRequest request)
    {
        MessageBuffer message;
        using (var writer = _connection.GetMessageWriter())
        {
            writer.WriteMethodCallHeader(Authority, AuthorityPath, AuthorityInterface, "EnumerateActions", "s");
            writer.WriteString(Locale());
            message = writer.CreateMessage();
        }
        var vendor = await _connection.CallMethodAsync(message, (Message m, object? _) =>
        {
            var reader = m.GetBodyReader();
            var end = reader.ReadArrayStart(DBusType.Struct);
            string? found = null;
            while (reader.HasNext(end))
            {
                reader.AlignStruct();
                var id = reader.ReadString();
                reader.ReadString();
                reader.ReadString();
                var name = reader.ReadString();
                reader.ReadString();
                reader.ReadString();
                reader.ReadUInt32();
                reader.ReadUInt32();
                reader.ReadUInt32();
                var annotations = reader.ReadDictionaryStart();
                while (reader.HasNext(annotations))
                {
                    reader.ReadString();
                    reader.ReadString();
                }
                if (id == request.ActionId)
                    found = name;
            }
            return found;
        }, null);
        Dispatcher.UIThread.Post(() => request.Vendor = vendor);
    }

    public void Dispose()
    {
        lock (_gate)
        {
            foreach (var request in _requests.Values)
                request.Done.TrySetResult(false);
        }
        _connection.Dispose();
    }

    /// <summary>A group's members, for <c>unix-group</c> identities (the <c>wheel</c> rule).</summary>
    static class Groups
    {
        [StructLayout(LayoutKind.Sequential)]
        unsafe struct Group
        {
            public byte* Name;
            public byte* Password;
            public uint Gid;
            public byte** Members;
        }

        [DllImport("libc", EntryPoint = "getgrgid_r")]
        static extern unsafe int GetGrGid(uint gid, Group* entry, byte* buffer, nuint size, Group** result);

        public static unsafe List<uint> MembersOf(uint gid)
        {
            var uids = new List<uint>();
            var buffer = new byte[65536];
            Group entry;
            Group* found = null;
            fixed (byte* b = buffer)
            {
                if (GetGrGid(gid, &entry, b, (nuint)buffer.Length, &found) != 0 || found is null || entry.Members is null)
                    return uids;
                for (var m = entry.Members; *m is not null; m++)
                {
                    if (Marshal.PtrToStringUTF8((nint)(*m)) is { } login && Account.UidOf(login) is { } uid)
                        uids.Add(uid);
                }
            }
            return uids;
        }
    }
}
