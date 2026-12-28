# SPDX-FileCopyrightText: 2026 ReikaDE contributors
# SPDX-License-Identifier: GPL-3.0-or-later

# The overview of the desktops and their windows (Meta+W): its name for
# assistive technology, and the tooltip of the button beside the pager.
shell-overview-name = Overview
shell-overview-tip = Overview (Meta+W)
# In place of the windows, on a desktop that has none.
shell-overview-empty = No windows on this desktop. Type to find a window or an app.
# The search field, and what it finds: windows on every desktop, and apps
# under their own heading. $query is what was typed.
shell-overview-search = Search windows and apps
shell-overview-apps = Applications
shell-overview-no-matches = No windows match “{ $query }”
# A desktop that has a name, on a window the search found there and in the
# tooltip below. In small capitals on the window.
shell-overview-desktop = Desktop { $number } · { $name }
# The buttons on a window's picture. $desktop is the text above, or
# "Desktop 3" for one without a name.
shell-overview-move = Move to { $desktop }
shell-overview-add = Add desktop
shell-overview-remove = Remove desktop { $number }
# What the keys do. Each stands after the picture of a key: Meta+W,
# Ctrl+Alt with the left and right arrows, and Esc.
shell-overview-hint = overview
shell-overview-switch = switch desktop
shell-overview-close = close
# With the keys, but not after one.
shell-overview-drag = drag a window onto a desktop to move it
