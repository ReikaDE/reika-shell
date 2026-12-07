// SPDX-FileCopyrightText: 2026 ReikaDE contributors
// SPDX-License-Identifier: GPL-3.0-or-later

using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using L = Reika.Localization.Localization;

namespace Reika.Shell.Panels;

/// <summary>
/// The panel's first button: 麗 in magenta. It opens the launcher on its
/// screen, as Meta does there, and shows while it is open.
/// </summary>
sealed class LauncherButton : Button
{
    // Reika's mark, not a word: the same in every language.
    const string Mark = "麗";

    readonly PanelWindow _panel;

    public LauncherButton(PanelWindow panel)
    {
        _panel = panel;
        Name = "Launcher";
        Classes.Add("launch");
        this.Res(ThemeProperty, "Reika.Shell.PanelButton");
        var glyph = new TextBlock
        {
            Text = Mark,
            FontSize = 20,
            // Room for the whole glyph: it comes from the CJK font, taller
            // than the line the UI font measures, and the glow draws only
            // inside the text's box.
            LineHeight = 30,
            Padding = new Avalonia.Thickness(4, 0),
            FontWeight = FontWeight.Bold,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
        };
        glyph.Res(EffectProperty, "Reika.Effect.GlowMagenta");
        Content = glyph;
        if (panel.Vertical)
            Height = 44;
        else
            Width = 44;
        panel.PlaceTip(this);
        Bind(ToolTip.TipProperty, L.Observe(() => Strings.ShellLauncher));
        Bind(Avalonia.Automation.AutomationProperties.NameProperty, L.Observe(() => Strings.ShellLauncher));
        Click += (_, _) => Toggle();
        ShellHost.LauncherChanged += OnLauncher;
        panel.Closed += (_, _) => ShellHost.LauncherChanged -= OnLauncher;
        IsOpen = ShellHost.LauncherOutput == panel.OutputName;
    }

    /// <summary>Whether the launcher it opens is shown.</summary>
    public bool IsOpen
    {
        get => Classes.Contains("open");
        set
        {
            if (value == IsOpen)
                return;
            Classes.Set("open", value);
            _panel.KeepShown(value);
            _panel.Log(value ? "launcher opened" : "launcher closed");
        }
    }

    void OnLauncher(object? sender, EventArgs e) => IsOpen = ShellHost.LauncherOutput == _panel.OutputName;

    void Toggle() => ShellHost.ToggleLauncher(_panel.OutputName);
}
