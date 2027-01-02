# For AI assistants (and people in a hurry)

Two native apps with the same features. **MacCrew**: a macOS menu bar app in Swift (SwiftPM, SwiftUI in an AppKit shell, no Xcode project). **WinCrew**: a Windows taskbar app in C# (.NET Framework 4.8, WPF built in code, one exe, nothing to install first), in `windows/`. New small utilities of the owner belong here, not in an app of their own: as a [JSON tool](docs/ADD_A_TOOL.md) when a script is enough, otherwise as a module in `Sources/MacCrewCore` with a page in `Sources/MacCrew`, and the same in `windows/Core` and `windows/App`.

What every Mac app of this family needs (new versions, installing, problem log, words, colours and building blocks) is not here but in the Swift package [crewkit](https://github.com/hello-mansoo/crewkit). A copy in `../crewkit` is used when there is one, otherwise the published version; `CREWKIT_PUBLISHED=1` always takes the published one, as `release.sh` does. When `../crewkit` has just come or gone, run `swift package purge-cache` once: Swift remembers what it saw. `Crew.app = Shared.crew` stays the first line of `main.swift`.

```bash
swift build && ./scripts/test.sh     # tests must pass before a commit
.build/debug/MacCrew --demo          # made-up data, deletes nothing
python3 scripts/shared.py --check    # the Mac and the Windows app agree
dotnet build windows/Tests/Tests.csproj -c Release  # compiles WinCrew and its tests, on a Mac too
./scripts/build.sh --install         # the real Mac app, in Applications
./scripts/pictures.sh                # after a screen changed: the README pictures
```

## When the Mac app changes, the Windows app follows

In the same commit, without being asked:

1. `python3 scripts/shared.py` after a change in `shared/`. Version, colours and caches are only written there.
2. `python3 scripts/shared.py --follow` carries changed sentences over to Windows.
3. Write the change of behaviour in the C# file that `shared/parity.json` names for the feature, and its test in `windows/Tests`. A new feature gets a line there.
4. A newer crewkit is a change of the Mac app too. Raise its version in `Package.swift`, read what changed there, and carry it over: `shared.py` does not see the sentences in crewkit.
5. Open a pull request. GitHub tries WinCrew on real Windows machines and keeps pictures of its screens for 7 days (`screens-windows-…`). Nobody here has a Windows PC, so look at them.

`[mac only]` or `[windows only]` in the commit message is for what the other system does not have, never for "later". Only the owner's account merges into `main`; then `./scripts/release.sh` on the owner's Mac has everything tried once more and publishes both, and installed apps offer the new version by themselves. Every release therefore needs a higher `version` in `shared/product.json`.

A pull request is only tried on the system whose files it changes, and a merge into `main` is not tried again. `scripts/sides.py` decides; a file it does not know is tried on both. Experiments on GitHub's machines are for what cannot be tried here: the owner's other projects wait for the same machines, and every red run is a mail.

## Rules that must hold

- **Deleting.** A new place to delete from goes into `CacheRules.swift` or `Catalog.swift` *and* must pass `DeleteRules.swift`. Never loosen `DeleteRules` to make something work. When in doubt whether something is in use, do not delete. `ticked: true` only for what is known by name; a guess stays unticked. An item of several things lists them in `pieces`, so that one can be left out.
- **After deleting** the whole disk is not measured again. `settle` takes what went out of the list and the parts; a new kind of action must be handled there too.
- **Reading.** Names, sizes, dates. Never open a file that is measured. Private places go into `Privacy.swift`.
- **Root.** Only through the password window (Windows: UAC), only for a fixed script or order, with nothing left behind. Everything a script takes from a file a user can write must be checked.
- **Battery.** Wait for events; no timers under ten minutes, no polling while nothing is on screen.
- **Nothing without an end.** A file of ours holds a number of lines, a list kept in memory has a limit, a loop that tries again counts. An error while drawing must not draw again for ever (`Brake`).
- **Windows.** Only what Windows 10 1903 has without a download. No package in `WinCrew.csproj`. Put back every setting that is changed, also after a crash.
- **macOS 27.** Status item clicks go through the button's own target and action, never an attached menu. Do not read `TCC.db`. See [docs/MACOS_27.md](docs/MACOS_27.md).
- **Updates.** `Updates` of crewkit and `Updates.cs` are the only network code. `Station` of crewkit, which talks to a server, is not for MacCrew: `traits: []` in `Package.swift` leaves it out. Never use a download whose signature was not checked. The keys in `~/Library/Application Support/MacCrew/signing` are never replaced: installed apps accept nothing signed with another one.
- **Words.** Every visible sentence in Korean and English: `t("…", "…")` or `Words("…", "…")`. Plain and short.
- **Look.** Colours and sizes only from crewkit's `UI`. `shared/theme.json` has the same colours for Windows, and a test compares them. Blue means "you can act here" or "you are here".
- **No personal data** in code, tests, pictures or documents.

`MacCrew --cost` and `WinCrew --cost` do everything the app does thousands of times and fail when something is slow or piles up. Something new that runs, draws or writes gets a line there. They open and close windows for four minutes: for GitHub's machines only.

`try-banks.sh`, `try-download.sh`, `try-update.sh` and `try-install.ps1` in `scripts` change the machine they run on and are for GitHub's machines only. `MacCrew --try --mouse` moves the real mouse; on a Mac in use leave `--mouse` out.
