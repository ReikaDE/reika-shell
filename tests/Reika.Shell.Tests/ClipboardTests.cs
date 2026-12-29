// SPDX-FileCopyrightText: 2026 ReikaDE contributors
// SPDX-License-Identifier: GPL-3.0-or-later

using System.Diagnostics;
using System.Reflection;
using System.Text;
using Reika.Shell.Clipboard;
using Reika.UI.Tests;
using SkiaSharp;
using Lines = Reika.Shell.Tests.PanelTests.Lines;

namespace Reika.Shell.Tests;

/// <summary>
/// The clipboard's popup in the headless compositor, with what the test
/// copies. Skipped without a <c>reika-comp</c> build (see
/// <see cref="HeadlessCompositor"/>). Set <c>REIKA_SHOTS</c> to a folder to
/// keep a screenshot, and <c>REIKA_SHOTS_LANGUAGE</c> and
/// <c>REIKA_SHOTS_THEME</c> to see it in another.
/// </summary>
public sealed class ClipboardTests
{
    // V, which the script knows by its number only.
    const string Open = """
        key meta down
        key 47
        key meta up
        wait 1200
        """;

    static string Shell => Path.GetFullPath(typeof(ClipboardTests).Assembly.GetCustomAttributes<AssemblyMetadataAttribute>()
        .Single(a => a.Key == "Shell").Value!);

    static string? Variable(string name) => Environment.GetEnvironmentVariable(name) is { Length: > 0 } value ? value : null;

    /// <summary>
    /// The shell with three things copied, "one", "two", and "three", then a
    /// script, whose <c>SHOT</c> stands for the pictures' folder.
    /// </summary>
    static async Task Run(string script, Func<Lines, CopyingProgram, string, Task> check, Func<CopyingProgram, Lines, Task>? copy = null,
        string language = "en-US", string? settings = null, bool audit = false)
    {
        var program = HeadlessCompositor.Program;
        Assert.SkipWhen(program is null, "No reika-comp: set REIKA_COMP, or build the reika-comp checkout beside this one.");
        var folder = Directory.CreateTempSubdirectory("reika-clipboard-").FullName;
        try
        {
            using var comp = await HeadlessCompositor.StartAsync(program!, outputs: ["1280x800"],
                settings: $"""
                    version = 1

                    [privileged]
                    "{PanelTests.Resolved(Shell)}" = ["windows", "clipboard"]
                    "{CopyingProgram.Self}" = ["clipboard"]
                    "{PanelTests.Resolved(HeadlessCompositor.Gallery)}" = ["lock"]

                    [session]
                    locker = "exec '{HeadlessCompositor.Gallery}' --lock"
                    """,
                script: $"""
                    wait-windows 1 60000
                    wait 1000
                    {script.Replace("SHOT", folder, StringComparison.Ordinal)}
                    screenshot {folder}/end.png
                    wait 60000
                    """);
            var own = Path.Combine(folder, "config");
            var file = Path.Combine(own, "reika", "shell", "shell.toml");
            Directory.CreateDirectory(Path.GetDirectoryName(file)!);
            File.WriteAllText(file, settings ?? "version = 1\n");
            string[] theme = Variable("REIKA_SHOTS_THEME") is { } name ? ["--theme", name] : [];
            var environment = new Dictionary<string, string> { ["XDG_CONFIG_HOME"] = own };
            if (audit)
                environment["REIKA_TEXT_AUDIT"] = "1";
            using var shell = new Lines(comp.Start(Shell, ["--no-tray", "--no-audio", "--no-notifications", "--no-theme-export", "--language", language, .. theme], environment));
            await shell.WaitFor(l => l.StartsWith("panel HEADLESS-1: layout: Launcher ", StringComparison.Ordinal));
            await shell.WaitFor(l => l.StartsWith("clipboard: history ", StringComparison.Ordinal));
            using var user = new CopyingProgram(comp);
            if (copy is null)
            {
                foreach (var text in new[] { "one", "two", "three" })
                {
                    await user.CopyAsync(text);
                    // Each is read before the next one.
                    await Task.Delay(300, TestContext.Current.CancellationToken);
                }
            }
            else
                await copy(user, shell);
            // A window: the script goes on.
            using var gallery = new Lines(comp.Start(HeadlessCompositor.Gallery, ["--previews"]));
            for (var i = 0; !File.Exists(Path.Combine(folder, "end.png")) && i < 600; i++)
                await Task.Delay(100, TestContext.Current.CancellationToken);
            await check(shell, user, folder);
            if (Variable("REIKA_SHOTS") is { } keep)
            {
                foreach (var shot in Directory.GetFiles(folder, "*.png").Where(f => !f.EndsWith("end.png", StringComparison.Ordinal)))
                    File.Copy(shot, Path.Combine(keep, Path.GetFileName(shot)), overwrite: true);
            }
            // Nothing of what was copied is in the log.
            if (!audit)
                Assert.DoesNotContain(shell.All, l => l.StartsWith("clipboard", StringComparison.Ordinal)
                    && (l.Contains("three", StringComparison.Ordinal) || l.Contains("secret", StringComparison.Ordinal)));
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    static string[] Log(Lines shell) => [.. shell.All.Where(l => l.StartsWith("clipboard: ", StringComparison.Ordinal) && !l.StartsWith("clipboard: layout", StringComparison.Ordinal))
        .Select(l => l["clipboard: ".Length..].Replace(" (HEADLESS-1)", "", StringComparison.Ordinal))];

    /// <summary>The arrows go to the second, and Enter puts it on the clipboard.</summary>
    [Fact]
    public Task TheKeyOpensItAndEnterChooses() => Run($"""
        {Open}
        key down
        key enter
        wait 800
        """, async (shell, user, _) =>
    {
        Assert.Equal(["history on", "opened, 3, scale 1", "chose Text", "closed"], Log(shell));
        Assert.Equal("two", await user.PasteAsync());
    });

    /// <summary>Typing searches, and Enter takes what was found.</summary>
    [Fact]
    public Task ASearchFindsIt() => Run($"""
        {Open}
        key 24
        key 49
        wait 300
        key enter
        wait 800
        """, async (_, user, _) => Assert.Equal("one", await user.PasteAsync()));

    /// <summary>Delete forgets the first, also on the clipboard's history when it opens again; then Clear forgets all.</summary>
    [Fact]
    public Task EntriesCanBeDeleted() => Run($"""
        {Open}
        key 111
        wait 500
        key esc
        wait 500
        {Open}
        key esc
        wait 500
        """, (shell, _, _) =>
    {
        Assert.Equal(["history on", "opened, 3, scale 1", "deleted Text", "closed", "opened, 2, scale 1", "closed"], Log(shell));
        return Task.CompletedTask;
    });

    /// <summary>
    /// The pointer: a row's button deletes it, Clear forgets all, the switch
    /// goes off and is saved, and a click beside the frame closes it.
    /// </summary>
    [Fact]
    public async Task ThePointerDeletesClearsAndSwitchesOff()
    {
        // Where the parts are, from a first run.
        var places = new Dictionary<string, (int X, int Y, int Width, int Height)>();
        await Run(Open, (shell, _, _) =>
        {
            var layout = shell.All.Single(l => l.StartsWith("clipboard: layout: ", StringComparison.Ordinal));
            foreach (var part in layout["clipboard: layout: ".Length..].Replace(" (HEADLESS-1)", "", StringComparison.Ordinal).Split("; "))
            {
                var n = part.Split([' ', ',', 'x']);
                places[n[0]] = (int.Parse(n[1], null), int.Parse(n[2], null), int.Parse(n[3], null), int.Parse(n[4], null));
            }
            return Task.CompletedTask;
        });
        string Middle(string name) => $"{places[name].X + places[name].Width / 2} {places[name].Y + places[name].Height / 2}";
        var (x, y, width, height) = places["row1"];
        await Run($"""
            {Open}
            click {x + width - 20} {y + height / 2}
            wait 500
            click {Middle("clear")}
            wait 500
            click {Middle("keep")}
            wait 800
            click 1000 200
            wait 800
            {Open}
            screenshot SHOT/off.png
            wait 1500
            """, async (shell, user, folder) =>
        {
            Assert.Equal(["history on", "opened, 3, scale 1", "deleted Text", "cleared", "closed", "opened, 0, scale 1"], Log(shell));
            Assert.Contains("settings: clipboard history off", shell.All);
            Assert.Contains("history = false", File.ReadAllText(Path.Combine(folder, "config", "reika", "shell", "shell.toml")), StringComparison.Ordinal);
            // What the program itself still has stays.
            Assert.Equal("three", await user.PasteAsync());
        });
    }

    [Fact]
    public Task SwitchedOffInTheSettingsNothingIsKept() => Run(Open, (shell, _, _) =>
    {
        Assert.Equal(["history off", "opened, 0, scale 1"], Log(shell));
        return Task.CompletedTask;
    }, settings: "version = 1\n\n[clipboard]\nhistory = false\n");

    /// <summary>The launcher closes it, and it closes the launcher; the key closes it again.</summary>
    [Fact]
    public Task OneOfThemIsOpen() => Run($"""
        {Open}
        key meta
        wait 1200
        {Open}
        {Open}
        """, (shell, _, _) =>
    {
        Assert.Equal(["clipboard: opened", "clipboard: closed", "launcher: opened", "launcher: closed", "clipboard: opened", "clipboard: closed"],
            shell.All.Where(l => (l.StartsWith("clipboard: ", StringComparison.Ordinal) || l.StartsWith("launcher: ", StringComparison.Ordinal))
                && (l.Contains(": opened", StringComparison.Ordinal) || l.Contains(": closed", StringComparison.Ordinal))).Select(l => string.Join(' ', l.Split([' ', ','])[..2])));
        return Task.CompletedTask;
    });

    /// <summary>The lock closes it, and the key does not open it over the lock.</summary>
    [Fact]
    public Task TheLockClosesIt() => Run($"""
        {Open}
        key ctrl down
        key alt down
        key 38
        key alt up
        key ctrl up
        wait 4000
        {Open}
        screenshot SHOT/locked.png
        wait 1500
        """, (shell, _, folder) =>
    {
        Assert.Equal(["history on", "opened, 3, scale 1", "closed"], Log(shell));
        // It is locked: the panel is not to be seen.
        using var locked = SKBitmap.Decode(Path.Combine(folder, "locked.png"));
        Assert.Equal(locked.GetPixel(640, 778), locked.GetPixel(640, 20));
        return Task.CompletedTask;
    });

    /// <summary>
    /// Every kind at once, in the pseudo-locale: each text is from the
    /// catalog or marked as data, and none is cut off. For screenshots,
    /// <c>REIKA_SHOTS_LANGUAGE</c> sets another language.
    /// </summary>
    [Fact]
    public Task EveryKindIsShown()
    {
        var language = Variable("REIKA_SHOTS_LANGUAGE") ?? "qps-ploc";
        return Run($"""
            {Open}
            wait 1000
            screenshot SHOT/kinds.png
            wait 1500
            """, (shell, _, folder) =>
        {
            Assert.Contains("clipboard: opened, 6, scale 1 (HEADLESS-1)", shell.All);
            // The picture is drawn.
            using var shot = SKBitmap.Decode(Path.Combine(folder, "kinds.png"));
            Assert.Contains(shot.Pixels, p => p == new SKColor(255, 0, 255));
            var texts = shell.All.Where(l => l.StartsWith("text: ", StringComparison.Ordinal)).ToList();
            Assert.Contains(texts, l => l.EndsWith(": report.pdf", StringComparison.Ordinal));
            Assert.DoesNotContain(texts, l => l.StartsWith("text: cut ", StringComparison.Ordinal) && !l.Contains("Lorem", StringComparison.Ordinal));
            if (language == "qps-ploc")
                Assert.DoesNotContain(texts, l => l.StartsWith("text: plain ", StringComparison.Ordinal));
            return Task.CompletedTask;
        }, async (user, _) =>
        {
            async Task Copy(params (string, byte[])[] data)
            {
                await user.CopyAsync(data);
                await Task.Delay(400, TestContext.Current.CancellationToken);
            }
            static (string, byte[]) Text(string text) => ("text/plain;charset=utf-8", Encoding.UTF8.GetBytes(text));
            static (string, byte[]) Files(params string[] files) => ("text/uri-list", Encoding.UTF8.GetBytes(string.Concat(files.Select(f => new Uri(f).AbsoluteUri + "\r\n"))));
            await Copy(Text(string.Join(' ', Enumerable.Repeat("Lorem ipsum dolor sit amet, consectetur adipiscing elit.", 40))));
            await Copy(Files("/home/user/Documents/report.pdf"));
            await Copy(Files("/home/user/Pictures/seaside.jpg", "/home/user/Pictures/mountains.jpg", "/home/user/Pictures/city.jpg"));
            await Copy(Text("https://example.com/"));
            await Copy(("image/png", Picture(1920, 1080)));
            await Copy(Text("    let total = items\n        .iter()\n        .sum();"));
            await Copy(Text("secret"), ("x-kde-passwordManagerHint", Encoding.UTF8.GetBytes("secret")));
        }, language, audit: true);
    }

    static byte[] Picture(int width, int height)
    {
        using var bitmap = new SKBitmap(width, height);
        bitmap.Erase(new SKColor(255, 0, 255));
        using (var canvas = new SKCanvas(bitmap))
            canvas.DrawCircle(width * 0.7f, height * 0.5f, height * 0.3f, new SKPaint { Color = new SKColor(0, 255, 255) });
        using var data = bitmap.Encode(SKEncodedImageFormat.Png, 100);
        return data.ToArray();
    }

    [Theory]
    [InlineData("  one\n\ttwo\r\n", "one two")]
    [InlineData("", "")]
    [InlineData("レイカ\u0000麗", "レイカ 麗")]
    public void ATextsBeginningIsOneLine(string text, string preview) => Assert.Equal(preview, ClipboardModel.Preview(text));

    [Fact]
    public void ALongTextIsShownQuickly()
    {
        var text = string.Concat(Enumerable.Repeat("😀 ", 250_000));
        var watch = Stopwatch.StartNew();
        var preview = ClipboardModel.Preview(text);
        Assert.True(watch.ElapsedMilliseconds < 200, $"{watch.ElapsedMilliseconds} ms");
        Assert.EndsWith("😀…", preview, StringComparison.Ordinal);
    }

    [Fact]
    public void FilesHaveTheirNamesAndFolder()
    {
        var (names, folder) = ClipboardModel.Files("/home/a/写真/x.jpg\n/home/a/folder/\n/");
        Assert.Equal(["x.jpg", "folder", "/"], names);
        Assert.Equal("/home/a/写真", folder);
        Assert.Equal("/", ClipboardModel.Files("/").Folder);
    }

    [Fact]
    public void WhatIsNoPictureIsNotDrawn() => Assert.Null(ClipboardPictures.Read(Encoding.UTF8.GetBytes("not a picture")));

    /// <summary>Its size is known, but it is not decoded: that would take gigabytes.</summary>
    [Fact]
    public void AHugePictureIsNotDecoded()
    {
        // The start of a PNG of 40,000 by 40,000: its signature, and its header.
        byte[] header = [(byte)'I', (byte)'H', (byte)'D', (byte)'R', 0, 0, 0x9c, 0x40, 0, 0, 0x9c, 0x40, 8, 2, 0, 0, 0];
        byte[] png = [0x89, (byte)'P', (byte)'N', (byte)'G', 13, 10, 26, 10, 0, 0, 0, 13, .. header, .. Crc(header),
            0, 0, 0, 0, (byte)'I', (byte)'D', (byte)'A', (byte)'T', .. Crc("IDAT"u8.ToArray())];
        Assert.Equal(new ClipboardPictures.Small(null, 40_000, 40_000), ClipboardPictures.Read(png));

        static byte[] Crc(byte[] data)
        {
            var crc = uint.MaxValue;
            foreach (var b in data)
            {
                crc ^= b;
                for (var i = 0; i < 8; i++)
                    crc = (crc & 1) != 0 ? (crc >> 1) ^ 0xEDB88320 : crc >> 1;
            }
            crc = ~crc;
            return [(byte)(crc >> 24), (byte)(crc >> 16), (byte)(crc >> 8), (byte)crc];
        }
    }
}
