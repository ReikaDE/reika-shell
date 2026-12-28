// SPDX-FileCopyrightText: 2026 ReikaDE contributors
// SPDX-License-Identifier: GPL-3.0-or-later

using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Reika.Shell.Panels;
using Reika.Shell.Surfaces;
using Reika.Shell.Switcher;

namespace Reika.Shell.Overview;

/// <summary>A window in the overview: its live picture over its icon and title. The active one glows.</summary>
sealed class OverviewCard : SwitcherEntry
{
    const double CardWidth = 240, ViewWidth = 228, ViewHeight = 143;

    readonly Border _frame;
    readonly Border _view;
    readonly Border _minimized = MinimizedLabel();
    readonly WindowPicture _picture;
    readonly Border _line = new() { BorderThickness = new Thickness(1), IsHitTestVisible = false };
    readonly AppIcon _icon = new(14) { Margin = new Thickness(0, 0, 6, 0) };
    readonly TextBlock _title = Text(12, 16);

    public OverviewCard(ShellToplevel window, int index) : base(window)
    {
        _picture = new WindowPicture(ViewWidth - 2, index, _minimized);
        _view = new Border { Width = ViewWidth, Height = ViewHeight, BorderThickness = new Thickness(1), Child = _picture };
        _view.Res(Border.BackgroundProperty, Ui.Brush("surface-200"));
        _title.Res(TextBlock.ForegroundProperty, Ui.Brush("ink"));
        _frame = new Border
        {
            Width = CardWidth,
            Padding = new Thickness(6),
            Child = new StackPanel
            {
                Children =
                {
                    _view,
                    new DockPanel { Margin = new Thickness(0, 6, 0, 0), Children = { _icon.Docked(Dock.Left), _title } },
                },
            },
        };
        // The line lies on the card's edge and takes no space from it.
        _line.Res(Border.BorderBrushProperty, Ui.Brush("cyan"));
        // The plate stays under the haze, or the title could not be read on a light wallpaper.
        Child = new Panel { Children = { _frame, _line } }.Res(Panel.BackgroundProperty, Ui.Brush("plate"));
    }

    protected override void Fill()
    {
        _icon.Names = AppIcon.For(Window.Icon, Window.AppId);
        _title.Text = Window.Title;
        _minimized.IsVisible = Window.IsMinimized;
        _picture.Window = Window.Identifier;
    }

    protected override void Paint()
    {
        var on = IsSelected || IsPointerOver;
        if (on)
            _frame.Res(Border.BackgroundProperty, Ui.Brush("cyan-haze"));
        else
            _frame.Background = null;
        _line.IsVisible = on;
        var active = TaskFocus.IsActive(Window);
        _view.Res(Border.BorderBrushProperty, Ui.Brush(active ? "cyan" : "line"));
        if (active)
            _view.Res(Border.BoxShadowProperty, "Reika.Shadow.FieldGlow");
        else
            _view.BoxShadow = default;
    }
}
