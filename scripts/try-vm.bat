@echo off
rem Runs inside the virtual machine of real-windows.yml when Windows has been set up. Everything it says goes to the shared folder.
rem The first sign-in only restarts: until it is over, Windows takes no icon beside the clock from any program.
if "%1"=="again" goto again
reg add "HKCU\Software\Microsoft\Windows\CurrentVersion\RunOnce" /v Crew /d "cmd /c start cmd /c C:\OEM\install.bat again" /f
shutdown /r /t 5
exit /b
:again
ping -n 60 127.0.0.1 >nul
set OUT=%TEMP%\out
set EXE=C:\OEM\WinCrew.exe
mkdir %OUT%
ver > %OUT%\1-version.txt
reg query "HKLM\SOFTWARE\Microsoft\NET Framework Setup\NDP\v4\Full" /v Release >> %OUT%\1-version.txt
start /wait cmd /c "%EXE% --check --strict > %OUT%\2-check.txt 2>&1"
start /wait cmd /c "%EXE% --try --measure > %OUT%\3-try.txt 2>&1"
start /wait cmd /c "%EXE% --try > %OUT%\4-again.txt 2>&1"
start /wait cmd /c "%EXE% --scan > %OUT%\5-scan.txt 2>&1"
start /wait cmd /c "%EXE% --battery > %OUT%\6-battery.txt 2>&1"
start /wait cmd /c "%EXE% --starters >> %OUT%\6-battery.txt 2>&1"
powershell -NoProfile -ExecutionPolicy Bypass -File C:\OEM\try-install.ps1 -Exe %EXE% > %OUT%\7-install.txt 2>&1
start /wait %EXE% --film %OUT%\pictures
start /wait %EXE% --film %OUT%\korean --korean --dark
xcopy /e /i /y %OUT% \\host.lan\Data
echo done > \\host.lan\Data\done.txt
