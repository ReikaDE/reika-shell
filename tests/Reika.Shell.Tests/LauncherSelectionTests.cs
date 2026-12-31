// SPDX-FileCopyrightText: 2026 ReikaDE contributors
// SPDX-License-Identifier: GPL-3.0-or-later

using System.Reflection;
using Reika.UI.Tests;
using SkiaSharp;
using Lines = Reika.Shell.Tests.PanelTests.Lines;

namespace Reika.Shell.Tests;

/// <summary>
/// The launcher in the headless compositor, with programs of its own.
/// Skipped without a <c>reika-comp</c> build (see
/// <see cref="HeadlessCompositor"/>).
/// </summary>
public sealed class LauncherSelectionTests
{
    static string Shell => Path.GetFullPath(typeof(LauncherSelectionTests).Assembly.GetCustomAttributes<AssemblyMetadataAttribute>()
        .Single(a => a.Key == "Shell").Value!);

    /// <summary>
    /// One program is selected, for the pointer and the keys: the first,
    /// also with the pointer resting on another, then the one the pointer
    /// moves to, and then the one an arrow goes to from there.
    /// </summary>
    [Fact]
    public async Task ThePointerAndTheArrowsShareOneSelection()
    {
        var program = HeadlessCompositor.Program;
        Assert.SkipWhen(program is null, "No reika-comp: set REIKA_COMP, or build the reika-comp checkout beside this one.");
        var folder = Directory.CreateTempSubdirectory("reika-launcher-").FullName;
        try
        {
            var programs = Directory.CreateDirectory(Path.Combine(folder, "data", "applications")).FullName;
            foreach (var letter in "ABCDEFGH")
                File.WriteAllText(Path.Combine(programs, $"test-{letter}.desktop"), $"[Desktop Entry]\nType=Application\nName=Test {letter}\nExec=true\n");
            string Shot(string name) => Path.Combine(folder, name + ".png");
            // Two rows of four, 106 x 88, from 205, 419. The pointer is on B.
            using var comp = await HeadlessCompositor.StartAsync(program!, outputs: ["1280x800"],
                settings: $"""
                    version = 1

                    [privileged]
                    "{PanelTests.Resolved(Shell)}" = ["windows"]
                    """,
                script: $"""
                    wait-windows 2 60000
                    wait 3000
                    move 370 470
                    key meta
                    wait 1500
                    screenshot {Shot("first")}
                    wait 500
                    move 372 472
                    wait 300
                    screenshot {Shot("pointed")}
                    wait 500
                    key down
                    wait 300
                    screenshot {Shot("arrow")}
                    wait 500
                    move 374 474
                    wait 300
                    key enter
                    wait 1000
                    screenshot {Shot("end")}
                    wait 60000
                    """);
            using var shell = new Lines(comp.Start(Shell, ["--no-tray", "--no-audio", "--no-notifications", "--no-theme-export", "--language", "en-US"],
                new Dictionary<string, string> { ["XDG_DATA_DIRS"] = Path.Combine(folder, "data"), ["XDG_DATA_HOME"] = Path.Combine(folder, "none") }));
            await shell.WaitFor(l => l.StartsWith("panel HEADLESS-1: layout: Launcher ", StringComparison.Ordinal));
            using var gallery = new Lines(comp.Start(HeadlessCompositor.Gallery, ["--previews"]));
            for (var i = 0; !File.Exists(Shot("end")) && i < 600; i++)
                await Task.Delay(100, TestContext.Current.CancellationToken);
            await Task.Delay(500, TestContext.Current.CancellationToken);

            Assert.Equal("A", Selected(Shot("first")));
            Assert.Equal("B", Selected(Shot("pointed")));
            Assert.Equal("F", Selected(Shot("arrow")));
            Assert.Contains(shell.All, l => l.StartsWith("launcher: start test-B.desktop", StringComparison.Ordinal));
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    /// <summary>The programs whose background is not the launcher's own.</summary>
    static string Selected(string shot)
    {
        using var picture = SKBitmap.Decode(shot);
        var plain = picture.GetPixel(400, 700);
        return string.Concat("ABCDEFGH".Where((_, i) => picture.GetPixel(215 + i % 4 * 106, 430 + i / 4 * 88) != plain));
    }
}
