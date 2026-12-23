# SPDX-FileCopyrightText: 2026 ReikaDE contributors
# SPDX-License-Identifier: GPL-3.0-or-later

# The network applet (the tray's network icon).

network = Network
# The gear, which opens the page in the settings app.
network-settings = Network settings

## The toggles, with their state below. The words are short: three toggles
## share the applet's width.

network-wifi = Wi-Fi
network-airplane = Airplane mode
network-vpn = VPN
network-on = On
network-off = Off
# While it is turned on or off.
network-changing = Changing…
# The VPN's name, as its state while it is on. A brand: not translated.
network-tailscale = Tailscale
network-vpn-logged-out = Logged out

## The VPN needs something from a terminal: the command follows, with a
## button to copy it.

network-vpn-operator = Tailscale does not let you change it yet. Run this once in a terminal:
network-vpn-login = Log in to Tailscale first, in a terminal:
network-vpn-service = Tailscale's service is not running. Start it in a terminal:
network-vpn-failed = Tailscale did not answer as expected. This tells more, in a terminal:
network-copy = Copy
network-copied = Copied

## What is connected

network-connected = Connected
network-connecting = Connecting…
network-no-internet = Connected, no internet
network-sign-in-needed = Sign-in needed
network-sign-in-open = Open sign-in page
network-not-connected = Not connected
network-disconnect = Disconnect
network-cancel = Cancel

## The networks in range

network-available = Available
network-nothing = No networks in range
network-airplane-on = Airplane mode is on
network-wifi-is-off = Wi-Fi is off
network-wifi-switch = Wi-Fi is turned off by a switch on the computer
network-no-wifi = Not connected
network-no-service = NetworkManager is not running
# A network without a password, and one that was joined before.
network-open = Open
network-saved = Saved
network-secured = needs a password
# A network, for screen readers. $level: its signal, 1 to 4; $security:
# network-open or network-secured.
network-row = { $name }, signal { $level } of 4, { $security }

## Joining one

network-connect = Connect
network-password = Password
network-password-for = Password for { $name }
network-password-show = Show
network-password-hide = Hide
network-hidden = Hidden network…
network-hidden-name = Network name
network-password-if-any = Password, if any

## Why it did not work

network-failed = It could not connect.
network-failed-password = The password was not accepted.
# A saved network without a password that works.
network-failed-saved = The saved password does not work. Type it again.
network-failed-range = The network is out of range.
network-failed-answer = The network did not answer.
network-failed-address = The network gave no address.
network-failed-support = Networks with an account (802.1X) or outdated security are not supported yet.

## The tray icon's tooltip. $name: the network; $state: one of the states
## above.

network-tip = { $name }: { $state }

## A notification: the network shows a page to sign in first.

network-sign-in-summary = Sign in to { $name }
network-sign-in-body = The network wants you to sign in before you can use the internet.
