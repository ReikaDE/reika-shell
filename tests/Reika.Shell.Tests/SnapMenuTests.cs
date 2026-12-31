// SPDX-FileCopyrightText: 2026 ReikaDE contributors
// SPDX-License-Identifier: GPL-3.0-or-later

using System.Reflection;
using Reika.Services.Tests;
using Reika.UI.Tests;
using SkiaSharp;
using Lines = Reika.Shell.Tests.PanelTests.Lines;

namespace Reika.Shell.Tests;

/// <summary>
/// The menu of snap layouts in the headless compositor, at the toolkit's
/// gallery's red window. Skipped without a <c>reika-comp</c> build (see
/// <see cref="HeadlessCompositor"/>). When it opens and closes, and where
/// windows go, is tested there.
/// </summary>
public sealed class SnapMenuTests
{
    // Z, which the script knows by its number only.
    const string Open = """
        key meta down
        key 44
        key meta up
        wait 1200
        """;

    static string Shell => Path.GetFullPath(typeof(SnapMenuTests).Assembly.GetCustomAttributes<AssemblyMetadataAttribute>()
        .Single(a => a.Key == "Shell").Value!);

    /// <summary>
    /// Runs a script with the red window (360 x 180, in the middle, its
    /// maximize button around 769, 288) in front, and returns what the menu
    /// logged. <c>SHOT</c> stands for the pictures' folder.
    /// </summary>
    static async Task<string[]> Run(string output, string script, Action<Func<string, SKBitmap>>? pictures = null)
    {
        var program = HeadlessCompositor.Program;
        Assert.SkipWhen(program is null, "No reika-comp: set REIKA_COMP, or build the reika-comp checkout beside this one.");
        var folder = Directory.CreateTempSubdirectory("reika-snap-menu-").FullName;
        try
        {
            using var comp = await HeadlessCompositor.StartAsync(program!, outputs: [output],
                settings: $"""
                    version = 1

                    [privileged]
                    "{PanelTests.Resolved(Shell)}" = ["windows"]
                    """,
                script: $"""
                    wait-windows 2 60000
                    wait 3000
                    {script.Replace("SHOT", folder, StringComparison.Ordinal)}
                    screenshot {folder}/end.png
                    wait 60000
                    """);
            using var shell = new Lines(comp.Start(Shell, ["--no-tray", "--no-notifications", "--no-theme-export", "--language", "en-US"]));
            await shell.WaitFor(l => l.StartsWith("panel HEADLESS-1: layout: Launcher ", StringComparison.Ordinal));
            using var gallery = new Lines(comp.Start(HeadlessCompositor.Gallery, ["--previews"]));
            for (var i = 0; !File.Exists(Path.Combine(folder, "end.png")) && i < 600; i++)
                await Task.Delay(100, TestContext.Current.CancellationToken);
            await Task.Delay(500, TestContext.Current.CancellationToken);
            pictures?.Invoke(name => SKBitmap.Decode(Path.Combine(folder, name + ".png")));
            return [.. shell.All.Where(l => l.StartsWith("snap menu: ", StringComparison.Ordinal))
                .Select(l => l["snap menu: ".Length..].Replace(" (HEADLESS-1)", "", StringComparison.Ordinal))];
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    static bool IsRed(SKColor color) => color == new SKColor(255, 0, 0);

    /// <summary>
    /// The pointer rests on the button, goes over the space below it to a
    /// zone, stays there until its tooltip shows, and clicks.
    /// </summary>
    [Fact]
    public async Task ThePointerOpensItAndChoosesAZone()
    {
        var log = await Run("1280x800", """
            move 700 500
            move 769 288
            wait 1000
            move 769 301
            wait 200
            move 740 345
            wait 1500
            click 760 345
            wait 1000
            """, shot =>
        {
            // The right third, from the top; not the middle one.
            using var end = shot("end");
            Assert.True(IsRed(end.GetPixel(1000, 100)));
            Assert.True(IsRed(end.GetPixel(1000, 700)));
            Assert.False(IsRed(end.GetPixel(700, 370)));
        });
        Assert.Equal(["opened at 554,303, scale 1", "chose 16800 0 25200 25200", "closed"], log);
    }

    /// <summary>
    /// A window at the bottom right corner: the menu is above its button,
    /// and within the screen. The arrows go from layout to layout.
    /// </summary>
    [Fact]
    public async Task TheKeyboardChoosesAZoneAtTheScreensCorner()
    {
        var log = await Run("1920x1200*1.5", $"""
            move 600 288
            down
            move 600 400
            move 1200 730
            up
            wait 500
            {Open}
            screenshot SHOT/first.png
            wait 500
            key right
            key right
            key down
            wait 300
            screenshot SHOT/moved.png
            wait 500
            key enter
            wait 1000
            """, shot =>
        {
            // The first zone's middle, and the first quarter's.
            var (first, quarter) = ((1070, 624), (1146, 674));
            using var before = shot("first");
            using var moved = shot("moved");
            SKColor At(SKBitmap picture, (int X, int Y) p) => picture.GetPixel(p.X * 3 / 2, p.Y * 3 / 2);
            Assert.NotEqual(At(before, first), At(before, quarter));
            Assert.Equal(At(before, first), At(moved, quarter));
            Assert.Equal(At(before, quarter), At(moved, first));
            using var end = shot("end");
            Assert.True(IsRed(At(end, (300, 200))));
            Assert.False(IsRed(At(end, (300, 600))));
        });
        Assert.Equal(["opened at 1048,579, scale 1.5", "chose 0 0 12600 12600", "closed"], log);
    }

    /// <summary>
    /// Opened by the key, it shows one zone as chosen: the first, also with
    /// the pointer resting on another, then the one the pointer moves to,
    /// and then the one an arrow goes to from there.
    /// </summary>
    [Fact]
    public async Task ThePointerAndTheArrowsShareOneChoice()
    {
        var log = await Run("1280x800", $"""
            move 760 420
            {Open}
            screenshot SHOT/first.png
            wait 500
            move 758 418
            wait 300
            screenshot SHOT/pointed.png
            wait 500
            key left
            wait 300
            screenshot SHOT/arrow.png
            wait 500
            key enter
            wait 1000
            """, shot =>
        {
            // The first half, the right upper quarter, and the whole
            // screen, away from the pointer.
            (int X, int Y)[] zones = [(580, 358), (684, 397), (716, 393)];
            bool[] Lit(string name)
            {
                using var picture = shot(name);
                var colors = zones.Select(z => picture.GetPixel(z.X, z.Y)).ToArray();
                Assert.Equal(2, colors.Distinct().Count());
                return [.. colors.Select(c => colors.Count(o => o == c) == 1)];
            }
            Assert.Equal([true, false, false], Lit("first"));
            Assert.Equal([false, false, true], Lit("pointed"));
            Assert.Equal([false, true, false], Lit("arrow"));
        });
        Assert.Equal(["opened at 554,303, scale 1", "chose 12600 0 25200 12600", "closed"], log);
    }

    /// <summary>
    /// Escape closes it, and so do the launcher and the overview, which
    /// have the keyboard then; neither has the menu over it.
    /// </summary>
    [Fact]
    public async Task EscapeTheLauncherAndTheOverviewCloseIt()
    {
        var log = await Run("1280x800", $"""
            {Open}
            key esc
            wait 500
            {Open}
            key meta
            wait 1200
            {Open}
            key esc
            wait 800
            {Open}
            key meta down
            key 17
            key meta up
            wait 1200
            key esc
            wait 800
            {Open}
            key 107
            key enter
            wait 1000
            """, shot =>
        {
            using var end = shot("end");
            Assert.True(IsRed(end.GetPixel(20, 700)));
            Assert.True(IsRed(end.GetPixel(1260, 100)));
        });
        const string opened = "opened at 554,303, scale 1";
        Assert.Equal([opened, "canceled", "closed", opened, "closed", opened, "closed", opened, "chose 0 0 25200 25200", "closed"], log);
    }
}
