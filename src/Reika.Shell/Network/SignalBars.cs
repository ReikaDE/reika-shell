// SPDX-FileCopyrightText: 2026 ReikaDE contributors
// SPDX-License-Identifier: GPL-3.0-or-later

using Avalonia.Controls;
using Avalonia.Layout;

namespace Reika.Shell.Network;

/// <summary>A signal in four bars (the design's <c>rk-signal</c>).</summary>
sealed class SignalBars : StackPanel
{
    int _level = -1;

    public SignalBars()
    {
        Orientation = Orientation.Horizontal;
        Spacing = 2;
        Height = 16;
        VerticalAlignment = VerticalAlignment.Center;
        for (var i = 1; i <= 4; i++)
            Children.Add(new Border { Width = 3, Height = 3 + 3 * i, VerticalAlignment = VerticalAlignment.Bottom });
    }

    public void Set(int level)
    {
        if (level == _level)
            return;
        _level = level;
        for (var i = 0; i < 4; i++)
            ((Border)Children[i]).Res(Border.BackgroundProperty, Ui.Brush(i < level ? "cyan" : "surface-400"));
    }
}
