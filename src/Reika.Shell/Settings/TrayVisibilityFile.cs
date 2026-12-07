// SPDX-FileCopyrightText: 2026 ReikaDE contributors
// SPDX-License-Identifier: GPL-3.0-or-later

using Reika.Config;

namespace Reika.Shell.Settings;

/// <summary>
/// Writes one tray item's visibility into the user's <c>shell.toml</c>,
/// under <c>[tray.visibility]</c>, keeping the rest of the file (comments
/// too) as it is.
/// </summary>
static class TrayVisibilityFile
{
    const string Section = "tray.visibility";

    public static string Name(TrayVisibility v) => v switch
    {
        TrayVisibility.Shown => "shown",
        TrayVisibility.Hidden => "hidden",
        TrayVisibility.Disabled => "disabled",
        _ => "auto",
    };

    /// <summary>Saves it in the user's layer (the last one).</summary>
    /// <exception cref="IOException">The file cannot be read or written.</exception>
    public static void Save(ConfigLayers layers, string id, TrayVisibility visibility)
        => SettingsFile.Save(layers, Section, id, Value(visibility));

    /// <summary>The file's text with the item's line set.</summary>
    public static string With(string text, string id, TrayVisibility visibility)
        => SettingsFile.With(text, Section, id, Value(visibility));

    static string Value(TrayVisibility visibility) => $"\"{Name(visibility)}\"";
}
