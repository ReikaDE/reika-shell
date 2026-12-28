// SPDX-FileCopyrightText: 2026 ReikaDE contributors
// SPDX-License-Identifier: GPL-3.0-or-later

using Reika.Config;
using Reika.Shell.Panels;
using Reika.Shell.Settings;
using Reika.Shell.Surfaces;

namespace Reika.Shell.Tests;

public sealed class SettingsTests : IDisposable
{
    readonly string _folder = Directory.CreateTempSubdirectory("reika-shell-test-").FullName;

    public void Dispose() => Directory.Delete(_folder, recursive: true);

    ShellSettings Load(string text, List<string>? problems = null)
    {
        var path = Path.Combine(_folder, "shell.toml");
        File.WriteAllText(path, text);
        return ShellSettings.Load(new ConfigLayers([path]), p => problems?.Add(p));
    }

    [Fact]
    public void TheBuiltInFileHasTheDefaults()
    {
        var problems = new List<string>();
        var s = ShellSettings.Load(ConfigLayers.None, problems.Add);
        Assert.Empty(problems);
        Assert.Equal(new ShellSettings(), s);
    }

    [Fact]
    public void ReadsTheUsersChoices()
    {
        var s = Load("""
            version = 1
            [panel]
            edge = "left"
            thickness = 56
            other-screens = "full"
            primary-tasks = "screen"
            grouping = "always"
            labels = false
            auto-hide = true
            [switcher]
            layout = "icons"
            [clock]
            24-hour = false
            world-clocks = ["Asia/Tokyo"]
            first-day = "monday"
            [titlebar]
            buttons = "minimize,close"
            [power]
            key = "sleep"
            [tray.visibility]
            sync = "shown"
            "org.example.Chat" = "disabled"
            """);
        Assert.Equal(PanelEdge.Left, s.Edge);
        Assert.True(s.Vertical);
        Assert.Equal(56, s.Thickness);
        Assert.Equal(OtherScreens.Full, s.OtherScreens);
        Assert.Equal(PrimaryTasks.Screen, s.PrimaryTasks);
        Assert.Equal(Grouping.Always, s.Grouping);
        Assert.False(s.Labels);
        Assert.True(s.AutoHide);
        Assert.Equal(SwitcherLayout.Icons, s.Switcher);
        Assert.False(s.Clock24);
        Assert.Equal(["Asia/Tokyo"], s.WorldClocks);
        Assert.Equal(DayOfWeek.Monday, s.FirstDay);
        Assert.Equal(DayOfWeek.Monday, s.FirstDayIn(System.Globalization.CultureInfo.GetCultureInfo("en-US")));
        Assert.Equal(DayOfWeek.Sunday, new ShellSettings().FirstDayIn(System.Globalization.CultureInfo.GetCultureInfo("en-US")));
        Assert.Equal(DayOfWeek.Monday, new ShellSettings().FirstDayIn(System.Globalization.CultureInfo.GetCultureInfo("de-DE")));
        Assert.Equal("minimize,close", s.TitleButtons);
        Assert.Equal(PowerKey.Sleep, s.PowerKey);
        Assert.Equal(TrayVisibility.Shown, s.TrayVisibilityOf("sync"));
        Assert.Equal(TrayVisibility.Disabled, s.TrayVisibilityOf("org.example.Chat"));
        Assert.Equal(TrayVisibility.Auto, s.TrayVisibilityOf("other"));
    }

    [Fact]
    public void ReportsAndReplacesBadValues()
    {
        var problems = new List<string>();
        var s = Load("""
            version = 1
            [panel]
            edge = "middle"
            thickness = 200
            [titlebar]
            buttons = "close,close"
            [switcher]
            layout = "cube"
            [power]
            key = "hibernate"
            [clock]
            first-day = "wednesday"
            [tray.visibility]
            sync = "loud"
            """, problems);
        Assert.Equal(SwitcherLayout.Thumbnails, s.Switcher);
        Assert.Contains(problems, p => p.StartsWith("switcher.layout: \"cube\"", StringComparison.Ordinal));
        Assert.Null(s.FirstDay);
        Assert.Contains(problems, p => p.StartsWith("clock.first-day: \"wednesday\"", StringComparison.Ordinal));
        Assert.Equal(PowerKey.Prompt, s.PowerKey);
        Assert.Contains(problems, p => p.StartsWith("power.key: \"hibernate\"", StringComparison.Ordinal));
        Assert.Equal("minimize,maximize,close", s.TitleButtons);
        Assert.Contains(problems, p => p.StartsWith("titlebar.buttons: \"close,close\"", StringComparison.Ordinal));
        Assert.Equal(PanelEdge.Bottom, s.Edge);
        Assert.Equal(44, s.Thickness);
        Assert.Equal(TrayVisibility.Auto, s.TrayVisibilityOf("sync"));
        Assert.Contains(problems, p => p.StartsWith("panel.edge: \"middle\"", StringComparison.Ordinal));
        Assert.Contains(problems, p => p.StartsWith("panel.thickness: 200", StringComparison.Ordinal));
        Assert.Contains(problems, p => p.StartsWith("tray.visibility.sync: \"loud\"", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("minimize,maximize,close", true)]
    [InlineData("close", true)]
    [InlineData("maximize,close", true)]
    [InlineData("close,minimize", true)]
    [InlineData("", false)]
    [InlineData("menu:close", false)]
    [InlineData("minimize,,close", false)]
    [InlineData("minimize,minimize", false)]
    public void TitleButtonsAreSomeOfThree(string buttons, bool valid)
    {
        Assert.Equal(valid, ShellSettings.ValidTitleButtons(buttons));
        if (valid)
            Assert.Equal(":" + buttons, ThemeExport.ButtonLayout(buttons));
    }

    [Fact]
    public void AddsATrayItemsPlaceToAnEmptyFile() =>
        Assert.Equal("version = 1\n\n[tray.visibility]\nsync = \"shown\"\n",
            TrayVisibilityFile.With("", "sync", TrayVisibility.Shown));

    [Fact]
    public void ChangesATrayItemsPlaceAndKeepsTheRest()
    {
        const string text = """
            version = 1
            # The panel.
            [panel]
            edge = "top"

            [tray.visibility]
            # Quiet.
            "org.example.Chat" = "hidden"
            sync = "auto"

            [clock]
            24-hour = false

            """;
        var changed = TrayVisibilityFile.With(text, "org.example.Chat", TrayVisibility.Disabled);
        Assert.Equal(text.Replace("\"org.example.Chat\" = \"hidden\"", "\"org.example.Chat\" = \"disabled\"", StringComparison.Ordinal), changed);
        var added = TrayVisibilityFile.With(text, "mail", TrayVisibility.Hidden);
        Assert.Contains("sync = \"auto\"\nmail = \"hidden\"\n\n[clock]", added, StringComparison.Ordinal);
        // And it reads back.
        var s = Load(added);
        Assert.Equal(TrayVisibility.Hidden, s.TrayVisibilityOf("mail"));
        Assert.Equal(TrayVisibility.Hidden, s.TrayVisibilityOf("org.example.Chat"));
        Assert.Equal(PanelEdge.Top, s.Edge);
    }

    [Fact]
    public void QuotesKeysThatNeedIt()
    {
        var text = TrayVisibilityFile.With("", "say \"hi\"", TrayVisibility.Shown);
        Assert.Contains("\"say \\\"hi\\\"\" = \"shown\"", text, StringComparison.Ordinal);
        Assert.Equal(TrayVisibility.Shown, Load(text).TrayVisibilityOf("say \"hi\""));
        // Found again by its unquoted key.
        Assert.Equal(text.Replace("shown", "hidden", StringComparison.Ordinal),
            TrayVisibilityFile.With(text, "say \"hi\"", TrayVisibility.Hidden));
    }

    [Theory]
    [InlineData("", 1, false)]
    [InlineData("1", 1, false)]
    [InlineData(" 2 ", 2, false)]
    [InlineData("Mail", 1, true)]
    [InlineData("2", 1, true)]
    public void DesktopsNamedByTheirNumberShowOnlyIt(string name, int number, bool named) =>
        Assert.Equal(named, Pager.Named(new ShellDesktop("d", name, number, false, false)));
}
