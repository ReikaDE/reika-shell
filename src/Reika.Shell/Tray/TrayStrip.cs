// SPDX-FileCopyrightText: 2026 ReikaDE contributors
// SPDX-License-Identifier: GPL-3.0-or-later

using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Reika.Services.Tray;
using Reika.Shell.Panels;
using Reika.Shell.Settings;
using Reika.UI.Controls;
using L = Reika.Localization.Localization;

namespace Reika.Shell.Tray;

/// <summary>
/// A panel's tray: the expander (only when items are hidden; with the amber
/// dot when one of them asks for attention), then the items shown in the
/// panel, in the order they came. 2 px apart.
/// </summary>
sealed class TrayStrip : StackPanel
{
    readonly PanelWindow _panel;
    readonly ShellTray _tray;
    readonly Button _expander;
    readonly Control _expanderDot;
    readonly Control _expanderLine;
    TrayOverflow? _overflow;

    public TrayStrip(PanelWindow panel, ShellTray tray)
    {
        _panel = panel;
        _tray = tray;
        Name = "Tray";
        Spacing = 2;
        Orientation = panel.Vertical ? Orientation.Vertical : Orientation.Horizontal;
        VerticalAlignment = VerticalAlignment.Center;
        HorizontalAlignment = HorizontalAlignment.Center;
        Margin = panel.Vertical ? new Thickness(0, 4) : new Thickness(4, 0);

        // The arrow points away from the panel's edge.
        var arrow = new Icon { Glyph = "arrow", Size = 16, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        arrow.RenderTransform = new RotateTransform(panel.Edge switch
        {
            PanelEdge.Top => 90,
            PanelEdge.Left => 0,
            PanelEdge.Right => 180,
            _ => -90,
        });
        _expander = new Button
        {
            Name = "TrayExpander",
            Width = TrayButton.Size,
            Height = TrayButton.Size,
            HorizontalContentAlignment = HorizontalAlignment.Stretch,
            VerticalContentAlignment = VerticalAlignment.Stretch,
            Content = TrayButton.Face(panel, new Panel(), arrow, out _expanderDot, out _expanderLine),
        };
        _expander.Classes.Add("tray");
        _expander.Res(ThemeProperty, "Reika.Shell.PanelButton");
        _expander.Bind(ToolTip.TipProperty, L.Observe(() => Strings.ShellTrayExpander));
        _expander.Bind(Avalonia.Automation.AutomationProperties.NameProperty, L.Observe(() => Strings.ShellTrayExpander));
        panel.PlaceTip(_expander);
        _expander.Click += (_, _) => ToggleOverflow();

        tray.Changed += OnChanged;
        ShellHost.SettingsChanged += OnChanged;
        panel.Closed += (_, _) =>
        {
            tray.Changed -= OnChanged;
            ShellHost.SettingsChanged -= OnChanged;
            foreach (var b in Children.OfType<TrayButton>())
                b.Detach();
        };
        Rebuild();
    }

    void OnChanged(object? sender, EventArgs e) => Rebuild();

    bool _rebuilding;

    void Rebuild()
    {
        // Detaching controls can raise events that change the tray again:
        // once this one is done.
        if (_rebuilding)
        {
            Avalonia.Threading.Dispatcher.UIThread.Post(Rebuild);
            return;
        }
        _rebuilding = true;
        try
        {
            RebuildNow();
        }
        finally
        {
            _rebuilding = false;
        }
    }

    void RebuildNow()
    {
        var buttons = Children.OfType<TrayButton>().ToDictionary(b => b.Item);
        var shown = _tray.Items.Where(i => ShellTray.PlaceOf(i) == TrayPlace.Panel).ToList();
        var hidden = _tray.Items.Where(i => ShellTray.PlaceOf(i) == TrayPlace.Overflow).ToList();
        Children.Clear();
        _expander.IsVisible = hidden.Count > 0 || _overflow is not null;
        _expanderDot.IsVisible = hidden.Any(i => i.Status == TrayItemStatus.NeedsAttention);
        Children.Add(_expander);
        foreach (var item in shown)
            Children.Add(buttons.TryGetValue(item, out var b) ? b : new TrayButton(_panel, item));
        foreach (var gone in buttons.Values.Where(b => !shown.Contains(b.Item)))
            gone.Detach();
        _overflow?.Refresh();
        IsVisible = Children.Count > 1 || _expander.IsVisible;
        _panel.Log($"tray: {string.Join(", ", shown.Select(ShellTray.KeyOf))}{(hidden.Count > 0 ? $"; hidden {string.Join(", ", hidden.Select(ShellTray.KeyOf))}" : "")}");
    }

    void ToggleOverflow()
    {
        if (_overflow is { } open)
        {
            open.Close();
            return;
        }
        var overflow = new TrayOverflow(_panel, _tray, _expander);
        _overflow = overflow;
        _expander.Classes.Add("open");
        _expanderLine.IsVisible = true;
        overflow.Closed += (_, _) =>
        {
            _overflow = null;
            _expander.Classes.Remove("open");
            _expanderLine.IsVisible = false;
            Rebuild();
        };
        overflow.Open();
    }
}
