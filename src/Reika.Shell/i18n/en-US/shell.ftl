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

## The menus of a right click on the panel (where it has no button) and
## on the desktop, which open pages of the settings app.

shell-panel-settings = Panel settings…
shell-desktop-wallpaper = Wallpaper and theme…
shell-desktop-displays = Display settings…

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

## The launcher

# For screen readers: the launcher as a whole.
shell-launcher-name = Application launcher
# Above the categories.
shell-launcher-browse = Browse
shell-launcher-favorites = Favorites
shell-launcher-all = All apps
shell-launcher-network = Network
shell-launcher-media = Media
shell-launcher-development = Development
shell-launcher-system = System
shell-launcher-search = Search apps
# The key that opens the launcher, shown in the search field.
shell-launcher-key = Meta
# Above the programs a search found.
shell-launcher-results = Results
# $query: what was typed.
shell-launcher-no-matches = No matches for “{ $query }”
shell-launcher-no-favorites = No favorites yet. Right-click a program to add it.
shell-launcher-nothing = No programs here.
# The greeting by the time of day. $name: the user's first name.
shell-launcher-morning = Good morning, { $name }
shell-launcher-afternoon = Good afternoon, { $name }
shell-launcher-evening = Good evening, { $name }
shell-launcher-lock = Lock
shell-launcher-logout = Log out
shell-launcher-shutdown = Shut down
shell-launcher-add-favorite = Add to favorites
shell-launcher-remove-favorite = Remove from favorites

## Notifications

shell-notifications = Notifications
# The bell's tooltip.
shell-notifications-count = { $count ->
        [0] No new notifications
        [one] One notification
       *[other] { $count } notifications
    }
shell-notifications-empty = No new notifications
shell-notifications-clear-all = Clear all
shell-notifications-dnd = Do not disturb
shell-notifications-dismiss = Dismiss
# The time of a notification that came less than a minute ago.
shell-notifications-now = now

## The on-screen display

shell-osd-volume = Volume
shell-osd-microphone = Microphone
shell-osd-brightness = Brightness
# In place of the level while muted; the design writes it in capitals.
shell-osd-mute = MUTE
# For screen readers. $what: one of the names above. $value: percent.
shell-osd-level = { $what } { $value }%
shell-osd-muted = { $what } muted
shell-osd-dnd-on = Do not disturb is on
shell-osd-dnd-off = Do not disturb is off

## The volume applet (the tray's speaker).

shell-audio = Audio
# The section with the output devices, and the output's own level.
shell-audio-output = Output
shell-audio-microphone = Microphone
shell-audio-programs = Applications
shell-audio-muted = Muted
# $what: Output, Microphone, or a program's name.
shell-audio-mute = Mute { $what }
shell-audio-unmute = Unmute { $what }
shell-audio-no-server = No audio server
shell-audio-no-programs = Nothing is playing
# The tray item's tooltip. $value: percent.
shell-audio-tip = Volume { $value }%
shell-audio-tip-muted = Volume muted
# Opens the Sound page of the settings app.
shell-audio-settings = Sound settings…

## The power applet (the tray's battery).

shell-power = Power and battery
shell-power-charging = Charging
shell-power-discharging = On battery
shell-power-full = Fully charged
shell-power-waiting = Plugged in, not charging
shell-power-empty = Empty
# $time: shell-power-hours or shell-power-minutes.
shell-power-full-in = Full in { $time }
shell-power-left = { $time } left
shell-power-hours = { $hours } h { $minutes } min
shell-power-minutes = { $minutes } min
shell-power-profile = Power profile
shell-power-saver = Power save
shell-power-balanced = Balanced
shell-power-performance = Performance
shell-power-performance-note = Uses more power and runs warmer.
shell-power-screen = Screen brightness
shell-power-keyboard = Keyboard backlight
shell-power-block-sleep = Block sleep and screen locking
shell-power-devices = Devices
# A connected device at 15% or less. $value: percent.
shell-power-low = { $value }% · low
# The tray item's tooltip. $value: percent; $state: one of the states above.
shell-power-tip = Battery { $value }%, { $state }
# Opens the Power page of the settings app.
shell-power-settings = Power settings…
