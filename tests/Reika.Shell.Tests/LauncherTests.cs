// SPDX-FileCopyrightText: 2026 ReikaDE contributors
// SPDX-License-Identifier: GPL-3.0-or-later

using System.Globalization;
using Reika.Config;
using Reika.Desktop;
using Reika.Shell.Launcher;
using Reika.Shell.Settings;

namespace Reika.Shell.Tests;

public sealed class LauncherTests
{
    static readonly CultureInfo En = CultureInfo.GetCultureInfo("en-US");
    static readonly CultureInfo Ja = CultureInfo.GetCultureInfo("ja-JP");

    static DesktopEntry Entry(string id, string body)
        => DesktopEntry.Parse(id, "/usr/share/applications/" + id, "[Desktop Entry]\nType=Application\n" + body)!;

    static readonly DesktopEntry Terminal = Entry("Alacritty.desktop", """
        Name=Alacritty
        GenericName=Terminal
        GenericName[ja]=ターミナル
        Comment=A fast, cross-platform, OpenGL terminal emulator
        Exec=alacritty
        Categories=System;TerminalEmulator;
        Keywords=shell;prompt;command;commandline;
        """);

    static readonly DesktopEntry Files = Entry("org.kde.dolphin.desktop", """
        Name=Dolphin
        Name[ja]=ドルフィン
        GenericName=File Manager
        GenericName[ja]=ファイルマネージャ
        Exec=dolphin %u
        Categories=Qt;KDE;System;FileTools;FileManager;
        """);

    static readonly DesktopEntry Browser = Entry("firefox.desktop", """
        Name=Firefox
        GenericName=Web Browser
        Comment=Browse the World Wide Web
        Exec="/usr/lib/firefox/firefox" %u
        Categories=Network;WebBrowser;
        """);

    static readonly DesktopEntry Editor = Entry("code.desktop", """
        Name=Code - Open Source
        Comment=Code editing. Redefined.
        Exec=/usr/bin/code-oss --unity-launch %F
        Categories=TextEditor;Development;IDE;
        """);

    static readonly DesktopEntry[] All = [Terminal, Files, Browser, Editor];

    static DesktopEntry? ById(string id) => All.FirstOrDefault(e => e.Id == id);

    static List<string> Ids(IEnumerable<DesktopEntry> entries) => entries.Select(e => e.Id).ToList();

    [Fact]
    public void FavoritesKeepTheirOrderAndSkipWhatIsGone() =>
        Assert.Equal(["org.kde.dolphin.desktop", "Alacritty.desktop"],
            Ids(LauncherModel.InView(All, LauncherView.Favorites, ["org.kde.dolphin.desktop", "gone.desktop", "Alacritty.desktop", "Alacritty.desktop"], ById, En)));

    [Fact]
    public void CategoriesHoldTheirProgramsByName()
    {
        Assert.Equal(["Alacritty.desktop", "code.desktop", "org.kde.dolphin.desktop", "firefox.desktop"], Ids(LauncherModel.InView(All, LauncherView.All, [], ById, En)));
        Assert.Equal(["Alacritty.desktop", "org.kde.dolphin.desktop"], Ids(LauncherModel.InView(All, LauncherView.System, [], ById, En)));
        Assert.Equal(["firefox.desktop"], Ids(LauncherModel.InView(All, LauncherView.Network, [], ById, En)));
        Assert.Equal(["code.desktop"], Ids(LauncherModel.InView(All, LauncherView.Development, [], ById, En)));
        Assert.Empty(LauncherModel.InView(All, LauncherView.Media, [], ById, En));
    }

    [Fact]
    public void AProgramIsInEveryCategoryItNames()
    {
        // As Steam's entry: network and games.
        var steam = Entry("steam.desktop", "Name=Steam\nExec=steam %U\nCategories=Network;FileTransfer;Game;\n");
        DesktopEntry[] all = [.. All, steam];
        Assert.Contains("steam.desktop", Ids(LauncherModel.InView(all, LauncherView.Network, [], ById, En)));
        Assert.Contains("steam.desktop", Ids(LauncherModel.InView(all, LauncherView.Media, [], ById, En)));
        Assert.Contains("steam.desktop", Ids(LauncherModel.InView(all, LauncherView.All, [], ById, En)));
        Assert.DoesNotContain("steam.desktop", Ids(LauncherModel.InView(all, LauncherView.System, [], ById, En)));
    }

    [Fact]
    public void NamesThatStartWithTheWordComeFirst()
    {
        // "fi": Firefox by its name; Dolphin by "File Manager".
        Assert.Equal(["firefox.desktop", "org.kde.dolphin.desktop"], Ids(LauncherModel.Search(All, "fi", En)));
        Assert.Equal(["Alacritty.desktop"], Ids(LauncherModel.Search(All, "alac", En)));
        Assert.Empty(LauncherModel.Search(All, "zzz", En));
        Assert.Empty(LauncherModel.Search(All, "  ", En));
    }

    [Fact]
    public void FindsByGenericNameKeywordsProgramAndDescription()
    {
        Assert.Equal(["Alacritty.desktop"], Ids(LauncherModel.Search(All, "terminal", En)));
        Assert.Equal(["Alacritty.desktop"], Ids(LauncherModel.Search(All, "prompt", En)));
        Assert.Equal(["code.desktop"], Ids(LauncherModel.Search(All, "code-oss", En)));
        Assert.Equal(["firefox.desktop"], Ids(LauncherModel.Search(All, "world wide", En)));
    }

    [Fact]
    public void EveryWordMustMatch()
    {
        Assert.Equal(["org.kde.dolphin.desktop"], Ids(LauncherModel.Search(All, "file manager", En)));
        Assert.Empty(LauncherModel.Search(All, "file browser", En));
    }

    [Fact]
    public void FindsInEveryLanguageAndAcrossKana()
    {
        // The Japanese name while the launcher is in English, and the other way round.
        Assert.Equal(["org.kde.dolphin.desktop"], Ids(LauncherModel.Search(All, "ドルフィン", En)));
        Assert.Equal(["org.kde.dolphin.desktop"], Ids(LauncherModel.Search(All, "dolphin", Ja)));
        // What an input method leaves in hiragana finds katakana.
        Assert.Equal(["Alacritty.desktop"], Ids(LauncherModel.Search(All, "たーみなる", Ja)));
        // Full-width Latin letters too.
        Assert.Equal(["firefox.desktop"], Ids(LauncherModel.Search(All, "ｆｉｒｅ", Ja)));
    }

    [Theory]
    [InlineData("alacritty", "alacritty")]
    [InlineData("dolphin %u", "dolphin")]
    [InlineData("\"/usr/lib/firefox/firefox\" %u", "firefox")]
    [InlineData("  /usr/bin/code-oss --unity-launch %F", "code-oss")]
    [InlineData("", "")]
    public void TheProgramOfAnExecLine(string exec, string program) => Assert.Equal(program, LauncherModel.Program(exec));

    [Fact]
    public void EveryViewHasAGlyph()
    {
        foreach (var view in LauncherModel.Views)
            Assert.True(CategoryGlyph.Has(LauncherModel.Glyph(view)), view.ToString());
    }

    [Fact]
    public void FavoritesAreSavedInPlaceOfAnArrayOverSeveralLines()
    {
        const string text = """
            version = 1
            [launcher]
            # Mine.
            favorites = [
              "a.desktop", # The first.
              "b].desktop",
            ]
            other = 1

            [desktop]
            icons = false

            """;
        var changed = ConfigEditor.With(text, "launcher", "favorites", ConfigEditor.Array(["b].desktop", "c \"d\".desktop"]));
        Assert.Equal("""
            version = 1
            [launcher]
            # Mine.
            favorites = ["b].desktop", "c \"d\".desktop"]
            other = 1

            [desktop]
            icons = false

            """, changed);
        // A file without the section gets it at the end.
        Assert.Equal("version = 1\n\n[launcher]\nfavorites = []\n", ConfigEditor.With("", "launcher", "favorites", ConfigEditor.Array([])));
        Assert.Equal("version = 1\n[desktop]\nicons = false\nfavorites = [\"x\"]\n",
            ConfigEditor.With("version = 1\n[desktop]\nicons = false\n", "desktop", "favorites", ConfigEditor.Array(["x"])));
    }
}
