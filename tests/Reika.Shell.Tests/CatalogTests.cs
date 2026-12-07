// SPDX-FileCopyrightText: 2026 ReikaDE contributors
// SPDX-License-Identifier: GPL-3.0-or-later

using System.Reflection;
using System.Text.RegularExpressions;

namespace Reika.Shell.Tests;

public sealed partial class CatalogTests
{
    static readonly string Folder = typeof(CatalogTests).Assembly.GetCustomAttributes<AssemblyMetadataAttribute>()
        .Single(a => a.Key == "Catalogs").Value!;

    [GeneratedRegex(@"^(-?[a-z][a-z0-9-]*)\s*=", RegexOptions.Multiline)]
    private static partial Regex Message();

    [GeneratedRegex(@"\{\s*\$([a-z][a-z0-9-]*)")]
    private static partial Regex Variable();

    /// <summary>Each message and the variables it uses.</summary>
    static Dictionary<string, SortedSet<string>> Messages(string language)
    {
        var text = File.ReadAllText(Path.Combine(Folder, language, "shell.ftl"));
        var starts = Message().Matches(text).ToList();
        var result = new Dictionary<string, SortedSet<string>>(StringComparer.Ordinal);
        for (var i = 0; i < starts.Count; i++)
        {
            var end = i + 1 < starts.Count ? starts[i + 1].Index : text.Length;
            var body = text[starts[i].Index..end];
            // Comments name variables too; only the message's own lines count.
            var own = string.Join('\n', body.Split('\n').Where(l => !l.TrimStart().StartsWith('#')));
            result[starts[i].Groups[1].Value] = [.. Variable().Matches(own).Select(m => m.Groups[1].Value)];
        }
        return result;
    }

    [Fact]
    public void JapaneseHasEveryMessageWithTheSameVariables()
    {
        var english = Messages("en-US");
        var japanese = Messages("ja-JP");
        Assert.NotEmpty(english);
        Assert.Empty(english.Keys.Except(japanese.Keys));
        Assert.Empty(japanese.Keys.Except(english.Keys));
        foreach (var (id, vars) in english)
            Assert.True(vars.SetEquals(japanese[id]), $"{id}: {string.Join(",", vars)} in English, {string.Join(",", japanese[id])} in Japanese");
    }
}
