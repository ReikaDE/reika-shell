// SPDX-FileCopyrightText: 2026 ReikaDE contributors
// SPDX-License-Identifier: GPL-3.0-or-later

using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Reika.Shell.Surfaces;
using L = Reika.Localization.Localization;

namespace Reika.Shell.Panels;

/// <summary>
/// The panel's first button: 麗 in magenta. It opens the launcher (part 4);
/// the compositor's launcher shortcut on this panel's screen does the same.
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
        ShellWindows.LauncherRequested += OnRequested;
        panel.Closed += (_, _) => ShellWindows.LauncherRequested -= OnRequested;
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

    void OnRequested(object? sender, string output)
    {
        if (output == _panel.OutputName)
            Toggle();
    }

    // The launcher itself is part 4; until then the button only shows the state.
    void Toggle() => IsOpen = !IsOpen;
}
