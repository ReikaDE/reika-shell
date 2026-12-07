# reika-shell

Part of [Reika DE](https://github.com/ReikaDE), a Wayland desktop environment.

The desktop shell: the panel on any screen edge, with the launcher
button, the task manager, the desktop pager, the tray, and the clock with
its calendar; the launcher, which Meta opens on the screen under the
pointer; and the desktop under the windows, with the wallpaper and, on
the primary screen, the Desktop folder's icons. It runs as a privileged client of `reika-comp` (the
`windows` group) and reads its settings from
`~/.config/reika/shell/shell.toml`; `src/Reika.Shell/Resources/shell.toml`
documents every setting.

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

See `CONTRIBUTING.md` for the rules every Reika repository follows.

## License

`GPL-3.0-or-later`, see `LICENSES/`.
