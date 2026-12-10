// SPDX-FileCopyrightText: 2026 ReikaDE contributors
// SPDX-License-Identifier: GPL-3.0-or-later

using Reika.Desktop;

namespace Reika.Shell.Tests;

public sealed class ApplicationsWatcherTests : IDisposable
{
    readonly string _root = Directory.CreateTempSubdirectory("reika-apps-").FullName;

    public void Dispose() => Directory.Delete(_root, recursive: true);

    [Fact]
    public async Task NewProgramsAndNewFoldersAreSeenOnceEach()
    {
        // The user's data folder has no applications/ yet; the system's has.
        var home = Path.Combine(_root, "home");
        var system = Path.Combine(_root, "system");
        Directory.CreateDirectory(home);
        Directory.CreateDirectory(Path.Combine(system, "applications"));
        var environment = new XdgEnvironment { DataHome = home, DataDirs = [system] };
        var calls = 0;
        using var watcher = new ApplicationsWatcher(environment, () => Interlocked.Increment(ref calls));

        // A package's files: one call after they stop.
        for (var i = 0; i < 20; i++)
            File.WriteAllText(Path.Combine(system, "applications", $"app{i}.desktop"), Entry($"App {i}"));
        await Until(() => Volatile.Read(ref calls) == 1);
        await Task.Delay(ApplicationsWatcher.Quiet * 2, TestContext.Current.CancellationToken);
        Assert.Equal(1, Volatile.Read(ref calls));

        // The user's applications/ made later, and a file in it.
        Directory.CreateDirectory(Path.Combine(home, "applications"));
        await Until(() => Volatile.Read(ref calls) == 2);
        File.WriteAllText(Path.Combine(home, "applications", "mine.desktop"), Entry("Mine"));
        await Until(() => Volatile.Read(ref calls) == 3);

        // A removed one.
        File.Delete(Path.Combine(system, "applications", "app0.desktop"));
        await Until(() => Volatile.Read(ref calls) == 4);
    }

    [Fact]
    public async Task NothingAfterItIsDisposed()
    {
        var data = Path.Combine(_root, "data");
        Directory.CreateDirectory(Path.Combine(data, "applications"));
        var calls = 0;
        var watcher = new ApplicationsWatcher(new XdgEnvironment { DataHome = data, DataDirs = [] },
            () => Interlocked.Increment(ref calls));
        watcher.Dispose();
        File.WriteAllText(Path.Combine(data, "applications", "late.desktop"), Entry("Late"));
        await Task.Delay(ApplicationsWatcher.Quiet * 2, TestContext.Current.CancellationToken);
        Assert.Equal(0, Volatile.Read(ref calls));
    }

    static string Entry(string name) => $"[Desktop Entry]\nType=Application\nName={name}\nExec=true\n";

    static async Task Until(Func<bool> condition)
    {
        var end = DateTime.UtcNow + TimeSpan.FromSeconds(10);
        while (!condition())
        {
            Assert.True(DateTime.UtcNow < end, "not in 10 s");
            await Task.Delay(50, TestContext.Current.CancellationToken);
        }
    }
}
