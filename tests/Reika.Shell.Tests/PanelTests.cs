// SPDX-FileCopyrightText: 2026 ReikaDE contributors
// SPDX-License-Identifier: GPL-3.0-or-later

using System.Diagnostics;
using System.Reflection;
using System.Text;
using Reika.UI.Tests;
using SkiaSharp;

namespace Reika.Shell.Tests;

/// <summary>
/// The shell in the headless compositor, with the toolkit's gallery as a
/// window. Skipped without a <c>reika-comp</c> build (see
/// <see cref="HeadlessCompositor"/>).
/// </summary>
public sealed class PanelTests
{
    static readonly TimeSpan Patience = TimeSpan.FromSeconds(60);

    static string Shell => Path.GetFullPath(typeof(PanelTests).Assembly.GetCustomAttributes<AssemblyMetadataAttribute>()
        .Single(a => a.Key == "Shell").Value!);

    [Fact]
    public async Task TheTaskMenuGivesTheKeyboardBackAndMiddleClickCloses()
    {
        var program = HeadlessCompositor.Program;
        Assert.SkipWhen(program is null, "No reika-comp: set REIKA_COMP, or build the reika-comp checkout beside this one.");
        // At 640x480 the panel's middle is at y 458 and the first task
        // button starts at x 44. The script waits for the gallery, which
        // the test starts once the panel is there.
        using var comp = await HeadlessCompositor.StartAsync(program!,
            settings: $"""
                version = 1

                [privileged]
                "{Resolved(Shell)}" = ["windows"]
                "{Resolved(HeadlessCompositor.Gallery)}" = ["windows"]
                """,
            script: """
            wait-windows 1 60000
            wait 3000
            right-click 100 458
            wait 1500
            key esc
            wait 2000
            middle-click 100 458
            wait 60000
            """);
        using var shell = new Lines(comp.Start(Shell, ["--no-tray", "--language", "en-US"]));
        await shell.WaitFor(l => l == "panel HEADLESS-1: primary");
        await shell.WaitFor(l => l.StartsWith("panel HEADLESS-1: layout: Launcher ", StringComparison.Ordinal));
        using var gallery = new Lines(comp.Start(HeadlessCompositor.Gallery, ["--windows", "--language", "en-US"]));
        await shell.WaitFor(l => l.StartsWith("panel HEADLESS-1: tasks: Reika Gallery* 44,", StringComparison.Ordinal));
        await shell.WaitFor(l => l == "panel HEADLESS-1: menu opened");
        await shell.WaitFor(l => l == "panel HEADLESS-1: menu closed");
        // The gallery lists its own window: active, not while the menu holds
        // the keyboard, then active again.
        await gallery.WaitFor(l => Own(l) is { } w && !w.Contains("Activated", StringComparison.Ordinal));
        var away = gallery.All.ToList().FindLastIndex(l => Own(l) is { } w && !w.Contains("Activated", StringComparison.Ordinal));
        await gallery.WaitFor(l => gallery.All.Skip(away + 1).Any(m => Own(m)?.Contains("Activated", StringComparison.Ordinal) == true));
        // The middle click closes it.
        Assert.True(await gallery.Exited(Patience), "The gallery is still open.");
        await shell.WaitFor(l => l == "panel HEADLESS-1: tasks: ");
    }

    /// <summary>
    /// A group's popup shows a live picture of each window: also of a
    /// minimized one, and without a new picture when only a window's state
    /// changes. A card raises its window.
    /// </summary>
    [Fact]
    public async Task AGroupsPopupShowsItsWindows()
    {
        var program = HeadlessCompositor.Program;
        Assert.SkipWhen(program is null, "No reika-comp: set REIKA_COMP, or build the reika-comp checkout beside this one.");
        var folder = Directory.CreateTempSubdirectory("reika-group-").FullName;
        try
        {
            Directory.CreateDirectory(Path.Combine(folder, "reika", "shell"));
            File.WriteAllText(Path.Combine(folder, "reika", "shell", "shell.toml"), "[panel]\ngrouping = \"always\"\n");
            string Shot(string name) => Path.Combine(folder, name + ".png");
            // The popup is at x 44 to 694, above the panel, with four cards of
            // 150 x 118 in a row. The last of the six windows is a red one:
            // the second card of the second row, and once chosen, the topmost
            // window (number 5).
            using var comp = await HeadlessCompositor.StartAsync(program!, outputs: ["1280x800"],
                settings: $"""
                    version = 1

                    [privileged]
                    "{Resolved(Shell)}" = ["windows"]
                    "{Resolved(HeadlessCompositor.Gallery)}" = ["windows"]
                    """,
                script: $"""
                    wait-windows 6 60000
                    wait 4000
                    click 100 778
                    wait 1500
                    screenshot {Shot("open")}
                    wait 300
                    attention 1
                    wait 1000
                    screenshot {Shot("attention")}
                    wait 300
                    click 290 690
                    wait 1500
                    button 5 minimize
                    wait 1000
                    click 100 778
                    wait 1500
                    screenshot {Shot("minimized")}
                    wait 300
                    wait 4000
                    screenshot {Shot("two")}
                    wait 60000
                    """);
            using var shell = new Lines(comp.Start(Shell, ["--no-tray", "--no-notifications", "--no-theme-export", "--language", "en-US"],
                new Dictionary<string, string> { ["XDG_CONFIG_HOME"] = folder }));
            await shell.WaitFor(l => l.StartsWith("panel HEADLESS-1: layout: Launcher ", StringComparison.Ordinal));
            // Each has a red window of 360 x 180, and the gallery's own.
            using var first = new Lines(comp.Start(HeadlessCompositor.Gallery, ["--previews"]));
            using var second = new Lines(comp.Start(HeadlessCompositor.Gallery, ["--previews"]));
            var third = comp.Start(HeadlessCompositor.Gallery, ["--previews"]);
            using var thirds = new Lines(third);
            for (var i = 0; !File.Exists(Shot("minimized")) && i < 600; i++)
                await Task.Delay(100, TestContext.Current.CancellationToken);
            await Task.Delay(500, TestContext.Current.CancellationToken);
            third.Kill();
            for (var i = 0; !File.Exists(Shot("two")) && i < 600; i++)
                await Task.Delay(100, TestContext.Current.CancellationToken);
            await Task.Delay(500, TestContext.Current.CancellationToken);

            var log = shell.All;
            var output = string.Join('\n', log);
            int Count(string what) => log.Count(l => l.StartsWith("panel HEADLESS-1: " + what, StringComparison.Ordinal));
            Assert.True(Count("group opened") == 2, output);
            Assert.True(Count("activate ") == 1, output);
            // The three red ones' pictures each time it opened, and no others.
            Assert.True(log.Count(l => l.StartsWith("panel HEADLESS-1: preview ", StringComparison.Ordinal) && l.EndsWith(": 360x180", StringComparison.Ordinal)) == 6, output);

            // The red in the popup, from its top: 136 x 68 in each red window's card.
            (int Red, bool Topmost) In(string name, int top)
            {
                using var picture = SKBitmap.Decode(Shot(name));
                var red = 0;
                for (var y = top; y < 750; y++)
                {
                    for (var x = 44; x < 694; x++)
                        red += picture.GetPixel(x, y) == new SKColor(255, 0, 0) ? 1 : 0;
                }
                return (red, picture.GetPixel(870, 530) == new SKColor(255, 0, 0));
            }
            Assert.Equal((3 * 136 * 68, true), In("open", 452));
            Assert.Equal((3 * 136 * 68, true), In("attention", 452));
            Assert.Equal((3 * 136 * 68, false), In("minimized", 452));
            Assert.Equal((2 * 136 * 68, false), In("two", 580));
        }
        finally
        {
            if (Environment.GetEnvironmentVariable("REIKA_SHOTS") is { Length: > 0 } keep)
            {
                foreach (var shot in Directory.GetFiles(folder, "*.png"))
                    File.Copy(shot, Path.Combine(keep, "group-" + Path.GetFileName(shot)), overwrite: true);
            }
            Directory.Delete(folder, recursive: true);
        }
    }

    /// <summary>The program a path leads to, as the compositor sees it.</summary>
    internal static string Resolved(string path)
    {
        var file = new FileInfo(path);
        return file.ResolveLinkTarget(returnFinalTarget: true)?.FullName ?? file.FullName;
    }

    /// <summary>The gallery's own window in a <c>windows:</c> line.</summary>
    static string? Own(string line)
        => line.StartsWith("windows: ", StringComparison.Ordinal) && line.Contains("org.reika.Gallery", StringComparison.Ordinal)
            ? line
            : null;

    /// <summary>A program's output lines as they come.</summary>
    internal sealed class Lines : IDisposable
    {
        readonly Process _process;
        readonly List<string> _lines = [];
        readonly StringBuilder _errors = new();
        readonly SemaphoreSlim _more = new(0);

        public Lines(Process process)
        {
            _process = process;
            process.OutputDataReceived += (_, e) =>
            {
                if (e.Data is null)
                    return;
                lock (_lines)
                    _lines.Add(e.Data);
                _more.Release();
            };
            process.ErrorDataReceived += (_, e) =>
            {
                lock (_errors)
                    _errors.AppendLine(e.Data);
            };
            process.BeginOutputReadLine();
            process.BeginErrorReadLine();
        }

        public IReadOnlyList<string> All
        {
            get
            {
                lock (_lines)
                    return [.. _lines];
            }
        }

        public async Task WaitFor(Func<string, bool> match)
        {
            var deadline = Stopwatch.StartNew();
            while (!All.Any(match))
            {
                var left = Patience - deadline.Elapsed;
                if (left <= TimeSpan.Zero || _process.HasExited)
                {
                    string errors;
                    lock (_errors)
                        errors = _errors.ToString();
                    Assert.Fail($"Not seen in time. Output:\n{string.Join('\n', All)}\nErrors:\n{errors}");
                }
                await _more.WaitAsync(TimeSpan.FromMilliseconds(Math.Min(500, left.TotalMilliseconds)), TestContext.Current.CancellationToken);
            }
        }

        public async Task<bool> Exited(TimeSpan patience)
        {
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
            timeout.CancelAfter(patience);
            try
            {
                await _process.WaitForExitAsync(timeout.Token);
                return true;
            }
            catch (OperationCanceledException)
            {
                return false;
            }
        }

        public void Dispose()
        {
            if (!_process.HasExited)
                _process.Kill();
            _process.WaitForExit();
            _process.Dispose();
            _more.Dispose();
        }
    }
}
