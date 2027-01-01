#!/bin/bash
# Packs the disk image, opens it, takes a picture of its window, and lets MacCrew move itself into Applications from there.
# It writes into /Applications and presses keys, so it runs on GitHub's machines only.
set -uo pipefail
cd "$(dirname "$0")/.."
[ "${GITHUB_ACTIONS:-}" = true ] || { echo "Only on GitHub's machines: it writes into /Applications"; exit 1; }
OUT=${1:-pictures}; mkdir -p "$OUT"; bad=0
say() { if eval "$2"; then echo "✔ $1"; else echo "✘ $1"; bad=1; fi; }
./scripts/build.sh --dmg | tail -1 || exit 1
say "it runs on both kinds of Mac" '[ "$(lipo -archs dist/MacCrew.app/Contents/MacOS/MacCrew | wc -w)" -eq 2 ]'
[ "$(uname -m)" != arm64 ] || say "the part for Intel Macs works too" 'arch -x86_64 dist/MacCrew.app/Contents/MacOS/MacCrew --check --strict >/tmp/intel.txt 2>&1 || { cat /tmp/intel.txt; false; }'
for look in light dark; do
  osascript -e "tell application \"System Events\" to tell appearance preferences to set dark mode to $([ $look = dark ] && echo true || echo false)" 2>&1 | head -1
  open dist/MacCrew.dmg; sleep 5
  screencapture -x "$OUT/disk-image-$look.png"; osascript -e 'tell application "Finder" to close every window' >/dev/null 2>&1; hdiutil detach -quiet /Volumes/MacCrew || hdiutil detach -quiet -force /Volumes/MacCrew
done
# As a browser leaves it
pkill -x MacCrew; rm -rf /Applications/MacCrew.app ~/Applications/MacCrew.app
open dist/MacCrew.dmg; sleep 3; open /Volumes/MacCrew/MacCrew.app; 
ask() { osascript -e "tell application \"System Events\" to tell (first process whose bundle identifier is \"com.mansoo.hub\") to $1" 2>&1; }
for _ in $(seq 20); do sleep 0.5; [ "$(ask 'count windows')" = 1 ] && break; done; sleep 1; screencapture -x "$OUT/offer.png"
say "it asks, in front of the disk image: $(ask 'get name of buttons of window 1')" '[ "$(ask "get frontmost")" = true ]'
ask 'click button 1 of window 1' | head -1; for _ in $(seq 30); do sleep 0.5; [ ! -d /Volumes/MacCrew ] && break; done; sleep 1; screencapture -x "$OUT/after-offer.png"
say "it moved itself into Applications" '[ -d /Applications/MacCrew.app ] && codesign --verify --strict /Applications/MacCrew.app'
say "and runs from there" 'pgrep -qf "^/Applications/MacCrew.app/Contents/MacOS/MacCrew"'
say "the disk image is put away" '[ ! -d /Volumes/MacCrew ]'
# The one line for Terminal, over the one that runs
MACCREW_DMG="file://$PWD/dist/MacCrew.dmg" sh scripts/get.sh 2>&1 | grep -v "#"; sleep 3
say "one line in Terminal installs it over a running one" '[ "$(pgrep -f "^/Applications/MacCrew.app/Contents/MacOS/MacCrew" | wc -l)" -eq 1 ] && codesign --verify --strict /Applications/MacCrew.app'
say "and leaves nothing behind" '[ -z "$(ls -d /Applications/.MacCrew* /Volumes/MacCrew* 2>/dev/null)" ]'
pkill -x MacCrew; exit $bad
