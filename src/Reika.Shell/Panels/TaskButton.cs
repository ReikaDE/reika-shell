// SPDX-FileCopyrightText: 2026 ReikaDE contributors
// SPDX-License-Identifier: GPL-3.0-or-later

using Reika.UI;
using Avalonia;
using Avalonia.Animation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Styling;
using Reika.Shell.Settings;
using Reika.Shell.Surfaces;
using L = Reika.Localization.Localization;

namespace Reika.Shell.Panels;

/// <summary>
/// One window, or a program's windows, in the task manager: the icon, the
/// title (or the program's name), the state line on the screen's edge, and
/// the count. Click: raise, or minimize the active window; a group opens
/// its popup. Middle click: close. Right click: the window's menu. Drag:
/// move it among the others.
/// </summary>
sealed class TaskButton : Button
{
    const double DragDistance = 6;

    readonly TaskBar _bar;
    readonly AppIcon _icon = new(22);
    // The window's title or its program's name.
    readonly TextBlock _label = new TextBlock { TextTrimming = TextTrimming.CharacterEllipsis, TextWrapping = TextWrapping.NoWrap, VerticalAlignment = VerticalAlignment.Center }.AsData();
    readonly Border _indicator = new();
    readonly Border _badge = new() { MinWidth = 14, Height = 14, Padding = new(3, 0), IsHitTestVisible = false };
    readonly TextBlock _count = new() { Classes = { "badge" } };
    readonly Animation _pulse;
    CancellationTokenSource? _pulsing;
    Point? _pressedAt;
    bool _dragging;

    public TaskButton(TaskBar bar, TaskEntry entry)
    {
        _bar = bar;
        Entry = entry;
        Classes.Add("task");
        // The key stays for the button's life: w:ID or g:APP.
        Name = "Task-" + entry.Key.Replace(':', '-');
        this.Res(ThemeProperty, "Reika.Shell.PanelButton");
        _badge.Child = _count;
        _badge.Res(Border.BackgroundProperty, Ui.Brush("magenta"));
        _badge.Res(Border.CornerRadiusProperty, "Reika.CornerRadius.RadiusSm");

        var edge = bar.Panel.Edge;
        var vertical = bar.Panel.Vertical;
        _indicator.HorizontalAlignment = edge switch { PanelEdge.Left => HorizontalAlignment.Left, PanelEdge.Right => HorizontalAlignment.Right, _ => HorizontalAlignment.Stretch };
        _indicator.VerticalAlignment = edge switch { PanelEdge.Top => VerticalAlignment.Top, PanelEdge.Bottom => VerticalAlignment.Bottom, _ => VerticalAlignment.Stretch };
        _indicator.Margin = vertical ? new Thickness(0, 8) : new Thickness(8, 0);
        if (vertical)
            _indicator.Width = 2;
        else
            _indicator.Height = 2;
        _indicator.IsHitTestVisible = false;

        var face = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, VerticalAlignment = VerticalAlignment.Center };
        face.Children.Add(_icon);
        face.Children.Add(_label);
        Content = face;
        HorizontalContentAlignment = HorizontalAlignment.Left;

        _pulse = new Animation
        {
            Duration = TimeSpan.FromMilliseconds(1200),
            IterationCount = IterationCount.Infinite,
            Easing = new Avalonia.Animation.Easings.SineEaseInOut(),
            Children =
            {
                new KeyFrame { Cue = new Cue(0), Setters = { new Setter(OpacityProperty, 1.0) } },
                new KeyFrame { Cue = new Cue(0.5), Setters = { new Setter(OpacityProperty, 0.35) } },
                new KeyFrame { Cue = new Cue(1), Setters = { new Setter(OpacityProperty, 1.0) } },
            },
        };

        bar.Panel.PlaceTip(this);
        Host = new Panel { Children = { this, _indicator, _badge } };
        Click += OnClick;
        AddHandler(PointerPressedEvent, OnPressed, Avalonia.Interactivity.RoutingStrategies.Tunnel);
        AddHandler(PointerReleasedEvent, OnReleased, Avalonia.Interactivity.RoutingStrategies.Tunnel);
        PointerMoved += OnMoved;
        Update(entry);
    }

    public TaskEntry Entry { get; private set; }

    /// <summary>The window IDs it stands for.</summary>
    public IReadOnlyList<long> Ids => Entry.Windows.Select(w => w.Id).ToList();

    /// <summary>The button with its indicator and badge over it: what the task bar lays out.</summary>
    public Panel Host { get; }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        // The glows need the theme, which it has only now.
        Update(Entry);
    }

    public void Update(TaskEntry entry)
    {
        Entry = entry;
        var panel = _bar.Panel;
        var iconOnly = panel.Vertical || !ShellHost.Settings.Labels;
        var name = entry.IsGroup ? AppName(entry.AppId) : entry.First.Title;
        _icon.Names = AppIcon.For(entry.First.Icon, entry.AppId);
        _label.Text = name;
        _label.IsVisible = !iconOnly;
        ToolTip.SetTip(this, name);
        Avalonia.Automation.AutomationProperties.SetName(this, name);

        if (panel.Vertical)
        {
            Height = 42;
            Width = double.NaN;
            MaxWidth = double.PositiveInfinity;
            Padding = default;
            HorizontalContentAlignment = HorizontalAlignment.Center;
        }
        else if (iconOnly)
        {
            Width = 44;
            Padding = default;
            HorizontalContentAlignment = HorizontalAlignment.Center;
        }
        else
        {
            Width = double.NaN;
            MaxWidth = 200;
            Padding = new Thickness(10, 0);
            HorizontalContentAlignment = HorizontalAlignment.Left;
        }

        Classes.Set("active", entry.Active);
        var attention = entry.Attention && !entry.Active;
        Classes.Set("attention", attention);
        _indicator.Res(Border.BackgroundProperty, Ui.Brush(entry.Active ? "cyan" : attention ? "amber" : "line-strong"));
        _indicator.Effect = entry.Active || attention ? Glow(entry.Active ? "cyan" : "amber") : null;
        Pulse(attention);

        _badge.IsVisible = entry.Windows.Count > 1;
        _count.Text = entry.Windows.Count.ToString(L.Culture);
        _badge.HorizontalAlignment = HorizontalAlignment.Left;
        _badge.VerticalAlignment = VerticalAlignment.Top;
        // At top 5, left 26 beside a label; at the right on icon-only buttons.
        _badge.Margin = iconOnly ? new Thickness(0, 5, 5, 0) : new Thickness(26, 5, 0, 0);
        _badge.HorizontalAlignment = iconOnly ? HorizontalAlignment.Right : HorizontalAlignment.Left;
    }

    /// <summary>CSS <c>0 0 8px</c> in a color token.</summary>
    DropShadowEffect? Glow(string token)
        => this.BrushOf(token) is ISolidColorBrush b ? new DropShadowEffect { OffsetX = 0, OffsetY = 0, BlurRadius = 8, Color = b.Color } : null;

    /// <summary>A program's name in the current language, else its app ID.</summary>
    public static string AppName(string appId)
        => ShellHost.Apps.ForAppId(appId)?.Name.For(L.Culture) ?? appId;

    void Pulse(bool on)
    {
        if (on == (_pulsing is not null))
            return;
        _pulsing?.Cancel();
        _pulsing = null;
        _indicator.Opacity = 1;
        if (on)
        {
            _pulsing = new CancellationTokenSource();
            _ = _pulse.RunAsync(_indicator, _pulsing.Token);
        }
    }

    void OnClick(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
    {
        if (_dragging)
            return;
        if (Entry.IsGroup)
        {
            _bar.ShowGroup(this);
            return;
        }
        _bar.Panel.Log($"toggle {Entry.First.Id}");
        // With the overview open, its window is wanted, not gone.
        if (Overview.OverviewHost.Output is not null)
        {
            Overview.OverviewHost.Close();
            ShellWindows.Activate(Entry.First);
            return;
        }
        ShellWindows.Toggle(Entry.First);
    }

    void OnPressed(object? sender, PointerPressedEventArgs e)
    {
        var point = e.GetCurrentPoint(this);
        _dragging = false;
        _pressedAt = point.Properties.IsLeftButtonPressed ? e.GetPosition(_bar) : null;
    }

    void OnMoved(object? sender, PointerEventArgs e)
    {
        if (_pressedAt is not { } start || !e.GetCurrentPoint(this).Properties.IsLeftButtonPressed)
            return;
        var at = e.GetPosition(_bar);
        if (!_dragging && Math.Abs(_bar.Panel.Vertical ? at.Y - start.Y : at.X - start.X) < DragDistance)
            return;
        if (!_dragging)
        {
            _dragging = true;
            Classes.Add("dragging");
            _bar.Panel.Log($"drag {Name}");
        }
        _bar.DragOver(this, at);
    }

    void OnReleased(object? sender, PointerReleasedEventArgs e)
    {
        switch (e.InitialPressMouseButton)
        {
            case MouseButton.Middle:
                _bar.Panel.Log($"close {string.Join(' ', Ids)}");
                foreach (var w in Entry.Windows)
                    ShellWindows.Close(w);
                e.Handled = true;
                break;
            case MouseButton.Right:
                _bar.ShowMenu(this);
                e.Handled = true;
                break;
            case MouseButton.Left when _dragging:
                Classes.Remove("dragging");
                _bar.Panel.Log($"dropped {Name}");
                // The click that follows the release is not a click.
                Avalonia.Threading.Dispatcher.UIThread.Post(() => _dragging = false);
                break;
        }
        _pressedAt = null;
    }

}
