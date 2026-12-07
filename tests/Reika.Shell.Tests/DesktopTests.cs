// SPDX-FileCopyrightText: 2026 ReikaDE contributors
// SPDX-License-Identifier: GPL-3.0-or-later

using System.Globalization;
using Reika.Config;
using Reika.Shell.Desktop;
using Reika.Shell.Settings;

namespace Reika.Shell.Tests;

public sealed class DesktopTests : IDisposable
{
    readonly string _folder = Directory.CreateTempSubdirectory("reika-shell-test-").FullName;

    public void Dispose() => Directory.Delete(_folder, recursive: true);

    [Theory]
    [InlineData("XDG_DESKTOP_DIR=\"$HOME/Desktop\"", "/home/u/Desktop")]
    [InlineData("# a comment\nXDG_DOWNLOAD_DIR=\"$HOME/dl\"\n  XDG_DESKTOP_DIR=\"$HOME/デスクトップ\"  \n", "/home/u/デスクトップ")]
    [InlineData("XDG_DESKTOP_DIR=\"/srv/desk\"", "/srv/desk")]
    [InlineData("XDG_DESKTOP_DIR=\"$HOME/my \\\"desk\\\"\"", "/home/u/my \"desk\"")]
    // The home folder itself means there is no desktop folder.
    [InlineData("XDG_DESKTOP_DIR=\"$HOME/\"", null)]
    [InlineData("XDG_DESKTOP_DIR=\"relative\"", null)]
    [InlineData("XDG_MUSIC_DIR=\"$HOME/Music\"", null)]
    public void TheDesktopFolderFromUserDirs(string text, string? folder) => Assert.Equal(folder, DesktopFolder.FromUserDirs(text, "/home/u"));

    [Fact]
    public void TheDesktopFolderIsDesktopInHomeWithoutUserDirs() =>
        Assert.Equal("/home/u/Desktop", DesktopFolder.Path("/home/u", Path.Combine(_folder, "none")));

    static readonly Mime Types = Mime.From("""
        # comment
        50:application/pdf:*.pdf
        50:application/x-compressed-tar:*.tar.gz
        50:application/gzip:*.gz
        50:image/png:*.png
        50:text/x-makefile:Makefile
        50:text/x-c:*.[ch]
        """, """
        application/x-compressed-tar:package-x-generic
        application/gzip:package-x-generic
        """);

    [Theory]
    [InlineData("report.pdf", "application/pdf")]
    [InlineData("REPORT.PDF", "application/pdf")]
    [InlineData("src.tar.gz", "application/x-compressed-tar")]
    [InlineData("log.gz", "application/gzip")]
    [InlineData("Makefile", "text/x-makefile")]
    [InlineData("notes", null)]
    [InlineData("main.c", null)]
    public void FileTypesByName(string name, string? type) => Assert.Equal(type, Types.TypeOf(name));

    [Fact]
    public void IconsForAFile()
    {
        Assert.Equal(["application-pdf", "application-x-generic", "text-x-generic"], Types.IconsFor("a.pdf"));
        Assert.Equal(["application-x-compressed-tar", "package-x-generic", "text-x-generic"], Types.IconsFor("a.tar.gz"));
        Assert.Equal(["text-x-generic"], Types.IconsFor("a"));
    }

    [Fact]
    public void ReadsTheFolderAsTheDesktopShowsIt()
    {
        var desk = Path.Combine(_folder, "desk");
        Directory.CreateDirectory(Path.Combine(desk, "Projects"));
        File.WriteAllText(Path.Combine(desk, "b.pdf"), "");
        File.WriteAllText(Path.Combine(desk, ".hidden"), "");
        const string launcher = "[Desktop Entry]\nType=Application\nName=Calculator\nName[ja]=電卓\nIcon=accessories-calculator\nExec=kcalc\n";
        var trusted = Path.Combine(desk, "calc.desktop");
        File.WriteAllText(trusted, launcher);
        File.SetUnixFileMode(trusted, File.GetUnixFileMode(trusted) | UnixFileMode.UserExecute);
        File.WriteAllText(Path.Combine(desk, "untrusted.desktop"), launcher);

        var items = DesktopFolder.Read(desk, Types, CultureInfo.GetCultureInfo("en-US"));
        Assert.Equal(["b.pdf", "Calculator", "Projects", "untrusted.desktop"], items.Select(i => i.Label));
        var calc = items.Single(i => i.Name == "calc.desktop");
        Assert.NotNull(calc.Entry);
        Assert.Equal(["accessories-calculator", "application-x-executable"], calc.Icons);
        Assert.Equal(["folder"], items.Single(i => i.Name == "Projects").Icons);
        Assert.Null(items.Single(i => i.Name == "untrusted.desktop").Entry);
        Assert.Equal("電卓", DesktopFolder.Read(desk, Types, CultureInfo.GetCultureInfo("ja-JP")).Single(i => i.Name == "calc.desktop").Label);
        Assert.Empty(DesktopFolder.Read(Path.Combine(_folder, "none"), Types, CultureInfo.InvariantCulture));
    }

    static DesktopItem Item(string name) => new(name, "/d/" + name, name, [], null);

    [Fact]
    public void PlacesFillColumnsAndAreKept()
    {
        var file = Path.Combine(_folder, "state", "places");
        var places = new DesktopPlaces(file);
        var at = places.Arrange([Item("a"), Item("b"), Item("c")], rows: 2);
        Assert.Equal((0, 0), at["a"]);
        Assert.Equal((0, 1), at["b"]);
        Assert.Equal((1, 0), at["c"]);

        // Read back: b is gone, d comes, a and c stay; d takes b's place.
        var again = new DesktopPlaces(file).Arrange([Item("a"), Item("c"), Item("d")], rows: 2);
        Assert.Equal((0, 0), again["a"]);
        Assert.Equal((1, 0), again["c"]);
        Assert.Equal((0, 1), again["d"]);
        Assert.DoesNotContain("b\t", File.ReadAllText(file), StringComparison.Ordinal);
    }

    [Fact]
    public void AShorterScreenMovesItemsButKeepsTheirPlaces()
    {
        var file = Path.Combine(_folder, "places");
        File.WriteAllText(file, "a\t0\t0\nz\t0\t3\nbad line\n");
        var places = new DesktopPlaces(file);
        var short_ = places.Arrange([Item("a"), Item("z")], rows: 2);
        Assert.Equal((0, 1), short_["z"]);
        // Tall enough again: back where it was.
        Assert.Equal((0, 3), places.Arrange([Item("a"), Item("z")], rows: 4)["z"]);
    }

    [Fact]
    public void TheDesktopSettings()
    {
        var path = Path.Combine(_folder, "shell.toml");
        File.WriteAllText(path, """
            version = 1
            [launcher]
            favorites = ["a.desktop"]
            [desktop]
            wallpaper = "/pics/city.png"
            icons = false
            """);
        var s = ShellSettings.Load(new ConfigLayers([path]), _ => { });
        Assert.Equal(["a.desktop"], s.Favorites);
        Assert.Equal("/pics/city.png", s.Wallpaper);
        Assert.False(s.DesktopIcons);
        Assert.NotEqual(new ShellSettings(), s);
        var defaults = new ShellSettings();
        Assert.Equal("", defaults.Wallpaper);
        Assert.True(defaults.DesktopIcons);
    }
}
