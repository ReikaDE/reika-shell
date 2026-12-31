// SPDX-FileCopyrightText: 2026 ReikaDE contributors
// SPDX-License-Identifier: GPL-3.0-or-later

namespace Reika.Lock;

/// <summary>
/// The test build's stand-in for the fingerprint reader: a test appends
/// lines to a file, and each is one thing that happens: <c>again</c> (not
/// read), <c>wrong</c>, <c>right</c>, <c>timeout</c>, or <c>broken</c> (the
/// next check fails at once). Without a file there is no reader. It exists
/// only in <c>reika-lock-test</c>.
/// </summary>
sealed class TestFingerReader(string? file) : IFingerReader
{
    int _read;

    public Task<bool> KnowsAsync() => Task.FromResult(file is not null);

    public (FingerResult Result, string? Detail) Check(string user, Action<bool> heard)
    {
        if (Peek() == "broken")
        {
            _read++;
            return (FingerResult.Nothing, "test");
        }
        heard(false);
        while (true)
        {
            Thread.Sleep(50);
            switch (Peek())
            {
                case null:
                    continue;
                case "again":
                    heard(true);
                    break;
                case "wrong":
                    _read++;
                    return (FingerResult.Miss, null);
                case "right":
                    _read++;
                    return (FingerResult.Match, null);
                case "broken":
                    return (FingerResult.Nothing, "test");
                default:
                    _read++;
                    return (FingerResult.Nothing, "timeout");
            }
            _read++;
        }
    }

    string? Peek() => File.ReadAllText(file!).Split('\n', StringSplitOptions.RemoveEmptyEntries).ElementAtOrDefault(_read);
}
