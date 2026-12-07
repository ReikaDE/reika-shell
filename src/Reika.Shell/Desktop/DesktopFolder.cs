// SPDX-FileCopyrightText: 2026 ReikaDE contributors
// SPDX-License-Identifier: GPL-3.0-or-later

using System.Globalization;
using System.Text;
using Reika.Desktop;

namespace Reika.Shell.Desktop;

/// <summary>Something in the Desktop folder.</summary>
/// <param name="Name">The file's name: its key, and where it is kept.</param>
/// <param name="Path">The full path.</param>
/// <param name="Label">What the icon says.</param>
/// <param name="Icons">Icon names to try, best first.</param>
/// <param name="Entry">For a launcher that may run: its entry.</param>
sealed record DesktopItem(string Name, string Path, string Label, IReadOnlyList<string> Icons, DesktopEntry? Entry);

/// <summary>
/// The Desktop folder (<c>XDG_DESKTOP_DIR</c>): its files, folders, and
/// launchers. A launcher (a <c>.desktop</c> file) runs only when it is
/// executable, as in KDE; otherwise it is a file like any other.
/// </summary>
static class DesktopFolder
{
    /// <summary>
    /// The folder: <c>XDG_DESKTOP_DIR</c> from <c>user-dirs.dirs</c> in the
    /// settings folder, else <c>~/Desktop</c>.
    /// </summary>
    public static string Path(string home, string configHome)
    {
        var file = System.IO.Path.Combine(configHome, "user-dirs.dirs");
        try
        {
            if (File.Exists(file) && FromUserDirs(File.ReadAllText(file), home) is { } dir)
                return dir;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
        }
        return System.IO.Path.Combine(home, "Desktop");
    }

    /// <summary>The <c>XDG_DESKTOP_DIR="$HOME/…"</c> line of a <c>user-dirs.dirs</c> file.</summary>
    public static string? FromUserDirs(string text, string home)
    {
        foreach (var raw in text.Split('\n'))
        {
            var line = raw.Trim();
            if (!line.StartsWith("XDG_DESKTOP_DIR=", StringComparison.Ordinal))
                continue;
            var value = line["XDG_DESKTOP_DIR=".Length..].Trim();
            if (value.Length >= 2 && value[0] == '"' && value[^1] == '"')
                value = value[1..^1];
            value = value.Replace("\\\"", "\"", StringComparison.Ordinal).Replace("\\\\", "\\", StringComparison.Ordinal);
            if (value.StartsWith("$HOME", StringComparison.Ordinal))
                value = home + value["$HOME".Length..];
            else if (!value.StartsWith('/'))
                return null;
            // "$HOME/" alone means the home folder, which is no desktop.
            return value.TrimEnd('/') == home.TrimEnd('/') ? null : value;
        }
        return null;
    }

    /// <summary>What is in it, hidden files left out, by name.</summary>
    public static List<DesktopItem> Read(string folder, Mime mime, CultureInfo culture)
    {
        var items = new List<DesktopItem>();
        if (!Directory.Exists(folder))
            return items;
        IEnumerable<string> paths;
        try
        {
            paths = Directory.EnumerateFileSystemEntries(folder).ToList();
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return items;
        }
        foreach (var path in paths)
        {
            var name = System.IO.Path.GetFileName(path);
            if (name.StartsWith('.'))
                continue;
            if (Directory.Exists(path))
            {
                items.Add(new DesktopItem(name, path, name, ["folder"], null));
                continue;
            }
            if (name.EndsWith(".desktop", StringComparison.Ordinal) && Launcher(path, name) is { } entry)
            {
                items.Add(new DesktopItem(name, path, entry.Name.For(culture), entry.Icon.Length > 0 ? [entry.Icon, "application-x-executable"] : ["application-x-executable"], entry));
                continue;
            }
            items.Add(new DesktopItem(name, path, name, mime.IconsFor(name), null));
        }
        items.Sort((a, b) => string.Compare(a.Label, b.Label, culture, CompareOptions.IgnoreCase));
        return items;
    }

    static DesktopEntry? Launcher(string path, string name)
    {
        try
        {
            if (!File.GetUnixFileMode(path).HasFlag(UnixFileMode.UserExecute))
                return null;
            var entry = DesktopEntry.Parse(name, path, File.ReadAllText(path));
            return entry is { Hidden: false } && entry.Exec.Length > 0 ? entry : null;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }
}

/// <summary>
/// File types by name, from shared-mime-info's <c>globs2</c> files, and
/// their icons (the type's own, its <c>generic-icons</c> one, then a
/// generic file).
/// </summary>
sealed class Mime
{
    readonly Dictionary<string, string> _extensions = new(StringComparer.Ordinal);
    readonly Dictionary<string, string> _names = new(StringComparer.Ordinal);
    readonly Dictionary<string, string> _generic = new(StringComparer.Ordinal);

    /// <summary>The types in every <c>mime</c> folder of these data folders, earlier first.</summary>
    public static Mime Load(IEnumerable<string> dataDirs)
    {
        var mime = new Mime();
        foreach (var dir in dataDirs.Reverse())
        {
            mime.Read(System.IO.Path.Combine(dir, "mime", "globs2"), (m, line) => m.AddGlob(line));
            mime.Read(System.IO.Path.Combine(dir, "mime", "generic-icons"), (m, line) => m.AddGeneric(line));
        }
        return mime;
    }

    /// <summary>For tests: types from the text of a <c>globs2</c> and a <c>generic-icons</c> file.</summary>
    public static Mime From(string globs2, string genericIcons)
    {
        var mime = new Mime();
        foreach (var line in globs2.Split('\n'))
            mime.AddGlob(line);
        foreach (var line in genericIcons.Split('\n'))
            mime.AddGeneric(line);
        return mime;
    }

    void Read(string path, Action<Mime, string> add)
    {
        try
        {
            if (!File.Exists(path))
                return;
            foreach (var line in File.ReadLines(path, Encoding.UTF8))
                add(this, line);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
        }
    }

    // weight:type:glob[:flags]; higher weights first in the file, and the
    // first match of a glob wins.
    void AddGlob(string line)
    {
        if (line.StartsWith('#'))
            return;
        var parts = line.Split(':');
        if (parts.Length < 3)
            return;
        var type = parts[1];
        var glob = parts[2];
        if (glob.StartsWith("*.", StringComparison.Ordinal) && glob.IndexOfAny(['*', '?', '['], 2) < 0)
            _extensions.TryAdd(glob[2..].ToLowerInvariant(), type);
        else if (glob.IndexOfAny(['*', '?', '[']) < 0)
            _names.TryAdd(glob, type);
    }

    void AddGeneric(string line)
    {
        var at = line.IndexOf(':', StringComparison.Ordinal);
        if (at > 0)
            _generic[line[..at]] = line[(at + 1)..].Trim();
    }

    /// <summary>A file's type by its name; null when unknown.</summary>
    public string? TypeOf(string name)
    {
        if (_names.TryGetValue(name, out var exact))
            return exact;
        // The longest extension first: .tar.gz before .gz.
        var lower = name.ToLowerInvariant();
        for (var dot = lower.IndexOf('.', StringComparison.Ordinal); dot >= 0 && dot < lower.Length - 1; dot = lower.IndexOf('.', dot + 1))
        {
            if (_extensions.TryGetValue(lower[(dot + 1)..], out var type))
                return type;
        }
        return null;
    }

    /// <summary>The icon names for a file, best first.</summary>
    public IReadOnlyList<string> IconsFor(string name)
    {
        var icons = new List<string>();
        if (TypeOf(name) is { } type)
        {
            icons.Add(type.Replace('/', '-'));
            icons.Add(_generic.TryGetValue(type, out var generic) ? generic : type[..type.IndexOf('/', StringComparison.Ordinal)] + "-x-generic");
        }
        icons.Add("text-x-generic");
        return icons;
    }
}

/// <summary>
/// Where each item sits, by name, as column and row from the top-left:
/// kept in a file, so items stay where they were when others come and go.
/// </summary>
sealed class DesktopPlaces
{
    readonly string? _file;
    readonly Dictionary<string, (int Column, int Row)> _places = new(StringComparer.Ordinal);

    public DesktopPlaces(string? file)
    {
        _file = file;
        if (file is null || !File.Exists(file))
            return;
        try
        {
            foreach (var line in File.ReadLines(file, Encoding.UTF8))
            {
                var parts = line.Split('\t');
                if (parts.Length == 3 && int.TryParse(parts[1], CultureInfo.InvariantCulture, out var c)
                    && int.TryParse(parts[2], CultureInfo.InvariantCulture, out var r) && c >= 0 && r >= 0)
                    _places[parts[0]] = (c, r);
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
        }
    }

    /// <summary>
    /// Places for these items in a grid of this many rows: each keeps its
    /// place while the place exists and is not taken; the others take the
    /// first free places, column by column. Places of items that are gone
    /// are forgotten. Saves when something changed.
    /// </summary>
    public Dictionary<string, (int Column, int Row)> Arrange(IReadOnlyList<DesktopItem> items, int rows)
    {
        rows = Math.Max(1, rows);
        var result = new Dictionary<string, (int Column, int Row)>(StringComparer.Ordinal);
        var taken = new HashSet<(int, int)>();
        foreach (var item in items)
        {
            if (_places.TryGetValue(item.Name, out var p) && p.Row < rows && taken.Add(p))
                result[item.Name] = p;
        }
        var next = 0;
        foreach (var item in items)
        {
            if (result.ContainsKey(item.Name))
                continue;
            while (taken.Contains((next / rows, next % rows)))
                next++;
            var place = (next / rows, next % rows);
            taken.Add(place);
            result[item.Name] = place;
        }
        // Items that moved because the screen got shorter keep their old
        // place on file: they go back when it is tall enough again.
        var changed = false;
        foreach (var (name, place) in result)
        {
            if (!_places.ContainsKey(name))
            {
                _places[name] = place;
                changed = true;
            }
        }
        foreach (var name in _places.Keys.Where(n => !result.ContainsKey(n)).ToList())
        {
            _places.Remove(name);
            changed = true;
        }
        if (changed)
            Save();
        return result;
    }

    void Save()
    {
        if (_file is null)
            return;
        try
        {
            Directory.CreateDirectory(System.IO.Path.GetDirectoryName(_file)!);
            // Lines are tab-separated: names with tabs or line breaks are not kept.
            var text = string.Concat(_places.Where(p => p.Key.IndexOfAny(['\t', '\n', '\r']) < 0).OrderBy(p => p.Key, StringComparer.Ordinal)
                .Select(p => FormattableString.Invariant($"{p.Key}\t{p.Value.Column}\t{p.Value.Row}\n")));
            Reika.Config.ConfigFiles.WriteAtomic(_file, text);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Log.Write($"desktop: places not saved: {e.Message}");
        }
    }
}
