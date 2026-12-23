// SPDX-FileCopyrightText: 2026 ReikaDE contributors
// SPDX-License-Identifier: GPL-3.0-or-later

using Avalonia;
using Avalonia.Controls;
using Avalonia.Input.Platform;
using Avalonia.Layout;
using Avalonia.Media;
using Reika.UI;
using Reika.UI.Controls;

namespace Reika.Shell.Network;

/// <summary>A note that something needs a command in a terminal, which can be copied. The shell does not run it.</summary>
sealed class CommandNote : ChamferBorder
{
    readonly TextBlock _why = new() { Name = "NoteText", FontSize = 12, LineHeight = 16, TextWrapping = TextWrapping.Wrap };
    readonly TextBlock _command = new TextBlock { Name = "NoteCommand", Classes = { "mono" }, FontSize = 11, LineHeight = 16, TextWrapping = TextWrapping.Wrap }.AsData();
    readonly Button _copy = new() { Name = "NoteCopy", Classes = { "ghost", "small" }, HorizontalAlignment = HorizontalAlignment.Left };
    Func<string>? _text;
    bool _copied;

    public CommandNote()
    {
        Padding = new Thickness(12, 8);
        AccentSide = AccentSide.Left;
        AccentThickness = 2;
        this.Res(AccentBrushProperty, Ui.Brush("amber"));
        this.Res(BackgroundProperty, Ui.Brush("surface-300"));
        _copy.Click += (_, _) => Log.Run(CopyAsync(), "copy");
        Child = new StackPanel { Spacing = 4, Children = { _why, _command, _copy } };
    }

    async Task CopyAsync()
    {
        if (TopLevel.GetTopLevel(this)?.Clipboard is not { } clipboard)
            return;
        await clipboard.SetTextAsync(_command.Text ?? "");
        _copied = true;
        Refresh();
    }

    public void Show(Func<string> why, string command)
    {
        _text = why;
        _command.Text = command;
        _copied = false;
        IsVisible = true;
        Refresh();
    }

    public void Refresh()
    {
        _why.Text = _text?.Invoke();
        _copy.Content = _copied ? Strings.NetworkCopied : Strings.NetworkCopy;
    }
}
