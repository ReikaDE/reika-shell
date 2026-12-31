#!/bin/sh
# SPDX-FileCopyrightText: 2026 ReikaDE contributors
# SPDX-License-Identifier: GPL-3.0-or-later
#
# Checks the installed package: its files, that the programs and Skia's and
# HarfBuzz's libraries find every library they link to, and that the shell
# starts and shows its panel on a headless reika-comp. CI runs it after
# installing the package; ROOT checks a package unpacked elsewhere, and
# REIKA_COMP names a compositor that is not installed.
#
# Without a compositor (CI installs reika-comp only where the job asks for
# it), the shell is started without one and must get as far as
# connecting: that runs the program, but not Skia.
set -eu
root=${ROOT:-}
lib="$root/usr/lib/reika-shell"

for file in usr/lib/reika-shell/reika-shell usr/lib/reika-shell/reika-lock \
    usr/lib/reika-shell/libSkiaSharp.so usr/lib/reika-shell/libHarfBuzzSharp.so \
    usr/lib/pam.d/reika-lock usr/lib/pam.d/reika-lock-fingerprint \
    usr/lib/systemd/system-sleep/reika-fprintd usr/share/doc/reika-shell/polkit-1-fingerprint \
    usr/share/licenses/reika-shell/GPL-3.0-or-later.txt; do
    [ -e "$root/$file" ] || { echo "missing: /$file" >&2; exit 1; }
done
for file in "$lib"/reika-shell "$lib"/reika-lock "$lib"/*.so; do
    if ldd "$file" | grep -q "not found"; then
        ldd "$file" >&2
        echo "$file: a library is missing" >&2
        exit 1
    fi
done

dir=$(mktemp -d)
pids=
trap 'for pid in $pids; do kill "$pid" 2>/dev/null || true; done; wait; rm -rf "$dir"' EXIT
mkdir -m 700 "$dir/run"
set -- env -i HOME="$dir" PATH=/usr/bin XDG_RUNTIME_DIR="$dir/run" XDG_CONFIG_HOME="$dir/config" \
    XDG_STATE_HOME="$dir/state" XDG_CURRENT_DESKTOP=Reika LANG=C.UTF-8 \
    DBUS_SESSION_BUS_ADDRESS=unix:path=/nonexistent
comp=${REIKA_COMP:-/usr/bin/reika-comp}

if [ ! -x "$comp" ]; then
    # It ends with an exception (SIGABRT); its own sh keeps "Aborted" quiet.
    "$@" sh -c '"$@" > "$0" 2>&1; exit 0' "$dir/log" timeout 60 "$lib/reika-shell" 2>/dev/null
    grep -q "Unable to connect to Wayland display" "$dir/log" \
        || { cat "$dir/log" >&2; echo "reika-shell did not get as far as connecting" >&2; exit 1; }
    echo "reika-shell: the files and libraries are there; it runs as far as connecting"
    echo "skipped: the start on a compositor ($comp is not installed)"
    exit 0
fi

printf 'wait 60000\nquit\n' > "$dir/script"
"$@" "$comp" --backend headless --socket reika-package-check --no-xwayland --output 1280x720 \
    --script "$dir/script" > "$dir/comp.log" 2>&1 &
pids="$!"
for _ in $(seq 100); do [ -S "$dir/run/reika-package-check" ] && break; sleep 0.1; done
"$@" WAYLAND_DISPLAY=reika-package-check "$lib/reika-shell" --no-tray --no-notifications --no-polkit \
    --no-power-key --no-audio --no-theme-export > "$dir/log" 2>&1 &
pids="$pids $!"
for _ in $(seq 600); do
    grep -q "^panel HEADLESS-1: layout: " "$dir/log" && break
    sleep 0.1
done
grep -q "^panel HEADLESS-1: layout: " "$dir/log" \
    || { cat "$dir/log" >&2; echo "reika-shell showed no panel" >&2; exit 1; }
echo "reika-shell: the files and libraries are there; it shows its panel on reika-comp"
