// SPDX-FileCopyrightText: 2026 ReikaDE contributors
// SPDX-License-Identifier: GPL-3.0-or-later

using Reika.UI;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Reika.Shell.Settings;
using Reika.Shell.Surfaces;
using Reika.UI.Controls;
using L = Reika.Localization.Localization;

namespace Reika.Shell.Panels;

/// <summary>
/// A group's windows, opened from its button away from the panel's edge:
/// the program and the count, then one card per window with its title and
/// a sketch of it. A card raises its window; Escape or a click elsewhere
/// closes it.
/// </summary>
sealed class TaskGroupPopup
{
    // The sketch's lines: widths in percent, as the design draws them.
    static readonly int[][] Sketches = [[70, 40, 85, 55], [50, 90, 30, 65], [80, 60, 45, 75], [40, 75, 90, 35]];

    readonly TaskBar _bar;
    readonly Popup _popup;
    readonly TextBlock _title = new() { Classes = { "label" }, VerticalAlignment = VerticalAlignment.Center };
    readonly AppIcon _icon = new(16);
    readonly StackPanel _list = new() { Spacing = 8 };

    public TaskGroupPopup(TaskBar bar, TaskButton button)
    {
        _bar = bar;
        Button = button;
        var edge = bar.Panel.Edge;
        _list.Orientation = bar.Panel.Vertical ? Orientation.Vertical : Orientation.Horizontal;
        var head = new DockPanel { Margin = new Thickness(0, 0, 0, 8) };
        DockPanel.SetDock(_icon, Dock.Right);
        _icon.Opacity = 0.7;
        head.Children.Add(_icon);
        head.Children.Add(_title);
        var body = new StackPanel { Children = { head, _list } };
        var frame = new ChamferBorder
        {
            Name = "GroupPopup",
            Padding = new Thickness(12),
            MinWidth = 260,
            Child = body,
            Focusable = true,
        };
        frame.Res(ChamferBorder.BackgroundProperty, Ui.Brush("surface-200"));
        frame.Res(ChamferBorder.EdgeBrushProperty, Ui.Brush("line"));
        frame.Res(ChamferBorder.ChamferProperty, "Reika.Radius.Chamfer");
        frame.KeyDown += (_, e) =>
        {
            if (e.Key == Key.Escape)
            {
                Close();
                e.Handled = true;
            }
        };
        _popup = new Popup
        {
            Child = frame,
            PlacementTarget = button,
            Placement = edge switch
            {
                PanelEdge.Top => PlacementMode.BottomEdgeAlignedLeft,
                PanelEdge.Left => PlacementMode.RightEdgeAlignedTop,
                PanelEdge.Right => PlacementMode.LeftEdgeAlignedTop,
                _ => PlacementMode.TopEdgeAlignedLeft,
            },
            HorizontalOffset = edge switch { PanelEdge.Left => 8, PanelEdge.Right => -8, _ => 0 },
            VerticalOffset = edge switch { PanelEdge.Top => 8, PanelEdge.Bottom => -8, _ => 0 },
            IsLightDismissEnabled = true,
        };
        _popup.Opened += (_, _) =>
        {
            frame.Focus();
            bar.Panel.KeysTo(frame);
            Ui.CloseWithWindow(_popup);
            bar.Panel.Log($"group opened: {button.Entry.AppId}");
        };
        _popup.Closed += (_, _) =>
        {
            button.Classes.Remove("open");
            bar.Panel.PopupClosed();
            ((ISetLogicalParent)_popup).SetParent(null);
            bar.Panel.Log("group closed");
            Closed?.Invoke(this, EventArgs.Empty);
        };
        Refresh();
    }

    public TaskButton Button { get; }

    public event EventHandler? Closed;

    public void Open()
    {
        Button.Classes.Add("open");
        _bar.Panel.PopupOpened();
        ((ISetLogicalParent)_popup).SetParent(_bar);
        _popup.IsOpen = true;
    }

    public void Close() => _popup.IsOpen = false;

    /// <summary>Shows the group as it is now.</summary>
    public void Refresh()
    {
        var entry = Button.Entry;
        var name = TaskButton.AppName(entry.AppId);
        _title.Text = Strings.ShellGroupTitle(name, entry.Windows.Count);
        _icon.Names = AppIcon.For(entry.First.Icon, entry.AppId);
        _list.Children.Clear();
        for (var i = 0; i < entry.Windows.Count; i++)
            _list.Children.Add(Card(entry.Windows[i], Sketches[i % Sketches.Length]));
    }

    Control Card(ShellToplevel window, int[] sketch)
    {
        var icon = new AppIcon(14) { Names = AppIcon.For(window.Icon, window.AppId) };
        var title = new TextBlock
        {
            Text = window.Title,
            FontSize = 12,
            LineHeight = 16,
            TextTrimming = TextTrimming.CharacterEllipsis,
            VerticalAlignment = VerticalAlignment.Center,
        }.AsData();
        var top = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6, Margin = new Thickness(8, 6), Children = { icon, title } };
        var view = new Canvas { Height = 84, Margin = new Thickness(6, 0, 6, 6), ClipToBounds = true };
        view.Res(Panel.BackgroundProperty, Ui.Brush("surface-000"));
        const double ViewWidth = 150 - 12;
        for (var j = 0; j < sketch.Length; j++)
        {
            var line = new Border { Height = 3, Width = (ViewWidth - 8) * sketch[j] / 100.0, Opacity = j == 0 ? 0.6 : 1 };
            line.Res(Border.BackgroundProperty, Ui.Brush(j == 0 ? "cyan" : "line"));
            Canvas.SetLeft(line, 8);
            Canvas.SetTop(line, 10 + j * 12);
            view.Children.Add(line);
        }
        var card = new Button
        {
            Name = $"Card-{window.Id}",
            Width = 150,
            Padding = default,
            Content = new StackPanel { Children = { top, view } },
            HorizontalContentAlignment = HorizontalAlignment.Stretch,
        };
        card.Classes.Add("card");
        card.Classes.Set("current", TaskFocus.IsActive(window));
        card.Res(StyledElement.ThemeProperty, "Reika.Shell.PanelButton");
        card.Res(Avalonia.Controls.Primitives.TemplatedControl.BackgroundProperty, Ui.Brush("surface-300"));
        Avalonia.Automation.AutomationProperties.SetName(card, window.Title);
        card.Click += (_, _) =>
        {
            _bar.Panel.Log($"activate {window.Id}");
            ShellWindows.Activate(window);
            Close();
        };
        return card;
    }
}
