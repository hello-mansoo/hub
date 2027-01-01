<h1 align="center">MacCrew</h1>

<p align="center">
  <b>You do the work. The crew keeps your Mac ready.</b><br>
  One small app that frees up the disk, shows what drains the battery, keeps the Mac running<br>
  with the lid closed, and switches your own little programs on and off.
</p>

<p align="center">
  <img src="docs/images/maccrew.gif" alt="MacCrew in use: choosing caches to delete, finding what drains the battery, turning bank security programs off, keeping the Mac awake" width="760">
</p>

<p align="center"><sub>Every name and number in these pictures is made up. They are taken from the real screens with <code>MacCrew --demo</code> data.</sub></p>

<p align="center">
  <a href="#install-it-from-zero">Install</a> ·
  <a href="#what-it-does">What it does</a> ·
  <a href="#how-a-mac-app-is-put-together">How a Mac app works</a> ·
  <a href="docs/PERMISSIONS.md">Permissions and safety</a> ·
  <a href="docs/ADD_A_TOOL.md">Add your own tool</a> ·
  <a href="docs/MACOS_27.md">macOS 27</a>
</p>

---

## What it does

| | |
|---|---|
| **Clean up** | Lists what takes the space. Caches and leftovers that are made again come first, largest at the top. What MacCrew knows for certain is ticked; the rest is for you to decide. Open a row to see which projects or folders it means, and untick the ones to keep. Large files and folders of your own are a separate list and only ever go to the Trash. |
| **Battery** | Ranks programs by what they use now and by their daily average. Korean bank security programs, which start by themselves and never stop, can be turned off for good, or on for one hour when a bank asks for them. |
| **Stay awake** | Keeps the Mac running with the lid closed, until a time or a battery level you choose. Keeps the screen on, like Caffeine. |
| **Programs** | Menu bar apps, login jobs and your own scripts, each with a switch. Works even when an icon has vanished from the menu bar. |

It lives in the menu bar. Opening the app shows the same things in a window, so nothing is lost when the icon is hidden. Korean and English, light and dark.

<p align="center">
  <img src="docs/images/clean-up.png" alt="The clean up page" width="49%">
  <img src="docs/images/battery.png" alt="The battery page" width="49%">
</p>

## Install it, from zero

You do not need to know Swift, and you need no Apple developer account and no Xcode. About ten minutes, most of it waiting for a download.

**You need** a Mac with macOS 15 or newer and about 3 GB of free space for Apple's tools.

### 1. Open Terminal

Press <kbd>⌘ Space</kbd>, type `Terminal`, press <kbd>Return</kbd>. The commands below go there, one at a time.

### 2. Get Apple's command line tools

They contain `git` (downloads the code) and `swift` (turns the code into an app).

```bash
xcode-select --install
```

A window opens: press **Install** and wait. If it says the tools are already installed, go on. Then check:

```bash
swift --version     # must say 6.0 or higher
```

If the number is lower, update the tools in **System Settings › General › Software Update**.

### 3. Download the code

```bash
git clone https://github.com/hello-mansoo/maccrew.git ~/maccrew
cd ~/maccrew
```

### 4. Build and install

```bash
./scripts/build.sh --install
```

The first time takes a minute or two. The script

1. compiles the code,
2. puts the result into `dist/MacCrew.app`,
3. makes a signing certificate that exists only on your Mac, and signs the app with it,
4. copies it to the `Applications` folder in your home folder and opens it.

You now see an alpaca in the menu bar at the top right, and the window.

### 5. Give it the one permission it uses

MacCrew finds caches without any permission. To see large files on the Desktop, in Downloads and in the Trash too:

**System Settings › Privacy & Security › Full Disk Access** → turn on **MacCrew**. If it is not in the list, press **+** and choose `Applications/MacCrew.app` in your home folder. macOS then offers to reopen MacCrew.

[What MacCrew can and cannot do with it](docs/PERMISSIONS.md)

### 6. Optional: start at login

In MacCrew: **Settings and check › Open at login**.

### Later

| To | Do |
|---|---|
| Update | `cd ~/maccrew && git pull && ./scripts/build.sh --install`. The permission stays, because the signature stays the same. |
| Check that everything works, for example after a macOS update | **Settings and check › Check** |
| Uninstall | Turn off *Open at login* and *Stay awake*, quit MacCrew (right click on the icon), then delete `~/Applications/MacCrew.app`, `~/Library/Application Support/MacCrew` and `~/maccrew`. Bank programs you turned off stay off: turn them on first if you want them back. |

### When something goes wrong

| You see | It means |
|---|---|
| `xcrun: error: invalid active developer path` | The tools from step 2 are missing, often after a macOS update. Run step 2 again. |
| `permission denied: ./scripts/build.sh` | Run `chmod +x scripts/*.sh` once. |
| The icon is not in the menu bar | The bar may be full, or the notch covers it. Open MacCrew from `~/Applications`: the window does everything the icon does. |
| *Close the app first* next to a cache | That app is running and uses its cache. Press *Close it*, or leave it. |
| The permission is on, but MacCrew says it is off | Quit MacCrew and open it again. If that is not enough, remove MacCrew from the list with **−** and add it again. |

## How a Mac app is put together

For people who know the web or nothing at all. MacCrew is a **native** app: written in Swift, with Apple's own SwiftUI for the screens. It is not an Electron app.

| | Electron app | Native app, like this one |
|---|---|---|
| Made with | HTML, CSS, JavaScript | Swift |
| Brings along | A whole Chromium browser and Node.js | Nothing; macOS has all it needs |
| Size on disk | Usually 200 MB or more | 3 MB |
| Runs on | macOS, Windows, Linux | macOS |

An app that cleans the disk and watches the battery should not cost much of either, so native won.

A few words you will meet:

- **`MacCrew.app` is a folder.** Finder shows it as one thing. Right click › *Show Package Contents* and you see the program (`Contents/MacOS/MacCrew`), its pictures (`Contents/Resources`) and a note about it (`Contents/Info.plist`: name, version, identifier).
- **Identifier.** `com.mansoo.hub` is the name macOS uses for the app inside, like a domain name. MacCrew was called Hub for its first day. The identifier stayed, because permissions hang on it.
- **Signature.** A seal over the app. macOS ties permissions to it, so that a changed or swapped app does not inherit them. That is why the build makes one certificate and keeps using it.
- **Permission (TCC).** macOS keeps some folders shut, even to your own programs, until you allow an app in System Settings.
- **launchd.** The part of macOS that starts programs at login or at a set time. Each job is a small `.plist` file in a `LaunchAgents` folder. Bank programs use it to come back after every restart.

## Change it

```bash
swift build                                   # compile while you work, a few seconds
./scripts/test.sh                             # all tests, a few seconds once it is compiled
.build/debug/MacCrew --demo                       # open it with made-up data; deletes nothing
./scripts/build.sh --install                  # the real app
```

```mermaid
flowchart LR
  subgraph MacCrew["Sources/MacCrew: what you see"]
    App["App.swift<br/>icon, panel, window"] --> Model["Model.swift<br/>state of the screens"]
    Pages["Pages, DiskViews, BatteryViews"] --> Model
  end
  subgraph Core["Sources/MacCrewCore: what it does, with tests"]
    Walker["TreeWalker<br/>measures folders"] --> Catalog["Catalog + CacheRules<br/>may go, look first, keep"]
    Catalog --> Cleaner["Cleaner + DeleteRules<br/>checks again, deletes"]
    Awake["KeepAwake<br/>lid and screen"]
    Battery["Battery<br/>programs, bank programs"]
    Jobs["Jobs, Tools<br/>switches"]
  end
  Model --> Walker & Cleaner & Awake & Battery & Jobs
```

| To | Change |
|---|---|
| Teach it a new cache | One entry in `Sources/MacCrewCore/CacheRules.swift` |
| Shut one more private folder | One line in `Sources/MacCrewCore/Privacy.swift` |
| Add a bank program | One entry in `BankProgram.all` in `Sources/MacCrewCore/Battery.swift` |
| Put your own script into MacCrew | [One JSON file, no build](docs/ADD_A_TOOL.md) |
| Change a colour or a size | `Sources/MacCrew/Theme.swift` |
| Take the pictures on this page again | `./scripts/pictures.sh` |

Useful from a terminal, all read-only: `MacCrew --scan`, `MacCrew --battery`, `MacCrew --check`. The program is `~/Applications/MacCrew.app/Contents/MacOS/MacCrew`.

## It should not drain the battery either

MacCrew does not poll. macOS tells it when the lid or the power source changes. One timer runs every ten minutes, and macOS may shift it to run together with others. Measured on an M1 MacBook Air with the window open: 0.03 seconds of CPU in 45 seconds, 17 MB of memory. Reading the whole disk is the one heavy thing (about 75 seconds of CPU for 440 GB). It happens once a day at most by itself, only while plugged in, except for the very first time.

## Contributing

Issues and pull requests are welcome. Each one is built and tested on macOS 26 and 27. Only the owner can merge or push to `main`.

Code is under the [MIT License](LICENSE).
