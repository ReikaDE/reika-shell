// SPDX-FileCopyrightText: 2026 ReikaDE contributors
// SPDX-License-Identifier: GPL-3.0-or-later

using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Reika.Shell.Panels;
using Reika.Shell.Surfaces;

namespace Reika.Shell.Overview;

/// <summary>
/// A window being dragged to another desktop: a small live picture beside the
/// pointer. Live pictures lie over all the shell draws, newer ones on top, so
/// nothing else would be seen over the other windows'.
/// </summary>
sealed class WindowDrag : Canvas
{
    // Beside the pointer, so it does not hide the desktop it points at.
    const double Offset = 12;

    readonly Border _picture;

    public WindowDrag(ShellToplevel window, IPointer pointer)
    {
        Window = window;
        Pointer = pointer;
        IsHitTestVisible = false;
        _picture = new Border
        {
            Width = 122,
            Height = 77,
            BorderThickness = new Thickness(1),
            Child = new WindowPicture(120, 0) { Window = window.Identifier },
        };
        _picture.Res(Border.BorderBrushProperty, Ui.Brush("cyan"));
        _picture.Res(Border.BackgroundProperty, Ui.Brush("surface-200"));
        Children.Add(_picture);
    }

    public ShellToplevel Window { get; }

    public IPointer Pointer { get; }

    public void MoveTo(Point at)
    {
        SetLeft(_picture, at.X + Offset);
        SetTop(_picture, at.Y + Offset);
    }
}
