// SPDX-FileCopyrightText: 2026 ReikaDE contributors
// SPDX-License-Identifier: GPL-3.0-or-later

using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Reika.Shell.Panels;
using Reika.Shell.Surfaces;
using Reika.UI;
using Reika.UI.Controls;
using L = Reika.Localization.Localization;

namespace Reika.Shell.Clipboard;

/// <summary>
/// The popup's frame: the switch, a search field, what was copied, the
/// latest first, and what the keys do. Enter or a click puts an entry on the
/// clipboard and closes the popup; pasting it is up to the user. Delete, or
/// the button on a row, forgets one; Clear forgets all.
/// </summary>
sealed class ClipboardView : UserControl
{
    public const double FrameWidth = 440, FrameHeight = 480;
    const double PictureHeight = 56, PictureWidth = 200;

    readonly ClipboardWindow _window;
    readonly ToggleSwitch _keep = new() { Name = "KeepHistory", VerticalAlignment = VerticalAlignment.Center };
    readonly TextBox _search = new() { Name = "ClipboardSearch", Classes = { "search" }, Padding = new Thickness(12, 9) };
    readonly StackPanel _list = new() { Spacing = 2 };
    readonly ScrollViewer _scroll;
    readonly TextBlock _empty = new() { Classes = { "muted" }, TextAlignment = TextAlignment.Center, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(16, 24) };
    readonly Button _clear = new() { Name = "ClearClipboard", Classes = { "ghost", "small" } };
    readonly StackPanel _hints = new() { Orientation = Orientation.Horizontal, Spacing = 12, VerticalAlignment = VerticalAlignment.Center };
    readonly List<Row> _rows = [];
    int _current;
    Point? _pointer;
    bool _refreshing;

    /// <summary>An entry in the list, with its button to forget it.</summary>
    sealed record Row(ClipboardEntry Entry, Panel Panel, Button Button);

    public ClipboardView(ClipboardWindow window)
    {
        _window = window;
        Width = FrameWidth;
        Height = FrameHeight;
        Name = "Clipboard";
        Bind(Avalonia.Automation.AutomationProperties.NameProperty, L.Observe(() => Strings.ShellClipboardName));

        var title = new TextBlock { FontSize = 16, LineHeight = 22, FontWeight = FontWeight.SemiBold, VerticalAlignment = VerticalAlignment.Center };
        title.Bind(TextBlock.TextProperty, L.Observe(() => Strings.ShellClipboardName));
        _keep.Bind(ContentControl.ContentProperty, L.Observe(() => Strings.ShellClipboardKeep));
        _keep.IsCheckedChanged += (_, _) =>
        {
            if (!_refreshing)
                ShellHost.SetClipboardHistory(_keep.IsChecked == true);
        };
        _search.Bind(TextBox.PlaceholderTextProperty, L.Observe(() => Strings.ShellClipboardSearch));
        _search.Bind(Avalonia.Automation.AutomationProperties.NameProperty, L.Observe(() => Strings.ShellClipboardSearch));
        _search.PropertyChanged += (_, e) =>
        {
            if (e.Property == TextBox.TextProperty)
                Refresh(0);
        };
        _clear.Bind(ContentControl.ContentProperty, L.Observe(() => Strings.ShellClipboardClear));
        _clear.Click += (_, _) =>
        {
            _window.Log("clipboard: cleared");
            _search.Focus();
            ShellClipboard.Clear();
        };

        var header = new DockPanel { Margin = new Thickness(0, 0, 0, 12), Children = { _keep.Docked(Dock.Right), title } };
        _search.Margin = new Thickness(0, 0, 0, 12);
        var footer = new DockPanel { Height = 28, Children = { _clear.Docked(Dock.Right), _hints } };
        var line = new PixelLine { Margin = new Thickness(0, 8) };
        line.Res(PixelLine.BrushProperty, Ui.Brush("line"));
        _scroll = new ScrollViewer
        {
            Content = _list,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
        };
        var frame = new ChamferBorder
        {
            Corners = ChamferCorners.Diagonal,
            EdgeThickness = 1,
            Child = new DockPanel
            {
                Margin = new Thickness(16, 16, 16, 8),
                Children =
                {
                    header.Docked(Dock.Top),
                    _search.Docked(Dock.Top),
                    footer.Docked(Dock.Bottom),
                    line.Docked(Dock.Bottom),
                    new Panel { Children = { _scroll, _empty } },
                },
            },
        };
        frame.Res(ChamferBorder.ChamferProperty, "Reika.Radius.Chamfer");
        frame.Res(ChamferBorder.EdgeBrushProperty, Ui.Brush("line-strong"));
        frame.Res(ChamferBorder.BackgroundProperty, Ui.Brush("surface-200"));
        var shadow = new Border { Child = frame };
        shadow.Res(EffectProperty, "Reika.Effect.Elevation");
        Content = shadow;
        this.Res(TextElement.ForegroundProperty, Ui.Brush("ink"));

        AddHandler(TextInputEvent, OnText, RoutingStrategies.Tunnel);
        ShellClipboard.Changed += OnChanged;
        ShellHost.IconsChanged += OnChanged;
        L.LanguageChanged += OnChanged;
        DetachedFromVisualTree += (_, _) =>
        {
            ShellClipboard.Changed -= OnChanged;
            ShellHost.IconsChanged -= OnChanged;
            L.LanguageChanged -= OnChanged;
        };
        Refresh(0);
    }

    /// <summary>Puts the keyboard in the search field.</summary>
    public void FocusSearch() => _search.Focus();

    /// <summary>Where the parts are, for scripts; not what they show.</summary>
    public string Layout(Visual window)
    {
        string At(string name, Visual part)
        {
            var at = part.TranslatePoint(default, window) ?? default;
            return FormattableString.Invariant($"{name} {at.X:F0},{at.Y:F0} {part.Bounds.Width:F0}x{part.Bounds.Height:F0}");
        }
        return $"clipboard: layout: {string.Join("; ", new[] { At("frame", this), At("keep", _keep), At("clear", _clear) }.Concat(_rows.Select((r, i) => At($"row{i}", r.Panel))))}";
    }

    // The same entry stays selected, or what is in its place.
    void OnChanged(object? sender, EventArgs e)
    {
        var id = _rows.Count > 0 ? _rows[_current].Entry.Id : 0;
        var before = _current;
        Refresh(before, id);
    }

    static string Kind(ClipboardKind kind) => kind == ClipboardKind.Picture ? Strings.ShellClipboardPicture : Strings.ShellClipboardFiles;

    void Refresh(int current, long id = 0)
    {
        _refreshing = true;
        _keep.IsChecked = ShellClipboard.IsEnabled;
        _refreshing = false;
        var query = (_search.Text ?? "").Trim();
        var all = ShellClipboard.Entries;
        var shown = ClipboardModel.Search(all, query, Kind);
        var focused = _rows.Exists(r => r.Button.IsFocused);
        _list.Children.Clear();
        _rows.Clear();
        foreach (var entry in shown)
        {
            var row = RowOf(entry);
            _rows.Add(row);
            _list.Children.Add(row.Panel);
        }
        _empty.IsVisible = shown.Count == 0;
        _empty.Text = !ShellClipboard.IsEnabled ? Strings.ShellClipboardOff
            : all.Count == 0 ? Strings.ShellClipboardEmpty : Strings.ShellClipboardNoMatches(query);
        _clear.IsVisible = all.Count > 0;
        _hints.Children.Clear();
        if (shown.Count > 0)
        {
            _hints.Children.Add(new KeyHint("Enter", Strings.ShellClipboardHintCopy));
            // In a search, the key is the field's.
            if (query.Length == 0)
                _hints.Children.Add(new KeyHint("Del", Strings.ShellClipboardHintDelete));
        }
        _hints.Children.Add(new KeyHint("Esc", Strings.ShellClipboardHintClose));
        SetCurrent(id != 0 && _rows.FindIndex(r => r.Entry.Id == id) is var at and >= 0 ? at : current);
        if (focused)
            (_rows.Count > 0 ? (Control)_rows[_current].Button : _search).Focus();
    }

    Row RowOf(ClipboardEntry entry)
    {
        var (content, name) = entry.Kind switch
        {
            ClipboardKind.Picture => (PictureOf(entry), Strings.ShellClipboardPicture),
            ClipboardKind.Files => FilesOf(entry),
            _ => TextOf(entry),
        };
        var button = new Button { Classes = { "clip" }, Content = content };
        button.Res(ThemeProperty, "Reika.Shell.PanelButton");
        Avalonia.Automation.AutomationProperties.SetName(button, name);
        button.Click += (_, _) => Choose(entry);
        // Tab goes from entry to entry, too.
        button.GotFocus += (_, _) => SetCurrent(_rows.FindIndex(r => r.Button == button));

        // Beside the row's button, not in it. For the pointer: the keyboard has Delete.
        var delete = new Button
        {
            Classes = { "power" },
            Focusable = false,
            Content = new Icon { Glyph = "close", Size = 14 },
            HorizontalAlignment = HorizontalAlignment.Right,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(0, 0, 6, 0),
        };
        delete.Res(ThemeProperty, "Reika.Shell.PanelButton");
        ToolTip.SetTip(delete, Strings.ShellClipboardDelete);
        Avalonia.Automation.AutomationProperties.SetName(delete, Strings.ShellClipboardDelete);
        delete.Click += (_, _) => Delete(entry);
        return new Row(entry, new Panel { Children = { button, delete } }, button);
    }

    static (Control, string) TextOf(ClipboardEntry entry)
    {
        var preview = ClipboardModel.Preview(entry.Text);
        return (new TextBlock
        {
            Text = preview,
            TextWrapping = TextWrapping.Wrap,
            TextTrimming = TextTrimming.CharacterEllipsis,
            MaxLines = 2,
            VerticalAlignment = VerticalAlignment.Center,
        }.AsData(), preview);
    }

    static (Control, string) FilesOf(ClipboardEntry entry)
    {
        var (names, folder) = ClipboardModel.Files(entry.Text);
        var icon = new AppIcon(32) { Names = ShellHost.Mime.IconsFor(names[0]), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 12, 0) };
        var name = new TextBlock { Text = ClipboardModel.Preview(names[0]), TextTrimming = TextTrimming.CharacterEllipsis }.AsData();
        var where = new TextBlock { Text = folder, Classes = { "muted" }, FontSize = 11, LineHeight = 16, TextTrimming = TextTrimming.CharacterEllipsis }.AsData();
        var first = new DockPanel();
        if (names.Count > 1)
        {
            first.Children.Add(new TextBlock { Text = Strings.ShellClipboardMore(names.Count - 1), Classes = { "muted" }, Margin = new Thickness(8, 0, 0, 0) }.Docked(Dock.Right));
        }
        first.Children.Add(name);
        first.HorizontalAlignment = HorizontalAlignment.Left;
        return (new DockPanel
        {
            Children = { icon.Docked(Dock.Left), new StackPanel { VerticalAlignment = VerticalAlignment.Center, Children = { first, where } } },
        }, string.Join(", ", names.Take(5)));
    }

    static StackPanel PictureOf(ClipboardEntry entry)
    {
        var image = new Image
        {
            Stretch = Stretch.Uniform,
            // Small ones, an icon say, are not made larger.
            StretchDirection = StretchDirection.DownOnly,
            MaxHeight = PictureHeight,
            MaxWidth = PictureWidth,
            HorizontalAlignment = HorizontalAlignment.Left,
        };
        var size = new TextBlock { Classes = { "muted" }, FontSize = 11, LineHeight = 16 };
        var content = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 12,
            // The rows do not move when the picture comes.
            Height = PictureHeight,
            Children =
            {
                image,
                new StackPanel
                {
                    VerticalAlignment = VerticalAlignment.Center,
                    Children = { new TextBlock { Text = Strings.ShellClipboardPicture }, size },
                },
            },
        };
        Load();
        return content;

        async void Load()
        {
            if (await ClipboardPictures.Of(entry) is not { } small)
                return;
            image.Source = small.Image;
            size.Text = Strings.ShellClipboardSize(FormattableString.Invariant($"{small.Width}"), FormattableString.Invariant($"{small.Height}"));
        }
    }

    void Choose(ClipboardEntry entry)
    {
        ShellClipboard.Choose(entry);
        _window.Log($"clipboard: chose {entry.Kind}");
        ClipboardHost.Close();
    }

    void Delete(ClipboardEntry entry)
    {
        ShellClipboard.Remove(entry);
        _window.Log($"clipboard: deleted {entry.Kind}");
    }

    void SetCurrent(int index)
    {
        Mark(index);
        if (_rows.Count > 0)
            _rows[_current].Panel.BringIntoView();
    }

    void Mark(int index)
    {
        _current = _rows.Count == 0 ? 0 : Math.Clamp(index, 0, _rows.Count - 1);
        for (var i = 0; i < _rows.Count; i++)
            _rows[i].Button.Classes.Set("current", i == _current);
    }

    protected override void OnPointerEntered(PointerEventArgs e)
    {
        base.OnPointerEntered(e);
        OnPointer(e);
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        OnPointer(e);
    }

    /// <summary>
    /// Selects the entry the pointer moved to, as in the launcher: one that
    /// only lies under a pointer that rests is not meant.
    /// </summary>
    void OnPointer(PointerEventArgs e)
    {
        var at = e.GetPosition(this);
        var moved = _pointer is { } before && before != at;
        _pointer = at;
        if (!moved || e.Pointer.Type == PointerType.Touch)
            return;
        var index = _rows.FindIndex(r => r.Panel.IsPointerOver);
        if (index < 0 || index == _current)
            return;
        // The keyboard stays in the search field, but does not stay on another entry.
        if (_rows.Exists(r => r.Button.IsFocused))
            _search.Focus();
        Mark(index);
    }

    /// <summary>The window's keys, before what has the focus gets them.</summary>
    public void OnKey(object? sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape)
        {
            ClipboardHost.Close();
            e.Handled = true;
            return;
        }
        var inSearch = _search.IsKeyboardFocusWithin;
        var onRow = _rows.FindIndex(r => r.Button.IsFocused);
        if (_rows.Count == 0 || (!inSearch && onRow < 0))
            return;
        if (onRow >= 0)
            _current = onRow;
        switch (e.Key)
        {
            case Key.Enter:
                Choose(_rows[_current].Entry);
                break;
            case Key.Delete when onRow >= 0 || string.IsNullOrEmpty(_search.Text):
                Delete(_rows[_current].Entry);
                break;
            case Key.Up when _current == 0:
                _search.Focus();
                break;
            case Key.Up or Key.Down or Key.PageUp or Key.PageDown:
                var step = e.Key switch { Key.Up => -1, Key.Down => 1, Key.PageUp => -5, _ => 5 };
                SetCurrent(_current + step);
                if (onRow >= 0)
                    _rows[_current].Button.Focus();
                break;
            default:
                return;
        }
        e.Handled = true;
    }

    // Typing on an entry goes to the search field.
    void OnText(object? sender, TextInputEventArgs e)
    {
        if (_search.IsKeyboardFocusWithin || string.IsNullOrWhiteSpace(e.Text))
            return;
        _search.Focus();
        _search.Text = (_search.Text ?? "") + e.Text;
        _search.CaretIndex = _search.Text.Length;
        e.Handled = true;
    }
}
