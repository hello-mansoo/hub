# Permissions and safety

MacCrew and WinCrew can delete files, and MacCrew can be given Full Disk Access. This page says what keeps that safe, and where it ends. Both follow the same rules; where the systems differ, it says so.

## What they may read

| Layer | What it does |
|---|---|
| The system | They run as you. Everything of the system and of other accounts stays shut, and they never ask for an administrator to read. |
| A list: [`Privacy.swift`](../Sources/MacCrewCore/Privacy.swift), [`Privacy.cs`](../windows/Core/Privacy.cs) | Places they never enter, allowed or not: passwords and keys, mail, `.ssh` and more; on the Mac also Messages, Safari and cookies, contacts, calendars, health and the search index. They count as "not measured". |
| The code | Reads names, sizes and dates. No code opens a file it measures, and nothing about your computer is sent anywhere. The only network code is the one for [new versions](#new-versions). |

**Mac.** Without Full Disk Access, MacCrew leaves out the folders macOS would ask about one by one (Desktop, Documents, Downloads, other apps' data), so no questions pop up. Caches are still found.
**Windows** has no such permission: what you may read, every program you start may read. That is why the list and the code matter there.

## What they may delete

They delete as you and never ask for root or an administrator to do it. If you start WinCrew as administrator yourself, the same list decides: it refuses the Windows folder, Program Files and the files of other people all the same. Every path passes [`DeleteRules.swift`](../Sources/MacCrewCore/DeleteRules.swift) or [`DeleteRules.cs`](../windows/Core/DeleteRules.cs) twice: when the list is made, and again right before the delete.

- **For good:** only places on a list of things that are made again (caches, temporary files, `node_modules` of projects nobody touched for a month) and the Trash or Recycle Bin when you empty it. Ticked for you is only what is known by name. What you untick, and what you pin to keep, holds after the next look at the disk and after a restart. If the list changes while a question stands on the screen, the question closes: a yes counts only for what you were shown.
- **To the Trash or Recycle Bin only:** your own files in Desktop, Documents, Downloads, Movies or Videos, Music and Pictures; on the Mac also folders that finished work left behind. Nothing here is ticked for you. If the Recycle Bin is switched off, too small for a file or nearly full, the file stays where it is.
- **In OneDrive or iCloud Drive** a file you move to the bin leaves your other devices as well. OneDrive keeps it in its own recycle bin on the web, for 30 days with a personal account; that is also where files go that were only online.
- **Nothing else.** Another path is refused, even if a bug put it on the list.
- **Whole or not at all.** On Windows a folder in which a program or a library runs is left alone. A delete that a power cut interrupts is ended at the next start, by the same rules.

They also refuse

- a link, or a path that leads somewhere else through a link,
- a cache of an app that is open,
- Docker, when it works on another computer,
- a folder some program works in, or a project you came back to since the list was made,
- everything, when they cannot find out what is in use.

Each clean-up is written to `cleanup-log.jsonl` in `~/Library/Application Support/MacCrew` or `%LOCALAPPDATA%\WinCrew`.

## When they ask for more

The system shows the window; the apps never see a password.

| | Mac | Windows |
|---|---|---|
| Install | Nothing | Nothing: it goes into your own programs folder |
| Keep running with the lid closed | Your password. As root run `pmset -a disablesleep 1` and a small loop that sets it back | Nothing. What closing the lid does is a setting you may change yourself |
| Turn programs off or on | Your password, for `launchctl` with the known jobs and `kill` for programs in the known folders | *Do you want to allow…* only for services and for programs set up for everyone. WinCrew then starts once more as administrator, for this one order |

- **It always goes back.** The lid setting is put back when you turn it off, when the time is up, when the battery is low, and when the app is gone for any reason. On Windows also at the next sign-in after a power cut. What somebody else changed meanwhile stays as they left it.
- **The administrator part believes nothing it is told.** It looks up every name again and leaves alone what belongs to Windows or to your antivirus.
- **Only your programs and the ones of the system.** What somebody else who is signed in at the same time has open stays open.
- **Turning off deletes nothing.** On Windows it is the same switch Task Manager has; a service goes back to exactly what it was.

To read the exact scripts on the Mac: `MacCrew --lid-script /tmp/flag 1` and `MacCrew --bank-script off`.

## Keeping others from borrowing MacCrew's permission

- The Mac app is signed with the hardened runtime, so other programs cannot load code into it.
- Your own tools (the JSON files) are started apart from MacCrew and get only the permissions they were given themselves. `MacCrew --check` tries this.

## The downloads

- `WinCrew.exe` of a release is the file GitHub built and tried for that commit. `MacCrew.dmg` is built and signed on the owner's Mac, because its key must never leave it. The checksums of both are in the [release](https://github.com/hello-mansoo/maccrew/releases/latest).
- Neither is registered with Apple or Microsoft, which is why both systems ask once. An app you build yourself is not asked about.

### New versions

- Once an hour, and when you open the app after that hour, it reads one small file of this project on GitHub, `update.txt`, for the number of the newest version. GitHub sees what it sees of every visitor: your internet address, and on the Mac the version of the app. **Settings and check › Tell me about new versions** turns this off. Then the app uses the network only when you press a button for it.
- Nothing is fetched or replaced until you press **Update**.
- What was fetched must be signed like the one you have. On the Mac that is the signature of the app, the same one its permissions hang on. On Windows `update.txt` holds a signature of `WinCrew.exe`, and the key to check it is in the app ([`Updates.swift`](https://github.com/hello-mansoo/crewkit/blob/main/Sources/CrewKit/Updates.swift), [`Updates.cs`](../windows/Core/Updates.cs)). Both private keys are on the owner's Mac only, so somebody who got into the GitHub account could still not hand you another program this way. An older version under a newer name is refused too.

## When you report a problem

Nothing is sent by itself. **Report** opens a mail to contact@teddy-kim.com in your own mail app, and it goes out only when you press send. If no mail app opens, **Copy the text** puts the same text on the clipboard.

- In it: what went wrong, the version of the app and of the system, the kind of processor, memory and free space, and the last errors.
- Not in it: names of files, folders, disks and accounts, and on the Mac also mail addresses and anything that looks like a key. They are replaced by `…` before anything is written down ([`Problems.swift`](https://github.com/hello-mansoo/crewkit/blob/main/Sources/CrewKit/Problems.swift), [`Problems.cs`](../windows/Core/Problems.cs)).
- The errors are kept in `errors.log` beside `cleanup-log.jsonl`. Each of the two files holds the newest 200 lines and never grows beyond that.

## Where it ends

- The signing certificate is self-made and stays in `~/Library/Application Support/MacCrew/signing`, with its password beside it, readable only by you. A program that already runs as you could sign something as MacCrew with it. If you have an Apple Developer ID, build with `MACCREW_SIGN_IDENTITY="Developer ID Application: …"` instead.
- The last report (`report.json`) contains names of large files, in a folder only your account can read.
- WinCrew lies in a folder that you may write to, as every app without an administrator does. A program that already runs as you could put another file there before you allow *Do you want to allow…*.
- Turning a program off does not remove it. An updater of its own may start it again: *Tell me when one comes back* looks every ten minutes.
