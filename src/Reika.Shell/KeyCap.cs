// SPDX-FileCopyrightText: 2026 ReikaDE contributors
// SPDX-License-Identifier: GPL-3.0-or-later

using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Reika.UI;

namespace Reika.Shell;

/// <summary>A key in a hint, by the name on it (the design's <c>rk-kbd</c>).</summary>
sealed class KeyCap : Border
{
    public KeyCap(string key)
    {
        Padding = new Thickness(5, 1);
        BorderThickness = new Thickness(1);
        VerticalAlignment = VerticalAlignment.Center;
        this.Res(BackgroundProperty, Ui.Brush("surface-300"));
        this.Res(BorderBrushProperty, Ui.Brush("line-strong"));
        // Keys go by the names on them.
        Child = new TextBlock { Text = key, Classes = { "mono" }, FontSize = 11, LineHeight = 14 }.AsData()
            .Res(TextBlock.ForegroundProperty, Ui.Brush("ink"));
    }
}
