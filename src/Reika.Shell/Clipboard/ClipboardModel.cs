// SPDX-FileCopyrightText: 2026 ReikaDE contributors
// SPDX-License-Identifier: GPL-3.0-or-later

using System.Text;
using Reika.Shell.Launcher;
using Reika.Shell.Surfaces;

namespace Reika.Shell.Clipboard;

/// <summary>What the clipboard's popup shows of an entry, and which ones a search finds.</summary>
static class ClipboardModel
{
    /// <summary>More than two lines have room for.</summary>
    const int Shown = 240;

    /// <summary>How much of a long text a search looks at, so that typing stays quick.</summary>
    const int Searched = 20_000;

    /// <summary>A text's beginning in one line: each run of spaces and line breaks is one space.</summary>
    public static string Preview(string text)
    {
        var line = new StringBuilder(Shown + 1);
        var space = false;
        foreach (var rune in text.EnumerateRunes())
        {
            if (Rune.IsWhiteSpace(rune) || Rune.IsControl(rune))
            {
                space = line.Length > 0;
                continue;
            }
            if (line.Length >= Shown)
                return line.Append('…').ToString();
            if (space)
                line.Append(' ');
            space = false;
            line.Append(rune.ToString());
        }
        return line.ToString();
    }

    /// <summary>The files' names, and the folder of the first one.</summary>
    public static (IReadOnlyList<string> Names, string Folder) Files(string paths)
    {
        var all = paths.Split('\n');
        return ([.. all.Select(p => Path.GetFileName(p.TrimEnd('/')) is { Length: > 0 } name ? name : p)],
            Path.GetDirectoryName(all[0].TrimEnd('/')) ?? "/");
    }

    /// <summary>
    /// The entries that have every word of the query, in their order; all of
    /// them without one. Pictures and files are also found by the word for
    /// them.
    /// </summary>
    public static List<ClipboardEntry> Search(IEnumerable<ClipboardEntry> entries, string query, Func<ClipboardKind, string> kind)
        => [.. entries.Where(e => LauncherModel.Matches(query, e.Text[..Math.Min(Searched, e.Text.Length)],
            e.Kind == ClipboardKind.Text ? "" : kind(e.Kind)))];
}
