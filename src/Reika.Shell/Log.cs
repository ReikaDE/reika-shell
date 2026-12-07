// SPDX-FileCopyrightText: 2026 ReikaDE contributors
// SPDX-License-Identifier: GPL-3.0-or-later

namespace Reika.Shell;

/// <summary>
/// The shell's log: one line per event on standard output, which the
/// session's journal keeps and the tests read.
/// </summary>
static class Log
{
    static readonly object Gate = new();

    /// <summary>Runs a task without waiting for it, and logs it if it fails.</summary>
    public static async void Run(Task task, string what)
    {
        try
        {
            await task;
        }
        catch (Exception e)
        {
            Write($"{what}: {e}");
        }
    }

    public static void Write(string line)
    {
        lock (Gate)
            Console.Out.WriteLine(line);
    }
}
