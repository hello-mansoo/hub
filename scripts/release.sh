#!/bin/bash
# Publishes a version for both systems: scripts/release.sh
#   Before: raise "version" in shared/product.json, run scripts/shared.py, merge into main and wait for the checks.
#   The Mac app is built and signed here, because the signature that permissions hang on must never leave this Mac.
#   The Windows app is the very file that GitHub built and tried for the same commit. It is signed here too, in update.txt: an installed
#   WinCrew takes nothing else. The key lies beside the one of the Mac app. Without these two keys nobody who has the apps can update from inside.
set -euo pipefail
cd "$(dirname "$0")/.."
export CREWKIT_PUBLISHED=1  # never what lies in ../crewkit: the same code that GitHub tried and everybody can read
REPO=hello-mansoo/maccrew; V=$(python3 -c 'import json; print(json.load(open("shared/product.json"))["version"])'); SHA=$(git rev-parse HEAD)
stop() { echo "✘ $1" >&2; exit 1; }
git fetch -q origin main --tags
[ -z "$(git status --porcelain)" ] || stop "There are changes that are not committed"
[ "$SHA" = "$(git rev-parse origin/main)" ] || stop "This is not what main has. Run: git checkout main && git pull"
! git rev-parse -q --verify "refs/tags/v$V" >/dev/null || stop "v$V exists already. Raise the version in shared/product.json"
python3 scripts/shared.py --check
KEY="$HOME/Library/Application Support/MacCrew/signing/update.pem"
[ "$(openssl rsa -in "$KEY" -noout -modulus | sed 's/^Modulus=//' | xxd -r -p | base64 | tr -d '\n')" = "$(python3 -c 'import json; print(json.load(open("shared/product.json"))["updateKey"])')" ] || stop "$KEY is not the key that WinCrew knows (updateKey in shared/product.json)"
RUN=$(gh run list --repo $REPO --workflow check.yml --branch main --commit "$SHA" --status success --limit 1 --json databaseId -q '.[0].databaseId')
[ -n "$RUN" ] || stop "The checks of this commit are not green yet. Look at: gh run list --branch main"
./scripts/build.sh --dmg
OUT=dist/release; rm -rf "$OUT"; mkdir -p "$OUT"
gh run download "$RUN" --repo $REPO --name WinCrew --dir "$OUT"; cp dist/MacCrew.dmg "$OUT/"
[ -s "$OUT/WinCrew.exe" ] || stop "No WinCrew.exe in run $RUN"
./scripts/update-note.sh "$V" "$OUT/WinCrew.exe" "$KEY" > "$OUT/update.txt"
NOTES=$(mktemp); trap 'rm -f "$NOTES"' EXIT
LAST=$(git describe --tags --abbrev=0 2>/dev/null || true)
{
  echo "**Mac** (macOS 15 or newer, Apple silicon and Intel): \`MacCrew.dmg\` · **Windows** 10 and 11: \`WinCrew.exe\`"; echo
  echo "Have it already? Press **Update** in the app. New here? [How to install, with pictures](https://github.com/$REPO#install)"; echo
  if [ -n "$LAST" ]; then git log --format='- %s' "$LAST..HEAD"; else echo "The first version: clean up the disk, see what uses the battery, stay awake, switch programs on and off. [What it does](https://github.com/$REPO#what-it-does)"; fi
  echo; echo '```'; (cd "$OUT" && shasum -a 256 MacCrew.dmg WinCrew.exe); echo '```'
} > "$NOTES"
gh release create "v$V" --repo $REPO --target "$SHA" --title "$V" --notes-file "$NOTES" "$OUT/MacCrew.dmg" "$OUT/WinCrew.exe" "$OUT/update.txt"
# What people and the apps will ask for
for f in MacCrew.dmg WinCrew.exe update.txt; do
  curl -fsSL --retry 5 --retry-all-errors "https://github.com/$REPO/releases/latest/download/$f" | cmp - "$OUT/$f" && echo "✔ $f can be downloaded"
done
