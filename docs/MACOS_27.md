# macOS 27

Checked on 1 January 2027, before the owner's Mac was updated.

## Tried on a real macOS 27

Every pull request that touches the Mac app, and every version before it is published, runs [the same checks](../.github/workflows/check.yml) on GitHub's machines with macOS 26 and macOS 27. First run: [macOS 26.7.3 and 27.0.1, all passed](https://github.com/hello-mansoo/maccrew/actions/runs/53115689401).

| Tried | How | 27.0.1 |
|---|---|---|
| Tests, build, signature | `test.sh`, `build.sh` | passed |
| Menu bar icon: left click, second click, right click; hide it and bring it back; open the app again | Real mouse events (`MacCrew --try --mouse`) | passed |
| `pmset disablesleep` stays on and goes back by itself | The real loop as root, looked at after 1, 4, 15 and 70 seconds | passed |
| Keeping the screen on, reading the lid and login jobs, measuring, deleting | `MacCrew --check` | passed |
| Bank programs: off, still off when something loads them again, on for a minute, on for good | Two stand-ins with the real `launchctl`, one as root | passed |

## Not tried

- **Closing a real lid on macOS 27.** The machines above are virtual and have none. The setting holds; whether the Mac stays up with the lid down shows only on a real one. After the update: turn it on, close the lid for a minute while music plays.
- macOS 27.3. Its new Full Disk Access choices come after the version tested here.
- Programs of the banks themselves. Whether they run on macOS 27 is up to their makers.

## What changed in macOS 27, and what MacCrew does

| Change | MacCrew |
|---|---|
| A status item with a menu attached swallows the left click, and the item's own `target`/`action` no longer fire ([report](https://github.com/wailsapp/wails/issues/6147), [fix in another app](https://github.com/winebarrel/PagerCall/pull/133)) | Uses the button's `target`, `action` and `sendAction(on:)`. The menu is shown by hand on a right click. |
| Reading `TCC.db` no longer tells whether an app has Full Disk Access. Apple: there is no general way, [try the places you need](https://developer.apple.com/forums/thread/841091) | Tries three places that stay shut without the permission (`DiskAccess`). |
| `launchd` refuses a job file with the quarantine mark ([release notes](https://developer.apple.com/documentation/macos-release-notes/macos-27-release-notes)) | Login jobs with the mark are pointed out under **Programs** and in the check. |
| Data of other makers' apps is refused without a question ([tested here](https://blakecrosley.com/blog/macos-27-cross-team-container-access)) | Left out without Full Disk Access; counted as "not measured". |
| 27.3 asks differently about Full Disk Access; permissions already given stay ([Apple](https://developer.apple.com/news/?id=oqng0zjk)) | Nothing to do. |
| The menu bar shows when icons do not fit ([Apple](https://support.apple.com/en-us/148830)) | Opening the app always shows the window. |

`pmset disablesleep` is not documented by Apple. On 26.6.2 one person saw it [go back to 0 after two seconds](https://macky.dev/blog/pmset-disablesleep-explained). So MacCrew looks again after turning it on, sets it again up to 20 times if macOS undoes it, and says so plainly when it does not hold.

## After you update

Open MacCrew. It notices the new version and offers a check; **Settings and check › Check** does the same at any time. If `swift` is missing for the next build, run `xcode-select --install` again.
