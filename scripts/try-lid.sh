#!/bin/bash
# Runs the loop MacCrew starts as root, with the real pmset, and watches the system setting. For a machine where sudo asks
# nothing (GitHub's): MacCrew itself asks for the password in a window. It cannot close a lid.
set -uo pipefail
cd "$(dirname "$0")/.."
CREW=dist/MacCrew.app/Contents/MacOS/MacCrew; P=; T=$(mktemp -d)
state() { ioreg -r -d1 -k SleepDisabled | sed -n 's/.*"SleepDisabled" = \(.*\)/\1/p' | head -1; }
trap 'sudo pmset -a disablesleep 0; [ -z "$P" ] || kill "$P" 2>/dev/null; rm -rf "$T"' EXIT
# Stands in for MacCrew: the loop stops when a program of this name is gone
printf '#include <unistd.h>\nint main(void) { sleep(600); return 0; }\n' | cc -x c -o "$T/MacCrew" -
"$T/MacCrew" & P=$!
echo "0 5" > "$T/flag"
echo "before: $(state)"
"$CREW" --lid-script "$T/flag" "$P" > "$T/loop.sh"
sudo /bin/sh "$T/loop.sh" || { echo "pmset refused"; exit 1; }
last=0
for s in 1 4 15 70; do
  sleep $((s - last)); last=$s; echo "after $s s: $(state)"
  [ "$(state)" = Yes ] || { echo "macOS put the setting back"; exit 1; }
done
pmset -g | grep -i sleepdisabled
rm "$T/flag"; sleep 8
echo "flag taken away: $(state)"
[ "$(state)" = No ]
