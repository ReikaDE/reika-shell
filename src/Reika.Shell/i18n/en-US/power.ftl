# SPDX-FileCopyrightText: 2026 ReikaDE contributors
# SPDX-License-Identifier: GPL-3.0-or-later

# The power prompt (the screen that ends or pauses the session), in the
# shell and on the lock screen. Verbs only: the countdown is the
# confirmation, so no "Are you sure?".

power-prompt = Leave the session
power-actions = Action

## The tiles, and the confirm button without a countdown.

power-lock = Lock
power-sleep = Sleep
power-logout = Log out
power-restart = Restart
power-shutdown = Shut down

## The confirm button while counting down.

power-lock-now = Lock now
power-sleep-now = Sleep now
power-logout-now = Log out now
power-restart-now = Restart now
power-shutdown-now = Shut down now

## The status line. $seconds: the countdown.

power-locking-in = Locking in { $seconds } s
power-sleeping-in = Going to sleep in { $seconds } s
power-logging-out-in = Logging out in { $seconds } s
power-restarting-in = Restarting in { $seconds } s
power-shutting-down-in = Shutting down in { $seconds } s
power-locking = Locking…
power-sleeping = Going to sleep…
power-logging-out = Logging out…
power-restarting = Restarting…
power-shutting-down = Shutting down…
power-choose = Choose an action, then confirm.
power-cancel = Cancel
# When the action could not be started. $reason: the system's message.
power-failed = That did not work: { $reason }

## Who is signed in. $time: the time the login started; $host: the
## computer's name.

power-since = Signed in since { $time } on { $host }
power-since-host = Signed in on { $host }
# $time is a .NET time pattern: "HH:mm" (24 hours) or "h:mm tt".
power-time-24 = HH:mm
power-time-12 = h:mm tt
# $names: other users' login names, joined by ", ".
power-others-logout = { $count ->
        [one] { $names } is also signed in. Their session keeps running.
       *[other] { $names } are also signed in. Their sessions keep running.
    }
power-others-end = { $count ->
        [one] { $names } is also signed in. Their unsaved work will be lost.
       *[other] { $names } are also signed in. Their unsaved work will be lost.
    }

## The bottom bar.

power-keys-choose = choose
power-keys-confirm = confirm
power-keys-cancel = cancel
power-battery = { $percent }%
