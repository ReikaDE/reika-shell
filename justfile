# SPDX-FileCopyrightText: 2026 ReikaDE contributors
# SPDX-License-Identifier: GPL-3.0-or-later

configuration := "Release"
# Programs that ship: `just aot` publishes each with NativeAOT (CI runs it).
aot_projects := "src/Reika.Shell src/Reika.Lock"
prefix := env("PREFIX", "/usr/local")
destdir := env("DESTDIR", "")
export REIKA_FEED := env("REIKA_FEED", justfile_directory() / "../Avalonia/artifacts/reika-feed")

default:
    @just --list

build:
    dotnet build -c {{configuration}} -nologo

test:
    dotnet test -c {{configuration}}

run project *args:
    dotnet run --project src/{{project}} -- {{args}}

# CI treats every warning as an error, including trimming and AOT warnings.
lint:
    dotnet format --verify-no-changes
    dotnet build -c {{configuration}} -nologo -p:TreatWarningsAsErrors=true

# NativeAOT publish of every project in aot_projects into artifacts/aot;
# any warning, including trimming and AOT warnings, is an error.
aot:
    #!/bin/sh
    set -eu
    for project in {{aot_projects}}; do
        dotnet publish "$project" -c {{configuration}} -nologo -r linux-x64 -p:PublishAot=true \
            -p:TreatWarningsAsErrors=true -o "artifacts/aot/$(basename "$project")"
    done

# The shell and the lock, published with NativeAOT, into
# $DESTDIR$PREFIX/lib/reika-shell (the path the compositor's allow list
# names), and the lock's PAM services into $DESTDIR/usr/lib/pam.d (PAM's
# own folder for packages; one in /etc/pam.d wins over it), and the script
# that starts fprintd again after sleep. The PAM file for a finger in the
# password prompt is only an example, in share/doc.
install: aot
    @just destdir="{{destdir}}" prefix="{{prefix}}" install-built

# What `just aot` built, without building: the programs and their native
# libraries, not their symbols or documentation.
install-built:
    install -Dm755 -t "{{destdir}}{{prefix}}/lib/reika-shell" artifacts/aot/Reika.Shell/reika-shell artifacts/aot/Reika.Shell/*.so
    install -Dm755 -t "{{destdir}}{{prefix}}/lib/reika-shell" artifacts/aot/Reika.Lock/reika-lock
    install -Dm644 packaging/pam/reika-lock "{{destdir}}/usr/lib/pam.d/reika-lock"
    install -Dm644 packaging/pam/reika-lock-fingerprint "{{destdir}}/usr/lib/pam.d/reika-lock-fingerprint"
    install -Dm755 packaging/systemd/reika-fprintd "{{destdir}}/usr/lib/systemd/system-sleep/reika-fprintd"
    install -Dm644 packaging/pam/polkit-1-fingerprint "{{destdir}}{{prefix}}/share/doc/reika-shell/polkit-1-fingerprint"
