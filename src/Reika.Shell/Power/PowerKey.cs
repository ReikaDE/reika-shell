// SPDX-FileCopyrightText: 2026 ReikaDE contributors
// SPDX-License-Identifier: GPL-3.0-or-later

using Tmds.DBus.Protocol;

namespace Reika.Shell.Power;

/// <summary>
/// <c>reika-shell --power-key</c>: tells the running shell that the power
/// key was pressed (<c>org.reika.Shell.Power.PowerKey</c>), which opens the
/// power prompt, and ends. The compositor runs it for the key. The shell
/// holds logind's <c>handle-power-key</c> inhibitor while it runs, so
/// logind leaves the key to it; without a shell, logind acts as it is set.
/// </summary>
static class PowerKey
{
    /// <summary>Sends the key; 0 when the shell heard it, 1 when there is none.</summary>
    /// <param name="address">The session bus; the environment's when null.</param>
    public static int Send(string? address)
    {
        address ??= DBusAddress.Session;
        if (address is null)
        {
            Console.Error.WriteLine("reika-shell: no session bus");
            return 1;
        }
        try
        {
            using var connection = new DBusConnection(address);
            connection.ConnectAsync().AsTask().GetAwaiter().GetResult();
            MessageBuffer message;
            using (var writer = connection.GetMessageWriter())
            {
                writer.WriteMethodCallHeader(ShellExport.Name, ShellExport.ObjectPath, ShellExport.PowerInterface, "PowerKey", flags: MessageFlags.NoAutoStart);
                message = writer.CreateMessage();
            }
            connection.CallMethodAsync(message).WaitAsync(TimeSpan.FromSeconds(5)).GetAwaiter().GetResult();
            return 0;
        }
        catch (Exception e)
        {
            Console.Error.WriteLine($"reika-shell: the shell did not hear the power key: {e.Message}");
            return 1;
        }
    }
}
