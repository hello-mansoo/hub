<h1 align="center">MacCrew · WinCrew</h1>

<p align="center">
  <b>You do the work. The crew keeps your computer ready.</b><br>
  One small app that frees up the disk, shows what drains the battery, keeps the computer running<br>
  with the lid closed, and switches little programs on and off. <b>MacCrew</b> for the Mac, <b>WinCrew</b> for Windows.
</p>

<p align="center">
  <a href="https://github.com/hello-mansoo/maccrew/releases/latest/download/MacCrew.dmg"><b>⬇ Download for Mac</b></a> &nbsp;·&nbsp;
  <a href="https://github.com/hello-mansoo/maccrew/releases/latest/download/WinCrew.exe"><b>⬇ Download for Windows</b></a> &nbsp;·&nbsp;
  <a href="docs/INSTALL_KO.md">한국어 설치 안내</a>
</p>

## Install

### Mac

macOS 15 or newer, Apple silicon or Intel.

<img src="docs/images/install-mac.svg" alt="1 Drag MacCrew into Applications. 2 Open it and press Done. 3 In System Settings, Privacy & Security, press Open Anyway once. 4 The alpaca is in the menu bar." width="100%">

1. **[Download MacCrew.dmg](https://github.com/hello-mansoo/maccrew/releases/latest/download/MacCrew.dmg)**, open it, and drag the alpaca onto the **Applications** folder.
2. Open **MacCrew** in Applications. The first time, macOS says *“MacCrew” Not Opened*. Press **Done** (not *Move to Trash*).
3. Open **System Settings › Privacy & Security**, scroll down to *Security*, press **Open Anyway** and enter the password of your Mac. The button stays there for about an hour after step 2.
4. The alpaca now sits in the menu bar at the top right. macOS does not ask again.

<details><summary>Rather one line in Terminal, without the question of step 2?</summary>

```bash
curl -fsSL https://raw.githubusercontent.com/hello-mansoo/maccrew/main/scripts/get.sh | sh
```

[What it does](scripts/get.sh): downloads the same file, puts MacCrew into Applications and opens it. </details>

### Windows

Windows 10 (version 1903 or newer) or Windows 11. No administrator, nothing else to install.

<img src="docs/images/install-windows.svg" alt="1 Open WinCrew.exe. 2 Press More info, then Run anyway. 3 Press Install. 4 The alpaca is in the taskbar, perhaps behind the small arrow." width="100%">

1. **[Download WinCrew.exe](https://github.com/hello-mansoo/maccrew/releases/latest/download/WinCrew.exe)** and open it. If the browser hesitates, choose **Keep**.
2. The first time, Windows says *Windows protected your PC*. Press **More info**, then **Run anyway**.
3. Press **Install**.
4. The alpaca now sits beside the clock. Windows hides new icons behind the **^**: drag it out, or turn it on in *Settings › Personalization › Taskbar › Other system tray icons*.

### Why do both ask once?

Because the app carries no signature yet that says who made it. Apple asks for a yearly fee for one; on Windows you apply for one or buy a certificate. It says nothing about what is in the app: the [code is here](.), and the Windows file is built and tried by GitHub, not on somebody's own PC. If *Smart App Control* is on in Windows 11, it blocks every app like this one and offers no way around it; WinCrew cannot run there.

### Later

| To | Mac | Windows |
|---|---|---|
| Update | Press **Update** when MacCrew says that a new version is out. It fetches it, replaces itself and opens again. No warning, no password | The same button in WinCrew |
| Say that something is wrong | Press **Report** beside the message, or **Settings and check › Report a problem**. Your mail app opens with everything filled in ([what is in it](docs/PERMISSIONS.md#when-you-report-a-problem)); you read it and press send | The same button in WinCrew |
| Open at login | **Settings and check › Open at login** | Ticked when you install; the same switch in **Settings and check** |
| See large files everywhere | **System Settings › Privacy & Security › Full Disk Access** → turn on **MacCrew** ([what it may do with it](docs/PERMISSIONS.md)) | Nothing to do |
| Remove | Turn off *Open at login* and *Stay awake*, quit it (right click on the icon), then move it from Applications to the Trash | **Settings › Apps › WinCrew › Uninstall** |

Programs you turned off stay off after you remove it. Turn them on first if you want them back.

---

<p align="center">
  <img src="docs/images/maccrew.gif" alt="MacCrew in use: choosing caches to delete, finding what drains the battery, turning bank security programs off, keeping the Mac awake" width="760">
</p>

<p align="center"><sub>MacCrew. Every name and number here is made up; the screens are the real ones with <code>--demo</code> data.</sub></p>

<p align="center">
  <img src="docs/images/wincrew.gif" alt="WinCrew on a real Windows 11 desktop: installing it, opening the list of idle projects, deleting caches, the battery page, staying awake and the panel beside the clock" width="760">
</p>

<p align="center"><sub>WinCrew, filmed on Windows 11 in a virtual machine while a script moved the mouse. It really installs and really deletes; the projects and caches were made for the film.</sub></p>

<p align="center">
  <a href="#what-it-does">What it does</a> ·
  <a href="#it-should-not-drain-the-battery-either">What it costs</a> ·
  <a href="docs/PERMISSIONS.md">Permissions and safety</a> ·
  <a href="docs/ADD_A_TOOL.md">Add your own tool</a> ·
  <a href="#build-it-yourself-from-zero">Build it yourself</a> ·
  <a href="docs/MACOS_27.md">macOS 27</a>
</p>

## What it does

| | |
|---|---|
| **Clean up** | Lists what takes the space. Caches and leftovers that are made again come first, largest at the top. What the app knows for certain is ticked; the rest is for you to decide. Open a row to see which projects or folders it means, and untick the ones to keep. Large files and folders of your own are a separate list and only ever go to the Trash or the Recycle Bin. |
| **Battery** | Ranks programs by what they use now and by their daily average. Programs that start by themselves and never stop can be turned off for good, or on for one hour when you need them. On the Mac these are the Korean bank security programs; on Windows any program or service that is not part of Windows or your antivirus. |
| **Stay awake** | Keeps the computer running with the lid closed, until a time or a battery level you choose. Keeps the screen on, like Caffeine. While one of them is on, a small blue mark beside the alpaca says so. |
| **Programs** | Apps that open at login, scheduled jobs and your own scripts, each with a switch. Works even when an icon has vanished from the menu bar or the taskbar. |

It lives in the menu bar, or beside the clock on Windows. Opening the app shows the same things in a window, so nothing is lost when the icon is hidden. Korean and English, light and dark.

<p align="center">
  <img src="docs/images/clean-up.png" alt="The clean up page on the Mac" width="49%">
  <img src="docs/images/windows-battery.png" alt="The battery page on Windows" width="49%">
</p>

## Build it yourself, from zero

Only if you want to change something, or would rather run what you compiled yourself. You do not need to know Swift, and you need no Apple developer account and no Xcode. An app you build on your own Mac opens without any question.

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
swift --version     # must say 6.1 or higher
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

To update it: `cd ~/maccrew && git pull && ./scripts/build.sh --install`. The permission stays, because the signature stays the same. To remove it, also delete `~/Library/Application Support/MacCrew` and `~/maccrew`.

### For Windows

On a Windows PC with the [.NET SDK](https://dotnet.microsoft.com/download) 9 or newer: `dotnet build windows/WinCrew.csproj -c Release`. The result is one file, `windows/bin/Release/net48/WinCrew.exe`. The same command compiles it on a Mac, which is enough to find mistakes; trying it is what the [checks on GitHub](.github/workflows/check.yml) are for, on real Windows machines. Nobody needs to own a Windows PC to change WinCrew.

### When something goes wrong on the Mac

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
.build/debug/MacCrew --demo                   # open it with made-up data; deletes nothing
python3 scripts/shared.py --check             # do the Mac and the Windows app still agree?
./scripts/build.sh --install                  # the real app
```

```mermaid
flowchart LR
  Shared["shared/*.json<br/>version, colours, caches, words"]
  subgraph Mac["MacCrew, in Swift"]
    MacUI["Sources/MacCrew<br/>icon, panel, pages"] --> MacCore["Sources/MacCrewCore<br/>disk, battery, awake, jobs"]
    MacUI & MacCore --> Kit["crewkit, a package<br/>new versions, installing, problem log, look"]
  end
  subgraph Win["WinCrew, in C#"]
    WinUI["windows/App<br/>icon, panel, pages"] --> WinCore["windows/Core<br/>disk, battery, awake, startup"]
  end
  Shared -- scripts/shared.py --> MacCore & WinCore
  MacUI -. same sentences, checked .- WinUI
  MacCore -. same features, checked .- WinCore
```

| To | Change |
|---|---|
| Teach both a new cache | One entry in `shared/caches.json`, then `python3 scripts/shared.py` |
| Change the version | `shared/product.json`, then the same command |
| Change a colour | `shared/theme.json` for Windows, then the same command, and `Colours.swift` in [crewkit](https://github.com/hello-mansoo/crewkit) for the Mac. A test fails until the two are the same |
| Change how the Mac app updates, installs itself or writes down problems | crewkit, which other apps use too. Put a copy beside this folder to try a change |
| Change a sentence | The Mac app, then `python3 scripts/shared.py --follow` |
| Shut one more private folder | One line in `Privacy.swift` or `Privacy.cs` |
| Add a bank program (Mac) | One entry in `BankProgram.all` in `Sources/MacCrewCore/Battery.swift` |
| Put your own script into it | [One JSON file, no build](docs/ADD_A_TOOL.md) |
| Take the pictures on this page again | `./scripts/pictures.sh`, `python3 scripts/install-pictures.py` |
| Publish a version | `./scripts/release.sh`. It has everything tried once more on GitHub first |

### How the two stay the same

They are two programs, because a small native one costs the least battery on each system. What can be shared is shared, and the rest is watched:

1. **Written once.** The version, the colours and the list of caches are in `shared/`. Both apps get them as code; for the colours of the Mac app, which come with crewkit, it is a test.
2. **Carried over.** `scripts/shared.py --follow` takes sentences that changed in the Mac app to Windows, with *Finder* turned into *File Explorer* and so on.
3. **Checked.** GitHub refuses a change when a sentence is missing on Windows, or when a feature was changed on one side only. `[mac only]` or `[windows only]` in the commit message says that it was meant. The apps are then built and tried on the systems that the change touches.

New code for a feature still has to be written for each side. The check makes sure that nobody forgets.

Useful from a terminal, all read-only: `--scan`, `--battery`, `--check`. The program is `/Applications/MacCrew.app/Contents/MacOS/MacCrew` (or the same below `~/Applications`) and `%LOCALAPPDATA%\Programs\WinCrew\WinCrew.exe`.

## It should not drain the battery either

Neither app polls. The system tells them when the lid or the power source changes. One timer runs every ten minutes, and the system may shift it to run together with others. Every sixth time it also reads the number of the newest version from GitHub: about 0.05 s of CPU. A computer that sleeps is not woken for it.

What everything costs is tried with every change, on GitHub's machines (`--cost`: each thing many times over, then a look at what has piled up):

| | WinCrew: Windows 10, 11, 11 on ARM, Server 2022 and 2025 | MacCrew: macOS 26 and 27 |
|---|---|---|
| Left alone | 0 to 16 ms of CPU in 15 s, nothing read or written | 32 to 39 ms of CPU in 15 s, nothing read or written |
| The ten-minute clock, a month of it (4,320 times) | 1 to 2 ms of CPU each | 3 ms of CPU each |
| Panel opened and closed 50 times, window 30 times, 300 changes of page | the screen never stood still for more than 0.26 s | never for more than 0.15 s |
| Afterwards | memory +4 to +6 MB, no more open handles than before | +3 MB at most, as many open files as before |
| Its own files | settings, the last result, two lists of at most 200 lines | the same |
| Download | 0.6 MB | 2 MB |

The first opening after a start takes longer, one to two seconds on those machines and up to four in a virtual one, because the system loads what draws the window.

Reading the whole disk is the one heavy thing (about 75 seconds of CPU for 440 GB on the Mac). It runs at low priority, once a day at most by itself, and only while plugged in, except for the very first time. After a delete only what was deleted is looked at again. On a slow disk WinCrew also takes short rests, so that other programs do not wait for it; it needs longer then. What was not tried: an old hard disk with moving parts.

## Contributing

Issues and pull requests are welcome. Each one is built and tried on macOS 26 and 27, Windows 11, and Windows Server 2022 and 2025. Only the owner can merge or push to `main`.

Code is under the [MIT License](LICENSE).
