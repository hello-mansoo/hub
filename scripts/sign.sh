#!/bin/bash
# Signs an app so that macOS still knows it after a rebuild: permissions are tied to the signature.
# Usage: scripts/sign.sh <app>
#   MACCREW_SIGN_IDENTITY="Developer ID Application: …"  uses a certificate you already have.
#   Otherwise a self-signed certificate is made once, in a keychain of its own, and used from then on.
set -euo pipefail
APP=$1; ID=com.mansoo.hub
if [ -n "${MACCREW_SIGN_IDENTITY:-}" ]; then
  codesign --force --options runtime --identifier "$ID" --sign "$MACCREW_SIGN_IDENTITY" "$APP"; exit
fi
DIR="$HOME/Library/Application Support/MacCrew/signing"; KC="$DIR/maccrew.keychain-db"; PW="$DIR/password"
mkdir -p "$DIR"; chmod 700 "$DIR"
if [ ! -f "$KC" ]; then
  echo "Making a signing certificate for this Mac"
  T=$(mktemp -d); trap 'rm -rf "$T"' EXIT
  (umask 077; /usr/bin/openssl rand -hex 24 > "$PW")
  /usr/bin/openssl req -x509 -newkey rsa:2048 -nodes -days 7300 -subj "/CN=MacCrew (this Mac)" -keyout "$T/key.pem" -out "$T/cert.pem" \
    -config <(printf '[req]\ndistinguished_name=dn\nx509_extensions=ext\n[dn]\n[ext]\nkeyUsage=critical,digitalSignature\nextendedKeyUsage=critical,codeSigning\nbasicConstraints=critical,CA:false\n') 2>/dev/null
  /usr/bin/openssl pkcs12 -export -inkey "$T/key.pem" -in "$T/cert.pem" -out "$T/id.p12" -passout "file:$PW"
  security create-keychain -p "$(cat "$PW")" "$KC"
  security set-keychain-settings "$KC"
  security import "$T/id.p12" -k "$KC" -P "$(cat "$PW")" -T /usr/bin/codesign >/dev/null
  security set-key-partition-list -S apple-tool:,apple: -s -k "$(cat "$PW")" "$KC" >/dev/null 2>&1
fi
security unlock-keychain -p "$(cat "$PW")" "$KC"
HASH=$(security find-identity -p codesigning "$KC" | sed -n 's/^ *1) \([0-9A-F]\{40\}\) .*/\1/p' | head -1)
[ -n "$HASH" ] || { echo "No certificate in $KC. Delete $DIR and run again." >&2; exit 1; }
# codesign looks only in keychains on the search list, so ours is on it just while signing
OLD=(); while IFS= read -r k; do k=${k#*\"}; OLD+=("${k%\"*}"); done < <(security list-keychains -d user)
restore() { security list-keychains -d user -s "${OLD[@]}"; [ -z "${T:-}" ] || rm -rf "$T"; }
trap restore EXIT
security list-keychains -d user -s "${OLD[@]}" "$KC"
# The hardened runtime keeps other programs from loading code into MacCrew and using its permissions
codesign --force --options runtime --identifier "$ID" --keychain "$KC" --sign "$HASH" -r="designated => identifier \"$ID\" and certificate leaf = H\"$HASH\"" "$APP"
security lock-keychain "$KC"
