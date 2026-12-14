// SPDX-FileCopyrightText: 2026 ReikaDE contributors
// SPDX-License-Identifier: GPL-3.0-or-later

using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Reika.UI.Controls;

namespace Reika.Shell;

/// <summary>
/// Links to Reika's settings app: <c>reika-settings --page ID</c>, which
/// opens the page in the running app if there is one. <c>--settings
/// PROGRAM</c> names another program. Without the program, no link is
/// shown.
/// </summary>
static class SettingsApp
{
    static string _program = "reika-settings";

    public static void Start(string[] args)
    {
        if (Program.Option(args, "--settings") is { Length: > 0 } program)
            _program = program;
    }

    /// <summary>Whether the app is there, looked up each time it is asked.</summary>
    public static bool Installed => ShellHost.Apps.Environment.FindProgram(_program) is not null;

    /// <summary>Opens a page, the way the launcher starts programs.</summary>
    public static void Open(string page)
    {
        var ok = new Reika.Desktop.Launcher(ShellHost.Apps.Environment).Run([_program, "--page", page]);
        Log.Write($"settings: open {page}{(ok ? "" : " failed")}");
    }

    /// <summary>A footer link for an applet, which closes it first.</summary>
    public static Button Link(string name, string page, Func<string> label, Action close)
    {
        var link = new Button { Name = name, HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Left };
        link.Classes.Add("ghost");
        link.Classes.Add("small");
        link.Bind(ContentControl.ContentProperty, Reika.Localization.Localization.Observe(label));
        link.Click += (_, _) =>
        {
            close();
            Open(page);
        };
        return link;
    }

    /// <summary>A menu at the pointer with links to pages; null when the app is not there.</summary>
    public static MenuFlyout? Menu(params (string Name, string Page, string Header, string Glyph)[] links)
    {
        if (!Installed)
            return null;
        var menu = new MenuFlyout { Placement = PlacementMode.Pointer };
        foreach (var (name, page, header, glyph) in links)
        {
            var item = new MenuItem { Name = name, Header = header, Icon = new Icon { Glyph = glyph, Size = 16 } };
            item.Click += (_, _) => Open(page);
            menu.Items.Add(item);
        }
        return menu;
    }
}
