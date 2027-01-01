#!/bin/bash
# Writes update.txt of a release: the version, and the signature of its WinCrew.exe. Both apps read the first line to see whether there is a newer one.
# Usage: scripts/update-note.sh <version> <WinCrew.exe> <private key>
set -euo pipefail
echo "$1"; openssl dgst -sha256 -sign "$3" "$2" | base64 | tr -d '\r\n'; echo
