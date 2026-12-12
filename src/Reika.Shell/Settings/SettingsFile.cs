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
}
