// SPDX-FileCopyrightText: 2026 ReikaDE contributors
// SPDX-License-Identifier: GPL-3.0-or-later

using System.Text;
using Reika.Config;

namespace Reika.Shell.Settings;

/// <summary>
/// Changes one key of the user's <c>shell.toml</c>, keeping the rest of the
/// file (comments too) as it is: what the shell saves when something is
/// changed from the panel or the launcher.
/// </summary>
static class SettingsFile
{
    /// <summary>Sets the key in the user's layer (the last one).</summary>
    /// <exception cref="IOException">The file cannot be read or written.</exception>
    public static void Save(ConfigLayers layers, string section, string key, string value)
    {
        if (layers.Paths.Count < 2)
            throw new IOException("no user settings folder");
        var path = layers.Paths[^1];
        var text = File.Exists(path) ? File.ReadAllText(path) : "";
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        ConfigFiles.WriteAtomic(path, With(text, section, key, value));
    }

    /// <summary>
    /// The file's text with <c>key = value</c> in the section (a dotted
    /// name, as <c>tray.visibility</c>): the key's old value replaced, even
    /// one over several lines, or the line added at the section's end, or
    /// the section added at the file's end.
    /// </summary>
    /// <param name="value">The value as TOML text: <c>"shown"</c>, <c>["a", "b"]</c>.</param>
    public static string With(string text, string section, string key, string value)
    {
        var header = $"[{section}]";
        var line = $"{Key(key)} = {value}";
        var lines = text.Length == 0 ? new List<string>() : text.Replace("\r\n", "\n", StringComparison.Ordinal).Split('\n').ToList();
        if (lines.Count > 0 && lines[^1].Length == 0)
            lines.RemoveAt(lines.Count - 1);
        var start = lines.FindIndex(l => l.Trim() == header);
        if (start < 0)
        {
            if (lines.Count == 0)
                lines.Add("version = 1");
            lines.Add("");
            lines.Add(header);
            lines.Add(line);
            return string.Join('\n', lines) + "\n";
        }
        var end = start + 1;
        for (var i = start + 1; i < lines.Count; i = ValueEnd(lines, i) + 1)
        {
            if (lines[i].TrimStart().StartsWith('['))
                break;
            if (KeyOf(lines[i]) == key)
            {
                var last = ValueEnd(lines, i);
                lines.RemoveRange(i, last - i + 1);
                lines.Insert(i, line);
                return string.Join('\n', lines) + "\n";
            }
            if (lines[i].Trim().Length > 0)
                end = ValueEnd(lines, i) + 1;
        }
        // After the section's last key, before blank lines that end it.
        var at = end;
        while (at > start + 1 && lines[at - 1].Trim().Length == 0)
            at--;
        lines.Insert(at, line);
        return string.Join('\n', lines) + "\n";
    }

    /// <summary>
    /// The last line of the value that starts on this line: the line itself,
    /// or for an array or inline table left open, the line that closes it.
    /// </summary>
    static int ValueEnd(List<string> lines, int first)
    {
        var depth = 0;
        var seenValue = false;
        for (var i = first; i < lines.Count; i++)
        {
            var l = lines[i];
            var j = 0;
            if (!seenValue)
            {
                // Past the key and its '=' on the first line.
                var eq = EqualsAt(l);
                if (eq < 0)
                    return i;
                j = eq + 1;
                seenValue = true;
            }
            for (; j < l.Length; j++)
            {
                var c = l[j];
                if (c == '#')
                    break;
                if (c is '"' or '\'')
                {
                    j = StringEnd(l, j);
                    continue;
                }
                if (c is '[' or '{')
                    depth++;
                else if (c is ']' or '}')
                    depth--;
            }
            if (depth <= 0)
                return i;
        }
        return lines.Count - 1;
    }

    /// <summary>Where the <c>=</c> after the key is, quoted keys skipped; -1 when none.</summary>
    static int EqualsAt(string line)
    {
        for (var j = 0; j < line.Length; j++)
        {
            var c = line[j];
            if (c == '#')
                return -1;
            if (c is '"' or '\'')
                j = StringEnd(line, j);
            else if (c == '=')
                return j;
        }
        return -1;
    }

    /// <summary>The index of the quote that closes the string opened at <paramref name="open"/>.</summary>
    static int StringEnd(string line, int open)
    {
        var quote = line[open];
        for (var j = open + 1; j < line.Length; j++)
        {
            if (quote == '"' && line[j] == '\\')
                j++;
            else if (line[j] == quote)
                return j;
        }
        return line.Length;
    }

    /// <summary>A TOML key: bare when it can be, else a basic string.</summary>
    public static string Key(string key)
        => key.Length > 0 && key.All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_') ? key : String(key);

    /// <summary>A TOML basic string.</summary>
    public static string String(string value)
    {
        var b = new StringBuilder("\"");
        foreach (var c in value)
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

    /// <summary>A TOML array of basic strings, on one line.</summary>
    public static string Array(IEnumerable<string> values) => "[" + string.Join(", ", values.Select(String)) + "]";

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
