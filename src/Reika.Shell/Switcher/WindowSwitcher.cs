// SPDX-FileCopyrightText: 2026 ReikaDE contributors
// SPDX-License-Identifier: GPL-3.0-or-later

using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Avalonia.Media;
using Reika.Shell.Settings;
using Reika.Shell.Surfaces;
using Reika.UI;
using Reika.UI.Controls;
using L = Reika.Localization.Localization;

namespace Reika.Shell.Switcher;

/// <summary>
/// The switcher's frame (the design's <c>WindowSwitcher</c>): the count,
/// the windows in one of three layouts, and the keys. More windows than fit
/// on the screen scroll.
/// </summary>
sealed class WindowSwitcher : UserControl
{
    const double Gap = 8, ListWidth = 460, MaxColumns = 5;

    // The frame's padding, and the space it keeps from the screen's edges.
    const double Around = 2 * (16 + 24);
    // The same for the height, with the head and the keys.
    const double AroundHeight = 2 * 24 + 110;

    // The glow of the selected window reaches past the list's edge.
    const double Glow = 8;

    readonly SwitcherLayout _layout;
    readonly TextBlock _count = new TextBlock { Name = "SwitcherCount", Classes = { "mono", "muted" }, FontSize = 12, LineHeight = 16, VerticalAlignment = VerticalAlignment.Center }.AsData();
    readonly Panel _list;
    readonly ScrollViewer _scroll;
    readonly TextBlock? _title;
    readonly Dictionary<string, SwitcherEntry> _entries = new(StringComparer.Ordinal);

    public WindowSwitcher(SwitcherLayout layout)
    {
        _layout = layout;
        _list = layout switch
        {
            SwitcherLayout.List => new StackPanel { Width = ListWidth },
            SwitcherLayout.Icons => new WrapPanel { ItemSpacing = Gap, LineSpacing = Gap, HorizontalAlignment = HorizontalAlignment.Center },
            _ => new WrapPanel { ItemSpacing = Gap, LineSpacing = Gap, HorizontalAlignment = HorizontalAlignment.Left },
        };
        _list.Name = "SwitcherList";
        _list.Margin = new Thickness(Glow);
        AutomationProperties.SetName(_list, Strings.ShellSwitcherTitle);
        _scroll = new ScrollViewer
        {
            Content = _list,
            Margin = new Thickness(-Glow),
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
        };

        var head = new DockPanel
        {
            Children =
            {
                _count.Docked(Dock.Right),
                new TextBlock { Text = Strings.ShellSwitcherTitle.ToUpper(L.Culture), Classes = { "label" }, VerticalAlignment = VerticalAlignment.Center },
            },
        };
        var body = new StackPanel { Spacing = 12, Children = { head, _scroll } };
        if (layout == SwitcherLayout.Icons)
        {
            _title = new TextBlock
            {
                Name = "SwitcherTitle",
                FontSize = 14,
                LineHeight = 20,
                FontWeight = FontWeight.SemiBold,
                LetterSpacing = 0.28,
                TextAlignment = TextAlignment.Center,
                HorizontalAlignment = HorizontalAlignment.Center,
                TextTrimming = TextTrimming.CharacterEllipsis,
            }.AsData();
            body.Children.Add(_title);
        }
        var keys = Keys();
        body.Children.Add(keys);
        // The keys take more space than the list in some languages.
        if (layout == SwitcherLayout.List)
            keys.SizeChanged += (_, e) => _list.Width = e.NewSize.Width;

        var frame = new ChamferBorder
        {
            Name = "Switcher",
            Corners = ChamferCorners.Diagonal,
            EdgeThickness = 1,
            Padding = new Thickness(16, 12),
            Child = body,
        };
        frame.Res(ChamferBorder.ChamferProperty, "Reika.Radius.Chamfer");
        frame.Res(ChamferBorder.EdgeBrushProperty, Ui.Brush("line-strong"));
        frame.Res(ChamferBorder.BackgroundProperty, Ui.Brush("surface-200"));
        var shadow = new Border { Child = frame };
        shadow.Res(EffectProperty, "Reika.Effect.Elevation");
        Content = shadow;
        this.Res(TextElement.ForegroundProperty, Ui.Brush("ink"));
        AutomationProperties.SetName(this, Strings.ShellSwitcherName);
    }

    /// <summary>Keeps the frame inside a screen of this size.</summary>
    public void Fit(Size screen)
    {
        var width = Math.Max(SwitcherCard.CardWidth, screen.Width - Around);
        var columns = Math.Clamp(Math.Floor((width + Gap) / (SwitcherCard.CardWidth + Gap)), 1, MaxColumns);
        _list.MaxWidth = _layout == SwitcherLayout.Thumbnails ? columns * (SwitcherCard.CardWidth + Gap) - Gap : width;
        _scroll.MaxHeight = Math.Max(200, screen.Height - AroundHeight) + 2 * Glow;
        if (_title is not null)
            _title.MaxWidth = Math.Min(680, width);
    }

    /// <summary>What happened, for the log.</summary>
    public event EventHandler<string>? Logged;

    /// <summary>Shows a state of the switcher. Entries stay while their window does: a new picture would flicker.</summary>
    public void Show(ShellSwitch state)
    {
        var known = new Dictionary<string, ShellToplevel>(StringComparer.Ordinal);
        foreach (var w in ShellWindows.Windows)
        {
            if (w.Identifier.Length > 0)
                known[w.Identifier] = w;
        }
        var windows = state.Windows.Where(known.ContainsKey).Select(id => known[id]).ToList();
        foreach (var (id, entry) in _entries.Where(e => windows.All(w => w.Identifier != e.Key)).ToList())
        {
            _entries.Remove(id);
            _list.Children.Remove(entry);
        }
        SwitcherEntry? selected = null;
        for (var i = 0; i < windows.Count; i++)
        {
            var window = windows[i];
            if (!_entries.TryGetValue(window.Identifier, out var entry))
                _entries[window.Identifier] = entry = Entry(window, i);
            entry.Update(window);
            entry.IsSelected = window.Identifier == state.Selected;
            if (entry.IsSelected)
                selected = entry;
            if (i < _list.Children.Count && _list.Children[i] == entry)
                continue;
            _list.Children.Remove(entry);
            _list.Children.Insert(i, entry);
        }
        var at = windows.FindIndex(w => w.Identifier == state.Selected);
        _count.Text = at < 0 ? "" : FormattableString.Invariant($"{at + 1} / {windows.Count}");
        if (_title is not null)
            _title.Text = selected?.Window.Title ?? "";
        if (selected is not null)
        {
            Reveal(selected);
            Logged?.Invoke(this, $"window {selected.Window.Id}, {_count.Text}");
        }
    }

    SwitcherEntry Entry(ShellToplevel window, int index) => _layout switch
    {
        SwitcherLayout.List => new SwitcherRow(window),
        SwitcherLayout.Icons => new SwitcherIcon(window),
        _ => new SwitcherCard(window, index),
    };

    /// <summary>Scrolls to an entry once it has its place, with its glow.</summary>
    void Reveal(SwitcherEntry entry) => Avalonia.Threading.Dispatcher.UIThread.Post(() =>
        entry.BringIntoView(new Rect(entry.Bounds.Size).Inflate(Glow)), Avalonia.Threading.DispatcherPriority.Loaded);

    static StackPanel Keys()
    {
        var keys = new WrapPanel
        {
            ItemSpacing = 16,
            LineSpacing = 4,
            Children =
            {
                Hint(null, "Tab", Strings.ShellSwitcherNext),
                Hint(null, "Shift+Tab", Strings.ShellSwitcherBack),
                Hint(null, "`", Strings.ShellSwitcherSameApp),
                Hint(Strings.ShellSwitcherReleaseBefore, "Alt", Strings.ShellSwitcherReleaseAfter),
                Hint(null, "Esc", Strings.ShellSwitcherCancel),
            },
        };
        keys.Margin = new Thickness(0, 8, 0, 0);
        var line = new PixelLine();
        line.Res(PixelLine.BrushProperty, Ui.Brush("line"));
        return new StackPanel { Children = { line, keys } };
    }

    static StackPanel Hint(string? before, string key, string after)
    {
        var hint = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 4 };
        // Languages may put every word on one side of the key.
        if (!string.IsNullOrWhiteSpace(before))
            hint.Children.Add(Word(before));
        hint.Children.Add(new KeyCap(key));
        hint.Children.Add(Word(after));
        return hint;
    }

    static TextBlock Word(string text) => new()
    {
        Text = text,
        Classes = { "muted" },
        FontSize = 11,
        LineHeight = 16,
        VerticalAlignment = VerticalAlignment.Center,
    };
}
