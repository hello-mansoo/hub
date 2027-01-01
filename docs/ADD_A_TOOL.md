# Add your own tool

Any script or app gets a row with a switch through one JSON file. Nothing has to be built again. This page shows the Mac; [Windows](#on-windows) differs only in the paths.

Put the file into `~/Library/Application Support/MacCrew/tools` (**Programs › Open the tools folder**), then press **Refresh**.

```json
{
  "id": "photo-backup",
  "name": "Photo backup",
  "summary": "Copies new photos to the external disk",
  "icon": "externaldrive",
  "start": ["/bin/launchctl", "kickstart", "gui/501/com.example.photo-backup"],
  "stop": ["/bin/launchctl", "kill", "TERM", "gui/501/com.example.photo-backup"],
  "status": ["/usr/bin/pgrep", "-f", "photo-backup.sh"],
  "open": "https://example.com",
  "log": "~/Library/Logs/photo-backup.log"
}
```

| Field | |
|---|---|
| `id`, `name`, `summary` | Required. |
| `icon` | A name from Apple's free [SF Symbols](https://developer.apple.com/sf-symbols/) app. |
| `start`, `stop`, `status` | The program with its full path, then its arguments. All three or none. No shell reads them, so `~` works only at the beginning and `|` or `*` do not work: put those into a script. `status` ends with 0 while the tool is on. |
| `open` | A web page, a file or an app. Shows an **Open** button. |
| `log` | A file. Shows a **Log** button. |

- `start` must return within 15 seconds. Leave long work to launchd, as above, or end the script's last line with `&`.
- A tool does not get MacCrew's permissions. If it needs a protected folder, macOS asks for the tool itself.
- A tool should wait for events or run on a schedule. One that checks something every second costs battery all day.
- Jobs in `~/Library/LaunchAgents` appear under **Login jobs** without a JSON file.

## On Windows

The folder is `%LOCALAPPDATA%\WinCrew\tools` (**Programs › Open the tools folder**). Write `\\` for every `\`. `~\` and `%NAMES%` work at the beginning of a path. There is no `icon`.

```json
{
  "id": "photo-backup",
  "name": "Photo backup",
  "summary": "Copies new photos to the external disk",
  "start": ["%SystemRoot%\\System32\\schtasks.exe", "/run", "/tn", "Photo backup"],
  "stop": ["%SystemRoot%\\System32\\schtasks.exe", "/end", "/tn", "Photo backup"],
  "status": ["~\\scripts\\photo-backup-running.cmd"],
  "log": "~\\scripts\\photo-backup.log"
}
```

Uninstalling WinCrew leaves this folder alone unless it is empty. Your own tasks in Task Scheduler appear under **Scheduled jobs** without a JSON file.
