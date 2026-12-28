// SPDX-FileCopyrightText: 2026 ReikaDE contributors
// SPDX-License-Identifier: GPL-3.0-or-later

using Reika.Config;

namespace Reika.Shell.Settings;

/// <summary>
/// Changes one key of the user's <c>shell.toml</c> with
/// <see cref="ConfigEditor"/>, keeping the rest of the file (comments too)
/// as it is: what the shell saves when something is changed from the panel
/// or the launcher.
/// </summary>
static class SettingsFile
{
    /// <summary>Sets the key in the user's layer (the last one).</summary>
    /// <param name="value">TOML text, from <see cref="ConfigEditor.String"/> and the others.</param>
    /// <exception cref="IOException">The file cannot be read or written.</exception>
    /// <exception cref="ConfigException">The file has a mistake, so it is left as it is.</exception>
    public static void Save(ConfigLayers layers, string section, string key, string value)
    {
        if (layers.Paths.Count < 2)
            throw new IOException("no user settings folder");
        ConfigEditor.Set(layers.Paths[^1], section, key, value);
    }

    /// <summary>
    /// Writes the desktops into the user's <c>config.toml</c> of the
    /// compositor, in one write, so it never reads half of the change. A
    /// desktop without a name has an empty one; those at the end are left out.
    /// </summary>
    /// <inheritdoc cref="Save" path="/exception"/>
    public static void SaveDesktops(ConfigLayers layers, IReadOnlyList<string> names)
    {
        if (layers.Paths.Count < 2)
            throw new IOException("no user settings folder");
        var path = layers.Paths[^1];
        var last = names.Count;
        while (last > 0 && names[last - 1].Length == 0)
            last--;
        ConfigEditor.Edit(path, text => ConfigEditor.With(
            ConfigEditor.With(text, "desktops", "count", ConfigEditor.Integer(names.Count), path),
            "desktops", "names", ConfigEditor.Array(names.Take(last)), path));
    }
}
