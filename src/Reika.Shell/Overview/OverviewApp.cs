// SPDX-FileCopyrightText: 2026 ReikaDE contributors
// SPDX-License-Identifier: GPL-3.0-or-later

using System.Globalization;
using Avalonia.Controls;
using Avalonia.Layout;
using Reika.Desktop;
using Reika.Shell.Launcher;

namespace Reika.Shell.Overview;

/// <summary>A program the search found: a click, or Enter while it is selected, starts it.</summary>
sealed class OverviewApp : Button
{
    public OverviewApp(DesktopEntry entry, CultureInfo culture)
    {
        Entry = entry;
        Name = "App-" + entry.Id;
        Width = 96;
        Classes.Add("app");
        // The arrows reach it from the search field, which keeps the keyboard.
        Focusable = false;
        Content = AppLauncher.Tile(entry, culture);
        HorizontalContentAlignment = HorizontalAlignment.Stretch;
        this.Res(ThemeProperty, "Reika.Shell.PanelButton");
    }

    protected override Type StyleKeyOverride => typeof(Button);

    public DesktopEntry Entry { get; }
}
