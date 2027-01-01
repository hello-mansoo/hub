# Permissions and safety

Hub can delete files, and it can be given Full Disk Access. This page says what keeps that safe, and where it ends.

## What Hub may read

| Layer | What it does |
|---|---|
| macOS | Keeps everything of the system (root) and of other accounts shut. Hub never asks for an administrator to read. |
| [`Privacy.swift`](../Sources/HubCore/Privacy.swift) | Places Hub never enters, with the permission or without: passwords and keys, Messages, Mail, Safari and cookies, contacts, calendars, health, the search index, `.ssh` and a few more. They count as "not measured". |
| The code | Reads names, sizes and dates. No code in it opens a file it measures, and nothing is sent anywhere: Hub has no network code. |

Without Full Disk Access, Hub leaves out the folders macOS would ask about one by one (Desktop, Documents, Downloads, other apps' data), so no questions pop up. Caches are still found.

## What Hub may delete

Hub deletes as you, never as root. Every path passes [`DeleteRules.swift`](../Sources/HubCore/DeleteRules.swift) twice: when the list is made, and again right before the delete.

- **For good:** only places on a list of things that are made again (caches, `node_modules` of projects nobody touched for a month) and the Trash when you empty it.
- **To the Trash only:** your own files in Desktop, Documents, Downloads, Movies, Music and Pictures, and folders that finished work left behind. Never a part of a photo library or an app. Nothing here is ticked for you.
- **Nothing else.** Another path is refused, even if a bug put it on the list.

It also refuses

- a link, or a path that leads somewhere else through a link,
- anything that belongs to another account,
- a cache of an app that is open,
- a folder some program works in, or a project you came back to since the list was made,
- everything, when it cannot find out what is in use.

Each clean-up is written to `~/Library/Application Support/Hub/cleanup-log.jsonl`.

## When it asks for your password

macOS shows the window; Hub never sees the password. Two things need it:

| What | What runs as root |
|---|---|
| Keep running with the lid closed | `pmset -a disablesleep 1`, and a small loop that sets it back when you turn it off, the time is up, the battery is low or Hub is gone |
| Turn bank programs off or on | `launchctl` for the known jobs, and `kill` for programs in the known folders |

Nothing is installed for this and no rule is left behind. To read the exact scripts: `Hub --lid-script /tmp/flag 1` and `Hub --bank-script off`.

## Keeping others from borrowing Hub's permission

- The app is signed with the hardened runtime, so other programs cannot load code into it.
- Your own tools (the JSON files) are started apart from Hub and get only the permissions they were given themselves. `Hub --check` tries this.

## Where it ends

- The signing certificate is self-made and stays in `~/Library/Application Support/Hub/signing`, with its password beside it, readable only by you. A program that already runs as you could sign something as Hub with it. If you have an Apple Developer ID, build with `HUB_SIGN_IDENTITY="Developer ID Application: …"` instead.
- The last report (`report.json`) contains names of large files, in a folder only your account can read.
- Turning bank programs off does not remove them. An updater of theirs may start them again: *Tell me when one comes back* looks every ten minutes.
