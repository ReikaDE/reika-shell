// SPDX-FileCopyrightText: 2026 ReikaDE contributors
// SPDX-License-Identifier: GPL-3.0-or-later

using Avalonia.Controls;
using Avalonia.Layout;
using Reika.Shell.Overview;
using Reika.UI.Controls;
using L = Reika.Localization.Localization;

namespace Reika.Shell.Panels;

/// <summary>The button beside the pager: opens the overview on its screen, as Meta+W does there.</summary>
sealed class OverviewButton : Button
{
    readonly PanelWindow _panel;

    public OverviewButton(PanelWindow panel)
    {
        _panel = panel;
        Name = "Overview";
        Classes.Add("tray");
        this.Res(ThemeProperty, "Reika.Shell.PanelButton");
        Width = 28;
        Height = 28;
        VerticalAlignment = VerticalAlignment.Center;
        HorizontalAlignment = HorizontalAlignment.Center;
        Content = new Icon { Glyph = "grid", Size = 16 };
        panel.PlaceTip(this);
        Bind(ToolTip.TipProperty, L.Observe(() => Strings.ShellOverviewTip));
        Bind(Avalonia.Automation.AutomationProperties.NameProperty, L.Observe(() => Strings.ShellOverviewName));
        Click += (_, _) => OverviewHost.Toggle(_panel.OutputName);
        OverviewHost.Changed += OnOverview;
        panel.Closed += (_, _) => OverviewHost.Changed -= OnOverview;
        OnOverview(null, EventArgs.Empty);
    }

    void OnOverview(object? sender, EventArgs e)
    {
        var open = OverviewHost.Output == _panel.OutputName;
        if (open == Classes.Contains("open"))
            return;
        Classes.Set("open", open);
        _panel.KeepShown(open);
    }
}
