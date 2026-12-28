# SPDX-FileCopyrightText: 2026 ReikaDE contributors
# SPDX-License-Identifier: GPL-3.0-or-later

# The Bluetooth applet (the tray's Bluetooth icon).

bluetooth = Bluetooth
# The gear in the header.
bluetooth-settings = Bluetooth settings

## The toggles, with their state below. The words are short: two toggles
## share the applet's width.

bluetooth-on = On
bluetooth-off = Off
# While it is turned on or off.
bluetooth-turning = Changing…
# Whether other devices can find this computer.
bluetooth-visible = Visible
# $name: this computer's name.
bluetooth-visible-as = As { $name }
bluetooth-hidden = Hidden

## Bluetooth is off

bluetooth-is-off = Bluetooth is off
bluetooth-off-note = Paired devices reconnect when you turn it back on.
bluetooth-switched-off = Bluetooth is turned off by a switch on the computer
bluetooth-turn-on = Turn on
bluetooth-turn-failed = Bluetooth could not be turned on. Try again.

## The lists, and the search

# Also a device's state.
bluetooth-connected = Connected
bluetooth-paired = Paired
bluetooth-nearby = Nearby
bluetooth-searching = Searching…
bluetooth-search-again = Search again
bluetooth-nothing = No devices found. Put the device in pairing mode and search again.
bluetooth-unnamed = { $count ->
        [one] One device without a name is hidden.
       *[other] { $count } devices without names are hidden.
    }

## A device's state

bluetooth-not-connected = Not connected
bluetooth-connecting = Connecting…
bluetooth-disconnecting = Disconnecting…
bluetooth-pairing = Pairing…
bluetooth-pair-failed = Couldn't pair
bluetooth-connect-failed = Couldn't connect
bluetooth-battery = { $value }%
bluetooth-battery-low = { $value }% · low

## What a device nearby is

bluetooth-kind-mouse = Mouse
bluetooth-kind-keyboard = Keyboard
bluetooth-kind-headphones = Headphones
bluetooth-kind-speaker = Speaker
bluetooth-kind-phone = Phone
bluetooth-kind-computer = Computer
bluetooth-kind-gamepad = Game controller
bluetooth-kind-tablet = Drawing tablet
bluetooth-kind-other = Other device

## A device, for screen readers. $state: its state or what it is; $value:
## its battery in percent.

bluetooth-row = { $name }, { $state }
bluetooth-row-battery = { $name }, { $state }, battery { $value }%

## What can be done with a device

bluetooth-pair = Pair
bluetooth-connect = Connect
bluetooth-disconnect = Disconnect
bluetooth-forget = Forget
bluetooth-cancel = Cancel
bluetooth-try-again = Try again
bluetooth-close = Close

## Pairing. $name: the device's name.

# The code follows, and the two buttons below.
bluetooth-compare = Check that { $name } shows this code.
# The same, where the device asked and not the user.
bluetooth-asked-compare = { $name } wants to pair. Check that it shows this code.
bluetooth-codes-match = Codes match, pair
# The device asked, and has no code.
bluetooth-asked = { $name } wants to pair with this computer.
bluetooth-allow = Allow
bluetooth-refuse = Don't allow
# The code follows.
bluetooth-type = Type this code on { $name }, then press Enter.
bluetooth-waiting-keyboard = Waiting for the keyboard…
bluetooth-waiting-device = Waiting for the device…
# The code, for screen readers. $code: its digits, one by one.
bluetooth-code = Code { $code }

## What did not work. $name: the device's name.

bluetooth-pair-try-again = Couldn't pair with { $name }. Make sure it's in pairing mode and close by, then try again.
bluetooth-pair-refused = { $name } did not accept the pairing, or the code was wrong.
bluetooth-pair-pin = { $name } needs a PIN typed on this computer, which is not supported yet.
bluetooth-connect-try-again = Couldn't connect to { $name }. Make sure it's turned on and close by, then try again.
# "Forget" is the button below.
bluetooth-connect-forgotten = { $name } doesn't know this computer anymore. Forget it here, then pair it again.
bluetooth-connect-nothing = { $name } offers nothing that this computer can connect to.

## The tray icon's tooltip

bluetooth-tip = { $count ->
        [0] Bluetooth: no devices connected
        [one] Bluetooth: 1 device connected
       *[other] Bluetooth: { $count } devices connected
    }
bluetooth-tip-off = Bluetooth off
# A pairing waits for the user behind the closed applet.
bluetooth-tip-asks = Bluetooth: a device is waiting to be paired
