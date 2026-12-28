// SPDX-FileCopyrightText: 2026 ReikaDE contributors
// SPDX-License-Identifier: GPL-3.0-or-later

using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Reika.Shell.Panels;
using Reika.Shell.Surfaces;
using Reika.Shell.Switcher;
using Reika.UI;

namespace Reika.Shell.Overview;

/// <summary>
/// A window in the overview: its live picture over its icon and title. The
/// active one glows. Pointed at or selected, it has a button for every other
/// desktop, which moves it there.
/// </summary>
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
    readonly TextBlock _tag = Small(9, 12);
    readonly StackPanel _moves = new()
    {
        Orientation = Orientation.Horizontal,
        Spacing = 2,
        Margin = new Thickness(0, 3, 3, 0),
        HorizontalAlignment = HorizontalAlignment.Right,
        VerticalAlignment = VerticalAlignment.Top,
    };
    readonly Action<OverviewCard, int> _move;
    IReadOnlyList<ShellDesktop> _others = [];

    /// <param name="window">The window.</param>
    /// <param name="index">Which sketch stands for a missing picture.</param>
    /// <param name="move">Moves it to the desktop with this number.</param>
    public OverviewCard(ShellToplevel window, int index, Action<OverviewCard, int> move) : base(window)
    {
        _move = move;
        _tag.Margin = new Thickness(6, 0, 0, 0);
        _tag.MaxWidth = 130;
        _tag.TextTrimming = TextTrimming.CharacterEllipsis;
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
                    new DockPanel { Margin = new Thickness(0, 6, 0, 0), Children = { _icon.Docked(Dock.Left), _tag.Docked(Dock.Right), _title } },
                },
            },
        };
        // The line lies on the card's edge and takes no space from it.
        _line.Res(Border.BorderBrushProperty, Ui.Brush("cyan"));
        // The plate stays under the haze, or the title could not be read on a light wallpaper.
        Child = new Panel { Children = { _frame, _line } }.Res(Panel.BackgroundProperty, Ui.Brush("plate"));
    }

    /// <summary>The desktops it can go to, and the one it is on when that is not the shown one.</summary>
    public void SetDesktops(IReadOnlyList<ShellDesktop> desks, bool canMove)
    {
        var own = desks.FirstOrDefault(d => d.Number == Window.Desktop);
        _tag.IsVisible = own is { Active: false };
        _tag.Text = own is null ? "" : Upper(Name(own));
        var others = canMove ? desks.Where(d => d != own).ToList() : [];
        if (others.Select(d => (d.Number, d.Name)).SequenceEqual(_others.Select(d => (d.Number, d.Name))))
            return;
        _others = others;
        _moves.Children.Clear();
        foreach (var desk in others)
        {
            var number = desk.Number;
            var text = new TextBlock { Text = $"→ {number}", Classes = { "mono" }, FontSize = 11, LineHeight = 14, FontWeight = FontWeight.Medium }.AsData();
            var button = new Button { Name = $"Move-{number}", Classes = { "chip" }, Content = text };
            button.Res(ThemeProperty, "Reika.Shell.PanelButton");
            var tip = Strings.ShellOverviewMove(Name(desk));
            ToolTip.SetTip(button, tip);
            AutomationProperties.SetName(button, tip);
            button.Click += (_, _) => _move(this, number);
            _moves.Children.Add(button);
        }
        Paint();

        static string Name(ShellDesktop desk) => Pager.Named(desk)
            ? Strings.ShellOverviewDesktop(desk.Number, desk.Name)
            : Strings.ShellTaskDesktopNumber(desk.Number);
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
        // Only one thing can lie over the picture.
        _picture.Over = on && _moves.Children.Count > 0 ? _moves : _minimized;
        var active = TaskFocus.IsActive(Window);
        _view.Res(Border.BorderBrushProperty, Ui.Brush(active ? "cyan" : "line"));
        if (active)
            _view.Res(Border.BoxShadowProperty, "Reika.Shadow.FieldGlow");
        else
            _view.BoxShadow = default;
    }
}
