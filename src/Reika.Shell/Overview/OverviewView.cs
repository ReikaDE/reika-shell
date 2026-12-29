// SPDX-FileCopyrightText: 2026 ReikaDE contributors
// SPDX-License-Identifier: GPL-3.0-or-later

using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Reika.Shell.Launcher;
using Reika.Shell.Panels;
using Reika.Shell.Surfaces;
using Reika.UI;
using L = Reika.Localization.Localization;

namespace Reika.Shell.Overview;

/// <summary>
/// What the overview shows (the design's <c>Overview</c>): the desktops, a
/// search field, the windows of the desktop that is shown with their live
/// pictures, and the keys. A search shows the windows it finds on every
/// desktop, and programs. More than fits scrolls.
/// </summary>
sealed class OverviewView : UserControl
{
    const double Gap = 16, MaxWindowsWidth = 1100;

    // A row on most screens.
    const int MostApps = 8;

    // The glow of the active window reaches past the list's edge.
    const double Glow = 8;

    readonly string _output;
    readonly WrapPanel _desks = new() { Name = "OverviewDesktops", ItemSpacing = 12, LineSpacing = 12, HorizontalAlignment = HorizontalAlignment.Center };
    readonly WrapPanel _windows = new()
    {
        Name = "OverviewWindows",
        ItemSpacing = Gap,
        LineSpacing = Gap,
        MaxWidth = MaxWindowsWidth,
        ItemsAlignment = WrapPanelItemsAlignment.Center,
        HorizontalAlignment = HorizontalAlignment.Center,
        Margin = new Thickness(Glow),
    };
    readonly ScrollViewer _scroll;
    readonly TextBox _search = new() { Name = "OverviewSearch", Classes = { "search" }, Width = 420, Margin = new Thickness(0, Gap, 0, 0), HorizontalAlignment = HorizontalAlignment.Center };
    readonly Button _add = new() { Name = "AddDesktop", Classes = { "add" }, Width = 48, Height = 93, VerticalAlignment = VerticalAlignment.Top };
    readonly Border _empty;
    readonly TextBlock _emptyText = new() { TextWrapping = Avalonia.Media.TextWrapping.Wrap };
    readonly WrapPanel _apps = new() { ItemSpacing = 4, LineSpacing = 4 };
    readonly Border _appsPart;
    readonly Border _hint;
    readonly TextBlock _dragHint = KeyHint.Word(Strings.ShellOverviewDrag);
    readonly Action<string> _write;
    readonly Dictionary<int, OverviewDesktop> _byNumber = [];
    readonly Dictionary<long, OverviewCard> _cards = [];
    string _query = "";
    int _sketches;

    /// <param name="output">The screen it is on.</param>
    /// <param name="write">For logs.</param>
    public OverviewView(string output, Action<string> write)
    {
        _output = output;
        _write = write;
        _search.PlaceholderText = Strings.ShellOverviewSearch;
        AutomationProperties.SetName(_search, Strings.ShellOverviewSearch);
        _search.InnerRightContent = new KeyCap("Meta+W") { Margin = new Thickness(8, 0, 0, 0) };
        _search.PropertyChanged += (_, e) =>
        {
            if (e.Property == TextBox.TextProperty)
                Search();
        };
        _add.Res(ThemeProperty, "Reika.Shell.PanelButton");
        _add.Content = new TextBlock { Text = "+", Classes = { "mono" }, FontSize = 24, LineHeight = 24 }.AsData();
        ToolTip.SetTip(_add, Strings.ShellOverviewAdd);
        AutomationProperties.SetName(_add, Strings.ShellOverviewAdd);
        _add.Click += (_, _) =>
        {
            _write("adding a desktop");
            DesktopKeeper.Add();
            FocusSearch();
        };
        _desks.Children.Add(_add);
        var label = new TextBlock { Classes = { "label" }, HorizontalAlignment = HorizontalAlignment.Center, Text = Strings.ShellOverviewApps.ToUpper(L.Culture) };
        _appsPart = new Border
        {
            Name = "OverviewApps",
            Padding = new Thickness(16, 8),
            Margin = new Thickness(Glow),
            HorizontalAlignment = HorizontalAlignment.Center,
            Child = new StackPanel { Spacing = 8, Children = { label, _apps } },
        }.Res(Border.BackgroundProperty, Ui.Brush("plate"));
        _empty = new Border
        {
            Name = "OverviewEmpty",
            Padding = new Thickness(16, 12),
            Margin = new Thickness(Glow),
            HorizontalAlignment = HorizontalAlignment.Center,
            Child = _emptyText,
        }.Res(Border.BackgroundProperty, Ui.Brush("plate"));
        _scroll = new ScrollViewer
        {
            Content = new StackPanel { Children = { _windows, _empty, _appsPart } },
            Margin = new Thickness(0, Gap - Glow),
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
        };
        _hint = new Border
        {
            Padding = new Thickness(10, 6),
            HorizontalAlignment = HorizontalAlignment.Center,
            Child = new WrapPanel
            {
                ItemSpacing = 16,
                LineSpacing = 4,
                Children =
                {
                    new KeyHint("Meta+W", Strings.ShellOverviewHint),
                    new KeyHint("Ctrl+Alt+←/→", Strings.ShellOverviewSwitch),
                    _dragHint,
                    new KeyHint("Esc", Strings.ShellOverviewClose),
                },
            },
        }.Res(Border.BackgroundProperty, Ui.Brush("plate"));
        AutomationProperties.SetName(_windows, Strings.ShellSwitcherTitle);
        AutomationProperties.SetName(this, Strings.ShellOverviewName);
        Content = new DockPanel
        {
            Margin = new Thickness(24, 16),
            Children = { _desks.Docked(Dock.Top), _search.Docked(Dock.Top), _hint.Docked(Dock.Bottom), _scroll },
        };
        this.Res(TextElement.ForegroundProperty, Ui.Brush("ink"));
    }

    /// <summary>What Enter goes to: a window's <see cref="OverviewCard"/> or an <see cref="OverviewApp"/>.</summary>
    public Control? Selected { get; private set; }

    public Control? First => Items().FirstOrDefault();

    /// <summary>A program's tile was clicked.</summary>
    public event EventHandler<OverviewApp>? AppClicked;

    /// <summary>The windows and the programs, in order.</summary>
    IEnumerable<Control> Items() => _windows.Children.Concat(_apps.Children);

    /// <summary>Puts the keyboard in the search field.</summary>
    public void FocusSearch() => _search.Focus();

    /// <summary>Text typed while something else has the keyboard goes into the search.</summary>
    public void Type(string text)
    {
        FocusSearch();
        _search.Text += text;
        _search.CaretIndex = _search.Text?.Length ?? 0;
    }

    /// <summary>Empties the search; false when it is empty already.</summary>
    public bool ClearSearch()
    {
        if (string.IsNullOrEmpty(_search.Text))
            return false;
        _search.Text = "";
        return true;
    }

    void Search()
    {
        var query = (_search.Text ?? "").Trim();
        if (query == _query)
            return;
        _query = query;
        Update();
        if (query.Length > 0)
        {
            Select(First);
            _scroll.Offset = default;
            _write($"search: {_windows.Children.Count} windows, {_apps.Children.Count} programs");
        }
        else
        {
            SelectActive();
            _write("search: none");
        }
        Reveal();
    }

    /// <summary>The desktop at a point of this view, for a window dragged there from <paramref name="from"/>.</summary>
    public OverviewDesktop? DesktopAt(Point at, int from) => _byNumber.Values.FirstOrDefault(d =>
        d.Desk?.Number != from && d.TranslatePoint(default, this) is { } corner && new Rect(corner, d.Bounds.Size).Contains(at));

    /// <summary>Marks where a dragged window would go; null for nowhere.</summary>
    public void SetTarget(OverviewDesktop? target)
    {
        foreach (var desk in _byNumber.Values)
            desk.IsTarget = desk == target;
    }

    /// <summary>Moves a window to another desktop.</summary>
    public void Send(ShellToplevel window, int number)
    {
        _write($"moving {window.Id} to desktop {number}");
        ShellWindows.MoveToDesktop(window, number);
        FocusSearch();
    }

    /// <summary>Whether a click there is beside everything: it closes the overview.</summary>
    public bool IsBackground(Visual hit) => !Within(hit, _desks) && !Within(hit, _search) && !Within(hit, _appsPart) && !Within(hit, _hint) && !Within(hit, _empty) && !(hit is Control { TemplatedParent: ScrollBar } or ScrollBar);

    static bool Within(Visual hit, Visual part) => hit != part && part.IsVisualAncestorOf(hit) || hit == part && part is Border;

    /// <summary>The desktops and the windows, for logs.</summary>
    public IEnumerable<Control> Parts() => _byNumber.OrderBy(d => d.Key).Select(d => (Control)d.Value.Button)
        .Concat(_byNumber.OrderBy(d => d.Key).Select(d => d.Value.Remove)).Append(_add).Append(_search).Where(c => c.IsVisible).Concat(Items());

    /// <summary>Shows the desktops and windows as they are now. Cards stay while their window does: a new picture would flicker.</summary>
    public void Update()
    {
        var all = ShellWindows.Windows.Where(w => w.Parent is null)
            .OrderBy(w => ShellHost.Order.IndexOf(w.Id)).ThenBy(w => w.Id).ToList();
        var desks = ShellWindows.Desktops.OrderBy(d => d.Number).ToList();
        foreach (var number in _byNumber.Keys.Where(n => desks.All(d => d.Number != n)).ToList())
        {
            _byNumber.Remove(number, out var gone);
            _desks.Children.Remove(gone!);
        }
        foreach (var desk in desks)
        {
            if (!_byNumber.TryGetValue(desk.Number, out var shown))
            {
                _byNumber[desk.Number] = shown = Desktop(desk.Number);
                _desks.Children.Insert(Math.Min(desk.Number - 1, _desks.Children.Count), shown);
            }
            shown.Update(desk, all.Where(w => w.Desktop == desk.Number).ToList(), _output, desks.Count > 1);
        }
        _add.IsVisible = desks.Count is > 0 and < DesktopKeeper.Most;
        var canMove = ShellWindows.CanMoveToDesktop && desks.Count > 1;
        _dragHint.IsVisible = canMove;

        var current = desks.Find(d => d.Active)?.Number;
        // Without desktops, every window. A search looks on all of them, the shown one first.
        var windows = _query.Length > 0
            ? all.Where(w => LauncherModel.Matches(_query, w.Title, TaskButton.AppName(w.AppId))).OrderBy(w => w.Desktop != current).ToList()
            : all.Where(w => current is null || w.Desktop == current).ToList();
        var at = Selected is OverviewCard ? _windows.Children.IndexOf(Selected) : -1;
        foreach (var id in _cards.Keys.Where(id => windows.All(w => w.Id != id)).ToList())
        {
            _cards.Remove(id, out var gone);
            _windows.Children.Remove(gone!);
            if (Selected == gone)
                Selected = null;
        }
        for (var i = 0; i < windows.Count; i++)
        {
            if (!_cards.TryGetValue(windows[i].Id, out var card))
                _cards[windows[i].Id] = card = new OverviewCard(windows[i], _sketches++, (c, number) => Send(c.Window, number));
            card.Update(windows[i]);
            card.SetDesktops(desks, canMove);
            if (i < _windows.Children.Count && _windows.Children[i] == card)
                continue;
            _windows.Children.Remove(card);
            _windows.Children.Insert(i, card);
        }
        _windows.IsVisible = windows.Count > 0;
        _empty.IsVisible = windows.Count == 0;
        _emptyText.Text = _query.Length > 0 ? Strings.ShellOverviewNoMatches(_query) : Strings.ShellOverviewEmpty;
        ShowApps();
        // The selected window closed or went to another desktop: the next one.
        if (at >= 0 && Selected is null && windows.Count > 0)
            Select(_windows.Children[Math.Min(at, windows.Count - 1)]);
    }

    OverviewDesktop Desktop(int number)
    {
        var shown = new OverviewDesktop(number);
        shown.Button.Click += (_, _) =>
        {
            ClearSearch();
            if (shown.Desk is { Active: false } desk)
                ShellWindows.ActivateDesktop(desk);
            FocusSearch();
        };
        shown.Remove.Click += (_, _) =>
        {
            if (shown.Desk is not { } desk)
                return;
            _write($"removing desktop {desk.Number}");
            DesktopKeeper.Remove(desk);
            FocusSearch();
        };
        return shown;
    }

    /// <summary>The programs the search finds. Tiles stay while the result does.</summary>
    void ShowApps()
    {
        var entries = _query.Length > 0
            ? LauncherModel.Search(ShellHost.Apps.Shown(L.Culture), _query, L.Culture).Take(MostApps).ToList()
            : [];
        _appsPart.IsVisible = entries.Count > 0;
        if (entries.Select(e => e.Id).SequenceEqual(_apps.Children.OfType<OverviewApp>().Select(a => a.Entry.Id), StringComparer.Ordinal))
            return;
        if (Selected is OverviewApp)
            Selected = null;
        _apps.Children.Clear();
        foreach (var entry in entries)
        {
            var app = new OverviewApp(entry, L.Culture);
            app.Click += (_, _) => AppClicked?.Invoke(this, app);
            _apps.Children.Add(app);
        }
    }

    /// <summary>Selects the active window, if it is there.</summary>
    public void SelectActive() => Select(_cards.Values.FirstOrDefault(c => TaskFocus.IsActive(c.Window)));

    /// <summary>Selects the window or the program the pointer moved to; beside them, the last one stays selected.</summary>
    public void SelectAt(Visual? hit)
    {
        var item = (Control?)hit?.FindAncestorOfType<OverviewCard>(includeSelf: true) ?? hit?.FindAncestorOfType<OverviewApp>(includeSelf: true);
        if (item is not null && item != Selected)
            Select(item);
    }

    /// <summary>Selects what is beside, above, or below the selected window or program; the first one when there is none.</summary>
    public void Move(Key key)
    {
        var items = Items().ToList();
        if (items.Count == 0)
            return;
        var at = Selected is null ? -1 : items.IndexOf(Selected);
        var content = (Visual)_scroll.Content!;
        Select(items[Next(key, at, items.Select(i => new Rect(i.TranslatePoint(default, content) ?? default, i.Bounds.Size)).ToList())]);
        Reveal();
    }

    /// <summary>Scrolls to the selected one once it has its place, with its glow.</summary>
    public void Reveal() => Dispatcher.UIThread.Post(() =>
        Selected?.BringIntoView(new Rect(Selected.Bounds.Size).Inflate(Glow)), DispatcherPriority.Loaded);

    /// <summary>
    /// Where an arrow goes from <paramref name="at"/>. Up and down go to the
    /// nearest card of the next row, whose cards are centered; there is no
    /// wrapping around.
    /// </summary>
    internal static int Next(Key key, int at, IReadOnlyList<Rect> cards)
    {
        if (key == Key.Home || at < 0 && key != Key.End)
            return 0;
        if (key == Key.End)
            return cards.Count - 1;
        if (key is Key.Left or Key.Right)
            return Math.Clamp(at + (key == Key.Left ? -1 : 1), 0, cards.Count - 1);
        var from = cards[at];
        var beyond = Enumerable.Range(0, cards.Count)
            .Where(i => key == Key.Up ? cards[i].Bottom <= from.Top : cards[i].Top >= from.Bottom).ToList();
        return beyond.Count == 0 ? at : beyond
            .OrderBy(i => Math.Abs(cards[i].Top - from.Top)).ThenBy(i => Math.Abs(cards[i].Center.X - from.Center.X)).First();
    }

    void Select(Control? item)
    {
        Mark(Selected, false);
        Selected = item;
        Mark(item, true);

        static void Mark(Control? item, bool on)
        {
            if (item is OverviewCard card)
                card.IsSelected = on;
            else
                item?.Classes.Set("current", on);
        }
    }
}
