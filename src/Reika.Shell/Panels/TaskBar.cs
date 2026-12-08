// SPDX-FileCopyrightText: 2026 ReikaDE contributors
// SPDX-License-Identifier: GPL-3.0-or-later

using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Avalonia.Threading;
using Reika.Shell.Settings;
using Reika.Shell.Surfaces;
using Reika.UI.Theme;
using L = Reika.Localization.Localization;

namespace Reika.Shell.Panels;

/// <summary>
/// The panel's task manager: a button for each window (on this panel's
/// screen, or on all for the primary panel), or for each program's windows
/// when grouped; 2 px apart; labeled buttons share the room, at most 200
/// px each.
/// </summary>
sealed class TaskBar : Panel
{
    const double Gap = 2, MaxLabeled = 200, IconOnly = 44, VerticalHeight = 42;

    readonly Dictionary<string, TaskButton> _buttons = new(StringComparer.Ordinal);
    // The order they are laid out in. Children keep the order they came in:
    // moving a child would take the pointer from a button being dragged.
    List<TaskButton> _order = [];
    TaskGroupPopup? _group;
    string _logged = "";

    public TaskBar(PanelWindow panel)
    {
        Panel = panel;
        Name = "Tasks";
        ClipToBounds = true;
        ShellWindows.WindowsChanged += OnChanged;
        ShellWindows.DesktopsChanged += OnChanged;
        ShellHost.Order.Changed += OnChanged;
        ShellHost.SettingsChanged += OnChanged;
        ShellHost.IconsChanged += OnChanged;
        L.LanguageChanged += OnChanged;
        Appearance.Changed += OnAppearance;
        panel.Closed += (_, _) =>
        {
            ShellWindows.WindowsChanged -= OnChanged;
            ShellWindows.DesktopsChanged -= OnChanged;
            ShellHost.Order.Changed -= OnChanged;
            ShellHost.SettingsChanged -= OnChanged;
            ShellHost.IconsChanged -= OnChanged;
            L.LanguageChanged -= OnChanged;
            Appearance.Changed -= OnAppearance;
        };
        LayoutUpdated += (_, _) => LogLayout();
        Rebuild();
    }

    public PanelWindow Panel { get; }

    /// <summary>The buttons in their order.</summary>
    public IEnumerable<TaskButton> Buttons => _order;

    void OnChanged(object? sender, EventArgs e) => Rebuild();

    void OnAppearance(object? sender, ThemeData e) => Dispatcher.UIThread.Post(Rebuild);

    double Length => Panel.Vertical ? Bounds.Height : Bounds.Width;

    /// <summary>How many buttons fit without grouping.</summary>
    int Fits
    {
        get
        {
            if (Length <= 0)
                return int.MaxValue;
            var per = Panel.Vertical ? VerticalHeight : ShellHost.Settings.Labels ? 178 : IconOnly;
            return Math.Max(1, (int)((Length + Gap) / (per + Gap)));
        }
    }

    protected override void OnSizeChanged(SizeChangedEventArgs e)
    {
        base.OnSizeChanged(e);
        if (ShellHost.Settings.Grouping == Grouping.WhenFull)
            Rebuild();
    }

    void Rebuild()
    {
        var entries = TaskModel.Build(ShellWindows.Windows, Panel.TaskOutput, ShellWindows.Desktops.FirstOrDefault(d => d.Active)?.Number ?? 0, ShellHost.Settings.Grouping, Fits, ShellHost.Order);
        var keep = entries.Select(e => e.Key).ToHashSet(StringComparer.Ordinal);
        foreach (var (key, button) in _buttons.Where(b => !keep.Contains(b.Key)).ToList())
        {
            _buttons.Remove(key);
            Children.Remove(button.Host);
        }
        var order = new List<TaskButton>(entries.Count);
        foreach (var entry in entries)
        {
            if (_buttons.TryGetValue(entry.Key, out var button))
                button.Update(entry);
            else
            {
                _buttons[entry.Key] = button = new TaskButton(this, entry);
                Children.Add(button.Host);
            }
            order.Add(button);
        }
        if (!order.SequenceEqual(_order))
        {
            _order = order;
            InvalidateMeasure();
            InvalidateArrange();
        }
        LogLayout();
        if (_group is { } open && (!_buttons.TryGetValue(open.Button.Entry.Key, out var still) || still != open.Button))
            open.Close();
        else
            _group?.Refresh();
    }

    /// <summary>
    /// Logs the buttons and where they are on the screen, when that
    /// changes: what scripts click.
    /// </summary>
    void LogLayout()
    {
        var line = string.Join(", ", Buttons.Select(b =>
        {
            var at = b.Host.TranslatePoint(default, Panel) ?? default;
            var labels = b.Entry.IsGroup ? $"{b.Entry.AppId}×{b.Entry.Windows.Count}" : b.Entry.First.Title;
            var state = b.Entry.Active ? "*" : b.Entry.Attention ? "!" : "";
            return FormattableString.Invariant($"{labels}{state} {at.X:F0},{at.Y:F0} {b.Host.Bounds.Width:F0}x{b.Host.Bounds.Height:F0}");
        }));
        if (line == _logged)
            return;
        _logged = line;
        Panel.Log($"tasks: {line}");
    }

    /// <summary>A dragged button is over a point: it moves before or after the button there.</summary>
    public void DragOver(TaskButton moving, Point at)
    {
        var buttons = Buttons.ToList();
        foreach (var other in buttons)
        {
            if (other == moving)
                continue;
            var box = other.Host.Bounds;
            var (pos, start, length) = Panel.Vertical ? (at.Y, box.Y, box.Height) : (at.X, box.X, box.Width);
            if (pos < start || pos >= start + length)
                continue;
            var index = buttons.IndexOf(other);
            var before = pos < start + length / 2 ? other : index + 1 < buttons.Count ? buttons[index + 1] : null;
            if (before == moving)
                return;
            var mine = buttons.IndexOf(moving);
            // Already there.
            if ((before is null && mine == buttons.Count - 1) || (before is not null && buttons.IndexOf(before) == mine + 1))
                return;
            ShellHost.Order.MoveBefore(moving.Ids, before?.Ids);
            return;
        }
    }

    public void ShowGroup(TaskButton button)
    {
        if (_group is { } open)
        {
            var same = open.Button == button;
            open.Close();
            if (same)
                return;
        }
        var popup = new TaskGroupPopup(this, button);
        _group = popup;
        popup.Closed += (_, _) =>
        {
            if (_group == popup)
                _group = null;
        };
        popup.Open();
    }

    public void ShowMenu(TaskButton button) => TaskMenu.Show(this, button);

    protected override Size MeasureOverride(Size available)
    {
        var hosts = _order.Select(b => (Control)b.Host).ToList();
        if (Panel.Vertical)
        {
            foreach (var h in hosts)
                h.Measure(new Size(available.Width, VerticalHeight));
            return new Size(available.Width, Math.Min(available.Height, hosts.Count * (VerticalHeight + Gap)));
        }
        var share = Share(available.Width, hosts.Count);
        foreach (var h in hosts)
            h.Measure(new Size(share, available.Height));
        return new Size(Math.Min(available.Width, hosts.Sum(h => h.DesiredSize.Width + Gap)), available.Height);
    }

    protected override Size ArrangeOverride(Size final)
    {
        var pos = 0.0;
        var share = Share(final.Width, _order.Count);
        foreach (var h in _order.Select(b => b.Host))
        {
            if (Panel.Vertical)
            {
                h.Arrange(new Rect(0, pos, final.Width, VerticalHeight));
                pos += VerticalHeight + Gap;
            }
            else
            {
                var w = Math.Min(h.DesiredSize.Width, share);
                h.Arrange(new Rect(pos, 0, w, final.Height));
                pos += w + Gap;
            }
        }
        return final;
    }

    /// <summary>The most a labeled button gets: 200 px, less when they would not all fit.</summary>
    static double Share(double width, int count)
        => count == 0 || double.IsInfinity(width) ? MaxLabeled : Math.Clamp((width + Gap) / count - Gap, IconOnly, MaxLabeled);
}
