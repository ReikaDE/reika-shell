// SPDX-FileCopyrightText: 2026 ReikaDE contributors
// SPDX-License-Identifier: GPL-3.0-or-later

using Reika.Shell.Settings;
using Reika.Shell.Surfaces;

namespace Reika.Shell.Panels;

/// <summary>One task button: a window, or a program's windows together.</summary>
/// <param name="Key">Stable while the button stands for the same thing: <c>w:ID</c> or <c>g:APP</c>.</param>
/// <param name="AppId">The program's app ID.</param>
/// <param name="Windows">Its windows, in the task order.</param>
/// <param name="IsGroup">Grouped: a count badge, and a click opens the group popup.</param>
sealed record TaskEntry(string Key, string AppId, IReadOnlyList<ShellToplevel> Windows, bool IsGroup)
{
    public ShellToplevel First => Windows[0];

    public bool Active => Windows.Any(TaskFocus.IsActive);

    public bool Attention => Windows.Any(w => w.Attention);

    public bool Equals(TaskEntry? other)
        => other is not null && Key == other.Key && IsGroup == other.IsGroup && Windows.SequenceEqual(other.Windows);

    public override int GetHashCode() => Key.GetHashCode(StringComparison.Ordinal);
}

/// <summary>
/// Which window the task manager shows as active. While a panel holds the
/// keyboard for a popup, the compositor marks no window active; the one
/// that was stays shown as active, as it gets the keyboard back.
/// </summary>
static class TaskFocus
{
    static long? _last;
    static int _holding;

    /// <summary>Follows the windows: remembers the last active one.</summary>
    public static void Update(IEnumerable<ShellToplevel> windows)
    {
        if (windows.FirstOrDefault(w => w.IsActive) is { } active)
            _last = active.Id;
        else if (_holding == 0)
            _last = null;
    }

    /// <summary>A panel holds the keyboard (true) or gave it up (false).</summary>
    public static void Hold(bool on) => _holding = Math.Max(0, _holding + (on ? 1 : -1));

    public static bool IsActive(ShellToplevel window)
        => window.IsActive || (_holding > 0 && window.Id == _last);
}

/// <summary>
/// The order of windows in every task manager, shared by the panels: the
/// order they came in, changed by dragging buttons.
/// </summary>
sealed class TaskOrder
{
    readonly List<long> _ids = [];

    public event EventHandler? Changed;

    /// <summary>Adds new windows at the end and forgets closed ones.</summary>
    public void Update(IEnumerable<ShellToplevel> windows)
    {
        var present = windows.Select(w => w.Id).ToHashSet();
        _ids.RemoveAll(id => !present.Contains(id));
        foreach (var id in present.Order())
        {
            if (!_ids.Contains(id))
                _ids.Add(id);
        }
    }

    public int IndexOf(long id)
    {
        var i = _ids.IndexOf(id);
        return i < 0 ? int.MaxValue : i;
    }

    /// <summary>Moves windows (a button's) to just before others' first one, or to the end.</summary>
    public void MoveBefore(IReadOnlyList<long> moving, IReadOnlyList<long>? before)
    {
        if (before is not null && before.Any(moving.Contains))
            return;
        _ids.RemoveAll(moving.Contains);
        var at = before is null ? _ids.Count : before.Select(id => _ids.IndexOf(id)).Where(i => i >= 0).DefaultIfEmpty(_ids.Count).Min();
        _ids.InsertRange(at, moving);
        Changed?.Invoke(this, EventArgs.Empty);
    }
}

/// <summary>What a task manager shows, worked out from the windows and the settings.</summary>
static class TaskModel
{
    /// <summary>
    /// The buttons for these windows. <paramref name="output"/> keeps only
    /// the windows on it (null: all), and <paramref name="desktop"/> those on
    /// that desktop (0: all); a window asking for attention is kept wherever
    /// it is, and one whose desktop is unknown too. With <see cref="Grouping.WhenFull"/>,
    /// <paramref name="fits"/> says how many buttons fit; a program's
    /// windows are grouped once there are more.
    /// </summary>
    public static IReadOnlyList<TaskEntry> Build(IEnumerable<ShellToplevel> windows, string? output, int desktop, Grouping grouping, int fits, TaskOrder order)
    {
        var shown = windows.Where(w => w.Parent is null && (output is null || w.Outputs.Contains(output))
                && (desktop == 0 || w.Desktop == 0 || w.Desktop == desktop || w.Attention))
            .OrderBy(w => order.IndexOf(w.Id)).ThenBy(w => w.Id).ToList();
        var group = grouping switch
        {
            Grouping.Always => true,
            Grouping.Never => false,
            _ => shown.Count > fits,
        };
        if (!group)
            return shown.Select(w => new TaskEntry($"w:{w.Id}", w.AppId, [w], false)).ToList();
        var entries = new List<TaskEntry>();
        var seen = new Dictionary<string, List<ShellToplevel>>(StringComparer.Ordinal);
        foreach (var w in shown)
        {
            // Windows without an app ID are never grouped together.
            var app = w.AppId.Length > 0 ? w.AppId : $"#{w.Id}";
            if (!seen.TryGetValue(app, out var list))
            {
                seen[app] = list = [];
                entries.Add(new TaskEntry(app, w.AppId, list, false));
            }
            list.Add(w);
        }
        return entries.Select(e => e.Windows.Count > 1
            ? e with { Key = $"g:{e.Key}", IsGroup = true }
            : new TaskEntry($"w:{e.First.Id}", e.AppId, e.Windows, false)).ToList();
    }
}
