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
using Reika.Shell.Panels;
using Reika.Shell.Surfaces;

namespace Reika.Shell.Overview;

/// <summary>
/// What the overview shows (the design's <c>Overview</c>): the desktops,
/// the windows of the one that is shown with their live pictures, and the
/// keys. More windows than fit scroll.
/// </summary>
sealed class OverviewView : UserControl
{
    const double Gap = 16, MaxWindowsWidth = 1100;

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
    readonly Border _empty;
    readonly Border _hint;
    readonly Dictionary<int, OverviewDesktop> _byNumber = [];
    readonly Dictionary<long, OverviewCard> _cards = [];
    int _sketches;

    public OverviewView(string output)
    {
        _output = output;
        _scroll = new ScrollViewer
        {
            Content = _windows,
            Margin = new Thickness(0, Gap - Glow),
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
        };
        _empty = new Border
        {
            Name = "OverviewEmpty",
            Padding = new Thickness(16, 12),
            Margin = new Thickness(0, Gap, 0, 0),
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Top,
            Child = new TextBlock { Text = Strings.ShellOverviewEmpty, TextWrapping = Avalonia.Media.TextWrapping.Wrap },
        }.Res(Border.BackgroundProperty, Ui.Brush("plate"));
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
                    new KeyHint("Esc", Strings.ShellOverviewClose),
                },
            },
        }.Res(Border.BackgroundProperty, Ui.Brush("plate"));
        AutomationProperties.SetName(_windows, Strings.ShellSwitcherTitle);
        AutomationProperties.SetName(this, Strings.ShellOverviewName);
        Content = new DockPanel
        {
            Margin = new Thickness(24, 16),
            Children = { _desks.Docked(Dock.Top), _hint.Docked(Dock.Bottom), new Panel { Children = { _scroll, _empty } } },
        };
        this.Res(TextElement.ForegroundProperty, Ui.Brush("ink"));
    }

    /// <summary>The window Enter goes to, once the arrows chose one.</summary>
    public OverviewCard? Selected { get; private set; }

    public OverviewCard? First => _windows.Children.OfType<OverviewCard>().FirstOrDefault();

    /// <summary>Whether a click there is beside everything: it closes the overview.</summary>
    public bool IsBackground(Visual hit) => !Within(hit, _desks) && !Within(hit, _hint) && !Within(hit, _empty) && !(hit is Control { TemplatedParent: ScrollBar } or ScrollBar);

    static bool Within(Visual hit, Visual part) => hit != part && part.IsVisualAncestorOf(hit) || hit == part && part is Border;

    /// <summary>The desktops and the windows, for logs.</summary>
    public IEnumerable<Control> Parts() => _byNumber.OrderBy(d => d.Key).Select(d => (Control)d.Value.Button).Concat(_windows.Children);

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
                _byNumber[desk.Number] = shown = new OverviewDesktop(desk.Number);
                _desks.Children.Insert(Math.Min(desk.Number - 1, _desks.Children.Count), shown);
            }
            shown.Update(desk, all.Where(w => w.Desktop == desk.Number).ToList(), _output);
        }

        var current = desks.Find(d => d.Active)?.Number;
        // Without desktops, every window.
        var windows = all.Where(w => current is null || w.Desktop == current).ToList();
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
                _cards[windows[i].Id] = card = new OverviewCard(windows[i], _sketches++);
            card.Update(windows[i]);
            if (i < _windows.Children.Count && _windows.Children[i] == card)
                continue;
            _windows.Children.Remove(card);
            _windows.Children.Insert(i, card);
        }
        _empty.IsVisible = windows.Count == 0;
        _scroll.IsVisible = windows.Count > 0;
    }

    /// <summary>Selects the active window, if it is there.</summary>
    public void SelectActive() => Select(_cards.Values.FirstOrDefault(c => TaskFocus.IsActive(c.Window)));

    /// <summary>Selects the window beside, above, or below the selected one; the first one when there is none.</summary>
    public void Move(Key key)
    {
        var cards = _windows.Children.OfType<OverviewCard>().ToList();
        if (cards.Count == 0)
            return;
        var at = Selected is null ? -1 : cards.IndexOf(Selected);
        Select(cards[Next(key, at, cards.Select(c => c.Bounds).ToList())]);
        Reveal();
    }

    /// <summary>Scrolls to the selected window once it has its place, with its glow.</summary>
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

    void Select(OverviewCard? card)
    {
        if (Selected is { } before)
            before.IsSelected = false;
        Selected = card;
        if (card is not null)
            card.IsSelected = true;
    }
}
