// SPDX-FileCopyrightText: 2026 ReikaDE contributors
// SPDX-License-Identifier: GPL-3.0-or-later

using System.Diagnostics;
using Avalonia.Controls;
using Reika.Services.Tray;
using Reika.Shell.Panels;

namespace Reika.Shell.Tray;

/// <summary>
/// A tray item's menu, in the tray menu style, opened at a control: with
/// its entries if the program answers quickly, as it usually does;
/// otherwise at once with a loading entry, which the entries then replace.
/// </summary>
/// <param name="panel">The panel the items are in.</param>
/// <param name="stands">What stands for the items in the panel when they are
/// not in it themselves: the overflow's expander.</param>
sealed class TrayMenus(PanelWindow panel, Control? stands = null)
{
    static readonly TimeSpan Quick = TimeSpan.FromMilliseconds(150);

    MenuFlyout? _open;

    /// <summary>Raised when a menu opens (true) or closes (false).</summary>
    public event EventHandler<bool>? OpenChanged;

    public void Hide() => _open?.Hide();

    /// <summary>What a left click does: activate it, or its menu when it is only a menu.</summary>
    public async Task ActivateAsync(TrayItem item, Control at)
    {
        Log(item, "click");
        var (x, y) = PlaceFor(at);
        if (item.ItemIsMenu || await item.ActivateAsync(x, y) == TrayActivation.ShowMenu)
            await OpenAsync(item, at);
    }

    /// <summary>What a middle click does.</summary>
    public Task SecondaryActivateAsync(TrayItem item, Control at)
    {
        var (x, y) = PlaceFor(at);
        return item.SecondaryActivateAsync(x, y);
    }

    /// <summary>
    /// Where a program shows what it opens itself: without it, at the top
    /// left of the first screen.
    /// </summary>
    (int X, int Y) PlaceFor(Control at)
    {
        var place = panel.PlaceOf(stands ?? at);
        return (place.X, place.Y);
    }

    public async Task OpenAsync(TrayItem item, Control at)
    {
        _open?.Hide();
        var took = Stopwatch.StartNew();
        var (x, y) = PlaceFor(at);
        var asking = item.GetMenuAsync(x, y);
        MenuFlyout? loading = null;
        var closed = false;
        if (await Task.WhenAny(asking, Task.Delay(Quick)) != asking)
        {
            loading = New(item);
            loading.Items.Add(Disabled(Strings.ShellTrayLoading));
            loading.Closed += (_, _) => closed = true;
            loading.ShowAt(at);
        }
        var answer = await asking;
        if (closed || (loading is not null && _open != loading))
            return;
        if (answer.State == TrayMenuState.ShownByItem)
        {
            loading?.Hide();
            Log(item, $"shows its own menu, at {x},{y}");
            return;
        }
        // The loading menu is filled where it is; it grows away from the panel.
        var menu = loading ?? New(item);
        menu.Items.Clear();
        switch (answer.State)
        {
            case TrayMenuState.NotResponding:
                menu.Items.Add(Disabled(Strings.ShellTrayMenuNotResponding));
                break;
            case TrayMenuState.Broken:
                menu.Items.Add(Disabled(Strings.ShellTrayMenuBroken));
                break;
            default:
                foreach (var entry in answer.Entries)
                    menu.Items.Add(Entry(item, answer, entry));
                if (menu.Items.Count == 0)
                    menu.Items.Add(Disabled(Strings.ShellTrayMenuEmpty));
                break;
        }
        if (loading is null)
            menu.ShowAt(at);
        Log(item, $"menu {answer.State}, {answer.Entries.Count} entries, {took.ElapsedMilliseconds} ms{(loading is null ? "" : ", after a loading menu")}");
    }

    MenuFlyout New(TrayItem item)
    {
        var menu = new MenuFlyout
        {
            Placement = panel.Edge switch
            {
                Settings.PanelEdge.Top => Avalonia.Controls.PlacementMode.BottomEdgeAlignedRight,
                Settings.PanelEdge.Left => Avalonia.Controls.PlacementMode.RightEdgeAlignedBottom,
                Settings.PanelEdge.Right => Avalonia.Controls.PlacementMode.LeftEdgeAlignedBottom,
                _ => Avalonia.Controls.PlacementMode.TopEdgeAlignedRight,
            }
        };
        panel.PopupOpened();
        menu.Opened += (_, _) =>
        {
            panel.KeysTo(Ui.FocusMenu(menu));
            Ui.CloseWithWindow(menu);
            OpenChanged?.Invoke(this, true);
            Log(item, "menu opened");
        };
        menu.Closed += (_, _) =>
        {
            panel.PopupClosed();
            if (_open == menu)
                _open = null;
            OpenChanged?.Invoke(this, false);
            Log(item, "menu closed");
        };
        _open = menu;
        return menu;
    }

    Control Entry(TrayItem item, TrayMenu menu, TrayMenuEntry entry)
    {
        if (entry.Kind == TrayMenuEntryKind.Separator)
            return new Separator { IsVisible = entry.Visible };
        var row = new MenuItem
        {
            // The program's own words.
            Header = entry.Label,
            IsEnabled = entry.Enabled,
            IsVisible = entry.Visible,
            ToggleType = entry.Toggle switch
            {
                TrayMenuToggle.Check => MenuItemToggleType.CheckBox,
                TrayMenuToggle.Radio => MenuItemToggleType.Radio,
                _ => MenuItemToggleType.None,
            },
            IsChecked = entry.Checked,
        };
        foreach (var child in entry.Children)
            row.Items.Add(Entry(item, menu, child));
        if (entry.Children.Count == 0)
            row.Click += async (_, _) =>
            {
                Log(item, $"menu entry {entry.Id}");
                await menu.ClickAsync(entry);
            };
        return row;
    }

    static MenuItem Disabled(string text) => new() { IsEnabled = false, Header = text };

    void Log(TrayItem item, string what) => panel.Log($"tray {item.Service}: {what}");

}
