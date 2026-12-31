// SPDX-FileCopyrightText: 2026 ReikaDE contributors
// SPDX-License-Identifier: GPL-3.0-or-later

using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Reika.UI;
using Reika.UI.Controls;

namespace Reika.Shell.Auth;

/// <summary>What the fingerprint reader does, in a line below the password; hidden without a reader.</summary>
sealed class FingerLine : StackPanel
{
    readonly Icon _icon = new() { Glyph = "fingerprint", Size = 16, VerticalAlignment = VerticalAlignment.Top };
    readonly TextBlock _text;

    public FingerLine(double textWidth)
    {
        _text = new() { FontSize = 12, LineHeight = 16, MaxWidth = textWidth, TextWrapping = TextWrapping.Wrap };
        Orientation = Orientation.Horizontal;
        Spacing = 8;
        IsVisible = false;
        Children.Add(_icon);
        Children.Add(_text);
    }

    public void Show(FingerState state, int left)
    {
        IsVisible = state != FingerState.None;
        _text.Text = state switch
        {
            FingerState.None => "",
            FingerState.Again => Strings.FingerAgain,
            FingerState.Missed => Strings.FingerWrong(left),
            FingerState.Resting => Strings.FingerResting,
            FingerState.Unavailable => Strings.FingerUnavailable,
            FingerState.Off => Strings.FingerOff,
            _ => Strings.FingerReady,
        };
        var wrong = state is FingerState.Missed or FingerState.Off;
        _text.Res(TextBlock.ForegroundProperty, Ui.Brush(wrong ? "danger" : state == FingerState.Again ? "amber" : "ink-muted"));
        _icon.Res(Icon.ForegroundProperty, Ui.Brush(wrong ? "danger" : state switch
        {
            FingerState.Ready => "cyan",
            FingerState.Again => "amber",
            _ => "ink-muted",
        }));
        AutomationProperties.SetLiveSetting(_text, wrong ? AutomationLiveSetting.Assertive : AutomationLiveSetting.Polite);
    }
}
