// SPDX-FileCopyrightText: 2026 ReikaDE contributors
// SPDX-License-Identifier: GPL-3.0-or-later

using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.LogicalTree;
using Reika.Shell.Settings;
using Reika.UI.Controls;
using L = Reika.Localization.Localization;

namespace Reika.Shell.Panels;

/// <summary>
/// An applet from the panel (the design's <c>AppletPopup</c>): a popup at
/// the panel's end corner beside its button, closed by Escape, ×, or a
/// click outside. It holds the keyboard while open.
/// </summary>
abstract class ShellApplet
{
    readonly Popup _popup;
    readonly string _logName;
    Button? _settings;
    Button? _gear;

    protected ShellApplet(PanelWindow panel, Control at, string name, string icon, double width, Func<string> title, string logName)
    {
        Panel = panel;
        _logName = logName;
        Applet = new AppletPopup { Name = name, Icon = icon, Width = width, Focusable = true };
        Applet.Bind(HeaderedContentControl.HeaderProperty, L.Observe(title));
        Applet.CloseRequested += (_, _) => Close();
        Applet.KeyDown += (_, e) =>
        {
            if (e.Key == Key.Escape)
            {
                Close();
                e.Handled = true;
            }
        };
        _popup = new Popup
        {
            Child = Applet,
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
            Applet.Focus();
            panel.KeysTo(Applet);
            Ui.CloseWithWindow(_popup);
            OnOpened();
            panel.Log($"{_logName} opened");
        };
        _popup.Closed += (_, _) =>
        {
            OnClosed();
            panel.PopupClosed();
            ((ISetLogicalParent)_popup).SetParent(null);
            panel.Log($"{_logName} closed");
            Closed?.Invoke(this, EventArgs.Empty);
        };
    }

    protected PanelWindow Panel { get; }

    protected AppletPopup Applet { get; }

    public bool IsOpen => _popup.IsOpen;

    public event EventHandler? Closed;

    public void Open()
    {
        if (_settings is not null)
            Applet.Footer = SettingsApp.Installed ? _settings : null;
        if (_gear is not null)
            Applet.Actions = SettingsApp.Installed ? _gear : null;
        Panel.PopupOpened();
        ((ISetLogicalParent)_popup).SetParent(Panel);
        _popup.IsOpen = true;
    }

    public void Close() => _popup.IsOpen = false;

    /// <summary>A link to a page of the settings app in the footer, while the app is there.</summary>
    protected void SettingsLink(string name, string page, Func<string> label)
        => _settings = SettingsApp.Link(name, page, label, Close);

    /// <summary>The same as a gear in the header, for an applet that needs its footer.</summary>
    protected void SettingsGear(string name, string page, Func<string> label)
    {
        _gear = Ui.HeaderButton(name, "settings", label);
        _gear.Click += (_, _) =>
        {
            Close();
            SettingsApp.Open(page);
        };
    }

    /// <summary>Shown: start following what it shows.</summary>
    protected virtual void OnOpened()
    {
    }

    /// <summary>Gone: stop following.</summary>
    protected virtual void OnClosed()
    {
    }
}
