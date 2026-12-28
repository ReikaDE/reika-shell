// SPDX-FileCopyrightText: 2026 ReikaDE contributors
// SPDX-License-Identifier: GPL-3.0-or-later

using Avalonia;
using Reika.Shell.Panels;
using Reika.Shell.Surfaces;

namespace Reika.Shell.Tests;

/// <summary>Where windows go in the pager's miniatures.</summary>
public sealed class DesktopMapTests
{
    static readonly Size Miniature = new(34, 22), Screen = new(1920, 1080);

    static ShellToplevel Window(long id, Rect? frame, string output = "A", bool active = false)
        => new(id, $"{id}", "app", active ? ShellWindowStates.Activated : ShellWindowStates.None, [output], null, false, 1, "",
            Place: frame is { } f ? new ShellPlace(output, f, Screen) : null);

    [Fact]
    public void WindowsAreWhereTheyAreOnTheirScreen()
    {
        ShellToplevel[] windows =
        [
            Window(1, new Rect(0, 0, 960, 1080), active: true),
            Window(2, new Rect(960, 0, 960, 1080)),
            Window(3, new Rect(0, 0, 1920, 1080)),
            Window(4, new Rect(100, 100, 400, 300), output: "B"),
            Window(5, new Rect(1900, 1070, 10, 10)),
        ];
        var map = DesktopMap.Of(windows, "A", Miniature).ToList();
        // The large one below, the active one on top, and nothing of the other screen.
        Assert.Equal([3, 2, 5, 1], map.Select(m => m.Window.Id));
        Assert.Equal(new Rect(0, 0, 34, 22), map[0].Place);
        Assert.Equal(new Rect(17, 0, 17, 22), map[1].Place);
        Assert.Equal(new Rect(0, 0, 17, 22), map[3].Place);
        // Tiny ones can still be seen.
        Assert.Equal(new Size(4, 4), map[2].Place.Size);
    }

    [Fact]
    public void WithoutPlacesTheyAreCascaded()
    {
        var windows = Enumerable.Range(1, 6).Select(i => Window(i, null)).ToArray();
        var map = DesktopMap.Of(windows, "A", Miniature).ToList();
        Assert.Equal([3, 4, 5, 6], map.Select(m => m.Window.Id));
        Assert.Equal(4, map.Select(m => m.Place).Distinct().Count());
    }
}
