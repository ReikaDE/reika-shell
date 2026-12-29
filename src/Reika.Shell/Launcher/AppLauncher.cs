// SPDX-FileCopyrightText: 2026 ReikaDE contributors
// SPDX-License-Identifier: GPL-3.0-or-later

using Reika.UI;
using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Reika.Desktop;
using Reika.Shell.Panels;
using Reika.UI.Controls;
using L = Reika.Localization.Localization;

namespace Reika.Shell.Launcher;

/// <summary>
/// The launcher's frame (the design's AppLauncher): on the left the user,
/// the categories, and the power buttons; on the right a greeting, the
/// search field, and the programs, four to a row. Typing searches every
/// program's names, descriptions, and keywords in every language; Enter
/// starts the first result, or the one the arrows or the pointer moved to.
/// A right click adds a program to the favorites or takes it out.
/// </summary>
sealed class AppLauncher : UserControl
{
    public const double FrameWidth = 640, FrameHeight = 460;

    readonly LauncherWindow _window;
    readonly TextBox _search;
    readonly TextBlock _greeting = new() { FontSize = 20, LineHeight = 26, FontWeight = FontWeight.SemiBold };
    readonly TextBlock _label = new() { Classes = { "label" } };
    readonly UniformGrid _grid = new() { Columns = 4, VerticalAlignment = VerticalAlignment.Top };
    readonly ScrollViewer _scroll;
    readonly TextBlock _empty = new() { Classes = { "muted" }, TextAlignment = TextAlignment.Center, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 24) };
    readonly Dictionary<LauncherView, Button> _categories = [];
    readonly List<(Button Button, DesktopEntry Entry)> _apps = [];
    LauncherView _view = LauncherView.Favorites;
    int _current;
    Point? _pointer;

    public AppLauncher(LauncherWindow window)
    {
        _window = window;
        Width = FrameWidth;
        Height = FrameHeight;
        Name = "AppLauncher";
        Bind(Avalonia.Automation.AutomationProperties.NameProperty, L.Observe(() => Strings.ShellLauncherName));
        // With no favorites, All apps.
        if (LauncherModel.InView([], LauncherView.Favorites, ShellHost.Settings.Favorites, ShellHost.Apps.ById, L.Culture).Count == 0)
            _view = LauncherView.All;

        _search = new TextBox { Name = "LauncherSearch", Classes = { "search" } };
        _search.Bind(TextBox.PlaceholderTextProperty, L.Observe(() => Strings.ShellLauncherSearch));
        _search.Bind(Avalonia.Automation.AutomationProperties.NameProperty, L.Observe(() => Strings.ShellLauncherSearch));
        var key = new TextBlock { Text = Strings.ShellLauncherKey, FontSize = 11, LineHeight = 14, Classes = { "mono", "muted" } };
        var kbd = new ChamferBorder { Child = key, Padding = new Thickness(5, 1), EdgeThickness = 1, Margin = new Thickness(8, 0, 0, 0) };
        kbd.Res(ChamferBorder.EdgeBrushProperty, Ui.Brush("line-strong"));
        _search.InnerRightContent = kbd;
        _search.Padding = new Thickness(12, 9);
        _search.PropertyChanged += (_, e) =>
        {
            if (e.Property == TextBox.TextProperty)
                Refresh();
        };

        _scroll = new ScrollViewer
        {
            Content = _grid,
            HorizontalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled,
            VerticalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Auto,
        };

        var main = new DockPanel { Margin = new Thickness(16) };
        foreach (var top in new Control[] { _greeting, _search, _label })
        {
            top.Margin = new Thickness(0, 0, 0, 12);
            DockPanel.SetDock(top, Dock.Top);
            main.Children.Add(top);
        }
        main.Children.Add(new Panel { Children = { _scroll, _empty } });
        var mainArea = new Border { Child = main };
        mainArea.Res(Border.BackgroundProperty, Ui.Brush("surface-200"));
        Grid.SetColumn(mainArea, 1);

        var body = new Grid { ColumnDefinitions = new ColumnDefinitions("180,*"), Children = { Side(), mainArea } };
        var frame = new ChamferBorder
        {
            Corners = ChamferCorners.Diagonal,
            EdgeThickness = 1,
            Child = body,
        };
        frame.Res(ChamferBorder.ChamferProperty, "Reika.Radius.Chamfer");
        frame.Res(ChamferBorder.EdgeBrushProperty, Ui.Brush("line-strong"));
        frame.Res(ChamferBorder.BackgroundProperty, Ui.Brush("surface-200"));
        var shadow = new Border { Child = frame };
        shadow.Res(EffectProperty, "Reika.Effect.Elevation");
        Content = shadow;
        this.Res(TextElement.ForegroundProperty, Ui.Brush("ink"));

        AddHandler(KeyDownEvent, OnKey, RoutingStrategies.Tunnel);
        AddHandler(TextInputEvent, OnText, RoutingStrategies.Tunnel);
        ShellHost.SettingsChanged += OnChanged;
        ShellHost.IconsChanged += OnChanged;
        L.LanguageChanged += OnChanged;
        DetachedFromVisualTree += (_, _) =>
        {
            ShellHost.SettingsChanged -= OnChanged;
            ShellHost.IconsChanged -= OnChanged;
            L.LanguageChanged -= OnChanged;
        };
        Refresh();
    }

    /// <summary>Puts the keyboard in the search field.</summary>
    public void FocusSearch() => _search.Focus();

    void OnChanged(object? sender, EventArgs e) => Refresh(rebuild: true);

    Control Side()
    {
        var (full, _) = Who();
        var initial = new TextBlock
        {
            Text = full.Length > 0 ? char.ToUpper(full[0], CultureInfo.CurrentCulture).ToString() : "?",
            FontSize = 14,
            FontWeight = FontWeight.Bold,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
        };
        initial.Res(TextBlock.ForegroundProperty, Ui.Brush("magenta"));
        var avatar = new ChamferBorder { Width = 32, Height = 32, EdgeThickness = 1, Child = initial };
        avatar.Res(ChamferBorder.BackgroundProperty, Ui.Brush("surface-300"));
        avatar.Res(ChamferBorder.EdgeBrushProperty, Ui.Brush("magenta"));
        var host = new TextBlock { Text = Environment.MachineName, FontSize = 11, LineHeight = 14, Classes = { "mono", "muted" } };
        // The account's and the machine's names.
        var user = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 8,
            Margin = new Thickness(8, 0, 8, 16),
            Children =
            {
                avatar,
                new StackPanel
                {
                    VerticalAlignment = VerticalAlignment.Center,
                    Children = { new TextBlock { Text = full, TextTrimming = TextTrimming.CharacterEllipsis, MaxWidth = 116 }, host },
                },
            },
        }.AsData();
        var browse = new TextBlock { Classes = { "label" }, Margin = new Thickness(8, 0, 8, 6) };
        browse.Bind(TextBlock.TextProperty, L.Observe(() => Strings.ShellLauncherBrowse.ToUpper(L.Culture)));

        var list = new StackPanel { Spacing = 2 };
        list.Children.Add(user);
        list.Children.Add(browse);
        foreach (var view in LauncherModel.Views)
        {
            var text = new TextBlock { FontSize = 13, LineHeight = 18, VerticalAlignment = VerticalAlignment.Center };
            text.Bind(TextBlock.TextProperty, L.Observe(() => ViewName(view)));
            var button = new Button
            {
                Name = "Category-" + view,
                Classes = { "cat" },
                Content = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Children = { CategoryGlyph.Of(LauncherModel.Glyph(view), 16), text } },
                HorizontalContentAlignment = HorizontalAlignment.Stretch,
            };
            button.Res(ThemeProperty, "Reika.Shell.PanelButton");
            button.Click += (_, _) =>
            {
                _view = view;
                _search.Text = "";
                Refresh();
                _window.Log($"launcher: category {view}");
                _search.Focus();
            };
            _categories[view] = button;
            list.Children.Add(button);
        }

        var power = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 2, Margin = new Thickness(0, 8, 0, 0) };
        // Lock locks; the others open the power prompt with their action and its countdown.
        power.Children.Add(PowerButton("LauncherLock", "lock", () => Strings.ShellLauncherLock, null));
        power.Children.Add(PowerButton("LauncherLogout", "logout", () => Strings.ShellLauncherLogout, Power.PowerAction.Logout));
        power.Children.Add(PowerButton("LauncherPower", "power", () => Strings.ShellLauncherShutdown, Power.PowerAction.Shutdown));
        var powerLine = new PixelLine();
        powerLine.Res(PixelLine.BrushProperty, Ui.Brush("line"));
        var bottom = new StackPanel { Children = { powerLine, power } };
        DockPanel.SetDock(bottom, Dock.Bottom);

        var dock = new DockPanel { Margin = new Thickness(8, 16), Children = { bottom, list } };
        var edge = new PixelLine { Orientation = Orientation.Vertical, HorizontalAlignment = HorizontalAlignment.Right };
        edge.Res(PixelLine.BrushProperty, Ui.Brush("line"));
        var side = new Border { Child = new Panel { Children = { dock, edge } } };
        side.Res(Border.BackgroundProperty, Ui.Brush("surface-100"));
        return side;
    }

    Button PowerButton(string name, string glyph, Func<string> tip, Power.PowerAction? action)
    {
        var button = new Button { Name = name, Classes = { "power" }, Content = new Icon { Glyph = glyph, Size = 16 } };
        button.Res(ThemeProperty, "Reika.Shell.PanelButton");
        button.Bind(ToolTip.TipProperty, L.Observe(tip));
        button.Bind(Avalonia.Automation.AutomationProperties.NameProperty, L.Observe(tip));
        button.Click += (_, _) =>
        {
            var output = _window.OutputName;
            _window.Log($"launcher: {name}");
            _window.CloseLauncher();
            if (action is { } a)
                Power.PowerHost.Open(a, output, "the launcher");
            else
                Power.PowerHost.Lock("the launcher");
        };
        return button;
    }

    static string ViewName(LauncherView view) => view switch
    {
        LauncherView.Favorites => Strings.ShellLauncherFavorites,
        LauncherView.All => Strings.ShellLauncherAll,
        LauncherView.Network => Strings.ShellLauncherNetwork,
        LauncherView.Media => Strings.ShellLauncherMedia,
        LauncherView.Development => Strings.ShellLauncherDevelopment,
        _ => Strings.ShellLauncherSystem,
    };

    string _shown = "";

    /// <summary>Shows the programs for the search, or else the category.</summary>
    void Refresh(bool rebuild = false)
    {
        var culture = L.Culture;
        var query = (_search.Text ?? "").Trim();
        Greet(culture);
        foreach (var (view, button) in _categories)
            button.Classes.Set("selected", query.Length == 0 && view == _view);
        _label.Text = (query.Length > 0 ? Strings.ShellLauncherResults : ViewName(_view)).ToUpper(culture);

        var shown = ShellHost.Apps.Shown(culture).ToList();
        var entries = query.Length > 0
            ? LauncherModel.Search(shown, query, culture)
            : LauncherModel.InView(shown, _view, ShellHost.Settings.Favorites, ShellHost.Apps.ById, culture);
        var ids = string.Join('\n', entries.Select(e => e.Id));
        if (!rebuild && ids == _shown)
            return;
        _shown = ids;
        _grid.Children.Clear();
        _apps.Clear();
        foreach (var entry in entries)
        {
            var button = AppButton(entry, culture);
            _apps.Add((button, entry));
            _grid.Children.Add(button);
        }
        _grid.Rows = Math.Max(1, (entries.Count + 3) / 4);
        _empty.Text = entries.Count > 0 ? "" : query.Length > 0 ? Strings.ShellLauncherNoMatches(query)
            : _view == LauncherView.Favorites ? Strings.ShellLauncherNoFavorites : Strings.ShellLauncherNothing;
        _empty.IsVisible = entries.Count == 0;
        _scroll.Offset = default;
        SetCurrent(0);
        _window.Log(query.Length > 0
            ? $"launcher: {entries.Count} for \"{query}\": {string.Join(", ", entries.Take(8).Select(e => e.Id))}"
            : $"launcher: {_view}, {entries.Count}: {string.Join(", ", entries.Take(8).Select(e => e.Id))}");
    }

    void Greet(CultureInfo culture)
    {
        var (_, first) = Who();
        const string Mark = "\u0001";
        var hour = ClockButton.Now().Hour;
        var text = hour is >= 5 and < 12 ? Strings.ShellLauncherMorning(Mark)
            : hour is >= 12 and < 18 ? Strings.ShellLauncherAfternoon(Mark)
            : Strings.ShellLauncherEvening(Mark);
        var at = text.IndexOf(Mark, StringComparison.Ordinal);
        var name = new Run(first);
        name.Bind(Run.ForegroundProperty, _greeting.GetResourceObservable(Ui.Brush("cyan")));
        _greeting.Inlines = at < 0
            ? [new Run(text)]
            : [new Run(text[..at]), name, new Run(text[(at + 1)..])];
    }

    /// <summary>A program's icon over its name.</summary>
    internal static Control Tile(DesktopEntry entry, CultureInfo culture)
    {
        var icon = new AppIcon(28) { Names = entry.Icon.Length > 0 ? [entry.Icon, "application-x-executable"] : ["application-x-executable"] };
        icon.HorizontalAlignment = HorizontalAlignment.Center;
        icon.VerticalAlignment = VerticalAlignment.Center;
        var tile = new ChamferBorder { Width = 40, Height = 40, Corners = ChamferCorners.Diagonal, Chamfer = 6, Child = icon };
        tile.Res(ChamferBorder.BackgroundProperty, Ui.Brush("surface-300"));
        var text = new TextBlock
        {
            Text = entry.Name.For(culture),
            FontSize = 12,
            LineHeight = 16,
            TextAlignment = TextAlignment.Center,
            TextWrapping = TextWrapping.Wrap,
            TextTrimming = TextTrimming.CharacterEllipsis,
            MaxLines = 2,
        }.AsData();
        return new StackPanel { Spacing = 6, Children = { tile, text } };
    }

    Button AppButton(DesktopEntry entry, CultureInfo culture)
    {
        var name = entry.Name.For(culture);
        var button = new Button
        {
            Name = "App-" + entry.Id,
            Classes = { "app" },
            Content = Tile(entry, culture),
        };
        button.Res(ThemeProperty, "Reika.Shell.PanelButton");
        button.HorizontalContentAlignment = HorizontalAlignment.Stretch;
        var tip = entry.Comment?.For(culture) is { Length: > 0 } comment ? $"{name}\n{comment}" : name;
        ToolTip.SetTip(button, tip);
        button.Click += (_, _) => Start(entry);
        // Tab goes from program to program, too.
        button.GotFocus += (_, _) => SetCurrent(_apps.FindIndex(a => a.Button == button));
        button.ContextRequested += (_, e) =>
        {
            Favorite(button, entry);
            e.Handled = true;
        };
        return button;
    }

    void Favorite(Button button, DesktopEntry entry)
    {
        var favorites = ShellHost.Settings.Favorites;
        var isFavorite = favorites.Contains(entry.Id, StringComparer.Ordinal);
        var item = new MenuItem { Header = isFavorite ? Strings.ShellLauncherRemoveFavorite : Strings.ShellLauncherAddFavorite };
        item.Click += (_, _) =>
        {
            ShellHost.SetFavorites(isFavorite
                ? favorites.Where(f => f != entry.Id).ToList()
                : [.. favorites, entry.Id]);
            _window.Log($"launcher: {(isFavorite ? "unfavorite" : "favorite")} {entry.Id}");
        };
        var menu = new MenuFlyout { Items = { item }, Placement = PlacementMode.Pointer };
        menu.Opened += (_, _) =>
        {
            Ui.FocusMenu(menu);
            Ui.CloseWithWindow(menu);
        };
        menu.ShowAt(button, showAtPointer: true);
    }

    void Start(DesktopEntry entry)
    {
        var ok = new Reika.Desktop.Launcher(ShellHost.Apps.Environment).Launch(entry);
        _window.Log($"launcher: start {entry.Id}{(ok ? "" : " failed")}");
        _window.CloseLauncher();
    }

    void SetCurrent(int index)
    {
        Mark(index);
        if (_apps.Count > 0)
            _apps[_current].Button.BringIntoView();
    }

    void Mark(int index)
    {
        _current = _apps.Count == 0 ? 0 : Math.Clamp(index, 0, _apps.Count - 1);
        for (var i = 0; i < _apps.Count; i++)
            _apps[i].Button.Classes.Set("current", i == _current);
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
    /// Selects the program the pointer moved to, so that it and the arrows
    /// share one selection. One that only lies under the pointer, because
    /// the launcher opened there, a search changed, or the list scrolled, is
    /// not meant. The list does not scroll to it, or it would run away.
    /// </summary>
    void OnPointer(PointerEventArgs e)
    {
        var at = e.GetPosition(this);
        var moved = _pointer is { } before && before != at;
        _pointer = at;
        if (!moved || e.Pointer.Type == PointerType.Touch)
            return;
        var index = _apps.FindIndex(a => a.Button.IsPointerOver);
        if (index < 0 || index == _current)
            return;
        // The keyboard stays in the search field, but does not stay on another program.
        if (_apps.Exists(a => a.Button.IsFocused))
            _search.Focus();
        Mark(index);
    }

    void OnKey(object? sender, KeyEventArgs e)
    {
        var inSearch = _search.IsKeyboardFocusWithin;
        switch (e.Key)
        {
            case Key.Escape:
                _window.CloseLauncher();
                e.Handled = true;
                return;
            case Key.Enter when _apps.Count > 0 && (inSearch || _apps[_current].Button.IsFocused):
                Start(_apps[_current].Entry);
                e.Handled = true;
                return;
        }
        // Up and down move by a row from the search field; left and right
        // stay with its text.
        var step = e.Key switch
        {
            Key.Down => 4,
            Key.Up => -4,
            Key.Right when !inSearch => 1,
            Key.Left when !inSearch => -1,
            _ => 0,
        };
        if (step == 0 || _apps.Count == 0)
            return;
        var focusedApp = _apps.FindIndex(a => a.Button.IsFocused);
        if (focusedApp < 0 && !inSearch)
            return;
        if (focusedApp >= 0)
            _current = focusedApp;
        var next = _current + step;
        if (next < 0)
        {
            // Above the first row: back to the search field.
            _search.Focus();
            e.Handled = true;
            return;
        }
        SetCurrent(Math.Min(next, _apps.Count - 1));
        if (!inSearch)
            _apps[_current].Button.Focus();
        e.Handled = true;
    }

    // Typing on a program goes to the search field.
    void OnText(object? sender, TextInputEventArgs e)
    {
        if (_search.IsKeyboardFocusWithin || string.IsNullOrEmpty(e.Text))
            return;
        _search.Focus();
        _search.Text = (_search.Text ?? "") + e.Text;
        _search.CaretIndex = _search.Text.Length;
        e.Handled = true;
    }

    static (string Full, string First)? _who;

    /// <summary>The user's name from the account (its first part for the greeting), else the login name.</summary>
    static (string Full, string First) Who()
    {
        if (_who is { } known)
            return known;
        var login = Environment.UserName;
        var result = (login, login);
        try
        {
            foreach (var line in File.ReadLines("/etc/passwd"))
            {
                var parts = line.Split(':');
                if (parts.Length < 5 || parts[0] != login)
                    continue;
                var full = parts[4].Split(',')[0].Trim();
                if (full.Length > 0)
                    result = (full, full.Split(' ', StringSplitOptions.RemoveEmptyEntries)[0]);
                break;
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
        }
        _who = result;
        return result;
    }
}
