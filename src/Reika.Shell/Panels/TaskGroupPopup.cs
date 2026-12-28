// SPDX-FileCopyrightText: 2026 ReikaDE contributors
// SPDX-License-Identifier: GPL-3.0-or-later

using Reika.UI;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Layout;
using Reika.Shell.Settings;
using Reika.Shell.Surfaces;
using Reika.UI.Controls;
using L = Reika.Localization.Localization;

namespace Reika.Shell.Panels;

/// <summary>
/// A group's windows, opened from its button away from the panel's edge:
/// the program and the count, then one card per window with its title and
/// a live picture of it. A card raises its window; Escape or a click
/// elsewhere closes it.
/// </summary>
sealed class TaskGroupPopup
{
    readonly TaskBar _bar;
    readonly Popup _popup;
    readonly TextBlock _title = new() { Classes = { "label" }, VerticalAlignment = VerticalAlignment.Center };
    readonly AppIcon _icon = new(16);
    // A popup is at most 800 x 600: more windows go on in the next row (or
    // column), and more than fit then scroll.
    readonly WrapPanel _list = new() { ItemSpacing = 8, LineSpacing = 8 };
    readonly Dictionary<long, GroupCard> _cards = [];

    public TaskGroupPopup(TaskBar bar, TaskButton button)
    {
        _bar = bar;
        Button = button;
        var edge = bar.Panel.Edge;
        var vertical = bar.Panel.Vertical;
        _list.Orientation = vertical ? Orientation.Vertical : Orientation.Horizontal;
        // It reaches the popup's edge, or it would cut off the active card's glow.
        _list.Margin = new Thickness(12, 8, 12, 12);
        var scroll = new ScrollViewer
        {
            Content = _list,
            Margin = new Thickness(-12, -8, -12, -12),
            HorizontalScrollBarVisibility = vertical ? ScrollBarVisibility.Auto : ScrollBarVisibility.Disabled,
            VerticalScrollBarVisibility = vertical ? ScrollBarVisibility.Disabled : ScrollBarVisibility.Auto,
        };
        var head = new DockPanel { Margin = new Thickness(0, 0, 0, 8) };
        DockPanel.SetDock(_icon, Dock.Right);
        _icon.Opacity = 0.7;
        head.Children.Add(_icon);
        head.Children.Add(_title);
        DockPanel.SetDock(head, Dock.Top);
        var body = new DockPanel { Children = { head, scroll } };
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
        // The cards stay: a new one's picture would flicker with every title.
        foreach (var (id, card) in _cards.Where(c => entry.Windows.All(w => w.Id != c.Key)).ToList())
        {
            _cards.Remove(id);
            _list.Children.Remove(card);
        }
        for (var i = 0; i < entry.Windows.Count; i++)
        {
            var window = entry.Windows[i];
            if (!_cards.TryGetValue(window.Id, out var card))
            {
                _cards[window.Id] = card = new GroupCard(_bar.Panel, window, i);
                card.Click += (_, _) => Choose(card.Window);
            }
            else
            {
                card.Update(window);
            }
            if (i < _list.Children.Count && _list.Children[i] == card)
                continue;
            _list.Children.Remove(card);
            _list.Children.Insert(i, card);
        }
    }

    void Choose(ShellToplevel window)
    {
        _bar.Panel.Log($"activate {window.Id}");
        ShellWindows.Activate(window);
        Close();
    }
}
