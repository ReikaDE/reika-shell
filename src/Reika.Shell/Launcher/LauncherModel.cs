// SPDX-FileCopyrightText: 2026 ReikaDE contributors
// SPDX-License-Identifier: GPL-3.0-or-later

using System.Globalization;
using Reika.Desktop;

namespace Reika.Shell.Launcher;

/// <summary>What the launcher's side column picks.</summary>
enum LauncherView
{
    Favorites,
    All,
    Network,
    Media,
    Development,
    System,
}

/// <summary>Which programs the launcher shows, for a category or a search.</summary>
static class LauncherModel
{
    /// <summary>The views in the side column's order.</summary>
    public static readonly LauncherView[] Views =
        [LauncherView.Favorites, LauncherView.All, LauncherView.Network, LauncherView.Media, LauncherView.Development, LauncherView.System];

    /// <summary>The side column's glyph for a view.</summary>
    public static string Glyph(LauncherView view) => view switch
    {
        LauncherView.Favorites => "star",
        LauncherView.All => "apps",
        LauncherView.Network => "web",
        LauncherView.Media => "tracks",
        LauncherView.Development => "code",
        _ => "settings",
    };

    /// <summary>
    /// A category's programs, by name; the favorites in the order they were
    /// chosen, those no longer installed left out.
    /// </summary>
    public static List<DesktopEntry> InView(IEnumerable<DesktopEntry> shown, LauncherView view, IReadOnlyList<string> favorites,
        Func<string, DesktopEntry?> byId, CultureInfo culture)
    {
        if (view == LauncherView.Favorites)
        {
            return favorites.Distinct(StringComparer.Ordinal).Select(byId).OfType<DesktopEntry>()
                .Where(e => !e.Hidden).ToList();
        }
        var category = view switch
        {
            LauncherView.Network => LauncherCategory.Network,
            LauncherView.Media => LauncherCategory.Media,
            LauncherView.Development => LauncherCategory.Development,
            LauncherView.System => LauncherCategory.System,
            _ => LauncherCategory.None,
        };
        var list = shown.Where(e => category == LauncherCategory.None || e.LauncherCategories.HasFlag(category)).ToList();
        list.Sort((a, b) => string.Compare(a.Name.For(culture), b.Name.For(culture), culture, CompareOptions.IgnoreCase));
        return list;
    }

    const CompareOptions Loose = CompareOptions.IgnoreCase | CompareOptions.IgnoreKanaType | CompareOptions.IgnoreWidth | CompareOptions.IgnoreNonSpace;

    /// <summary>
    /// The programs that match every word of the query in some language:
    /// in the name, the generic name, the keywords, the program's file name,
    /// or the description (from the start of a word there). Best first: names that start with a word, then
    /// names with a word that starts with it, then the rest; hiragana finds
    /// katakana and the other way round.
    /// </summary>
    public static List<DesktopEntry> Search(IEnumerable<DesktopEntry> shown, string query, CultureInfo culture)
    {
        var words = query.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        if (words.Length == 0)
            return [];
        var compare = CultureInfo.InvariantCulture.CompareInfo;
        var scored = new List<(DesktopEntry Entry, int Score)>();
        foreach (var entry in shown)
        {
            var total = 0;
            foreach (var word in words)
            {
                var best = Score(entry, word, compare);
                if (best == 0)
                {
                    total = 0;
                    break;
                }
                total += best;
            }
            if (total > 0)
                scored.Add((entry, total));
        }
        scored.Sort((a, b) => a.Score != b.Score ? b.Score.CompareTo(a.Score)
            : string.Compare(a.Entry.Name.For(culture), b.Entry.Name.For(culture), culture, CompareOptions.IgnoreCase));
        return scored.Select(s => s.Entry).ToList();
    }

    /// <summary>Whether every word of the query is somewhere in one of the texts, as <see cref="Search"/> compares them.</summary>
    public static bool Matches(string query, params ReadOnlySpan<string> texts)
    {
        var compare = CultureInfo.InvariantCulture.CompareInfo;
        foreach (var word in query.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries))
        {
            var found = false;
            foreach (var text in texts)
                found |= compare.IndexOf(text, word, Loose) >= 0;
            if (!found)
                return false;
        }
        return true;
    }

    static int Score(DesktopEntry entry, string word, CompareInfo compare)
    {
        var best = 0;
        void Try(string text, int prefix, int wordStart, int inside)
        {
            if (text.Length == 0)
                return;
            if (compare.IsPrefix(text, word, Loose))
                best = Math.Max(best, prefix);
            else if (compare.IndexOf(text, word, Loose) is var at and >= 0)
                best = Math.Max(best, WordStart(text, word, at, compare) ? wordStart : inside);
        }
        foreach (var name in entry.Name.All)
            Try(name, 100, 80, 60);
        foreach (var generic in entry.GenericName?.All ?? [])
            Try(generic, 50, 45, 30);
        foreach (var keyword in entry.Keywords)
            Try(keyword, 50, 45, 30);
        Try(Program(entry.Exec), 70, 40, 30);
        // A description counts only from the start of a word.
        foreach (var comment in entry.Comment?.All ?? [])
            Try(comment, 20, 20, 0);
        return best;
    }

    /// <summary>Whether the word is found at the start of a word of the text, past the first.</summary>
    static bool WordStart(string text, string word, int at, CompareInfo compare)
    {
        for (var i = at; i >= 0 && i < text.Length; i = compare.IndexOf(text, word, i + 1, Loose))
        {
            if (i > 0 && !char.IsLetterOrDigit(text[i - 1]))
                return true;
        }
        return false;
    }

    /// <summary>The program's file name from an <c>Exec</c> line: <c>alacritty</c>.</summary>
    public static string Program(string exec)
    {
        var first = exec.TrimStart();
        if (first.Length == 0)
            return "";
        string token;
        if (first[0] == '"')
        {
            var close = first.IndexOf('"', 1);
            token = close > 0 ? first[1..close] : first[1..];
        }
        else
        {
            var space = first.IndexOfAny([' ', '\t']);
            token = space > 0 ? first[..space] : first;
        }
        return Path.GetFileName(token);
    }
}
