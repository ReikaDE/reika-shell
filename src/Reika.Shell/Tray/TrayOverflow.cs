// SPDX-FileCopyrightText: 2026 ReikaDE contributors
// SPDX-License-Identifier: GPL-3.0-or-later

using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Reika.Services.Tray;
using Reika.Shell.Panels;
using Reika.Shell.Settings;
using Reika.UI.Controls;
using L = Reika.Localization.Localization;

namespace Reika.Shell.Tray;

/// <summary>
/// "Status and notifications": the hidden items in two columns, opened from
/// the expander at the tray's end. A row acts as the item would in the
/// panel. Its settings list every item with its visibility; its pin keeps
/// it open when the pointer goes elsewhere.
/// </summary>
sealed class TrayOverflow
{
    readonly PanelWindow _panel;
    readonly ShellTray _tray;
    readonly Popup _popup;
    readonly AppletPopup _applet;
    readonly Button _settingsButton;
    readonly Button _pinButton;
    readonly TrayMenus _menus;
    bool _settings;
    bool _pinned;
    bool _closing;
    bool _holding;

    public TrayOverflow(PanelWindow panel, ShellTray tray, Control at)
    {
        _panel = panel;
        _tray = tray;
        _menus = new TrayMenus(panel, stands: at);
        _settingsButton = HeaderButton("TraySettings", "settings", () => Strings.ShellTraySettings);
        _settingsButton.Click += (_, _) =>
        {
            _settings = !_settings;
            _settingsButton.Classes.Set("on", _settings);
            Refresh();
        };
        _pinButton = HeaderButton("TrayPin", "pin", () => Strings.ShellTrayPin);
        _pinButton.Click += (_, _) => Pin(!_pinned);
        _applet = new AppletPopup
        {
            Name = "TrayOverflow",
            Icon = "apps",
            Actions = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 4, Children = { _settingsButton, _pinButton } },
            MinWidth = 300,
            Focusable = true,
        };
        _applet.Bind(HeaderedContentControl.HeaderProperty, L.Observe(() => Strings.ShellTrayOverflow));
        _applet.CloseRequested += (_, _) => Close();
        _applet.KeyDown += (_, e) =>
        {
            if (e.Key == Key.Escape)
            {
                Close();
                e.Handled = true;
            }
        };
        _popup = new Popup
        {
            Child = _applet,
            PlacementTarget = at,
            Placement = panel.Edge switch
            {
                PanelEdge.Top => PlacementMode.BottomEdgeAlignedRight,
                PanelEdge.Left => PlacementMode.RightEdgeAlignedBottom,
                PanelEdge.Right => PlacementMode.LeftEdgeAlignedBottom,
                _ => PlacementMode.TopEdgeAlignedRight,
            },
            HorizontalOffset = panel.Edge switch { PanelEdge.Left => 8, PanelEdge.Right => -8, _ => 0 },
            VerticalOffset = panel.Edge switch { PanelEdge.Top => 8, PanelEdge.Bottom => -8, _ => 0 },
            IsLightDismissEnabled = true,
        };
        _popup.Opened += (_, _) =>
        {
            if (_holding)
            {
                _applet.Focus();
                _panel.KeysTo(_applet);
            }
            Ui.CloseWithWindow(_popup);
            _panel.Log("tray overflow opened");
        };
        _popup.Closed += (_, _) =>
        {
            Hold(false);
            ((ISetLogicalParent)_popup).SetParent(null);
            if (_pinned && !_closing)
            {
                // Closed by the compositor (a press elsewhere) while pinned: again, without the keyboard.
                Dispatcher.UIThread.Post(() => Show(false));
                return;
            }
            _panel.Log("tray overflow closed");
            Closed?.Invoke(this, EventArgs.Empty);
        };
        Refresh();
    }

    public event EventHandler? Closed;

    public void Open() => Show(true);

    public void Close()
    {
        _closing = true;
        _menus.Hide();
        _popup.IsOpen = false;
    }

    void Show(bool keyboard)
    {
        Hold(keyboard);
        ((ISetLogicalParent)_popup).SetParent(_panel);
        _popup.IsOpen = true;
    }

    void Hold(bool on)
    {
        if (on == _holding)
            return;
        _holding = on;
        if (on)
            _panel.PopupOpened();
        else
            _panel.PopupClosed();
    }

    void Pin(bool on)
    {
        _pinned = on;
        _popup.IsLightDismissEnabled = !on;
        _pinButton.Classes.Set("on", on);
        _panel.Log(on ? "tray overflow pinned" : "tray overflow unpinned");
    }

    /// <summary>Shows the items as they are now.</summary>
    public void Refresh()
    {
        if (_settings)
        {
            var list = new StackPanel { Spacing = 4 };
            foreach (var item in _tray.Items)
                list.Children.Add(SettingsRow(item));
            if (_tray.Items.Count == 0)
                list.Children.Add(new TextBlock { Classes = { "muted" }, Text = Strings.ShellTrayNoItems });
            _applet.Content = list;
            return;
        }
        var hidden = _tray.Items.Where(i => ShellTray.PlaceOf(i) == TrayPlace.Overflow).ToList();
        var grid = new UniformGrid { Columns = 2, Name = "TrayHidden" };
        foreach (var item in hidden)
            grid.Children.Add(Row(item));
        _applet.Content = hidden.Count > 0 ? grid : new TextBlock { Classes = { "muted" }, Text = Strings.ShellTrayNothingHidden };
    }

    Control Row(TrayItem item)
    {
        var image = new Panels.IconView { Width = 16, Height = 16, VerticalAlignment = VerticalAlignment.Center };
        var title = new TextBlock { Text = item.Title.Length > 0 ? item.Title : item.Name, TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center };
        var row = new Button
        {
            Name = "TrayRow-" + ShellTray.KeyOf(item),
            Padding = new Thickness(12),
            HorizontalAlignment = HorizontalAlignment.Stretch,
            HorizontalContentAlignment = HorizontalAlignment.Left,
            Content = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Children = { image, title } },
        };
        row.Res(StyledElement.ThemeProperty, "Reika.Shell.PanelButton");
        row.AttachedToVisualTree += (_, _) =>
        {
            var tint = row.BrushOf("ink") is ISolidColorBrush b ? b.Color : Colors.White;
            image.Source = TrayIcons.For(item, 16, TopLevel.GetTopLevel(row)?.RenderScaling ?? 1, tint);
        };
        ToolTip.SetTip(row, TrayButton.Tip(item));
        Avalonia.Automation.AutomationProperties.SetName(row, TrayButton.Tip(item));
        row.Click += (_, _) => Log.Run(_menus.ActivateAsync(item, row), "tray");
        row.AddHandler(InputElement.PointerReleasedEvent, (_, e) =>
        {
            if (e.InitialPressMouseButton == MouseButton.Right)
                Log.Run(_menus.OpenAsync(item, row), "tray");
            else if (e.InitialPressMouseButton == MouseButton.Middle)
                Log.Run(_menus.SecondaryActivateAsync(item, row), "tray");
        }, RoutingStrategies.Bubble, handledEventsToo: true);
        return row;
    }

    Control SettingsRow(TrayItem item)
    {
        var key = ShellTray.KeyOf(item);
        var choices = new (TrayVisibility Value, string Text)[]
        {
            (TrayVisibility.Auto, Strings.ShellTrayAuto),
            (TrayVisibility.Shown, Strings.ShellTrayShown),
            (TrayVisibility.Hidden, Strings.ShellTrayHidden),
            (TrayVisibility.Disabled, Strings.ShellTrayDisabled),
        };
        var box = new ComboBox
        {
            Name = "TrayVisibility-" + key,
            Width = 190,
            ItemsSource = choices.Select(c => c.Text).ToList(),
            SelectedIndex = Array.FindIndex(choices, c => c.Value == ShellHost.Settings.TrayVisibilityOf(key)),
        };
        var name = item.Title.Length > 0 ? item.Title : item.Name;
        Avalonia.Automation.AutomationProperties.SetName(box, name);
        box.SelectionChanged += (_, _) =>
        {
            // Only the user's choice: not a box being taken down.
            if (box.SelectedIndex >= 0 && box.IsAttachedToVisualTree())
                ShellHost.SetTrayVisibility(key, choices[box.SelectedIndex].Value);
        };
        DockPanel.SetDock(box, Dock.Right);
        return new DockPanel
        {
            Children =
            {
                box,
                new TextBlock { Text = name, TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 12, 0) },
            },
        };
    }

    static Button HeaderButton(string name, string glyph, Func<string> tip)
    {
        var button = new Button { Name = name, Content = new Icon { Glyph = glyph, Size = 14 } };
        button.Res(StyledElement.ThemeProperty, "Reika.HeaderButton");
        button.Bind(ToolTip.TipProperty, L.Observe(tip));
        button.Bind(Avalonia.Automation.AutomationProperties.NameProperty, L.Observe(tip));
        return button;
    }
}
