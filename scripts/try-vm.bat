@echo off
rem Runs inside the virtual machine of real-windows.yml when Windows has been set up. Everything it says goes to the shared folder.
rem The first sign-in only restarts: until it is over, Windows takes no icon beside the clock from any program.
if "%1"=="again" goto again
echo set up > \\host.lan\Data\0-progress.txt
reg add "HKCU\Software\Microsoft\Windows\CurrentVersion\RunOnce" /v Crew /d "cmd /c start cmd /c C:\OEM\install.bat again" /f
shutdown /r /t 5
exit /b
:again
ping -n 60 127.0.0.1 >nul
rem After the first sign-in Windows is busy with itself. Wait until it is calm, four minutes at most.
powershell -NoProfile -Command "for ($i = 0; $i -lt 24 -and (Get-CimInstance Win32_Processor | Measure-Object LoadPercentage -Average).Average -gt 20; $i++) { Start-Sleep 9 }"
set OUT=%TEMP%\out
set EXE=C:\OEM\WinCrew.exe
mkdir %OUT%
echo signed in again >> \\host.lan\Data\0-progress.txt
ver > %OUT%\1-version.txt
reg query "HKLM\SOFTWARE\Microsoft\NET Framework Setup\NDP\v4\Full" /v Release >> %OUT%\1-version.txt
start /wait cmd /c "%EXE% --check --strict > %OUT%\2-check.txt 2>&1"
start /wait cmd /c "%EXE% --try --measure > %OUT%\3-try.txt 2>&1"
call :keep
start /wait cmd /c "%EXE% --try > %OUT%\4-again.txt 2>&1"
start /wait cmd /c "%EXE% --scan > %OUT%\5-scan.txt 2>&1"
call :keep
start /wait cmd /c "%EXE% --battery > %OUT%\6-battery.txt 2>&1"
start /wait cmd /c "%EXE% --starters >> %OUT%\6-battery.txt 2>&1"
powershell -NoProfile -ExecutionPolicy Bypass -File C:\OEM\try-install.ps1 -Exe %EXE% > %OUT%\7-install.txt 2>&1
call :keep
powershell -NoProfile -ExecutionPolicy Bypass -File C:\OEM\film-windows.ps1 -Exe %EXE% -Out %OUT%\film > %OUT%\9-film.txt 2>&1
call :keep
start /wait cmd /c "%EXE% --cost > %OUT%\8-cost.txt 2>&1"
call :keep
start /wait %EXE% --film %OUT%\pictures
start /wait %EXE% --film %OUT%\korean --korean --dark
call :keep
echo done > \\host.lan\Data\done.txt
exit /b
:keep
rem What there is so far: if something hangs, this says how far it came
xcopy /e /i /y /q %OUT% \\host.lan\Data >nul
exit /b
