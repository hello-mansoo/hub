#!/bin/bash
# Puts two stand-ins where bank security programs live, one started as root and one as the user, and turns them off and on
# with MacCrew's own scripts. It writes into /Applications and /Library, so it runs on GitHub's machines only.
set -uo pipefail
cd "$(dirname "$0")/.."
[ "${GITHUB_ACTIONS:-}" = true ] || { echo "Only on GitHub's machines: it writes into /Applications and /Library"; exit 1; }
CREW=dist/MacCrew.app/Contents/MacOS/MacCrew; ME=gui/$(id -u); bad=0
A=/Applications/Delfino/delfino.app/Contents/MacOS/delfino; AP=/Library/LaunchAgents/com.wizvera.delfino.plist
D=/Applications/SoftForum/AnySign4PC.app/Contents/MacOS/AnySign.ex; DP=/Library/LaunchDaemons/com.softforum.anysign.plist
for pair in "$A|$AP|com.wizvera.delfino" "$D|$DP|com.softforum.anysign"; do
  IFS='|' read -r bin plist label <<< "$pair"
  sudo mkdir -p "$(dirname "$bin")"
  printf '#include <unistd.h>\nint main(void) { for (;;) sleep(60); }\n' | cc -x c -o /tmp/stand-in - && sudo cp /tmp/stand-in "$bin"
  sudo tee "$plist" >/dev/null <<X
<?xml version="1.0" encoding="UTF-8"?><plist version="1.0"><dict><key>Label</key><string>$label</string>
<key>ProgramArguments</key><array><string>$bin</string></array><key>RunAtLoad</key><true/><key>KeepAlive</key><true/></dict></plist>
X
done
sudo launchctl bootstrap system "$DP"; launchctl bootstrap "$ME" "$AP"; sleep 2
up() { pgrep -u "0,$(id -u)" -qf "^$1"; }
want() { # text, expected, program
  local now=off; up "$3" && now=on
  if [ "$now" = "$2" ]; then echo "✔ $1: $now"; else echo "✘ $1: $now, expected $2"; bad=1; fi
}
both() { want "$1, as the user" "$2" "$A"; want "$1, as root" "$2" "$D"; }
go() { "$CREW" --bank-script "$@" > /tmp/bank.sh && sudo /bin/sh /tmp/bank.sh; sleep 3; }
both "started by launchd" on
go off; both "turned off" off
# What an updater does to start its program again
sudo launchctl load "$DP" 2>&1 | head -2; launchctl load "$AP" 2>&1 | head -2; sleep 2
both "after launchctl load" off
go visit 1; both "on for a minute" on
sleep 65; both "the minute is over" off
go on; both "on for good" on
# The same program of somebody else who is signed in at the same time
sudo perl -MPOSIX -e 'setuid(777); exec @ARGV' "$A" & sleep 1
go off; both "turned off while somebody else has it open" off
if pgrep -u 777 -qf "^$A"; then echo "✔ and theirs: on"; else echo "✘ and theirs: off, expected on"; bad=1; fi
sudo pkill -u 777; go on
"$CREW" --battery | grep -E "Delfino|AnySign"
exit $bad
