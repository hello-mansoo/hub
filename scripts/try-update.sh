#!/bin/bash
# An old version is installed, finds a newer one in a folder, and somebody presses "Update". On Windows and on the Mac.
# It installs and presses buttons, so it runs on GitHub's machines only. With --real nothing is made for the trial:
# the release before the last one is installed as people have it, and has to find the last one on GitHub.
set -uo pipefail
cd "$(dirname "$0")/.."
[ "${GITHUB_ACTIONS:-}" = true ] || { echo "Only on GitHub's machines: it replaces the installed app"; exit 1; }
REAL=; [ "${1:-}" != --real ] || { REAL=1; shift; }
OUT=${1:-pictures}; mkdir -p "$OUT"; T=$(mktemp -d); bad=0
say() { if eval "$2"; then echo "✔ $1"; else echo "✘ $1"; bad=1; fi; }
if [ -n "$REAL" ]; then
  read -r NEW OLD <<< "$(gh release list --repo hello-mansoo/maccrew --exclude-drafts --exclude-pre-releases --limit 2 --json tagName -q '[.[].tagName[1:]]|join(" ")' | tr -d '\r')"
  [ -n "${OLD:-}" ] || { echo "There is no release before $NEW"; exit 1; }; echo "$OLD has to become $NEW"
fi
wait_for() { for _ in $(seq 60); do eval "$1" && return 0; sleep 0.5; done; return 1; }

if [ "$(uname)" = Darwin ]; then
  APP=/Applications/MacCrew.app; PAGE="file://$T/page"; L=$T/page/releases
  csrutil status
  pkill -x MacCrew; rm -rf "$APP" ~/Applications/MacCrew.app; mkdir -p "$L/latest/download" "$L/download/v9.9.9" "$T/new"
  make() { ditto dist/MacCrew.app "$2"; /usr/libexec/PlistBuddy -c "Set :CFBundleShortVersionString $1" -c "Add :MacCrewUpdates string $PAGE" "$2/Contents/Info.plist"; }
  pack() { rm -f "$L/download/v9.9.9/MacCrew.dmg"; hdiutil create -quiet -volname MacCrew -srcfolder "$T/new" -format UDZO "$L/download/v9.9.9/MacCrew.dmg"; }
  version() { defaults read "$APP/Contents/Info" CFBundleShortVersionString; }
  if [ -n "$REAL" ]; then
    gh release download "v$OLD" --repo hello-mansoo/maccrew --pattern MacCrew.dmg --dir "$T" && hdiutil attach -quiet -nobrowse -readonly -mountpoint "$T/disk" "$T/MacCrew.dmg" && ditto "$T/disk/MacCrew.app" "$APP"; hdiutil detach -quiet "$T/disk"
    say "the old one is installed: $(version)" '[ "$(version)" = "$OLD" ]'
  else
  NEW=9.9.9; make 0.0.1 "$APP"; ./scripts/sign.sh "$APP" 2>/dev/null
  make 9.9.9 "$T/new/MacCrew.app"; echo 9.9.9 > "$L/latest/download/update.txt"
  codesign --force --options runtime --identifier com.mansoo.hub --sign - "$T/new/MacCrew.app" 2>/dev/null; pack
  say "one that somebody else signed is refused" '! "$APP/Contents/MacOS/MacCrew" --update && [ "$(version)" = 0.0.1 ]'
  ./scripts/sign.sh "$T/new/MacCrew.app" 2>/dev/null; pack
  fi
  defaults delete com.mansoo.hub newest 2>/dev/null; defaults write com.mansoo.hub english -bool true
  open "$APP"
  # Presses a button by its name, the way a screen reader does. Without "press" it only says whether the button is there.
  cat > "$T/press.swift" <<'SWIFT'
import AppKit
let name = CommandLine.arguments[1], press = CommandLine.arguments.contains("press"); var seen: [String] = []
func read(_ e: AXUIElement, _ a: String) -> AnyObject? { var v: AnyObject?; return AXUIElementCopyAttributeValue(e, a as CFString, &v) == .success ? v : nil }
func find(_ e: AXUIElement, _ depth: Int = 0) -> AXUIElement? {
    let children = read(e, kAXChildrenAttribute) as? [AXUIElement] ?? []
    if read(e, kAXRoleAttribute) as? String == kAXButtonRole {
        let words = ([e] + children).flatMap { x in [kAXTitleAttribute, kAXDescriptionAttribute, kAXValueAttribute].compactMap { read(x, $0) as? String } }
        seen.append(words.joined(separator: "/")); if words.contains(name) { return e }
    }
    if depth < 40 { for c in children { if let f = find(c, depth + 1) { return f } } }
    return nil
}
guard let app = NSRunningApplication.runningApplications(withBundleIdentifier: "com.mansoo.hub").first else { print("not running"); exit(1) }
guard let b = (read(AXUIElementCreateApplication(app.processIdentifier), kAXWindowsAttribute) as? [AXUIElement] ?? []).lazy.compactMap({ find($0) }).first else { print("trusted: \(AXIsProcessTrusted()), buttons: \(seen)"); exit(1) }
if press { exit(AXUIElementPerformAction(b, kAXPressAction as CFString) == .success ? 0 : 1) }
SWIFT
  swiftc "$T/press.swift" -o "$T/press"
  say "opening it finds the newer one" 'wait_for "\"$T/press\" Update >/dev/null" || { "$T/press" Update; false; }'; screencapture -x "$OUT/update-offer.png"
  WAS=$(pgrep -f "^$APP/Contents/MacOS/MacCrew"); "$T/press" Update press
  say "pressing Update replaces it" 'wait_for "[ \"\$(version)\" = $NEW ]" && codesign --verify --strict "$APP"'
  say "and the new one opens, one of them" 'wait_for "! kill -0 $WAS 2>/dev/null && [ \"\$(pgrep -f \"^$APP/Contents/MacOS/MacCrew\" | wc -l)\" -eq 1 ]"'; sleep 3; screencapture -x "$OUT/updated.png"
  say "nothing is left behind" '[ -z "$(ls -d /Applications/.MacCrew* "${TMPDIR:-/tmp}"/MacCrew-update* 2>/dev/null)" ]'
  pkill -x MacCrew; rm -rf "$APP"; exit $bad
fi

# Windows: two programs with a key and a page of their own
export PYTHONUTF8=1; W=$(cygpath -m "$T"); L=$T/releases; APP="$LOCALAPPDATA/Programs/WinCrew/WinCrew.exe"; mkdir -p "$T/0.0.1"
trap 'git checkout -q -- shared windows/Core/Shared.cs Sources/MacCrewCore/Shared.swift Resources/Info.plist' EXIT
make() {
  python - "$@" <<'PY'
import json, sys
p = json.load(open("shared/product.json", encoding="utf-8")); p["version"] = sys.argv[1]
if len(sys.argv) > 2: p["page"], p["updateKey"] = sys.argv[2:]
json.dump(p, open("shared/product.json", "w", encoding="utf-8"))
PY
  python scripts/shared.py >/dev/null && dotnet build windows/WinCrew.csproj -c Release -o "$T/$1" -v q --nologo | grep -E "error|Elapsed"
}
version() { pwsh -NoProfile -c "(Get-Item '$(cygpath -w "$APP")').VersionInfo.FileVersion" | tr -d '\r'; }
count() { pwsh -NoProfile -c "@(Get-Process WinCrew -ErrorAction SilentlyContinue).Count" | tr -d '\r'; }
if [ -n "$REAL" ]; then gh release download "v$OLD" --repo hello-mansoo/maccrew --pattern WinCrew.exe --dir "$T/0.0.1"
else
  OLD=0.0.1; NEW=9.9.9; mkdir -p "$L/latest/download" "$L/download/v$NEW"
  openssl genrsa -out "$T/key.pem" 3072 2>/dev/null; openssl genrsa -out "$T/other.pem" 3072 2>/dev/null
  PUB=$(openssl rsa -in "$T/key.pem" -noout -modulus | tr -d '\r' | sed 's/^Modulus=//' | xxd -r -p | base64 -w0)
  make 0.0.1 "file:///$W" "$PUB"; make $NEW "file:///$W" "$PUB"; cp "$T/$NEW/WinCrew.exe" "$L/download/v$NEW/"
fi
"$T/0.0.1/WinCrew.exe" --install --quiet; say "the old one is installed: $(version)" '[ "$(version)" = $OLD.0 ]'
if [ -z "$REAL" ]; then
  ./scripts/update-note.sh $NEW "$T/$NEW/WinCrew.exe" "$T/other.pem" > "$L/latest/download/update.txt"
  say "one that somebody else signed is refused" '! "$APP" --update && [ "$(version)" = 0.0.1.0 ]'
  ./scripts/update-note.sh $NEW "$T/$NEW/WinCrew.exe" "$T/key.pem" > "$L/latest/download/update.txt"
fi
cat > "$T/press.ps1" <<'PS'
param([string]$Shot)
$ErrorActionPreference = "Stop"
Add-Type -AssemblyName UIAutomationClient, UIAutomationTypes, System.Windows.Forms, System.Drawing
$A = [Windows.Automation.AutomationElement]; $inside = [Windows.Automation.TreeScope]::Descendants
$is = New-Object Windows.Automation.AndCondition (New-Object Windows.Automation.PropertyCondition $A::NameProperty, "Update"), (New-Object Windows.Automation.PropertyCondition $A::ControlTypeProperty, ([Windows.Automation.ControlType]::Button))
foreach ($i in 1..60) {
  $p = Get-Process WinCrew -ErrorAction SilentlyContinue | Where-Object MainWindowHandle -ne 0 | Select-Object -First 1
  if ($p) { $b = $A::FromHandle($p.MainWindowHandle).FindFirst($inside, $is); if ($b) { break } }
  Start-Sleep -Milliseconds 500
}
if (-not $b) { exit 1 }
$s = [Windows.Forms.Screen]::PrimaryScreen.Bounds; $m = New-Object Drawing.Bitmap $s.Width, $s.Height; [Drawing.Graphics]::FromImage($m).CopyFromScreen(0, 0, 0, 0, $m.Size); $m.Save($Shot)
# The page may have been drawn again since: then the button is a new one
foreach ($i in 1..20) {
  try { $A::FromHandle($p.MainWindowHandle).FindFirst($inside, $is).GetCurrentPattern([Windows.Automation.InvokePattern]::Pattern).Invoke(); exit 0 } catch { $why = $_; Start-Sleep -Milliseconds 300 }
}
"not pressed: $why"; exit 1
PS
"$APP" & sleep 1
say "opening it finds the newer one, and Update can be pressed" 'pwsh -NoProfile -File "$(cygpath -w "$T/press.ps1")" "$(cygpath -w "$PWD/$OUT/update-offer.png")"'
say "it is replaced: $(wait_for '[ "$(version)" = $NEW.0 ]'; version)" '[ "$(version)" = $NEW.0 ]'
say "and the new one opens, one of them" 'wait_for "[ \"\$(count)\" = 1 ]" && sleep 8 && [ "$(count)" = 1 ]'
say "nothing is left behind" '[ ! -e "$LOCALAPPDATA/WinCrew/update" ]'
"$APP" --uninstall --quiet; exit $bad
