#!/bin/bash
# Builds MacCrew.app. With --install it goes to ~/Applications and opens.
set -euo pipefail
cd "$(dirname "$0")/.."
swift build -c release --product MacCrew
APP=dist/MacCrew.app
rm -rf "$APP"; mkdir -p "$APP/Contents/MacOS" "$APP/Contents/Resources"
cp "$(swift build -c release --show-bin-path)/MacCrew" "$APP/Contents/MacOS/MacCrew"
cp Resources/Info.plist "$APP/Contents/Info.plist"
cp Resources/*.svg "$APP/Contents/Resources/"
if [ ! -f dist/MacCrew.icns ] || [ Resources/icon.svg -nt dist/MacCrew.icns ]; then
  S=dist/MacCrew.iconset; rm -rf "$S"; mkdir -p "$S"
  swift scripts/render.swift 1024 dist/icon.png Resources/icon.svg
  for n in 16 32 128 256 512; do
    sips -z $n $n dist/icon.png --out "$S/icon_${n}x${n}.png" >/dev/null
    sips -z $((n * 2)) $((n * 2)) dist/icon.png --out "$S/icon_${n}x${n}@2x.png" >/dev/null
  done
  iconutil -c icns "$S" -o dist/MacCrew.icns; rm -rf "$S" dist/icon.png
fi
cp dist/MacCrew.icns "$APP/Contents/Resources/"
scripts/sign.sh "$APP"
codesign --verify --strict "$APP"
echo "Built $APP ($(du -sh "$APP" | cut -f1 | tr -d ' '))"
if [ "${1:-}" = "--install" ]; then
  mkdir -p "$HOME/Applications"
  # Ask the running one to quit, so that it can put the lid setting back
  osascript -e 'if application id "com.mansoo.hub" is running then tell application id "com.mansoo.hub" to quit' >/dev/null 2>&1 || true
  for _ in 1 2 3 4 5 6 7 8 9 10; do pgrep -qf "$HOME/Applications/MacCrew.app/Contents/MacOS/MacCrew" || break; sleep 0.5; done
  rm -rf "$HOME/Applications/MacCrew.app"; ditto "$APP" "$HOME/Applications/MacCrew.app"
  open "$HOME/Applications/MacCrew.app"
  echo "Installed in ~/Applications and opened"
fi
