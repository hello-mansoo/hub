using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Management;
using System.Runtime.InteropServices;
using System.Threading;

namespace Crew;

/// <summary>Something running, added up by program. Windows counts processor time from the start of a program, so one look is enough:
/// WinCrew does not have to sit and watch, which would cost battery itself.</summary>
public sealed class ProgramUse
{
    /// <summary>Folder and product: the parts of one program belong together</summary>
    public string Id = "";
    public string Name = "", Maker = "";
    /// <summary>The program file that uses the most</summary>
    public string Path = "";
    public HashSet<string> Files = new(StringComparer.OrdinalIgnoreCase);
    public List<int> Pids = new();
    public double Cpu;
    /// <summary>How long the oldest of its processes has been running</summary>
    public double Age;
    /// <summary>Share of one processor core at this moment, 1 = a whole core. null when it was not measured.</summary>
    public double? Now;
    /// <summary>Processor time for each day it has been running. Short-lived programs are not blown up to a day.</summary>
    public double PerDay => Cpu / Math.Max(1, Age / 86400);
    /// <summary>What starts it by itself</summary>
    public List<Starter> Starters = new();
    public bool Running => Pids.Count > 0;
    public bool AtStart => Starters.Any(s => s.On);
}

public static unsafe class Programs
{
    public struct Proc { public int Pid, Session; public long Created; public double Cpu, Age; public string Path; }
    public struct About { public string Name, Product, Maker; }

    static readonly Dictionary<(int, long), string> paths = new();

    /// <summary>Everything that runs, services too, in one call. No administrator needed.</summary>
    public static List<Proc> Read()
    {
        var all = new List<Proc>(); int size = 1 << 20; long now = DateTime.UtcNow.ToFileTimeUtc();
        for (int i = 0; i < 8; i++)
        {
            byte* b = (byte*)Marshal.AllocHGlobal(size);
            try
            {
                int r = Native.NtQuerySystemInformation(5, b, size, out int needed);
                if (r == unchecked((int)0xC0000004)) { size = needed + (256 << 10); continue; }  // it grew
                if (r < 0) return all;
                lock (paths)
                {
                    var seen = new HashSet<(int, long)>();
                    for (byte* e = b; ; e += *(uint*)e)
                    {
                        var p = (Native.ProcessInfo*)e; int id = (int)p->Id;
                        if (id != 0)
                        {
                            var key = (id, p->Created); seen.Add(key);
                            if (!paths.TryGetValue(key, out string path))
                            {
                                path = Native.ImageOf(p->Id);
                                paths[key] = path = path.Length > 0 ? path : p->Name.At == null ? "" : new string(p->Name.At, 0, p->Name.Bytes / 2);
                            }
                            all.Add(new Proc { Pid = id, Session = (int)p->Session, Created = p->Created, Cpu = (p->User + p->Kernel) / 1e7, Age = Math.Max(0, (now - p->Created) / 1e7), Path = path });
                        }
                        if (*(uint*)e == 0) break;
                    }
                    foreach (var gone in paths.Keys.Where(k => !seen.Contains(k)).ToList()) paths.Remove(gone);
                }
                return all;
            }
            finally { Marshal.FreeHGlobal((IntPtr)b); }
        }
        return all;
    }

    static readonly int session = Process.GetCurrentProcess().SessionId;
    /// <summary>Of this person, or a service. Somebody else may be signed in as well, with the same program and unsaved work in it.</summary>
    public static bool Ours(Proc p) => p.Session == session || p.Session == 0 && Ours(Native.OwnerOf(p.Pid));
    /// <summary>Services have session 0 for themselves, but what Task Scheduler runs for a person without a window lies there too. So the account decides.</summary>
    /// <param name="owner">null when Windows does not say: then it cannot be ended from here either</param>
    public static bool Ours(string? owner) => owner == null || owner == me || !(owner.StartsWith("S-1-5-21-") || owner.StartsWith("S-1-12-1-"));
    static readonly string? me = System.Security.Principal.WindowsIdentity.GetCurrent().User?.Value;

    /// <summary>File names of everything that runs, such as chrome.exe</summary>
    public static HashSet<string> RunningFiles() => new(Read().Select(p => Paths.Name(p.Path)), StringComparer.OrdinalIgnoreCase);

    static readonly Dictionary<string, About> abouts = new(StringComparer.OrdinalIgnoreCase);
    /// <summary>What the program file says about itself. Read once for each file.</summary>
    public static About Describe(string path)
    {
        lock (abouts)
        {
            if (abouts.TryGetValue(path, out var a)) return a;
            if (abouts.Count > 3000) abouts.Clear();
            string file = Paths.Name(path), name = file.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ? file.Substring(0, file.Length - 4) : file;
            a = new About { Name = name, Product = "", Maker = "" };
            if (path.Contains('\\'))
                try
                {
                    var v = FileVersionInfo.GetVersionInfo(path);
                    a = new About { Name = string.IsNullOrWhiteSpace(v.FileDescription) ? name : v.FileDescription.Trim(), Product = v.ProductName?.Trim() ?? "", Maker = v.CompanyName?.Trim() ?? "" };
                }
                catch (Exception) { }
            return abouts[path] = a;
        }
    }

    /// <summary>Helpers in the same folder that carry the name of the same product belong together. Programs of Microsoft share folders and products (Office), so each stays by itself.</summary>
    public static string Key(string path, About a) => a.Product.Length > 0 && !a.Maker.StartsWith("Microsoft", StringComparison.OrdinalIgnoreCase) ? Paths.Up(path).ToLowerInvariant() + "|" + a.Product : path.ToLowerInvariant();

    /// <summary>Two looks, some seconds apart: what each program uses now, and since it started. Blocks for that long.</summary>
    public static List<ProgramUse> Use(double seconds = 2)
    {
        var first = Read(); var watch = Stopwatch.StartNew();
        Thread.Sleep((int)(seconds * 1000));
        var second = Read();
        return ByProgram(second, first, watch.Elapsed.TotalSeconds);
    }

    public static List<ProgramUse> ByProgram(List<Proc> all, List<Proc>? before = null, double passed = 1, Func<string, About>? describe = null)
    {
        describe ??= Describe;
        var found = new Dictionary<string, ProgramUse>(); var most = new Dictionary<string, double>();
        var earlier = (before ?? new()).ToDictionary(p => (p.Pid, p.Created), p => p.Cpu);
        foreach (var p in all.Where(p => p.Path.Length > 0))
        {
            var a = describe(p.Path); string id = Key(p.Path, a);
            if (!found.TryGetValue(id, out var u)) found[id] = u = new ProgramUse { Id = id, Maker = a.Maker };
            u.Pids.Add(p.Pid); u.Cpu += p.Cpu; u.Age = Math.Max(u.Age, p.Age); u.Files.Add(p.Path);
            if (!most.TryGetValue(id, out double top) || p.Cpu > top) { most[id] = p.Cpu; u.Path = p.Path; u.Name = a.Name; }
            if (before != null) u.Now = (u.Now ?? 0) + Math.Max(0, p.Cpu - (earlier.TryGetValue((p.Pid, p.Created), out double was) ? was : p.Cpu)) / Math.Max(0.1, passed);
        }
        foreach (var u in found.Values) if (u.Files.Count > 1) u.Name = describe(u.Path).Product;
        return found.Values.OrderByDescending(u => u.PerDay).ToList();
    }

    /// <summary>Joins what runs with what starts by itself. A program that is off, but would start, or that WinCrew turned off, is in it too.</summary>
    public static List<ProgramUse> WithStarters(List<ProgramUse> uses, List<Starter> starters, Func<string, About>? describe = null)
    {
        describe ??= Describe;
        foreach (var s in starters)
        {
            if (s.Program.Length == 0) continue;
            var u = uses.FirstOrDefault(x => x.Files.Contains(s.Program));
            if (u == null)
            {
                var a = describe(s.Program); string id = Key(s.Program, a);
                u = uses.FirstOrDefault(x => x.Id == id);
                if (u == null) uses.Add(u = new ProgramUse { Id = id, Name = a.Name, Maker = a.Maker, Path = s.Program });
                u.Files.Add(s.Program);
            }
            u.Starters.Add(s);
        }
        return uses;
    }

    /// <summary>Asks the windows of a program to close, as the X does, so that it can ask about unsaved work. Ends what is left without a window.</summary>
    /// <returns>null when it is closed, otherwise why not</returns>
    public static Words? Close(ProgramUse u)
    {
        if (Known.Guarded(u)) return new Words("윈도우가 쓰는 프로그램이라 그대로 둡니다", "Windows needs this program");
        List<Proc> Mine() => Read().Where(p => u.Files.Contains(p.Path) && Ours(p) && p.Pid != Native.GetCurrentProcessId()).ToList();
        bool Windows() { var open = Native.OpenWindows(); return Mine().Any(p => open.ContainsKey(p.Pid)); }
        var windows = Native.OpenWindows();
        foreach (var p in Mine()) if (windows.TryGetValue(p.Pid, out var list)) foreach (var w in list) Native.PostMessage(w, 0x10, IntPtr.Zero, IntPtr.Zero);  // WM_CLOSE
        // Four seconds for a window to close. A program that had one may still be writing its files afterwards, so it gets twelve.
        bool had = Mine().Any(p => windows.ContainsKey(p.Pid));
        for (int i = 0; Mine().Count > 0 && i < (Windows() ? 16 : had ? 48 : 4); i++) Thread.Sleep(250);
        if (Windows()) return new Words("앱이 저장할지 묻고 있는지 확인하세요", "See whether the app is asking about unsaved work");
        bool denied = false;
        foreach (var p in Mine())
        {
            IntPtr h = Native.OpenProcess(Native.Terminate, false, p.Pid);
            if (h == IntPtr.Zero) { denied = true; continue; }
            Native.TerminateProcess(h, 0); Native.CloseHandle(h);
        }
        Thread.Sleep(300);
        return denied && Mine().Count > 0 ? NeedsAdmin : null;
    }
    public static readonly Words NeedsAdmin = new("관리자 권한으로 켜진 프로그램입니다", "It runs as administrator");
}

/// <summary>What a program is, for the names nobody recognises, and which ones must be left alone</summary>
public static class Known
{
    public static Words? About(ProgramUse u)
    {
        string file = Paths.Name(u.Path).ToLowerInvariant();
        if (table.TryGetValue(file, out var w) && Guarded(u)) return w;
        if (Antivirus(u.Path)) return new Words("백신", "Antivirus");
        if (InWindows(u.Path)) return new Words("윈도우의 일부", "Part of Windows");
        return u.Maker.Length > 0 && !u.Name.StartsWith(u.Maker, StringComparison.OrdinalIgnoreCase) ? new Words(u.Maker) : null;
    }
    static readonly Dictionary<string, Words> table = new()
    {
        ["dwm.exe"] = new Words("화면을 그리는 윈도우. 움직이는 화면이 많으면 늘어납니다", "Windows drawing the screen. More movement, more work"),
        ["msmpeng.exe"] = new Words("윈도우 보안 검사. 파일이 많이 바뀌면 늘어납니다", "Windows Security checking files. Grows when many files change"),
        ["searchindexer.exe"] = new Words("윈도우 검색 색인", "The index of Windows Search"), ["searchhost.exe"] = new Words("윈도우 검색", "Windows Search"),
        ["svchost.exe"] = new Words("윈도우의 여러 서비스", "Many services of Windows"), ["explorer.exe"] = new Words("파일 창과 작업 표시줄", "File windows and the taskbar"),
        ["tiworker.exe"] = new Words("윈도우 업데이트 설치", "Installing Windows updates"), ["trustedinstaller.exe"] = new Words("윈도우 업데이트 설치", "Installing Windows updates"), ["mousocoreworker.exe"] = new Words("윈도우 업데이트 확인", "Looking for Windows updates"),
        ["audiodg.exe"] = new Words("소리", "Sound"), ["system"] = new Words("윈도우의 중심과 드라이버", "The core of Windows and its drivers"), ["memcompression"] = new Words("메모리를 아끼는 윈도우", "Windows saving memory"), ["registry"] = new Words("윈도우 설정", "Settings of Windows"),
        ["officeclicktorun.exe"] = new Words("오피스를 켜고 업데이트하는 서비스. 끄면 워드와 엑셀이 켜지지 않습니다", "Opens and updates Office. Without it Word and Excel do not start"),
        ["wmiprvse.exe"] = new Words("다른 프로그램이 윈도우에 묻는 창구", "Where programs ask Windows questions"), ["compattelrunner.exe"] = new Words("윈도우가 사용 정보를 모으는 작업", "Windows collecting usage data"),
    };

    public static bool InWindows(string path) => !path.Contains('\\') || Paths.Below(path, Paths.Windows)
        || path.IndexOf(@"\Windows Defender", StringComparison.OrdinalIgnoreCase) >= 0 || path.IndexOf(@"\WindowsApps\Microsoft.", StringComparison.OrdinalIgnoreCase) >= 0 && path.IndexOf("MicrosoftWindows", StringComparison.OrdinalIgnoreCase) >= 0;

    static List<string>? guards;
    /// <summary>The folder of an antivirus that is registered with Windows Security. Nobody should lose it with one click.</summary>
    public static bool Antivirus(string path)
    {
        if (guards == null)
        {
            var found = new List<string>();
            try
            {
                using var q = new ManagementObjectSearcher(@"root\SecurityCenter2", "SELECT pathToSignedProductExe, pathToSignedReportingExe FROM AntiVirusProduct");
                foreach (ManagementBaseObject o in q.Get())
                    foreach (string key in new[] { "pathToSignedProductExe", "pathToSignedReportingExe" })
                        if (o[key] is string s && s.Contains(":\\")) found.Add(Paths.Up(Run.ProgramOf(s)));
            }
            catch (Exception) { }  // Windows Server has no such list
            guards = found;
        }
        return guards.Any(g => Paths.Below(path, g));
    }

    /// <summary>Part of Windows, an antivirus, WinCrew itself, or the service Office does not open without: no button to turn it off</summary>
    public static bool Guarded(string path) => InWindows(path) || Antivirus(path) || Paths.Same(Paths.Name(path), Shared.Name + ".exe") || Paths.Same(Paths.Name(path), "OfficeClickToRun.exe");
    public static bool Guarded(ProgramUse u) => u.Files.Count == 0 || u.Files.Any(Guarded);
}
