// SPDX-FileCopyrightText: 2026 ReikaDE contributors
// SPDX-License-Identifier: GPL-3.0-or-later

using Avalonia.Markup.Xaml;
using Avalonia.Styling;

namespace Reika.Shell;

/// <summary>The shell's styles, over Reika's theme.</summary>
sealed class ShellStyles : Styles
{
    public ShellStyles() => AvaloniaXamlLoader.Load(this);
}
