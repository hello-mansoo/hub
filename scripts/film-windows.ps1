# Films WinCrew while a real mouse uses it: installing, measuring, deleting, the other pages and the icon beside the clock. Saves the whole
# desktop as it is, several times a second. Changes the machine it runs on, so only for GitHub's machines and the virtual ones.
param([string]$Exe, [string]$Out, [switch]$Record)
$ErrorActionPreference = "Stop"; $pause = "$Out\pause"; $stop = "$Out\stop"
Add-Type -AssemblyName System.Drawing, System.Windows.Forms, UIAutomationClient, UIAutomationTypes
Add-Type -ReferencedAssemblies System.Drawing, System.Windows.Forms @"
using System; using System.Drawing; using System.Drawing.Imaging; using System.IO; using System.Linq; using System.Runtime.InteropServices; using System.Threading; using System.Windows.Forms;
public static class Desk {
    [StructLayout(LayoutKind.Sequential)] struct Pointer { public int Size, Flags; public IntPtr Shape; public Point At; }
    [DllImport("user32")] static extern bool GetCursorInfo(ref Pointer p);
    [DllImport("user32")] static extern bool SetCursorPos(int x, int y);
    [DllImport("user32")] static extern void mouse_event(uint what, int x, int y, int data, IntPtr extra);
    [DllImport("user32")] public static extern bool SetProcessDPIAware();
    public static Bitmap Look() {
        var all = Screen.PrimaryScreen.Bounds; var b = new Bitmap(all.Width, all.Height, PixelFormat.Format24bppRgb);
        using (var g = Graphics.FromImage(b)) {
            g.CopyFromScreen(all.Location, Point.Empty, all.Size);
            var p = new Pointer(); p.Size = Marshal.SizeOf(p);
            // A machine without a real mouse hides the pointer: then the usual arrow is drawn where it is
            if (!GetCursorInfo(ref p)) p.At = Cursor.Position;
            bool seen = p.Flags == 1 && p.Shape != IntPtr.Zero; var c = seen ? new Cursor(p.Shape) : Cursors.Arrow;
            c.Draw(g, new Rectangle(p.At.X - c.HotSpot.X, p.At.Y - c.HotSpot.Y, c.Size.Width, c.Size.Height)); if (seen) c.Dispose();
        }
        return b;
    }
    public static void Film(string folder, double perSecond) {
        var jpeg = ImageCodecInfo.GetImageEncoders().First(e => e.MimeType == "image/jpeg"); var how = new EncoderParameters(1); how.Param[0] = new EncoderParameter(System.Drawing.Imaging.Encoder.Quality, 90L);
        int n = 0; var w = System.Diagnostics.Stopwatch.StartNew();
        while (!File.Exists(folder + @"\stop") && n < 1500) {
            double next = w.Elapsed.TotalMilliseconds + 1000 / perSecond;
            if (!File.Exists(folder + @"\pause")) try { using (var b = Look()) b.Save(folder + @"\f" + (n++).ToString("0000") + ".jpg", jpeg, how); } catch (Exception) { }
            Thread.Sleep(Math.Max(1, (int)(next - w.Elapsed.TotalMilliseconds)));
        }
    }
    public static void Go(int x, int y) {
        var from = Cursor.Position; int steps = 22;
        for (int i = 1; i <= steps; i++) { double k = i / (double)steps; k = k * k * (3 - 2 * k); SetCursorPos((int)(from.X + (x - from.X) * k), (int)(from.Y + (y - from.Y) * k)); Thread.Sleep(22); }
    }
    public static void Click(int x, int y) { Go(x, y); Thread.Sleep(250); mouse_event(2, 0, 0, 0, IntPtr.Zero); Thread.Sleep(70); mouse_event(4, 0, 0, 0, IntPtr.Zero); }
    public static void Wheel(int notches) { for (int i = 0; i < Math.Abs(notches); i++) { mouse_event(0x800, 0, 0, notches > 0 ? 120 : -120, IntPtr.Zero); Thread.Sleep(120); } }
}
"@
[void][Desk]::SetProcessDPIAware()
if ($Record) { [Desk]::Film($Out, 6); exit }

New-Item -ItemType Directory -Force $Out | Out-Null
function Say($t) { $line = "$([DateTime]::Now.ToString('HH:mm:ss')) $t"; Write-Host $line; Add-Content "$Out\tour.txt" $line }
function Still($name) { $b = [Desk]::Look(); $b.Save("$Out\$name.png"); $b.Dispose() }
$A = [System.Windows.Automation.AutomationElement]; $Tree = [System.Windows.Automation.TreeScope]
function Windows($of) {
    $ids = @(Get-Process $of -ErrorAction SilentlyContinue | ForEach-Object Id)
    foreach ($w in $A::RootElement.FindAll($Tree::Children, [System.Windows.Automation.Condition]::TrueCondition)) { if ($ids -contains $w.Current.ProcessId) { $w } }
}
# A button by what it says; waits for it. -Row: the row that opens, not the tick in front of it, which says the same
function Find($name, $seconds = 15, $of = "WinCrew", [switch]$Row) {
    $until = (Get-Date).AddSeconds($seconds)
    do {
        foreach ($w in Windows $of) {
            # A window that is being drawn again has nothing to say for a moment
            $all = @(); try { $all = $w.FindAll($Tree::Descendants, [System.Windows.Automation.Condition]::TrueCondition) } catch { }
            foreach ($b in $all) {
                try { $c = $b.Current; if ($c.Name -match $name -and $c.IsEnabled -and -not $c.BoundingRectangle.IsEmpty -and $c.ControlType.ProgrammaticName -match "Button|CheckBox|ListItem" -and (-not $Row -or $c.ItemStatus)) { return $b } } catch { }
            }
        }
        Start-Sleep -Milliseconds 400
    } while ((Get-Date) -lt $until)
    Say "not found: $name"; $null
}
function Press($name, $seconds = 15, $of = "WinCrew", [switch]$Row) {
    $b = Find $name $seconds $of -Row:$Row; if (-not $b) { return $false }
    $r = $b.Current.BoundingRectangle; [Desk]::Click([int]($r.X + $r.Width / 2), [int]($r.Y + $r.Height / 2)); Say "pressed: $($b.Current.Name)"; $true
}
function Hold($s) { Start-Sleep -Milliseconds ([int]($s * 1000)) }

# What a PC of somebody who writes programs looks like. Made here, deleted on film.
function Made($path, $mb) { New-Item -ItemType Directory -Force (Split-Path $path) | Out-Null; if (Test-Path $path) { Remove-Item $path }; fsutil file createnew $path ($mb * 1MB) | Out-Null }
$work = "$HOME\work"
foreach ($p in @("shop-admin", 1400, 430), @("weather-app", 900, 270), @("portfolio-2024", 700, 660), @("chat-prototype", 500, 150)) {
    $d = "$work\$($p[0])"; Made "$d\node_modules\lib\bundle.bin" $p[1]; New-Item -ItemType Directory -Force "$d\src" | Out-Null
    "{}" | Set-Content "$d\package.json"; "{}" | Set-Content "$d\package-lock.json"; "// code" | Set-Content "$d\src\index.js"
    $t = (Get-Date).AddDays(-$p[2]); Get-ChildItem $d -Recurse -Force | ForEach-Object { $_.CreationTime = $t; $_.LastWriteTime = $t }; $i = Get-Item $d; $i.CreationTime = $t; $i.LastWriteTime = $t
}
Made "$HOME\.gradle\caches\modules-2\files.bin" 1100; Made "$env:LOCALAPPDATA\pip\cache\http-v2\wheels.bin" 600; Made "$HOME\Videos\holiday-2023.mp4" 2100
Say "screen $([System.Windows.Forms.Screen]::PrimaryScreen.Bounds.Size)"

(New-Object -ComObject Shell.Application).MinimizeAll(); Hold 1
$film = Start-Process powershell -ArgumentList "-NoProfile", "-ExecutionPolicy", "Bypass", "-WindowStyle", "Hidden", "-File", $PSCommandPath, "-Out", $Out, "-Record" -PassThru -WindowStyle Hidden
Hold 3
Say "starting"; Start-Process $Exe; [void](Find "^Install$" 60); Hold 1.5; Still "1-install"
[void](Press "^Install$"); [void](Find "^Overview" 60); Hold 2; Still "2-measuring"
New-Item $pause -Force | Out-Null
$t = Get-Date; [void](Find "^Measure again$" 420); Say "measured after $([int]((Get-Date) - $t).TotalSeconds) s"; [void](Find "^Delete \d" 30)
Remove-Item $pause; Hold 1.5; Still "3-overview"
if (Press "^node_modules of idle projects" -Row) { Hold 2.5; Still "4-projects"; [void](Press "^node_modules of idle projects" -Row); Hold 1 }
if (-not (Find "^Delete \d" 2)) { [Desk]::Wheel(-4) }; Hold 0.5
if (Press "^Delete \d") { Hold 2; Still "5-question"; [void](Press "^Delete$"); [void](Find "^Done$" 120); Hold 2.5; Still "6-deleted"; [void](Press "^Done$"); Hold 1 }
[void](Press "^Battery"); Hold 4; Still "7-battery"
[void](Press "^Stay awake"); Hold 1.5; if (Press "^Keep running") { Hold 2.5; Still "8-awake" }
[void](Press "^Programs"); Hold 2.5; Still "9-programs"
foreach ($w in Windows "WinCrew") { try { $w.GetCurrentPattern([System.Windows.Automation.WindowPattern]::Pattern).Close() } catch { } }; Hold 1
if (-not (Find "^WinCrew.*free" 2 "explorer")) { [void](Press "(Show Hidden Icons|Notification Chevron|Show hidden icons)" 5 "explorer"); Hold 1.2 }
if (Press "^WinCrew.*free" 6 "explorer") { Hold 3; Still "10-panel" }
Hold 1; New-Item $stop -Force | Out-Null; [void]$film.WaitForExit(15000); Remove-Item $stop -ErrorAction SilentlyContinue
# Back as it was
if (Get-Process WinCrew -ErrorAction SilentlyContinue) { Start-Process "$env:LOCALAPPDATA\Programs\WinCrew\WinCrew.exe" "--uninstall", "--quiet" -Wait }
Remove-Item $work, "$HOME\.gradle", "$HOME\Videos\holiday-2023.mp4" -Recurse -Force -ErrorAction SilentlyContinue
Say "$((Get-ChildItem $Out -Filter f*.jpg).Count) pictures"
