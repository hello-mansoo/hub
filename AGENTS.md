# For AI assistants (and people in a hurry)

MacCrew is a native macOS menu bar app in Swift (SwiftPM, SwiftUI in an AppKit shell, no Xcode project). New small Mac utilities of the owner belong here, not in an app of their own: as a [JSON tool](docs/ADD_A_TOOL.md) when a script is enough, otherwise as a module in `Sources/MacCrewCore` with a page in `Sources/MacCrew`.

```bash
swift build && ./scripts/test.sh     # tests must pass before a commit
.build/debug/MacCrew --demo          # made-up data, deletes nothing
./scripts/build.sh --install         # the real app, in ~/Applications
./scripts/pictures.sh                # after a screen changed: the README pictures
```

## Rules that must hold

- **Deleting.** A new place to delete from goes into `CacheRules.swift` or `Catalog.swift` *and* must pass `DeleteRules.swift`. Never loosen `DeleteRules` to make something work. When in doubt whether something is in use, do not delete. `ticked: true` only for what is known by name; a guess stays unticked. An item of several things lists them in `pieces`, so that one can be left out.
- **Reading.** Names, sizes, dates. Never open a file that is measured. Private places go into `Privacy.swift`.
- **Root.** Only through the password window, only for a fixed script, with nothing left behind. Everything a script takes from a file a user can write must be checked.
- **Battery.** Wait for events; no timers under ten minutes, no polling while nothing is on screen.
- **macOS 27.** Status item clicks go through the button's own target and action, never an attached menu. Do not read `TCC.db`. See [docs/MACOS_27.md](docs/MACOS_27.md).
- **Words.** Every visible sentence in Korean and English: `t("…", "…")` or `Words("…", "…")`. Plain and short.
- **Look.** Colours and sizes only from `Theme.swift`. Blue means "you can act here" or "you are here".
- **No personal data** in code, tests, pictures or documents.

`./scripts/try-banks.sh` writes into `/Applications` and runs on GitHub's machines only. `MacCrew --try --mouse` moves the real mouse; on a Mac in use leave `--mouse` out.
