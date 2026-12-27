// SPDX-FileCopyrightText: 2026 ReikaDE contributors
// SPDX-License-Identifier: GPL-3.0-or-later

using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Media;
using Reika.UI.Controls;

namespace Reika.Shell.Network;

/// <summary>
/// An on/off button of an applet (the design's <c>rk-qt</c>): a glyph, a
/// name, and the state in words. It shows what is, not what was asked:
/// a click only raises <see cref="Asked"/>.
/// </summary>
sealed class QuickToggle : ToggleButton
{
    readonly Icon _icon;
    readonly TextBlock _label = new() { FontWeight = FontWeight.SemiBold, FontSize = 13, LineHeight = 16, TextWrapping = TextWrapping.Wrap };
    readonly TextBlock _state = new() { FontSize = 12, LineHeight = 16, TextWrapping = TextWrapping.Wrap };

    public QuickToggle(string name, string glyph)
    {
        Name = name;
        this.Res(ThemeProperty, "Reika.Shell.QuickToggle");
        _icon = new Icon { Glyph = glyph, Size = 18, HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Left };
        _label.Res(TextBlock.ForegroundProperty, Ui.Brush("ink"));
        Content = new StackPanel
        {
            Spacing = 6,
            Children =
            {
                _icon,
                new StackPanel { Children = { _label, _state } },
            },
        };
    }

    public string? Glyph
    {
        set => _icon.Glyph = value;
    }

    /// <summary>A click: the user wants it on (true) or off.</summary>
    public event EventHandler<bool>? Asked;

    protected override void Toggle() => Asked?.Invoke(this, IsChecked != true);

    public void Set(string label, bool on, string state)
    {
        _label.Text = label;
        _state.Text = state;
        IsChecked = on;
        Avalonia.Automation.AutomationProperties.SetName(this, $"{label}, {state}");
    }
}
