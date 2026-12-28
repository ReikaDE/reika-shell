// SPDX-FileCopyrightText: 2026 ReikaDE contributors
// SPDX-License-Identifier: GPL-3.0-or-later

using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Reika.Shell.Panels;
using Reika.Shell.Surfaces;
using Reika.UI;
using Reika.UI.Controls;
using L = Reika.Localization.Localization;

namespace Reika.Shell.Switcher;

/// <summary>A window in the switcher, or in the overview.</summary>
abstract class SwitcherEntry : Decorator
{
    bool _selected;

    protected SwitcherEntry(ShellToplevel window)
    {
        Window = window;
        Name = $"Window-{window.Id}";
        Cursor = new Cursor(StandardCursorType.Hand);
    }

    public ShellToplevel Window { get; private set; }

    /// <summary>Whether letting the keys go switches to it.</summary>
    public bool IsSelected
    {
        get => _selected;
        set
        {
            if (_selected == value)
                return;
            _selected = value;
            Paint();
        }
    }

    /// <summary>Shows the window as it is now.</summary>
    public void Update(ShellToplevel window)
    {
        Window = window;
        AutomationProperties.SetName(this, window.IsMinimized ? $"{window.Title}, {Strings.ShellSwitcherMinimized}" : window.Title);
        Fill();
        Paint();
    }

    protected override void OnPointerEntered(PointerEventArgs e)
    {
        base.OnPointerEntered(e);
        Paint();
    }

    protected override void OnPointerExited(PointerEventArgs e)
    {
        base.OnPointerExited(e);
        Paint();
    }

    /// <summary>The window's title, icon, and state.</summary>
    protected abstract void Fill();

    /// <summary>The colors: selected, under the pointer, or neither.</summary>
    protected abstract void Paint();

    protected static TextBlock Text(double size, double line) => new TextBlock
    {
        FontSize = size,
        LineHeight = line,
        TextTrimming = TextTrimming.CharacterEllipsis,
        VerticalAlignment = VerticalAlignment.Center,
    }.AsData();

    /// <summary>Small capitals: the design's 0.12 em tracking.</summary>
    protected static TextBlock Small(double size, double line) => new TextBlock
    {
        FontSize = size,
        LineHeight = line,
        FontWeight = FontWeight.SemiBold,
        LetterSpacing = size * 0.12,
        VerticalAlignment = VerticalAlignment.Center,
    }.AsData().Res(TextBlock.ForegroundProperty, Ui.Brush("ink-muted"));

    /// <summary>The label on a minimized window's picture.</summary>
    protected static Border MinimizedLabel()
    {
        var word = Small(9, 12);
        word.Text = Upper(Strings.ShellSwitcherMinimized);
        return new Border
        {
            Child = word,
            Padding = new Thickness(4, 1),
            Margin = new Thickness(0, 0, 3, 3),
            HorizontalAlignment = HorizontalAlignment.Right,
            VerticalAlignment = VerticalAlignment.Bottom,
        }.Res(Border.BackgroundProperty, Ui.Brush("plate"));
    }

    protected static string Upper(string text) => text.ToUpper(L.Culture);
}

/// <summary>A live picture over the window's icon and title.</summary>
sealed class SwitcherCard : SwitcherEntry
{
    public const double CardWidth = 200;
    const double ViewWidth = 188, ViewHeight = 118;

    readonly Border _frame;
    readonly Border _minimized = MinimizedLabel();
    readonly WindowPicture _picture;
    readonly Border _line = new() { BorderThickness = new Thickness(1), IsHitTestVisible = false, IsVisible = false };
    readonly AppIcon _icon = new(14);
    readonly TextBlock _title = Text(12, 16);

    public SwitcherCard(ShellToplevel window, int index) : base(window)
    {
        _picture = new WindowPicture(ViewWidth - 2, index, _minimized);
        var view = new Border { Width = ViewWidth, Height = ViewHeight, BorderThickness = new Thickness(1), Child = _picture };
        view.Res(Border.BorderBrushProperty, Ui.Brush("line"));
        view.Res(Border.BackgroundProperty, Ui.Brush("surface-200"));
        _icon.Margin = new Thickness(0, 0, 6, 0);
        _frame = new Border
        {
            Width = CardWidth,
            Padding = new Thickness(6),
            Child = new StackPanel
            {
                Children =
                {
                    view,
                    new DockPanel { Margin = new Thickness(0, 6, 0, 0), Children = { _icon.Docked(Dock.Left), _title } },
                },
            },
        };
        // The line lies on the card's edge and takes no space from it.
        _line.Res(Border.BorderBrushProperty, Ui.Brush("cyan"));
        Child = new Panel { Children = { _frame, _line } };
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
        _frame.Res(Border.BackgroundProperty, Ui.Brush(IsSelected ? "cyan-haze" : IsPointerOver ? "surface-300" : "surface-200"));
        _line.IsVisible = IsSelected;
        if (IsSelected)
            _frame.Res(Border.BoxShadowProperty, "Reika.Shadow.FieldGlow");
        else
            _frame.BoxShadow = default;
        _title.Res(TextBlock.ForegroundProperty, Ui.Brush(IsSelected ? "ink" : "ink-muted"));
    }
}

/// <summary>The program's icon alone; the switcher shows the selected one's title.</summary>
sealed class SwitcherIcon : SwitcherEntry
{
    readonly ChamferBorder _frame;
    readonly AppIcon _icon = new(36) { HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };

    public SwitcherIcon(ShellToplevel window) : base(window) =>
        Child = _frame = new ChamferBorder
        {
            Width = 72,
            Height = 72,
            Corners = ChamferCorners.Diagonal,
            Chamfer = 8,
            EdgeThickness = 1,
            Child = _icon,
        };

    protected override void Fill() => _icon.Names = AppIcon.For(Window.Icon, Window.AppId);

    protected override void Paint()
    {
        _frame.Res(ChamferBorder.BackgroundProperty, Ui.Brush(IsSelected ? "cyan-haze" : "surface-300"));
        if (IsSelected)
            _frame.Res(ChamferBorder.EdgeBrushProperty, Ui.Brush("cyan"));
        else
            _frame.EdgeBrush = null;
    }
}

/// <summary>A row: the icon, the title, and the program's name or that it is minimized.</summary>
sealed class SwitcherRow : SwitcherEntry
{
    readonly Border _frame;
    readonly Border _mark = new() { Width = 2, HorizontalAlignment = HorizontalAlignment.Left, IsHitTestVisible = false };
    readonly AppIcon _icon = new(18);
    readonly TextBlock _title = Text(14, 20);
    readonly TextBlock _meta = Small(10, 14);

    public SwitcherRow(ShellToplevel window) : base(window)
    {
        _icon.Margin = new Thickness(0, 0, 12, 0);
        _meta.Margin = new Thickness(12, 0, 0, 0);
        _meta.MaxWidth = 160;
        _meta.TextTrimming = TextTrimming.CharacterEllipsis;
        _mark.Res(Border.BackgroundProperty, Ui.Brush("cyan"));
        _frame = new Border
        {
            Padding = new Thickness(10, 7),
            Child = new DockPanel { Children = { _icon.Docked(Dock.Left), _meta.Docked(Dock.Right), _title } },
        };
        Child = new Panel { Children = { _frame, _mark } };
    }

    protected override void Fill()
    {
        _icon.Names = AppIcon.For(Window.Icon, Window.AppId);
        _title.Text = Window.Title;
        _meta.Text = Upper(Window.IsMinimized ? Strings.ShellSwitcherMinimized : TaskButton.AppName(Window.AppId));
    }

    protected override void Paint()
    {
        _frame.Res(Border.BackgroundProperty, Ui.Brush(IsSelected ? "cyan-haze" : IsPointerOver ? "surface-300" : "surface-200"));
        _mark.IsVisible = IsSelected;
    }
}
