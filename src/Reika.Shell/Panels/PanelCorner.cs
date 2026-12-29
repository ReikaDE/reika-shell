// SPDX-FileCopyrightText: 2026 ReikaDE contributors
// SPDX-License-Identifier: GPL-3.0-or-later

using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Reika.Shell.Settings;

namespace Reika.Shell.Panels;

/// <summary>Where the launcher's and the clipboard's frames are.</summary>
static class PanelCorner
{
    /// <summary>
    /// At the panel's start: bottom left under a bottom panel, top left by a
    /// top or left one, top right by a right one; clear of the panel when
    /// this screen has one.
    /// </summary>
    public static void Place(Control frame, string output)
    {
        var settings = ShellHost.Settings;
        var panel = ShellHost.All.ContainsKey(output) ? settings.Thickness : 0;
        (frame.HorizontalAlignment, frame.VerticalAlignment) = settings.Edge switch
        {
            PanelEdge.Top or PanelEdge.Left => (HorizontalAlignment.Left, VerticalAlignment.Top),
            PanelEdge.Right => (HorizontalAlignment.Right, VerticalAlignment.Top),
            _ => (HorizontalAlignment.Left, VerticalAlignment.Bottom),
        };
        frame.Margin = settings.Edge switch
        {
            PanelEdge.Top => new Thickness(8, 8 + panel, 8, 8),
            PanelEdge.Left => new Thickness(8 + panel, 8, 8, 8),
            PanelEdge.Right => new Thickness(8, 8, 8 + panel, 8),
            _ => new Thickness(8, 8, 8, 8 + panel),
        };
    }
}
