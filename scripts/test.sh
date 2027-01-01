#!/bin/sh
# The command line tools keep Swift Testing outside the usual path and ship its Foundation half without a module.
cd "$(dirname "$0")/.." || exit 1
D=$(xcode-select -p)/Library/Developer
F=$D/Frameworks
[ -d "$F/Testing.framework" ] || exec swift test "$@"
exec swift test -Xswiftc -F -Xswiftc "$F" -Xlinker -F -Xlinker "$F" -Xlinker -rpath -Xlinker "$F" -Xlinker -rpath -Xlinker "$D/usr/lib" \
  -Xswiftc -Xfrontend -Xswiftc -disable-cross-import-overlays "$@"
