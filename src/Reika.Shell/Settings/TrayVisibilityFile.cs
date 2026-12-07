// SPDX-FileCopyrightText: 2026 ReikaDE contributors
// SPDX-License-Identifier: GPL-3.0-or-later

using System.Text;
using Reika.Config;

namespace Reika.Shell.Settings;

/// <summary>
/// Writes one tray item's visibility into the user's <c>shell.toml</c>,
/// under <c>[tray.visibility]</c>, keeping the rest of the file (comments
/// too) as it is.
/// </summary>
static class TrayVisibilityFile
{
    const string Section = "[tray.visibility]";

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
    {
        if (layers.Paths.Count < 2)
            throw new IOException("no user settings folder");
        var path = layers.Paths[^1];
        var text = File.Exists(path) ? File.ReadAllText(path) : "";
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        ConfigFiles.WriteAtomic(path, With(text, id, visibility));
    }

    /// <summary>The file's text with the item's line set.</summary>
    public static string With(string text, string id, TrayVisibility visibility)
    {
        var line = $"{Quote(id)} = \"{Name(visibility)}\"";
        var lines = text.Length == 0 ? new List<string>() : text.Replace("\r\n", "\n", StringComparison.Ordinal).Split('\n').ToList();
        if (lines.Count > 0 && lines[^1].Length == 0)
            lines.RemoveAt(lines.Count - 1);
        var start = lines.FindIndex(l => l.Trim() == Section);
        if (start < 0)
        {
            if (lines.Count == 0)
                lines.Add("version = 1");
            lines.Add("");
            lines.Add(Section);
            lines.Add(line);
            return string.Join('\n', lines) + "\n";
        }
        var end = lines.FindIndex(start + 1, l => l.TrimStart().StartsWith('['));
        if (end < 0)
            end = lines.Count;
        for (var i = start + 1; i < end; i++)
        {
            if (KeyOf(lines[i]) == id)
            {
                lines[i] = line;
                return string.Join('\n', lines) + "\n";
            }
        }
        // After the section's last key, before blank lines that end it.
        var at = end;
        while (at > start + 1 && lines[at - 1].Trim().Length == 0)
            at--;
        lines.Insert(at, line);
        return string.Join('\n', lines) + "\n";
    }

    /// <summary>A TOML key: bare when it can be, else a basic string.</summary>
    static string Quote(string id)
    {
        if (id.Length > 0 && id.All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_'))
            return id;
        var b = new StringBuilder("\"");
        foreach (var c in id)
        {
            b.Append(c switch
            {
                '"' => "\\\"",
                '\\' => "\\\\",
                '\n' => "\\n",
                '\t' => "\\t",
                _ when char.IsControl(c) => $"\\u{(int)c:X4}",
                _ => c.ToString(),
            });
        }
        return b.Append('"').ToString();
    }

    /// <summary>The key of a <c>key = value</c> line, unquoted; null for others.</summary>
    static string? KeyOf(string line)
    {
        var t = line.Trim();
        if (t.Length == 0 || t[0] == '#')
            return null;
        if (t[0] == '"')
        {
            var b = new StringBuilder();
            for (var i = 1; i < t.Length; i++)
            {
                if (t[i] == '\\' && i + 1 < t.Length)
                {
                    i++;
                    b.Append(t[i] switch { 'n' => '\n', 't' => '\t', var c => c });
                }
                else if (t[i] == '"')
                    return b.ToString();
                else
                    b.Append(t[i]);
            }
            return null;
        }
        if (t[0] == '\'')
        {
            var close = t.IndexOf('\'', 1);
            return close > 0 ? t[1..close] : null;
        }
        var eq = t.IndexOf('=');
        return eq > 0 ? t[..eq].Trim() : null;
    }
}
