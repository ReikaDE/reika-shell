// SPDX-FileCopyrightText: 2026 ReikaDE contributors
// SPDX-License-Identifier: GPL-3.0-or-later

using Reika.Shell.Panels;
using Reika.Shell.Settings;
using Reika.Shell.Surfaces;

namespace Reika.Shell.Tests;

public sealed class TaskModelTests
{
    static ShellToplevel W(long id, string app, string output = "A", long? parent = null, int desktop = 1,
        bool attention = false, ShellWindowStates states = ShellWindowStates.None)
        => new(id, $"{app} {id}", app, states, [output], parent, attention, desktop, "");

    static TaskOrder Order(IEnumerable<ShellToplevel> windows)
    {
        var order = new TaskOrder();
        order.Update(windows);
        return order;
    }

    static string Keys(IEnumerable<TaskEntry> entries) => string.Join(" ", entries.Select(e => e.Key));

    [Fact]
    public void OneButtonPerWindowWhileTheyFit()
    {
        ShellToplevel[] windows = [W(1, "term"), W(2, "term"), W(3, "calc")];
        Assert.Equal("w:1 w:2 w:3", Keys(TaskModel.Build(windows, null, 0, Grouping.WhenFull, 3, Order(windows))));
        Assert.Equal("w:1 w:2 w:3", Keys(TaskModel.Build(windows, null, 0, Grouping.Never, 1, Order(windows))));
    }

    [Fact]
    public void GroupsAProgramsWindowsWhenFullOrAlways()
    {
        ShellToplevel[] windows = [W(1, "term"), W(2, "calc"), W(3, "term")];
        var full = TaskModel.Build(windows, null, 0, Grouping.WhenFull, 2, Order(windows));
        Assert.Equal("g:term w:2", Keys(full));
        Assert.True(full[0].IsGroup);
        Assert.Equal([1L, 3L], full[0].Windows.Select(w => w.Id));
        // A program with one window keeps a window button, even when grouping always.
        Assert.Equal("g:term w:2", Keys(TaskModel.Build(windows, null, 0, Grouping.Always, 10, Order(windows))));
    }

    [Fact]
    public void WindowsWithoutAnAppIdAreNeverGroupedTogether()
    {
        ShellToplevel[] windows = [W(1, ""), W(2, "")];
        Assert.Equal("w:1 w:2", Keys(TaskModel.Build(windows, null, 0, Grouping.Always, 10, Order(windows))));
    }

    [Fact]
    public void LeavesOutDialogsAndOtherScreensWindows()
    {
        ShellToplevel[] windows = [W(1, "term"), W(2, "term", parent: 1), W(3, "calc", output: "B")];
        Assert.Equal("w:1 w:3", Keys(TaskModel.Build(windows, null, 0, Grouping.Never, 10, Order(windows))));
        Assert.Equal("w:1", Keys(TaskModel.Build(windows, "A", 0, Grouping.Never, 10, Order(windows))));
        Assert.Equal("w:3", Keys(TaskModel.Build(windows, "B", 0, Grouping.Never, 10, Order(windows))));
    }

    [Fact]
    public void ShowsTheCurrentDesktopAndWindowsAskingForAttention()
    {
        ShellToplevel[] windows = [W(1, "term", desktop: 1), W(2, "calc", desktop: 2), W(3, "chat", desktop: 3, attention: true), W(4, "old", desktop: 0)];
        Assert.Equal("w:1 w:3 w:4", Keys(TaskModel.Build(windows, null, 1, Grouping.Never, 10, Order(windows))));
        Assert.Equal("w:2 w:3 w:4", Keys(TaskModel.Build(windows, null, 2, Grouping.Never, 10, Order(windows))));
        // Without desktops, all.
        Assert.Equal("w:1 w:2 w:3 w:4", Keys(TaskModel.Build(windows, null, 0, Grouping.Never, 10, Order(windows))));
    }

    [Fact]
    public void FollowsTheOrderTheUserDragged()
    {
        ShellToplevel[] windows = [W(1, "a"), W(2, "b"), W(3, "c")];
        var order = Order(windows);
        var moved = 0;
        order.Changed += (_, _) => moved++;
        order.MoveBefore([3], [1]);
        Assert.Equal("w:3 w:1 w:2", Keys(TaskModel.Build(windows, null, 0, Grouping.Never, 10, order)));
        order.MoveBefore([3], null);
        Assert.Equal("w:1 w:2 w:3", Keys(TaskModel.Build(windows, null, 0, Grouping.Never, 10, order)));
        // Onto itself: nothing.
        order.MoveBefore([2], [2]);
        Assert.Equal(2, moved);
        // New windows go last; closed ones leave.
        ShellToplevel[] next = [W(4, "d"), W(1, "a"), W(3, "c")];
        order.MoveBefore([3], [1]);
        order.Update(next);
        Assert.Equal("w:3 w:1 w:4", Keys(TaskModel.Build(next, null, 0, Grouping.Never, 10, order)));
    }

    [Fact]
    public void AGroupMovesAsOne()
    {
        ShellToplevel[] windows = [W(1, "term"), W(2, "calc"), W(3, "term")];
        var order = Order(windows);
        order.MoveBefore([2], [1, 3]);
        Assert.Equal("w:2 g:term", Keys(TaskModel.Build(windows, null, 0, Grouping.Always, 10, order)));
    }

    [Fact]
    public void KeepsTheActiveWindowWhileThePanelHoldsTheKeyboard()
    {
        var active = W(1, "term", states: ShellWindowStates.Activated);
        var other = W(2, "calc");
        TaskFocus.Update([active, other]);
        TaskFocus.Hold(true);
        try
        {
            // The compositor deactivates it while a panel menu is open.
            var inactive = active with { States = ShellWindowStates.None };
            TaskFocus.Update([inactive, other]);
            Assert.True(TaskFocus.IsActive(inactive));
            Assert.False(TaskFocus.IsActive(other));
        }
        finally
        {
            TaskFocus.Hold(false);
        }
        TaskFocus.Update([active with { States = ShellWindowStates.None }, other]);
        Assert.False(TaskFocus.IsActive(active with { States = ShellWindowStates.None }));
    }
}
