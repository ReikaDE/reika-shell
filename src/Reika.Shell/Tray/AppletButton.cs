// SPDX-FileCopyrightText: 2026 ReikaDE contributors
// SPDX-License-Identifier: GPL-3.0-or-later

using Avalonia.Controls;
using Avalonia.Layout;
using Reika.Shell.Panels;
using Reika.UI.Controls;

namespace Reika.Shell.Tray;

/// <summary>
/// One of Reika's own tray items, after other programs' items: a glyph
/// with an optional amber dot, and an applet it opens and closes.
/// </summary>
abstract class AppletButton : Button
{
    readonly Control _underline;
    ShellApplet? _applet;
    // When the applet closed. A click on the button closes it by light
    // dismiss on the press; the click that follows must not open it again.
    long _closedAt = -1000;

    protected AppletButton(PanelWindow panel, string name, string glyph)
    {
        Panel = panel;
        Name = name;
        Glyph = new Icon { Glyph = glyph, Size = TrayButton.IconSize, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        Classes.Add("tray");
        this.Res(ThemeProperty, "Reika.Shell.PanelButton");
        Width = Height = TrayButton.Size;
        HorizontalContentAlignment = HorizontalAlignment.Stretch;
        VerticalContentAlignment = VerticalAlignment.Stretch;
        VerticalAlignment = VerticalAlignment.Center;
        HorizontalAlignment = HorizontalAlignment.Center;
        Content = TrayButton.Face(panel, new Panel(), Glyph, out var dot, out _underline);
        Dot = dot;
        Dot.IsVisible = false;
        panel.PlaceTip(this);
        Click += (_, _) => Toggle();
        panel.Closed += (_, _) =>
        {
            _applet?.Close();
            Detach();
        };
    }

    protected PanelWindow Panel { get; }

    protected Icon Glyph { get; }

    protected Control Dot { get; }

    /// <summary>The applet, while it is open.</summary>
    protected ShellApplet? Open => _applet;

    /// <summary>Its applet, made each time it opens.</summary>
    protected abstract ShellApplet CreateApplet();

    /// <summary>The panel went: stop following services.</summary>
    protected abstract void Detach();

    protected virtual void OnAppletOpening()
    {
    }

    protected virtual void OnAppletClosed()
    {
    }

    /// <summary>Sets the tooltip and the name screen readers say.</summary>
    protected void Describe(string tip)
    {
        ToolTip.SetTip(this, tip);
        Avalonia.Automation.AutomationProperties.SetName(this, tip);
    }

    public void Toggle()
    {
        if (_applet is { } open)
        {
            open.Close();
            return;
        }
        if (Environment.TickCount64 - _closedAt < 300)
            return;
        var applet = CreateApplet();
        _applet = applet;
        Classes.Add("open");
        _underline.IsVisible = true;
        applet.Closed += (_, _) =>
        {
            _applet = null;
            _closedAt = Environment.TickCount64;
            Classes.Remove("open");
            _underline.IsVisible = false;
            OnAppletClosed();
        };
        OnAppletOpening();
        applet.Open();
    }
}
