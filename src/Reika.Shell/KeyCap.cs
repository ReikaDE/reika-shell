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

/// <summary>What a key does: its picture, and the words after it, or around it.</summary>
sealed class KeyHint : StackPanel
{
    public KeyHint(string key, string after, string? before = null)
    {
        Orientation = Orientation.Horizontal;
        Spacing = 4;
        // Languages may put every word on one side of the key.
        if (!string.IsNullOrWhiteSpace(before))
            Children.Add(Word(before));
        Children.Add(new KeyCap(key));
        Children.Add(Word(after));
    }

    /// <summary>Words of a hint, also one without a key.</summary>
    public static TextBlock Word(string text) => new()
    {
        Text = text,
        Classes = { "muted" },
        FontSize = 11,
        LineHeight = 16,
        VerticalAlignment = VerticalAlignment.Center,
    };
}
