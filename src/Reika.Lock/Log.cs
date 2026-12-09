// SPDX-FileCopyrightText: 2026 ReikaDE contributors
// SPDX-License-Identifier: GPL-3.0-or-later

namespace Reika.Lock;

/// <summary>
/// The lock's log: one line per event on standard output, which the
/// compositor's log or the journal keeps and the tests read. Never a
/// password, nor anything typed.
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
