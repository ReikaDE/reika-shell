# reika-shell

Part of [Reika DE](https://github.com/ReikaDE), a Wayland desktop environment.

The desktop shell: the panel on any screen edge, with the launcher
button, the task manager, the desktop pager, the tray, and the clock with
its calendar; the launcher, which Meta opens on the screen under the
pointer; the window switcher (Alt+Tab, whose keys the compositor has); the
overview of the desktops and their windows (Meta+W); the menu of snap
layouts at a window's maximize button (Meta+Z); what was copied lately
(Meta+V); and the desktop under the
windows, with the wallpaper and, on the primary screen, the Desktop
folder's icons. It runs as a privileged
client of `reika-comp` (the `windows` and `clipboard` groups, which the
compositor gives `/usr/lib/reika-shell/reika-shell`) and reads its settings from
`~/.config/reika/shell/shell.toml`; `src/Reika.Shell/Resources/shell.toml`
documents every setting.

The clipboard's history has text, pictures, and files, at most 50 entries,
only in memory: it is gone at logout, and never written to disk or to a
log. What password managers mark as secret (`x-kde-passwordManagerHint`)
is not kept. What was copied last stays on the clipboard when its program
closes. A switch in the popup turns the history off and forgets it.

The network icon and its applet work through NetworkManager, and the icon
is hidden where that does not run: the networks in range, joining one
(also a hidden one), Wi-Fi, and airplane mode. Networks that ask for an
account (802.1X) are listed, but cannot be joined there yet. Passwords
are kept in NetworkManager's own files, never by the shell. When a
network wants you to sign in, a notification and the applet offer to open
its page; it never opens by itself. Where Tailscale is installed, the VPN
button turns it on and off; that needs `sudo tailscale set
--operator=$USER` once, which the applet shows when it is missing.

Where `reika-settings` is installed, the shell links to its pages: the
volume and power applets' footers (Sound, Power), a right click on the
panel where it has no button (Panel & taskbar), and a right click on the
wallpaper (Appearance, Displays). A link runs `reika-settings --page ID`,
which opens the page in the app if it is running.

In a Reika session, `reika-session` starts it (`reika-shell.service`) and
starts it again after a crash. It ends with status 0 when the compositor
goes away, and on SIGTERM. Programs that it starts run in scopes of their
own, so they stay when the shell ends.

`reika-lock`, the lock screen, is built here too and installed beside the
shell as `/usr/lib/reika-shell/reika-lock`. Only the compositor starts it,
as its `[session] locker`, and starts it again if it dies: the session
stays locked until the lock program unlocks it. It checks the password
through PAM with the `reika-lock` service (`packaging/pam/reika-lock`,
installed to `/usr/lib/pam.d`; to change it, copy it to `/etc/pam.d`).
With `fprintd` and a finger added in Settings > Users, that finger
unlocks too, through a PAM service of its own (`reika-lock-fingerprint`),
and the password never waits for the reader. After five wrong fingers only
the password works until the next lock, and a minute after the last key or
pointer movement the reader rests. fprintd loses a reader that is in use
when the computer goes to sleep, so a script for systemd-sleep
(`packaging/systemd/reika-fprintd`) starts it again after waking.

In the password prompt (polkit), your finger works beside the password
too once polkit's PAM service asks for it. No package changes that; to
turn it on, look at the file and copy it:

    sudo cp /usr/share/doc/reika-shell/polkit-1-fingerprint /etc/pam.d/polkit-1

`sudo rm /etc/pam.d/polkit-1` turns it off again. `sudo` in a terminal has
a PAM service of its own and is not touched by this.

The lock's password panel is on the screen under the pointer; the other
screens show the clock. It shows what is playing (MPRIS) and how many
notifications came, never what they say.

The shell exports the theme to other toolkits: when it starts and when
`[appearance] theme` changes, it sets GSettings' `color-scheme`
(`prefer-dark` or `prefer-light`), which GTK 4 with libadwaita and Qt (at
its start) follow through the portal, and `gtk-theme`, which GTK 3 and
GTK 4 without libadwaita follow: `Adwaita-dark` or `Adwaita`, or a theme
you chose and its own dark variant when both are installed (`Breeze` and
`Breeze-Dark`); a theme without one stays. It also sets
`org.gnome.desktop.wm.preferences button-layout` from `[titlebar] buttons`
(`:minimize,maximize,close` by default), the buttons GTK programs, and
Chromium and Electron ones, show in the title bars they draw, and
`cursor-theme` and `cursor-size` from the compositor's `[cursor]`, which
GTK programs follow while they run. Programs the launcher starts get that
cursor in `XCURSOR_THEME` and `XCURSOR_SIZE`, also after a change. Only into
Reika's own dconf database (`reika-session` sets `DCONF_PROFILE`): without
it, nothing is written.

The shell is also the session's polkit agent: when a program asks for
administrator rights (`pkexec`, say), it asks for the password on the
primary screen and hands it to polkit's own helper through its socket
(`/run/polkit/agent-helper.socket`, polkit 126 or later); the shell never
checks a password itself. Three wrong passwords refuse the request, and a
lock cancels it. The power prompt (Lock, Sleep, Log out, Restart, Shut
down) opens from the launcher and from the power key: the shell holds
logind's `handle-power-key` lock, and the compositor's binding runs
`reika-shell --power-key`, which tells the running shell. `[power] key`
in `shell.toml` makes the key sleep, shut down (logging out first), or do
nothing instead.

## Building

Requires [`just`](https://github.com/casey/just), the .NET 10 SDK, and a
checkout of [reika-toolkit](https://github.com/ReikaDE/reika-toolkit)
beside this one (or `REIKA_TOOLKIT_DIR`).

```sh
just build
just test
```

The panel tests run the shell in a headless `reika-comp`: the release
build in a `reika-comp` checkout beside this one, or `REIKA_COMP`. Without
one they are skipped.

`just install` publishes the shell with NativeAOT into
`$DESTDIR$PREFIX/lib/reika-shell` (`PREFIX` is `/usr/local` unless set; the
compositor's allow list names the `/usr/lib` path). On Arch,
`packaging/arch/PKGBUILD` builds a package, with the toolkit, the protocols,
and the Avalonia fork at the revisions that `reika-epoch` pins:

```sh
REIKA_SRC=~/ReikaDE/reika-shell makepkg -s
```

See `CONTRIBUTING.md` for the rules every Reika repository follows.

## License

`GPL-3.0-or-later`, see `LICENSES/`.
