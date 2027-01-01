#!/bin/bash
# Takes the pictures of the README again, from the real screens with made-up data. Run after a screen changes.
set -euo pipefail
cd "$(dirname "$0")/.."
T=$(mktemp -d); trap 'rm -rf "$T"' EXIT
CREW=dist/MacCrew.app/Contents/MacOS/MacCrew
[ -x "$CREW" ] || ./scripts/build.sh
"$CREW" --film "$T/light"; "$CREW" --film "$T/dark" --dark --korean
swift scripts/make-gif.swift 960 docs/images/maccrew.gif 2.2:"$T/light/popover.png" 2:"$T/light/01-home.png" 1.6:"$T/light/02-disk.png" 2.2:"$T/light/projects.png" 1.8:"$T/light/03-confirm.png" 0.9:"$T/light/04-cleaning.png" \
  1.8:"$T/light/05-cleaned.png" 2.4:"$T/light/06-battery.png" 2:"$T/light/07-banks-off.png" 1.2:"$T/light/08-awake-off.png" 2:"$T/light/09-awake-on.png" 2.2:"$T/light/10-programs.png"
for p in light/06-battery:battery light/projects:clean-up dark/01-home:dark-korean; do sips -Z 1400 "$T/${p%%:*}.png" --out "docs/images/${p##*:}.png" >/dev/null; done
cp "$T/light/popover.png" docs/images/menu-bar.png
ls -la docs/images
