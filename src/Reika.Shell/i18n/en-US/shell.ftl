# SPDX-FileCopyrightText: 2026 ReikaDE contributors
# SPDX-License-Identifier: GPL-3.0-or-later

# The shell's text. The source language: every message is here first.

## The launcher button

shell-launcher = Applications

## The clock. The formats are .NET date patterns: "ddd" is the short
## weekday, "d" the day, "MMM" the short month, "HH" and "mm" the hours
## and minutes, "h" the hours from 1 to 12, "tt" AM or PM.

shell-clock-date = ddd d MMM
shell-clock-time-24 = HH:mm
shell-clock-time-12 = h:mm tt
# The clock's tooltip: the full date.
shell-clock-full-date = dddd, MMMM d, yyyy

## The task manager

# A group's popup: $app is the program's name, $count its windows.
shell-group-title = { $app } · { $count ->
        [one] one window
       *[other] { $count } windows
    }

## A task button's menu

shell-task-minimize = Minimize
shell-task-restore = Restore
shell-task-maximize = Maximize
shell-task-unmaximize = Restore size
shell-task-move-to = Move to desktop
# $number: the desktop's place, from 1. $name: its name.
shell-task-desktop = { $number }  { $name }
# A desktop without a name of its own.
shell-task-desktop-number = Desktop { $number }
shell-task-close = Close
shell-task-close-all = Close all

## The pager

# A desktop's tooltip and name for screen readers: $number from 1, $name,
# and $count windows on it.
shell-pager-desktop = Desktop { $number } · { $name } ({ $count ->
        [0] no windows
        [one] one window
       *[other] { $count } windows
    })
# The same, for a desktop without a name of its own.
shell-pager-desktop-number = Desktop { $number } ({ $count ->
        [0] no windows
        [one] one window
       *[other] { $count } windows
    })

## The tray

shell-tray-expander = Show hidden icons
shell-tray-overflow = Status and notifications
shell-tray-settings = Tray settings
shell-tray-pin = Keep open
shell-tray-nothing-hidden = Nothing is hidden.
shell-tray-no-items = No program shows a status icon.
# Visibility of a program's status icon.
shell-tray-auto = Shown when relevant
shell-tray-shown = Always shown
shell-tray-hidden = Always hidden
shell-tray-disabled = Disabled
# $name: the program's name.
shell-tray-not-responding = { $name } is not responding
shell-tray-loading = Loading…
shell-tray-menu-not-responding = The program is not responding.
shell-tray-menu-broken = This menu cannot be shown.
shell-tray-menu-empty = No entries

## The calendar

shell-calendar = Calendar
# The date under the weekday: a .NET date pattern.
shell-calendar-date = MMMM d, yyyy
shell-calendar-previous = Previous month
shell-calendar-next = Next month
shell-calendar-world-clocks = World clocks
# How many days a world clock is ahead (positive) or behind (negative).
shell-calendar-days = { $days ->
        [1] +1 day
        [-1] −1 day
       *[other] { $days } days
    }
