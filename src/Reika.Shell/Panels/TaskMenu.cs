// SPDX-FileCopyrightText: 2026 ReikaDE contributors
// SPDX-License-Identifier: GPL-3.0-or-later

using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Reika.Shell.Settings;
using Reika.Shell.Surfaces;

namespace Reika.Shell.Panels;

/// <summary>
/// A task button's menu: minimize or restore, maximize or restore the
/// size, move to another desktop, close. For a group, each applies to all
/// its windows.
/// </summary>
static class TaskMenu
{
    public static void Show(TaskBar bar, TaskButton button)
    {
        var windows = button.Entry.Windows;
        var group = windows.Count > 1;
        var minimized = windows.All(w => w.IsMinimized);
        var maximized = windows.All(w => w.States.HasFlag(ShellWindowStates.Maximized));
        var menu = new MenuFlyout
        {
            Placement = bar.Panel.Edge switch
            {
                PanelEdge.Top => PlacementMode.BottomEdgeAlignedLeft,
                PanelEdge.Left => PlacementMode.RightEdgeAlignedTop,
                PanelEdge.Right => PlacementMode.LeftEdgeAlignedTop,
                _ => PlacementMode.TopEdgeAlignedLeft,
            },
        };
        menu.Items.Add(Item("TaskMinimize", minimized ? Strings.ShellTaskRestore : Strings.ShellTaskMinimize, "minimize", () =>
        {
            foreach (var w in windows)
                ShellWindows.SetMinimized(w, !minimized);
        }));
        menu.Items.Add(Item("TaskMaximize", maximized ? Strings.ShellTaskUnmaximize : Strings.ShellTaskMaximize, "maximize", () =>
        {
            foreach (var w in windows)
                ShellWindows.SetMaximized(w, !maximized);
        }));
        if (ShellWindows.Desktops.Count > 1 && ShellWindows.CanMoveToDesktop)
        {
            var move = new MenuItem { Name = "TaskMove", Header = Strings.ShellTaskMoveTo };
            foreach (var desktop in ShellWindows.Desktops.OrderBy(d => d.Number))
            {
                var here = windows.All(w => w.Desktop == desktop.Number);
                var item = Item($"TaskMove{desktop.Number}", Pager.Named(desktop) ? Strings.ShellTaskDesktop(desktop.Number, desktop.Name) : Strings.ShellTaskDesktopNumber(desktop.Number), null, () =>
                {
                    foreach (var w in windows)
                        ShellWindows.MoveToDesktop(w, desktop.Number);
                });
                item.IsEnabled = !here;
                move.Items.Add(item);
            }
            menu.Items.Add(move);
        }
        menu.Items.Add(new Separator());
        menu.Items.Add(Item("TaskClose", group ? Strings.ShellTaskCloseAll : Strings.ShellTaskClose, "close", () =>
        {
            foreach (var w in windows)
                ShellWindows.Close(w);
        }));

        button.Classes.Add("open");
        bar.Panel.PopupOpened();
        menu.Opened += (_, _) =>
        {
            bar.Panel.KeysTo(Ui.FocusMenu(menu));
            Ui.CloseWithWindow(menu);
            bar.Panel.Log("menu opened");
        };
        menu.Closed += (_, _) =>
        {
            button.Classes.Remove("open");
            bar.Panel.PopupClosed();
            bar.Panel.Log("menu closed");
        };
        menu.ShowAt(button);

        MenuItem Item(string name, string header, string? icon, Action act)
        {
            var item = new MenuItem { Name = name, Header = header };
            if (icon is not null)
                item.Icon = new Reika.UI.Controls.Icon { Glyph = icon, Size = 16 };
            item.Click += (_, _) =>
            {
                bar.Panel.Log($"menu: {name} {string.Join(' ', windows.Select(w => w.Id))}");
                act();
            };
            return item;
        }
    }
}
