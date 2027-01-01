# Installs WinCrew for the person who runs this, looks at what it costs while nobody uses it, and removes it again.
# Runs on GitHub's machines. On your own PC it would also remove a WinCrew that is installed there.
param([string]$Exe = "windows/bin/Release/net48/WinCrew.exe", [int]$Seconds = 60)
$ErrorActionPreference = "Stop"; $bad = 0; [Console]::OutputEncoding = [Text.Encoding]::UTF8
function Say($name, $ok) { if ($ok) { "✔ $name" } else { "✘ $name"; $script:bad++ } }
function Go([string]$file, [string[]]$with) { $p = Start-Process $file $with -PassThru -Wait; $p.ExitCode }
$home2 = "$env:LOCALAPPDATA\Programs\WinCrew\WinCrew.exe"; $data = "$env:LOCALAPPDATA\WinCrew"
$run = "HKCU:\Software\Microsoft\Windows\CurrentVersion\Run"; $apps = "HKCU:\Software\Microsoft\Windows\CurrentVersion\Uninstall\WinCrew"; $link = "$env:APPDATA\Microsoft\Windows\Start Menu\Programs\WinCrew.lnk"

Say "the installer ends well" ((Go (Resolve-Path $Exe) "--install", "--quiet") -eq 0)
Say "the program is in its place ($([math]::Round((Get-Item $home2).Length / 1KB)) KB)" (Test-Path $home2)
Say "it is in the Start menu" (Test-Path $link)
Say "it is in the list of apps, version $((Get-ItemProperty $apps).DisplayVersion)" ((Get-ItemProperty $apps).UninstallString -like "*--uninstall*")
Say "it opens at login, without a window" ((Get-ItemProperty $run).WinCrew -like "*--quiet*")

$p = Start-Process $home2 "--quiet" -PassThru
Start-Sleep 12; $p.Refresh(); $cpu = $p.TotalProcessorTime.TotalMilliseconds
Start-Sleep $Seconds; $p.Refresh(); $used = $p.TotalProcessorTime.TotalMilliseconds - $cpu
Say "left alone for $Seconds s it uses $([math]::Round($used)) ms of processor (starting took $([math]::Round($cpu)) ms)" ($used -lt 100)
Say "and $([math]::Round($p.WorkingSet64 / 1MB)) MB of memory, $([math]::Round($p.PrivateMemorySize64 / 1MB)) MB its own, $($p.Threads.Count) threads" ($p.WorkingSet64 -lt 120MB)
$q = Start-Process $home2 "--quiet" -PassThru; Say "a second one does not stay" ($q.WaitForExit(10000)); Say "the first one goes on" (-not $p.HasExited)

Say "installing over a running one ends well" ((Go (Resolve-Path $Exe) "--install", "--quiet") -eq 0)
Say "the running one has ended" ($p.WaitForExit(5000))
$p = Start-Process $home2 "--quiet" -PassThru; Start-Sleep 5
Say "removing ends well" ((Go $home2 "--uninstall", "--quiet") -eq 0)
Start-Sleep 6
Say "it has ended" $p.HasExited
foreach ($x in $home2, (Split-Path $home2), $data, $link, $apps) { Say "gone: $x" (-not (Test-Path $x)) }
Say "it no longer opens at login" ($null -eq (Get-ItemProperty $run -ErrorAction SilentlyContinue).WinCrew)
exit $bad
