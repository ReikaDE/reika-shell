// SPDX-FileCopyrightText: 2026 ReikaDE contributors
// SPDX-License-Identifier: GPL-3.0-or-later

using System.Diagnostics;
using System.Reflection;
using Reika.Services.Tests;
using Reika.UI.Tests;
using Tmds.DBus.Protocol;

namespace Reika.Shell.Tests;

/// <summary>
/// The shell's notification server in the headless compositor, on a private
/// bus of the test's own. Never the session's bus. Skipped without a
/// <c>reika-comp</c> build or a <c>dbus-daemon</c>.
/// </summary>
public sealed class NotificationTests
{
    static readonly TimeSpan Patience = TimeSpan.FromSeconds(60);

    static string Shell => Path.GetFullPath(typeof(NotificationTests).Assembly.GetCustomAttributes<AssemblyMetadataAttribute>()
        .Single(a => a.Key == "Shell").Value!);

    [Fact]
    public async Task CardsShowReplaceAndGoWhenTheirProgramClosesThem()
    {
        var program = HeadlessCompositor.Program;
        Assert.SkipWhen(program is null, "No reika-comp: set REIKA_COMP, or build the reika-comp checkout beside this one.");
        Assert.SkipWhen(PrivateBus.Daemon is null, "No dbus-daemon.");
        await using var bus = await PrivateBus.StartAsync();
        using var comp = await HeadlessCompositor.StartAsync(program!,
            settings: $"""
                version = 1

                [privileged]
                "{Resolved(Shell)}" = ["windows"]
                """,
            script: "wait 120000");
        var output = new List<string>();
        var started = comp.Start(Shell, ["--no-tray", "--no-audio", "--language", "en-US", "--notifications-bus", bus.Address]);
        started.OutputDataReceived += (_, e) =>
        {
            if (e.Data is { } line)
                lock (output)
                    output.Add(line);
        };
        started.BeginOutputReadLine();
        try
        {
            await WaitFor(output, started, l => l == "notifications: the server: this one");

            using var connection = new DBusConnection(bus.Address);
            await connection.ConnectAsync();
            var critical = await NotifyAsync(connection, "Backup", 0, "Backup failed", "The disk is full.", urgency: 2);
            var normal = await NotifyAsync(connection, "Mail", 0, "Ada", "Hello", urgency: 1);
            await WaitFor(output, started, l => l == $"notifications: showing {critical}, {normal}");

            // A replacement keeps the id and the card.
            var replaced = await NotifyAsync(connection, "Mail", normal, "Ada", "Hello again", urgency: 1);
            Assert.Equal(normal, replaced);
            await WaitFor(output, started, l => l == $"notifications: replaced {normal} from Mail, normal");

            // Its program closes it: off the screen and out of the history.
            await CloseAsync(connection, normal);
            await WaitFor(output, started, l => l == $"notifications: withdrawn {normal}");
            await WaitFor(output, started, l => l == $"notifications: showing {critical}");
        }
        finally
        {
            if (!started.HasExited)
                started.Kill();
            started.WaitForExit();
            started.Dispose();
        }
    }

    internal static Task<uint> NotifyAsync(DBusConnection connection, string app, uint replaces, string summary, string body, byte urgency)
    {
        MessageBuffer message;
        using (var writer = connection.GetMessageWriter())
        {
            writer.WriteMethodCallHeader("org.freedesktop.Notifications", "/org/freedesktop/Notifications",
                "org.freedesktop.Notifications", "Notify", "susssasa{sv}i");
            writer.WriteString(app);
            writer.WriteUInt32(replaces);
            writer.WriteString("");
            writer.WriteString(summary);
            writer.WriteString(body);
            writer.WriteArray(Array.Empty<string>());
            var hints = writer.WriteDictionaryStart();
            writer.WriteDictionaryEntryStart();
            writer.WriteString("urgency");
            writer.WriteVariantByte(urgency);
            writer.WriteDictionaryEnd(hints);
            writer.WriteInt32(-1);
            message = writer.CreateMessage();
        }
        return connection.CallMethodAsync(message, static (Message m, object? _) => m.GetBodyReader().ReadUInt32(), null);
    }

    static Task CloseAsync(DBusConnection connection, uint id)
    {
        MessageBuffer message;
        using (var writer = connection.GetMessageWriter())
        {
            writer.WriteMethodCallHeader("org.freedesktop.Notifications", "/org/freedesktop/Notifications",
                "org.freedesktop.Notifications", "CloseNotification", "u");
            writer.WriteUInt32(id);
            message = writer.CreateMessage();
        }
        return connection.CallMethodAsync(message);
    }

    static async Task WaitFor(List<string> output, Process process, Func<string, bool> match)
    {
        var deadline = Stopwatch.StartNew();
        while (true)
        {
            lock (output)
                if (output.Any(match))
                    return;
            if (deadline.Elapsed > Patience || process.HasExited)
            {
                lock (output)
                    Assert.Fail($"Not seen in time. Output:\n{string.Join('\n', output)}");
            }
            await Task.Delay(100, TestContext.Current.CancellationToken);
        }
    }

    /// <summary>The program a path leads to, as the compositor sees it.</summary>
    static string Resolved(string path)
    {
        var file = new FileInfo(path);
        return file.ResolveLinkTarget(returnFinalTarget: true)?.FullName ?? file.FullName;
    }
}
