#!/bin/sh
# Installs MacCrew from the latest release without any window:
#   curl -fsSL https://raw.githubusercontent.com/hello-mansoo/maccrew/main/scripts/get.sh | sh
# It downloads MacCrew.dmg, copies the app into Applications and opens it. Run it again to update.
set -eu
T=$(mktemp -d); trap 'hdiutil detach -quiet "$T/disk" 2>/dev/null || true; rm -rf "$T"' EXIT
echo "Downloading MacCrew"
curl -fL --progress-bar -o "$T/MacCrew.dmg" "${MACCREW_DMG:-https://github.com/hello-mansoo/maccrew/releases/latest/download/MacCrew.dmg}"
mkdir "$T/disk"; hdiutil attach -quiet -nobrowse -readonly -mountpoint "$T/disk" "$T/MacCrew.dmg"
codesign --verify --strict "$T/disk/MacCrew.app" || { echo "The download is damaged. Try again." >&2; exit 1; }
# Over the one that is there, otherwise where every Mac app goes
A=/Applications; [ -d "$HOME/Applications/MacCrew.app" ] && A="$HOME/Applications"; [ -w "$A" ] || { A="$HOME/Applications"; mkdir -p "$A"; }
osascript -e 'if application id "com.mansoo.hub" is running then tell application id "com.mansoo.hub" to quit' >/dev/null 2>&1 || true
i=0; while pgrep -xq MacCrew && [ $i -lt 20 ]; do sleep 0.5; i=$((i + 1)); done
rm -rf "$A/.MacCrew-new.app"; ditto "$T/disk/MacCrew.app" "$A/.MacCrew-new.app"; rm -rf "$A/MacCrew.app"; mv "$A/.MacCrew-new.app" "$A/MacCrew.app"
open "$A/MacCrew.app"
echo "Installed in $A. The alpaca is in the menu bar at the top right."
