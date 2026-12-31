// SPDX-FileCopyrightText: 2026 ReikaDE contributors
// SPDX-License-Identifier: GPL-3.0-or-later

using System.Diagnostics;

namespace Reika.Lock.Tests;

/// <summary>
/// The lock program against the compositor's lock rules (M1 part 3's
/// table), as a second test written apart from the compositor's own: the
/// compositor's checks with a real lock client, and the lock's own
/// behavior. Headless, in folders of the test's own, with the test build
/// (a stand-in for PAM). Skipped without a <c>reika-comp</c> build.
/// </summary>
public sealed class LockTests
{
    const string Password = "rain on the street";

    /// <summary>
    /// Unlocking: a wrong password is refused, the right one unlocks, and
    /// the window behind gets the keyboard back. While locked, Alt+F4 and
    /// Ctrl+Alt+Backspace do nothing (the window stays, the compositor runs).
    /// </summary>
    /// <summary>
    /// In the pseudo-locale, every text the lock shows, a wrong password's
    /// included, comes from the catalog or is data, and none is cut off.
    /// <c>REIKA_SHOTS_LANGUAGE</c> checks another language (cut-off text
    /// only); with <c>REIKA_SHOTS</c>, the texts are kept there.
    /// </summary>
    static string Language =>
        Environment.GetEnvironmentVariable("REIKA_SHOTS_LANGUAGE") is { Length: > 0 } other ? other : "qps-ploc";

    [Fact]
    public async Task EveryTextIsTranslatedAndFits()
    {
        Assert.SkipWhen(LockRun.SkipReason is not null, LockRun.SkipReason ?? "");
        using var run = await LockRun.StartAsync($"""
            wait 1500
            {LockRun.LockKeys}
            wait 6000
            {LockRun.Type("xx")}
            key return tap
            wait 120000
            """, outputs: ["1280x800"], language: Language, audit: true);
        await run.WaitFor("a wrong password", r => r.LockLines.Any(l => l.StartsWith("lock: wrong password", StringComparison.Ordinal)));
        await Task.Delay(TimeSpan.FromSeconds(3), TestContext.Current.CancellationToken);
        var texts = run.LockLines.Where(l => l.StartsWith("text: ", StringComparison.Ordinal)).ToArray();
        if (Environment.GetEnvironmentVariable("REIKA_SHOTS") is { Length: > 0 } keep)
            File.WriteAllLines(Path.Combine(keep, "lock-texts.txt"), texts);
        Assert.True(texts.Length > 3, string.Join('\n', run.LockLines));
        Assert.DoesNotContain(texts, l => l.StartsWith("text: cut ", StringComparison.Ordinal));
        if (Language == "qps-ploc")
            Assert.DoesNotContain(texts, l => l.StartsWith("text: plain ", StringComparison.Ordinal));
    }

    /// <summary>
    /// The user's finger unlocks beside the password: a half-typed password
    /// stays, one not read is no wrong one, and a wrong one is counted.
    /// </summary>
    [Fact]
    public async Task AFingerUnlocksBesideThePassword()
    {
        Assert.SkipWhen(LockRun.SkipReason is not null, LockRun.SkipReason ?? "");
        using var run = await LockRun.StartAsync($"""
            wait 1500
            {LockRun.LockKeys}
            wait 4000
            {LockRun.Type("ab")}
            wait 120000
            """, extra: "--finger-file '{shots}/finger'");
        await run.WaitForLock("lock: locked (HEADLESS-1)");
        run.Finger("again");
        run.Finger("wrong");
        await run.WaitForLock("finger: not the user's; 4 tries left");
        Assert.DoesNotContain(run.CompLines, l => l.Contains("session unlocked", StringComparison.Ordinal));
        run.Finger("right");
        await run.WaitForLock("lock: unlocked");
        await run.WaitForComp("session unlocked");
        Assert.DoesNotContain("lock: checking the password", run.LockLines);
    }

    /// <summary>
    /// After five wrong fingers the user's own does nothing; the password
    /// unlocks as always, also while the reader waits for a finger.
    /// </summary>
    [Theory]
    [InlineData(5)]
    [InlineData(0)]
    public async Task ThePasswordUnlocksWhateverTheReaderDoes(int wrong)
    {
        Assert.SkipWhen(LockRun.SkipReason is not null, LockRun.SkipReason ?? "");
        using var run = await LockRun.StartAsync($"""
            wait 1500
            {LockRun.LockKeys}
            wait 12000
            {LockRun.Type(Password)}
            key return tap
            wait 120000
            """, extra: "--finger-file '{shots}/finger'");
        for (var i = 0; i < wrong; i++)
            run.Finger("wrong");
        if (wrong > 0)
        {
            await run.WaitForLock("finger: not the user's; 0 tries left");
            run.Finger("right");
        }
        await run.WaitForLock("lock: unlocked");
        await run.WaitForComp("session unlocked");
        Assert.Single(run.LockLines, l => l == "lock: checking the password");
        Assert.DoesNotContain("finger: it is the user's", run.LockLines);
    }

    /// <summary>Every text of the fingerprint reader is translated and fits; with <c>REIKA_SHOTS</c>, a picture of each.</summary>
    [Theory]
    [InlineData("ready")]
    [InlineData("again")]
    [InlineData("wrong")]
    [InlineData("off")]
    [InlineData("unavailable")]
    public async Task TheReadersTextsAreTranslatedAndFit(string state)
    {
        Assert.SkipWhen(LockRun.SkipReason is not null, LockRun.SkipReason ?? "");
        using var run = await LockRun.StartAsync($"""
            wait 1500
            {LockRun.LockKeys}
            wait 9000
            screenshot {"{shots}"}/finger-{state}-{Language}.png
            wait 1500
            quit
            """, outputs: ["1280x800"], extra: "--finger-file '{shots}/finger'", language: Language, audit: true);
        await run.WaitForLock("lock: locked (HEADLESS-1)");
        // Ready first, so that the reader counts as seen.
        await Task.Delay(TimeSpan.FromSeconds(1), TestContext.Current.CancellationToken);
        foreach (var what in state switch
        {
            "again" => ["again"],
            "wrong" => ["wrong"],
            "off" => Enumerable.Repeat("wrong", 5),
            "unavailable" => ["broken"],
            _ => Array.Empty<string>(),
        })
            run.Finger(what);
        await run.WaitForComp("script: quit");
        var texts = run.LockLines.Where(l => l.StartsWith("text: ", StringComparison.Ordinal)).ToArray();
        Assert.True(texts.Length > 3, string.Join('\n', run.LockLines));
        Assert.DoesNotContain(texts, l => l.StartsWith("text: cut ", StringComparison.Ordinal));
        if (Language == "qps-ploc")
            Assert.DoesNotContain(texts, l => l.StartsWith("text: plain ", StringComparison.Ordinal));
    }

    [Fact]
    public async Task OnlyThePasswordUnlocksAndTheWindowGetsTheKeyboardBack()
    {
        Assert.SkipWhen(LockRun.SkipReason is not null, LockRun.SkipReason ?? "");
        using var run = await LockRun.StartAsync($"""
            exec {"{gallery}"}
            wait-windows 1 30000
            wait 1500
            move 320 240
            {LockRun.LockKeys}
            wait 8000
            key alt down
            key f4 tap
            key alt up
            key ctrl down
            key alt down
            key backspace tap
            key alt up
            key ctrl up
            {LockRun.Type("xx")}
            key return tap
            wait 2000
            {LockRun.Type(Password)}
            key return tap
            wait 4000
            windows
            wait 120000
            """);
        await run.WaitForLock("lock: locked (HEADLESS-1)");
        await run.WaitForComp("session locked");
        await run.WaitFor("a wrong password", r => r.LockLines.Any(l => l.StartsWith("lock: wrong password", StringComparison.Ordinal) && l.EndsWith("2 tries left", StringComparison.Ordinal)));
        await run.WaitForLock("lock: unlocked");
        await run.WaitForComp("session unlocked");
        await run.WaitForComp("script: window");
        var comp = run.CompLines;
        // Alt+F4 closed nothing; the compositor did not quit; the window has the keyboard again.
        Assert.Single(comp, l => l.Contains("script: window", StringComparison.Ordinal));
        Assert.Contains(comp, l => l.Contains("script: keyboard focus", StringComparison.Ordinal) && l.Contains("focus=\"window", StringComparison.Ordinal));
        // The wrong password was checked once, and nothing was logged of what was typed.
        Assert.Equal(2, run.LockLines.Count(l => l == "lock: checking the password"));
        Assert.DoesNotContain(run.LockLines, l => l.Contains("rain", StringComparison.Ordinal) || l.Contains("xx", StringComparison.Ordinal));
    }

    /// <summary>
    /// A shortcut pressed while locked types nothing: with Meta, Alt, or Ctrl
    /// held, the letter is not part of the password. With Shift, it is.
    /// </summary>
    [Theory]
    [InlineData("super", false)]
    [InlineData("alt", false)]
    [InlineData("ctrl", false)]
    [InlineData("shift", true)]
    public async Task AShortcutTypesNothing(string modifier, bool types)
    {
        Assert.SkipWhen(LockRun.SkipReason is not null, LockRun.SkipReason ?? "");
        using var run = await LockRun.StartAsync($"""
            wait 1500
            {LockRun.LockKeys}
            wait 8000
            key {modifier} down
            {LockRun.Type("v")}
            key {modifier} up
            {LockRun.Type(Password)}
            key return tap
            wait 120000
            """);
        await run.WaitFor("a checked password", r => r.LockLines.Any(l =>
            l == "lock: unlocked" || l.StartsWith("lock: wrong password", StringComparison.Ordinal)));
        Assert.Equal(types, run.LockLines.Any(l => l.StartsWith("lock: wrong password", StringComparison.Ordinal)));
    }

    /// <summary>
    /// Two screens: the password panel is where the pointer is, and moves
    /// with it, clearing what was half typed. A screen plugged in while
    /// locked gets a lock; when the prompt's screen goes, the prompt moves.
    /// </summary>
    [Fact]
    public async Task ThePromptFollowsThePointerAcrossScreensAndPlugs()
    {
        Assert.SkipWhen(LockRun.SkipReason is not null, LockRun.SkipReason ?? "");
        using var run = await LockRun.StartAsync($"""
            wait 1500
            move 300 300
            {LockRun.LockKeys}
            wait 8000
            {LockRun.Type("ab")}
            wait 1000
            move 1100 300
            wait 1500
            plug 640x480
            wait 4000
            unplug HEADLESS-2
            wait 3000
            {LockRun.Type(Password)}
            key return tap
            wait 120000
            """, ["640x480", "640x480"]);
        await run.WaitForLock("lock: prompt on HEADLESS-1");
        await run.WaitFor("the lock on both screens", r => r.LockLines.Any(l => l.StartsWith("lock: locked (", StringComparison.Ordinal) && l.Contains("HEADLESS-2", StringComparison.Ordinal)));
        await run.WaitForLock("lock: a half-typed password on HEADLESS-1 cleared");
        await run.WaitForLock("lock: prompt on HEADLESS-2");
        await run.WaitForLock("lock: screen HEADLESS-3");
        await run.WaitForLock("lock: screen HEADLESS-2 gone");
        await run.WaitForLock("lock: unlocked");
        await run.WaitForComp("session unlocked");
        var lines = run.LockLines;
        // After HEADLESS-2 went, the prompt was on a screen that is there. It
        // can move there before the lock says that the screen is gone.
        Assert.True(lines.Last(l => l.StartsWith("lock: prompt on ", StringComparison.Ordinal))
            is "lock: prompt on HEADLESS-1" or "lock: prompt on HEADLESS-3", string.Join('\n', lines));
        // The half-typed "ab" was never checked: only the password was.
        Assert.Single(lines, l => l == "lock: checking the password");
    }

    /// <summary>
    /// Killing the lock, or ending it with SIGTERM, leaves the session
    /// locked: the compositor starts it again, and only the password
    /// unlocks. A second lock program is refused while one is alive.
    /// </summary>
    [Fact]
    public async Task EndingTheLockLeavesTheSessionLocked()
    {
        Assert.SkipWhen(LockRun.SkipReason is not null, LockRun.SkipReason ?? "");
        using var run = await LockRun.StartAsync($"""
            exec {"{gallery}"}
            wait-windows 1 30000
            wait 1500
            move 320 240
            {LockRun.LockKeys}
            wait 40000
            exec {"{lock}"}
            wait 13000
            windows
            {LockRun.Type(Password)}
            key return tap
            wait 4000
            windows
            wait 120000
            """);
        await run.WaitForLock("lock: locked (HEADLESS-1)");
        var first = run.LockPids.Single();
        using (var process = Process.GetProcessById(first))
            process.Kill();
        await run.WaitForComp("the lock program died; the session stays locked");
        await run.WaitForComp("starting the locker again");
        await run.WaitForLock("lock: locked (HEADLESS-1)", 2);
        var second = run.LockPids[1];
        Process.Start("kill", ["-TERM", second.ToString(System.Globalization.CultureInfo.InvariantCulture)])!.WaitForExit();
        await run.WaitForLock("lock: ending on SIGTERM; the session stays locked");
        await run.WaitForComp("the lock program died; the session stays locked", 2);
        await run.WaitForComp("starting the locker again", 2);
        await run.WaitForLock("lock: locked (HEADLESS-1)", 3);

        // The script's second lock program, while the third is alive: refused,
        // it ends (by the watchdog today: the toolkit waits for its surfaces'
        // first configure on the UI thread, which a refused lock never gets).
        await run.WaitForComp("refused another lock program");
        await run.WaitFor("the refused lock ending", r => r.LockLines.Any(l =>
            l == "lock: the compositor ended the lock, or another program holds it"
            || l.StartsWith("lock: not confirmed in", StringComparison.Ordinal)));
        await run.WaitForLock("lock: unlocked");
        await run.WaitForComp("session unlocked");
        await run.WaitForComp("script: window", 2);
        var comp = run.CompLines;
        // Unlocked once, at the end: after both ends and the refusal.
        Assert.Single(comp, l => l.Contains("session unlocked", StringComparison.Ordinal));
        var unlocked = Array.FindIndex(comp, l => l.Contains("session unlocked", StringComparison.Ordinal));
        var refused = Array.FindIndex(comp, l => l.Contains("refused another lock program", StringComparison.Ordinal));
        Assert.True(refused < unlocked);
        // While locked, the keyboard was on the lock's surface; after, on the window again.
        var focus = comp.Where(l => l.Contains("script: keyboard focus", StringComparison.Ordinal)).ToArray();
        Assert.Contains("focus=\"another surface\"", focus[0], StringComparison.Ordinal);
        Assert.Contains("focus=\"window", focus[1], StringComparison.Ordinal);
    }

    /// <summary>
    /// Three wrong passwords make a wait in which nothing is checked; an
    /// error from PAM is shown and counts as no try.
    /// </summary>
    /// <summary>The user's picture is in place of the letter, and a file that is none changes nothing.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task TheUsersPictureIsShown(bool good)
    {
        Assert.SkipWhen(LockRun.SkipReason is not null, LockRun.SkipReason ?? "");
        var folder = Directory.CreateTempSubdirectory("reika-lock-picture-");
        try
        {
            var picture = Path.Combine(folder.FullName, "picture");
            // Wide, with other sides: only the middle is shown.
            using var bitmap = new SkiaSharp.SKBitmap(300, 100);
            bitmap.Erase(SkiaSharp.SKColors.Red);
            bitmap.Erase(new SkiaSharp.SKColor(0, 200, 0), SkiaSharp.SKRectI.Create(100, 0, 100, 100));
            using (var png = bitmap.Encode(SkiaSharp.SKEncodedImageFormat.Png, 100))
                await File.WriteAllBytesAsync(picture, good ? png.ToArray() : [1, 2, 3], TestContext.Current.CancellationToken);
            var shot = Path.Combine(folder.FullName, "shot.png");
            using var run = await LockRun.StartAsync($"""
                wait 1500
                {LockRun.LockKeys}
                wait 8000
                screenshot {shot}
                wait 1500
                {LockRun.Type(Password)}
                key return tap
                wait 120000
                """, picture: picture);
            await run.WaitForComp("session unlocked");
            using var seen = SkiaSharp.SKBitmap.Decode(shot);
            var (green, red) = (0, 0);
            foreach (var pixel in seen.Pixels)
            {
                green += pixel is { Red: < 10, Green: > 190 and < 210, Blue: < 10 } ? 1 : 0;
                red += pixel is { Red: > 245, Green: < 10, Blue: < 10 } ? 1 : 0;
            }
            // 70 by 70 pixels, less two cut corners.
            Assert.InRange(green, good ? 4600 : 0, good ? 4900 : 0);
            Assert.InRange(red, 0, 0);
        }
        finally
        {
            folder.Delete(recursive: true);
        }
    }

    [Fact]
    public async Task ThreeWrongPasswordsMakeAWait()
    {
        Assert.SkipWhen(LockRun.SkipReason is not null, LockRun.SkipReason ?? "");
        using var run = await LockRun.StartAsync($"""
            wait 1500
            {LockRun.LockKeys}
            wait 8000
            {LockRun.Type("broken")}
            key return tap
            wait 1500
            {LockRun.Type("one")}
            key return tap
            wait 1500
            {LockRun.Type("two")}
            key return tap
            wait 1500
            {LockRun.Type("three")}
            key return tap
            wait 1500
            screenshot {"{shots}"}/wait.png
            {LockRun.Type(Password)}
            key return tap
            wait 120000
            """);
        await run.WaitFor("the third wrong password", r => r.LockLines.Any(l => l.EndsWith("0 tries left", StringComparison.Ordinal)));
        await run.WaitForComp("screenshot written");
        await Task.Delay(2000, TestContext.Current.CancellationToken);
        var lines = run.LockLines;
        Assert.Contains(lines, l => l.StartsWith("lock: the password cannot be checked", StringComparison.Ordinal));
        // "broken", one, two, three: four checks; the password typed in the wait is not one.
        Assert.Equal(4, lines.Count(l => l == "lock: checking the password"));
        Assert.DoesNotContain("lock: unlocking", lines);
        Assert.DoesNotContain(run.CompLines, l => l.Contains("session unlocked", StringComparison.Ordinal));
    }

    /// <summary>
    /// Locked by pam_faillock (three wrong passwords a minute ago): the lock
    /// says for how long, and checks nothing until then, not even the
    /// right password.
    /// </summary>
    [Fact]
    public async Task FaillocksLockIsShownAndWaitedFor()
    {
        Assert.SkipWhen(LockRun.SkipReason is not null, LockRun.SkipReason ?? "");
        var dir = Directory.CreateTempSubdirectory("reika-faillock-").FullName;
        try
        {
            var now = DateTimeOffset.UtcNow;
            File.WriteAllBytes(Path.Combine(dir, Environment.UserName), FaillockTests.Tally(
                ("/dev/tty1", 0x5, now.AddSeconds(-70)),
                ("/dev/tty1", 0x5, now.AddSeconds(-65)),
                ("/dev/tty1", 0x5, now.AddSeconds(-60))));
            var conf = Path.Combine(dir, "faillock.conf");
            // even_deny_root: CI runs as root, whom pam_faillock spares by default.
            File.WriteAllText(conf, $"dir = {dir}\ndeny = 3\nunlock_time = 600\neven_deny_root\n");
            using var run = await LockRun.StartAsync($"""
                wait 1500
                {LockRun.LockKeys}
                wait 8000
                screenshot {"{shots}"}/faillock.png
                {LockRun.Type(Password)}
                key return tap
                wait 120000
                """, extra: $"--faillock-conf '{conf}'");
            await run.WaitFor("faillock's lock", r => r.LockLines.Any(l => l == "lock: faillock: the account is locked for 9 min"));
            await run.WaitForComp("screenshot written");
            await Task.Delay(2500, TestContext.Current.CancellationToken);
            var lines = run.LockLines;
            Assert.DoesNotContain("lock: checking the password", lines);
            Assert.DoesNotContain("lock: unlocking", lines);
        }
        finally
        {
            Directory.Delete(dir, recursive: true);
        }
    }
}
