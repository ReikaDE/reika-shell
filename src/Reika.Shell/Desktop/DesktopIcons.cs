// SPDX-FileCopyrightText: 2026 ReikaDE contributors
// SPDX-License-Identifier: GPL-3.0-or-later

using Reika.UI;
using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using L = Reika.Localization.Localization;
using Reika.Shell.Panels;
using Reika.Shell.Settings;
using Reika.UI.Controls;

namespace Reika.Shell.Desktop;

/// <summary>
/// The Desktop folder's items on the primary screen: a glyph tile over a
/// label plate each, column by column from the top-left of the area the
/// panel leaves, 8 px apart. A click selects, a double click or Enter
/// opens (files and folders as their default program would, launchers by
/// their entry), the arrow keys move the selection, and Escape or a click
/// on the wallpaper clears it. Items keep their places as others come and
/// go.
/// </summary>
sealed class DesktopIcons : Canvas
{
    /// <summary>An icon's size, with the 8 px between icons.</summary>
    public const double CellWidth = 84 + 8, CellHeight = 108 + 8;

    readonly DesktopWindow _window;
    readonly string _folder;
    readonly Mime _mime;
    readonly DesktopPlaces _places;
    readonly FileSystemWatcher? _watcher;
    readonly DispatcherTimer _reread = new() { Interval = TimeSpan.FromMilliseconds(300) };
    List<DesktopItem> _items = [];
    Dictionary<string, (int Column, int Row)> _at = [];
    readonly Dictionary<string, Border> _views = new(StringComparer.Ordinal);
    string? _selected;

    public DesktopIcons(DesktopWindow window, string folder, Mime mime, DesktopPlaces places)
    {
        _window = window;
        _folder = folder;
        _mime = mime;
        _places = places;
        Background = Brushes.Transparent;
        Focusable = true;
        _reread.Tick += (_, _) =>
        {
            _reread.Stop();
            Reread();
        };
        try
        {
            // A folder that is not there is not made: nothing shows.
            if (Directory.Exists(folder))
                _watcher = new FileSystemWatcher(folder) { IncludeSubdirectories = false, EnableRaisingEvents = true };
            if (_watcher is not null)
            {
                FileSystemEventHandler changed = (_, _) => Dispatcher.UIThread.Post(Later);
                _watcher.Created += changed;
                _watcher.Deleted += changed;
                _watcher.Changed += changed;
                _watcher.Renamed += (_, _) => Dispatcher.UIThread.Post(Later);
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException)
        {
            window.Log($"icons: {folder} is not watched ({e.Message})");
        }
        PointerPressed += (_, e) =>
        {
            if (e.Source == this)
                Select(null);
            Focus();
        };
        KeyDown += OnKey;
        ShellHost.IconsChanged += OnIcons;
        ShellHost.SettingsChanged += OnIcons;
        L.LanguageChanged += OnIcons;
        DetachedFromVisualTree += (_, _) =>
        {
            _watcher?.Dispose();
            _reread.Stop();
            ShellHost.IconsChanged -= OnIcons;
            ShellHost.SettingsChanged -= OnIcons;
            L.LanguageChanged -= OnIcons;
        };
        Reread();
    }

    /// <summary>Space the panel takes on this screen, so icons stay clear of it.</summary>
    public static Thickness PanelSpace(ShellSettings settings)
    {
        if (settings.AutoHide)
            return default;
        double t = settings.Thickness;
        return settings.Edge switch
        {
            PanelEdge.Top => new Thickness(0, t, 0, 0),
            PanelEdge.Left => new Thickness(t, 0, 0, 0),
            PanelEdge.Right => new Thickness(0, 0, t, 0),
            _ => new Thickness(0, 0, 0, t),
        };
    }

    void Later()
    {
        _reread.Stop();
        _reread.Start();
    }

    void OnIcons(object? sender, EventArgs e)
    {
        _views.Clear();
        Reread();
    }

    void Reread()
    {
        _items = DesktopFolder.Read(_folder, _mime, CultureInfo.CurrentUICulture);
        if (_selected is not null && _items.All(i => i.Name != _selected))
            _selected = null;
        Arrange();
        _window.Log($"icons: {_items.Count} in {_folder}");
    }

    int Rows
    {
        get
        {
            var free = Bounds.Height - PanelSpace(ShellHost.Settings).Top - PanelSpace(ShellHost.Settings).Bottom - 8;
            return Math.Max(1, (int)(free / CellHeight));
        }
    }

    protected override void OnSizeChanged(SizeChangedEventArgs e)
    {
        base.OnSizeChanged(e);
        if (e.HeightChanged)
            Arrange();
    }

    void Arrange()
    {
        if (Bounds.Height <= 0)
            return;
        _at = _places.Arrange(_items, Rows);
        var space = PanelSpace(ShellHost.Settings);
        var keep = new HashSet<string>(StringComparer.Ordinal);
        Children.Clear();
        foreach (var item in _items)
        {
            if (!_views.TryGetValue(item.Name, out var view) || view.Tag is not DesktopItem old || old != item)
                _views[item.Name] = view = View(item);
            keep.Add(item.Name);
            var (column, row) = _at[item.Name];
            SetLeft(view, space.Left + 8 + column * CellWidth);
            SetTop(view, space.Top + 8 + row * CellHeight);
            Children.Add(view);
            Mark(view, item.Name == _selected);
        }
        foreach (var name in _views.Keys.Where(n => !keep.Contains(n)).ToList())
            _views.Remove(name);
        LogLayout();
    }

    Border View(DesktopItem item)
    {
        var icon = new AppIcon(32) { Names = item.Icons };
        var tile = new ChamferBorder
        {
            Width = 52,
            Height = 52,
            Corners = ChamferCorners.TopRight | ChamferCorners.BottomLeft,
            Chamfer = 8,
            EdgeThickness = 1,
            Child = icon,
            Name = "tile",
        };
        icon.HorizontalAlignment = HorizontalAlignment.Center;
        icon.VerticalAlignment = VerticalAlignment.Center;
        var text = new TextBlock
        {
            Text = item.Label,
            FontSize = 12,
            LineHeight = 16,
            TextAlignment = TextAlignment.Center,
            TextWrapping = TextWrapping.Wrap,
            TextTrimming = TextTrimming.CharacterEllipsis,
            MaxLines = 2,
        }.AsData();
        var plate = new Border { Child = text, Padding = new Thickness(4, 1), HorizontalAlignment = HorizontalAlignment.Center, Name = "plate" };
        var view = new Border
        {
            Width = 84,
            Height = 108,
            Padding = new Thickness(4, 8),
            Background = Brushes.Transparent,
            Tag = item,
            Name = "Icon-" + item.Name,
            Child = new StackPanel { Spacing = 6, Children = { tile, plate } },
        };
        ToolTip.SetTip(view, item.Label);
        view.PointerEntered += (_, _) => Mark(view, item.Name == _selected, hover: true);
        view.PointerExited += (_, _) => Mark(view, item.Name == _selected);
        // The desktop's menu is for the wallpaper, not an icon.
        view.PointerReleased += (_, e) => e.Handled |= e.InitialPressMouseButton == MouseButton.Right;
        view.PointerPressed += (_, e) =>
        {
            if (!e.GetCurrentPoint(view).Properties.IsLeftButtonPressed)
                return;
            Select(item.Name);
            Focus();
            if (e.ClickCount == 2)
                Open(item);
            e.Handled = true;
        };
        return view;
    }

    void Mark(Border view, bool selected, bool hover = false)
    {
        if (view.Child is not StackPanel { Children: [ChamferBorder tile, Border plate] })
            return;
        var text = (TextBlock)plate.Child!;
        tile.Res(ChamferBorder.EdgeBrushProperty, Ui.Brush(selected ? "cyan" : "line-strong"));
        tile.Res(ChamferBorder.BackgroundProperty, Ui.Brush(selected || hover ? "surface-300" : "tile"));
        plate.Res(Border.BackgroundProperty, Ui.Brush(selected ? "cyan" : "plate"));
        text.Res(TextBlock.ForegroundProperty, Ui.Brush(selected ? "on-neon" : "ink"));
    }

    void Select(string? name)
    {
        if (name == _selected)
            return;
        _selected = name;
        foreach (var (key, view) in _views)
            Mark(view, key == name);
        if (name is not null)
            _window.Log($"icons: selected {name}");
    }

    void OnKey(object? sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape)
        {
            Select(null);
            e.Handled = true;
            return;
        }
        var current = _items.FirstOrDefault(i => i.Name == _selected);
        if (e.Key == Key.Enter && current is not null)
        {
            Open(current);
            e.Handled = true;
            return;
        }
        (int dc, int dr)? step = e.Key switch
        {
            Key.Up => (0, -1),
            Key.Down => (0, 1),
            Key.Left => (-1, 0),
            Key.Right => (1, 0),
            _ => null,
        };
        if (step is not { } s)
            return;
        e.Handled = true;
        if (current is null)
        {
            Select(_items.OrderBy(i => _at[i.Name].Column).ThenBy(i => _at[i.Name].Row).FirstOrDefault()?.Name);
            return;
        }
        // The nearest item that way.
        var (c, r) = _at[current.Name];
        var next = _items.Where(i => i != current)
            .Select(i => (Item: i, Place: _at[i.Name]))
            .Where(p => s.dc != 0 ? Math.Sign(p.Place.Column - c) == s.dc : p.Place.Column == c && Math.Sign(p.Place.Row - r) == s.dr)
            .OrderBy(p => Math.Abs(p.Place.Column - c) + Math.Abs(p.Place.Row - r) * (s.dc != 0 ? 2 : 1))
            .FirstOrDefault();
        if (next.Item is not null)
            Select(next.Item.Name);
    }

    void Open(DesktopItem item)
    {
        var launcher = new Reika.Desktop.Launcher(ShellHost.Apps.Environment);
        var ok = item.Entry is { } entry ? launcher.Launch(entry) : launcher.Run(["xdg-open", item.Path]);
        _window.Log($"icons: open {item.Name}{(ok ? "" : " failed")}");
    }

    string _layout = "";

    /// <summary>Logs where the icons are, for scripts.</summary>
    void LogLayout()
    {
        var space = PanelSpace(ShellHost.Settings);
        var line = string.Join(", ", _items.Select(i =>
        {
            var (c, r) = _at[i.Name];
            return FormattableString.Invariant($"{i.Name} {space.Left + 8 + c * CellWidth + 42:F0},{space.Top + 8 + r * CellHeight + 34:F0}");
        }));
        if (line == _layout)
            return;
        _layout = line;
        _window.Log($"icons: {line}");
    }
}
