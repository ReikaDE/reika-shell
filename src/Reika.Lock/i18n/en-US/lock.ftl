# SPDX-FileCopyrightText: 2026 ReikaDE contributors
# SPDX-License-Identifier: GPL-3.0-or-later

# The lock screen's text. The source language: every message is here first.

# The screen's name for screen readers.
lock-screen = Screen locked
# The tag above the clock: $host is the computer's name.
lock-label = { $host } · session locked

## The clock. The formats are .NET date patterns: "dddd" is the weekday,
## "d" the day, "MMMM" the month, "HH" the hours from 00 to 23, "h" from
## 1 to 12, "mm" the minutes, "tt" AM or PM.

lock-date = dddd d MMMM
lock-hours-24 = HH
lock-hours-12 = %h
lock-minutes = mm
lock-designator = tt

## The password panel

lock-password = Password
lock-unlock = Unlock
lock-prompt = Enter your password to unlock
lock-verifying = Verifying…
lock-caps-lock = Caps Lock is on
# $left: the tries before the lock makes the user wait 30 seconds.
lock-wrong = Wrong password. { $left ->
        [one] One try left before a 30 s wait.
       *[other] { $left } tries left before a 30 s wait.
    }
# $seconds: how long until the next try.
lock-wait = Wrong password. Try again in { $seconds } s.
lock-error = The password cannot be checked now.
# From pam_faillock, which locks the account after too many wrong
# passwords. $left: wrong passwords before it does; $minutes: for how long.
lock-wrong-faillock = Wrong password. { $left ->
        [one] One more wrong one locks the account for { $minutes } min.
       *[other] { $left } more wrong ones lock the account for { $minutes } min.
    }
lock-wrong-faillock-forever = Wrong password. { $left ->
        [one] One more wrong one locks the account until an administrator unlocks it.
       *[other] { $left } more wrong ones lock the account until an administrator unlocks it.
    }
# $minutes: until it unlocks, rounded up.
lock-locked-out = Too many wrong passwords: the account is locked. Try again in { $minutes } min.
lock-locked-out-forever = Too many wrong passwords: the account is locked until an administrator unlocks it (faillock --reset).

## The fingerprint reader, below the password: either one unlocks

lock-finger-ready = Or use the fingerprint reader
lock-finger-again = Finger not read. Try again.
# $left: wrong fingers before only the password unlocks.
lock-finger-wrong = Finger not recognized. { $left ->
        [one] One try left.
       *[other] { $left } tries left.
    }
lock-finger-off = Too many wrong fingers. Use your password.
# The reader is off, as nobody has been here for a while.
lock-finger-resting = Press any key to use the fingerprint reader
lock-finger-unavailable = The fingerprint reader cannot be used now

## The other screens: the password panel is on the screen with the pointer.

lock-hint-title = Locked
lock-hint = Move the pointer here to unlock

## Now playing

lock-media-previous = Previous
lock-media-play = Play
lock-media-pause = Pause
lock-media-next = Next

## The bottom bar

# Notifications are never shown while locked, only how many came.
lock-notifications = { $count ->
        [one] One notification · hidden while locked
       *[other] { $count } notifications · hidden while locked
    }
# $percent: the battery's charge.
lock-battery = { $percent }%
# The bar's power button, for screen readers and its tooltip.
lock-power = Power
