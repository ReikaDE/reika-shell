// SPDX-FileCopyrightText: 2026 ReikaDE contributors
// SPDX-License-Identifier: GPL-3.0-or-later

using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Reika.Services.Tray;
using Reika.Shell.Panels;
using Reika.Shell.Settings;

namespace Reika.Shell.Tray;

/// <summary>
/// One item in the panel: 28 × 28, its icon in ink-muted (ink on hover,
/// cyan with an underline while its menu is open), an amber dot when it
/// asks for attention. Left click activates it (or opens its menu, for
/// items that are only a menu), middle click is its secondary action,
/// right click opens its menu, and the wheel scrolls it.
/// </summary>
sealed class TrayButton : Button
{
    public const double Size = 28, IconSize = 16;

    readonly PanelWindow _panel;
    readonly TrayMenus _menus;
    readonly TextBlock _letter = new() { HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, FontSize = 12 };
    readonly Panels.IconView _image = new() { Width = IconSize, Height = IconSize, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };

    public TrayButton(PanelWindow panel, TrayItem item)
    {
        _panel = panel;
        Item = item;
        _menus = new TrayMenus(panel);
        Name = "Tray-" + ShellTray.KeyOf(item);
        Classes.Add("tray");
        this.Res(ThemeProperty, "Reika.Shell.PanelButton");
        Width = Height = Size;
        HorizontalContentAlignment = HorizontalAlignment.Stretch;
        VerticalContentAlignment = VerticalAlignment.Stretch;
        Content = Face(panel, _letter, _image, out var dot, out var underline);
        Dot = dot;
        Underline = underline;
        panel.PlaceTip(this);
        _menus.OpenChanged += (_, open) =>
        {
            Classes.Set("open", open);
            Refresh();
        };
        Click += (_, _) => Log.Run(_menus.ActivateAsync(Item, this), "tray");
        AddHandler(PointerReleasedEvent, (_, e) =>
        {
            if (e.InitialPressMouseButton == MouseButton.Right)
                Log.Run(_menus.OpenAsync(Item, this), "tray");
            else if (e.InitialPressMouseButton == MouseButton.Middle)
                Log.Run(_menus.SecondaryActivateAsync(Item, this), "tray");
        }, RoutingStrategies.Bubble, handledEventsToo: true);
        PointerWheelChanged += (_, e) =>
        {
            var horizontal = Math.Abs(e.Delta.X) > Math.Abs(e.Delta.Y);
            Log.Run(Item.ScrollAsync((int)Math.Round(-(horizontal ? e.Delta.X : e.Delta.Y)), horizontal), "tray");
        };
        PointerEntered += (_, _) => Refresh();
        PointerExited += (_, _) => Refresh();
        item.Changed += OnChanged;
        ShellHost.IconsChanged += OnChanged;
        Refresh();
    }

    public TrayItem Item { get; }

    Control Dot { get; }

    Control Underline { get; }

    /// <summary>The face shared by tray buttons: the icon or letter, the dot, and the underline toward the screen edge.</summary>
    public static Panel Face(PanelWindow panel, Control letter, Control image, out Control dot, out Control underline)
    {
        dot = new Border { Width = 6, Height = 6, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, 5, 5, 0), IsHitTestVisible = false, IsVisible = false };
        dot.Res(Border.BackgroundProperty, Ui.Brush("amber"));
        var line = new Border { IsHitTestVisible = false, IsVisible = false };
        line.Res(Border.BackgroundProperty, Ui.Brush("cyan"));
        switch (panel.Edge)
        {
            case PanelEdge.Top:
                line.Height = 2;
                line.VerticalAlignment = VerticalAlignment.Top;
                break;
            case PanelEdge.Left:
                line.Width = 2;
                line.HorizontalAlignment = HorizontalAlignment.Left;
                break;
            case PanelEdge.Right:
                line.Width = 2;
                line.HorizontalAlignment = HorizontalAlignment.Right;
                break;
            default:
                line.Height = 2;
                line.VerticalAlignment = VerticalAlignment.Bottom;
                break;
        }
        underline = line;
        return new Panel { Children = { letter, image, dot, line } };
    }

    public void Detach()
    {
        Item.Changed -= OnChanged;
        ShellHost.IconsChanged -= OnChanged;
        _menus.Hide();
    }

    void OnChanged(object? sender, EventArgs e) => Refresh();

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        Refresh();
    }

    void Refresh()
    {
        var item = Item;
        var name = item.Name;
        var token = Classes.Contains("open") ? "cyan" : IsPointerOver ? "ink" : "ink-muted";
        var tint = this.BrushOf(token) is ISolidColorBrush b ? b.Color : Colors.Gray;
        _image.Source = TopLevel.GetTopLevel(this) is { } top ? TrayIcons.For(item, (int)IconSize, top.RenderScaling, tint) : null;
        _letter.Text = item.State == TrayItemState.Loading ? "…" : name.Length > 0 ? name[..1].ToUpperInvariant() : "?";
        _letter.IsVisible = _image.Source is null;
        Dot.IsVisible = item.Status == TrayItemStatus.NeedsAttention;
        Underline.IsVisible = Classes.Contains("open");
        Opacity = item.State == TrayItemState.NotResponding ? 0.5 : 1;
        var tip = Tip(item);
        ToolTip.SetTip(this, tip);
        Avalonia.Automation.AutomationProperties.SetName(this, tip);
    }

    /// <summary>What an item says about itself: its tooltip, else its name.</summary>
    public static string Tip(TrayItem item)
        => item.State == TrayItemState.NotResponding ? Strings.ShellTrayNotResponding(item.Name)
            : item.ToolTipTitle.Length > 0 ? item.ToolTipText.Length > 0 ? $"{item.ToolTipTitle}\n{item.ToolTipText}" : item.ToolTipTitle
            : item.Name;
}
