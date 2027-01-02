using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Security.Principal;
using System.ServiceProcess;
using System.Text;
using System.Threading;
using Microsoft.Win32;

namespace Crew;

public enum StarterKind { Run, RunMachine, RunMachine32, Folder, FolderMachine, Task, Service }

/// <summary>One of the places Windows starts programs from without being asked. Turning one off deletes nothing: it is the same switch Task Manager has.</summary>
public sealed class Starter
{
    public StarterKind Kind { get; set; }
    /// <summary>Its name there: the value, the link, the path of the task, the name of the service</summary>
    public string Id { get; set; } = "";
    public string Label { get; set; } = "";
    /// <summary>The whole command, and the program file in it</summary>
    public string Command { get; set; } = "";
    public string Program { get; set; } = "";
    public bool On { get; set; }
    public Words When { get; set; } = new();
    /// <summary>Made by this person, so it can be changed without being administrator</summary>
    public bool Own { get; set; }
}

public static class Startup
{
    const string Key = @"Software\Microsoft\Windows\CurrentVersion\";
    const string Approved = Key + @"Explorer\StartupApproved\";
    static readonly Words atLogin = new("로그인할 때", "at login");

    static RegistryKey Hive(bool machine) => RegistryKey.OpenBaseKey(machine ? RegistryHive.LocalMachine : RegistryHive.CurrentUser, Environment.Is64BitOperatingSystem ? RegistryView.Registry64 : RegistryView.Default);
    static (bool Machine, string From, string Approval) Place(StarterKind k) => k switch
    {
        StarterKind.Run => (false, Key + "Run", Approved + "Run"),
        StarterKind.RunMachine => (true, Key + "Run", Approved + "Run"),
        StarterKind.RunMachine32 => (true, @"Software\WOW6432Node\Microsoft\Windows\CurrentVersion\Run", Approved + "Run32"),
        StarterKind.Folder => (false, Environment.GetFolderPath(Environment.SpecialFolder.Startup), Approved + "StartupFolder"),
        _ => (true, Environment.GetFolderPath(Environment.SpecialFolder.CommonStartup), Approved + "StartupFolder"),
    };

    /// <summary>Programs that start at a sign-in, and services that start with Windows. Nothing that belongs to Windows itself.</summary>
    public static List<Starter> Read(bool tasks = true)
    {
        var all = new List<Starter>();
        foreach (var kind in new[] { StarterKind.Run, StarterKind.RunMachine, StarterKind.RunMachine32 }) Quietly(() => Values(kind, all));
        foreach (var kind in new[] { StarterKind.Folder, StarterKind.FolderMachine }) Quietly(() => Links(kind, all));
        Quietly(() => Services(all));
        if (tasks) Quietly(() => Tasks(all));
        return all.Where(s => !Known.InWindows(s.Program) && !Paths.Same(s.Id, Shared.Name)).ToList();
    }
    static void Quietly(Action a) { try { a(); } catch (Exception) { } }

    static void Values(StarterKind kind, List<Starter> all)
    {
        var (machine, from, approval) = Place(kind);
        using var hive = Hive(machine); using var run = hive.OpenSubKey(from); using var ok = hive.OpenSubKey(approval);
        foreach (string name in run?.GetValueNames() ?? Array.Empty<string>())
            if (run!.GetValue(name) is string command && command.Trim().Length > 0)
                all.Add(new Starter { Kind = kind, Id = name, Label = name, Command = command, Program = Run.ProgramOf(command), On = IsOn(ok, name), When = atLogin, Own = !machine });
    }
    static void Links(StarterKind kind, List<Starter> all)
    {
        var (machine, from, approval) = Place(kind);
        if (!Directory.Exists(from)) return;
        using var hive = Hive(machine); using var ok = hive.OpenSubKey(approval);
        foreach (string file in Directory.GetFiles(from).Where(f => !f.EndsWith("desktop.ini", StringComparison.OrdinalIgnoreCase)))
            all.Add(new Starter { Kind = kind, Id = Paths.Name(file), Label = Path.GetFileNameWithoutExtension(file), Command = file, Program = file.EndsWith(".lnk", StringComparison.OrdinalIgnoreCase) ? Target(file) : file, On = IsOn(ok, Paths.Name(file)), When = atLogin, Own = !machine });
    }
    static string Target(string link) { dynamic shell = Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell")); return (string)shell.CreateShortcut(link).TargetPath; }

    /// <summary>Task Manager writes 12 bytes. An odd first byte means off; without an entry a program is on.</summary>
    static bool IsOn(RegistryKey? approved, string name) => !(approved?.GetValue(name) is byte[] { Length: > 0 } b && (b[0] & 1) == 1);

    static void Services(List<Starter> all)
    {
        using var hive = Hive(true); using var services = hive.OpenSubKey(@"SYSTEM\CurrentControlSet\Services"); using var ours = hive.OpenSubKey(Ours);
        foreach (string name in services!.GetSubKeyNames())
            using (var k = services.OpenSubKey(name))
            {
                // 0x10 and 0x20 are programs; drivers are something else and are never touched
                if (k?.GetValue("Type") is not int type || (type & 0x30) == 0 || k.GetValue("Start") is not int start || k.GetValue("ImagePath") is not string path) continue;
                if (start != 2 && ours?.GetValue(name) == null) continue;
                string program = Run.ProgramOf(path), label = k.GetValue("DisplayName") as string ?? name;
                if (!Known.InWindows(program)) all.Add(new Starter { Kind = StarterKind.Service, Id = name, Label = label.StartsWith("@") ? name : label, Command = path, Program = program, On = start == 2, When = new Words("윈도우가 켜질 때", "with Windows") });
            }
    }

    static void Tasks(List<Starter> all)
    {
        dynamic service = Activator.CreateInstance(Type.GetTypeFromProgID("Schedule.Service"));
        service.Connect();
        string me = WindowsIdentity.GetCurrent().Name;
        void Look(dynamic folder)
        {
            foreach (dynamic task in folder.GetTasks(0))
                Quietly(() =>
                {
                    dynamic d = task.Definition; string command = "", program = "";
                    foreach (dynamic action in d.Actions) if ((int)action.Type == 0) { program = Run.ProgramOf((string)action.Path); command = Run.Quote(program) + " " + (string)(action.Arguments ?? ""); break; }
                    if (program.Length == 0) return;
                    string author = (string)(d.RegistrationInfo.Author ?? "");
                    all.Add(new Starter { Kind = StarterKind.Task, Id = (string)task.Path, Label = (string)task.Name, Command = command, Program = program, On = (bool)task.Enabled, When = Schedule(d.Triggers), Own = author.Equals(me, StringComparison.OrdinalIgnoreCase) });
                });
            foreach (dynamic f in folder.GetFolders(0)) if (!((string)f.Path).StartsWith(@"\Microsoft", StringComparison.OrdinalIgnoreCase)) Look(f);
        }
        Look(service.GetFolder(@"\"));
    }
    static Words Schedule(dynamic triggers)
    {
        foreach (dynamic t in triggers)
        {
            string at = DateTime.TryParse((string)(t.StartBoundary ?? ""), out DateTime d) ? d.ToString("HH:mm") : "";
            switch ((int)t.Type)
            {
                case 2: return new Words($"매일 {at}", $"daily {at}");
                case 3: return new Words($"매주 {at}", $"weekly {at}");
                case 4 or 5: return new Words($"매달 {at}", $"monthly {at}");
                case 8: return new Words("윈도우가 켜질 때", "with Windows");
                case 9: return atLogin;
                case 1: return new Words(at.Length > 0 ? $"정한 시각 {at}" : "정한 시각", $"at a set time {at}".Trim());
            }
        }
        return new Words("정한 때", "at set times");
    }

    // ------------------------------------------------------------ changing

    /// <summary>What a service was before WinCrew turned it off, so that it goes back to exactly that</summary>
    const string Ours = @"SOFTWARE\WinCrew\Services";

    public static bool NeedsAdmin(Starter s) => s.Kind is StarterKind.RunMachine or StarterKind.RunMachine32 or StarterKind.FolderMachine or StarterKind.Service;

    /// <summary>Turns one on or off for the next start. Throws when Windows refuses.</summary>
    public static void Set(Starter s, bool on)
    {
        if (s.Kind == StarterKind.Service)
        {
            using var hive = Hive(true); using var k = hive.OpenSubKey(@"SYSTEM\CurrentControlSet\Services\" + s.Id, false); using var ours = hive.CreateSubKey(Ours);
            int now = (int)k!.GetValue("Start");
            if (on) { Configure(s.Id, ours.GetValue(s.Id) is int was ? was : 2); ours.DeleteValue(s.Id, false); }
            else if (now != 4) { ours.SetValue(s.Id, now == 2 && k.GetValue("DelayedAutostart") is 1 ? Delayed : now, RegistryValueKind.DWord); Configure(s.Id, 4); }
        }
        else if (s.Kind == StarterKind.Task)
        {
            dynamic service = Activator.CreateInstance(Type.GetTypeFromProgID("Schedule.Service")); service.Connect();
            service.GetFolder(@"\").GetTask(s.Id).Enabled = on;
        }
        else
        {
            var (machine, _, approval) = Place(s.Kind);
            using var hive = Hive(machine); using var ok = hive.CreateSubKey(approval);
            byte[] value = new byte[12]; value[0] = (byte)(on ? 2 : 3);
            if (!on) BitConverter.GetBytes(DateTime.UtcNow.ToFileTimeUtc()).CopyTo(value, 4);
            ok.SetValue(s.Id, value, RegistryValueKind.Binary);
        }
    }
    /// <summary>Through the service manager, which then knows it at once. 2 automatic, 3 when asked, 4 never, 12 automatic but a little later.</summary>
    const int Delayed = 12;
    static void Configure(string service, int start)
    {
        var r = Run.Program(Paths.Windows + @"\System32\sc.exe", new[] { "config", service, "start=", start == Delayed ? "delayed-auto" : start == 2 ? "auto" : start == 3 ? "demand" : "disabled" }, 20);
        if (!r.Ok) throw new InvalidOperationException((r.Out + r.Err).Trim());
    }

    public static void StartService(string name) { using var c = new ServiceController(name); if (c.Status != ServiceControllerStatus.Running) { c.Start(); c.WaitForStatus(ServiceControllerStatus.Running, TimeSpan.FromSeconds(20)); } }
    /// <summary>false when it refuses to stop, as some security programs do. It is gone after the next restart then.</summary>
    public static bool StopService(string name)
    {
        try
        {
            using var c = new ServiceController(name);
            if (c.Status == ServiceControllerStatus.Stopped) return true;
            // Something of Windows leans on it: leave it running now
            if (c.DependentServices.Any(d => d.Status == ServiceControllerStatus.Running && Known.InWindows(ServiceProgram(d.ServiceName)))) return false;
            c.Stop(); c.WaitForStatus(ServiceControllerStatus.Stopped, TimeSpan.FromSeconds(15));
            return true;
        }
        catch (Exception) { return false; }
    }
    static string ServiceProgram(string name) { using var hive = Hive(true); using var k = hive.OpenSubKey(@"SYSTEM\CurrentControlSet\Services\" + name); return Run.ProgramOf(k?.GetValue("ImagePath") as string ?? ""); }

    /// <summary>Starts a program the way Windows would have at the sign-in</summary>
    public static void Launch(Starter s)
    {
        if (s.Kind == StarterKind.Task) { dynamic service = Activator.CreateInstance(Type.GetTypeFromProgID("Schedule.Service")); service.Connect(); service.GetFolder(@"\").GetTask(s.Id).Run(null); return; }
        string command = Environment.ExpandEnvironmentVariables(s.Command); int at = command.IndexOf(s.Program, StringComparison.OrdinalIgnoreCase);
        string rest = at < 0 ? "" : command.Substring(at + s.Program.Length).TrimStart('"', ' ');
        Process.Start(new ProcessStartInfo(s.Kind is StarterKind.Folder or StarterKind.FolderMachine ? s.Command : s.Program, rest) { UseShellExecute = true })?.Dispose();
    }

    // ------------------------------------------------------------ WinCrew itself

    public static bool OpensAtLogin { get { using var hive = Hive(false); using var run = hive.OpenSubKey(Key + "Run"); using var ok = hive.OpenSubKey(Approved + "Run"); return run?.GetValue(Shared.Name) != null && IsOn(ok, Shared.Name); } }
    public static void OpenAtLogin(bool on, string program)
    {
        using var hive = Hive(false); using var run = hive.CreateSubKey(Key + "Run"); using var ok = hive.CreateSubKey(Approved + "Run");
        if (on) run.SetValue(Shared.Name, $"\"{program}\" --quiet"); else run.DeleteValue(Shared.Name, false);
        ok.DeleteValue(Shared.Name, false);
    }
    /// <summary>One command for the next sign-in, which Windows then forgets</summary>
    public static void OnceAtLogin(string? command)
    {
        using var hive = Hive(false); using var once = hive.CreateSubKey(Key + "RunOnce");
        if (command != null) once.SetValue(Shared.Name, command); else once.DeleteValue(Shared.Name, false);
    }
}

/// <summary>What a program is asked to become. Turning a service off needs an administrator, so WinCrew starts itself once more as one, for this order only.</summary>
public sealed class Order
{
    public bool On { get; set; }
    /// <summary>On for a while, and off again by itself. 0: for good.</summary>
    public int Minutes { get; set; }
    public List<Starter> Starters { get; set; } = new();
    /// <summary>Program files to end</summary>
    public List<string> Files { get; set; } = new();
    public string Name { get; set; } = "";
    /// <summary>Only for the next start: nothing is started or stopped now</summary>
    public bool Later { get; set; }
}

public static class Switch
{
    public static bool IsAdmin { get { using var me = WindowsIdentity.GetCurrent(); return new WindowsPrincipal(me).IsInRole(WindowsBuiltInRole.Administrator); } }

    /// <summary>Off: what is on. On: what WinCrew turned off, so that what the person had turned off before stays off.</summary>
    public static Order OrderFor(ProgramUse u, bool on, int minutes = 0)
    {
        var ours = u.Starters.Where(TurnedOff).ToList();
        return new() { On = on, Minutes = minutes, Name = u.Id, Starters = on ? ours.Count > 0 ? ours : u.Starters.ToList() : u.Starters.Where(s => s.On || s.Kind == StarterKind.Service).ToList(), Files = u.Files.ToList() };
    }
    public const string Memory = @"Software\WinCrew";
    static bool TurnedOff(Starter s) { using var k = Registry.CurrentUser.OpenSubKey(Memory + @"\TurnedOff"); return k?.GetValue($"{s.Kind} {s.Id}") != null; }
    static void Remember(IEnumerable<Starter> all, Order o)
    {
        using var k = Registry.CurrentUser.CreateSubKey(Memory + @"\TurnedOff");
        foreach (var s in all) if (!o.On) k.SetValue($"{s.Kind} {s.Id}", 1); else if (o.Minutes == 0) k.DeleteValue($"{s.Kind} {s.Id}", false);
    }

    /// <summary>Carries out an order, with the question of Windows (UAC) when it is needed. Blocks. null when all went well.</summary>
    /// <param name="self">WinCrew's own program file</param>
    public static Words? Do(Order o, string self)
    {
        foreach (string f in o.Files.Concat(o.Starters.Select(s => s.Program))) if (Known.Guarded(f)) return new Words("윈도우가 쓰는 프로그램이라 그대로 둡니다", "Windows needs this program");
        bool admin = IsAdmin; var left = new Order { On = o.On, Minutes = o.Minutes, Name = o.Name };
        Words? trouble = null;
        foreach (var s in o.Starters)
        {
            if (Startup.NeedsAdmin(s) && !admin) { left.Starters.Add(s); continue; }
            try { if (s.Kind == StarterKind.Service) Service(s, o); else Startup.Set(s, o.On && o.Minutes == 0); Remember(new[] { s }, o); }
            catch (UnauthorizedAccessException) when (!admin) { left.Starters.Add(s); }
            catch (Exception x) { trouble = new Words(x.Message); }
        }
        if (!o.On)
        {
            var stay = Programs.Close(new ProgramUse { Files = new(o.Files, StringComparer.OrdinalIgnoreCase) });
            if (stay == Programs.NeedsAdmin && !admin) left.Files = o.Files; else if (stay != null) trouble = stay;
        }
        if (left.Starters.Count > 0 || left.Files.Count > 0)
        {
            if (!o.On) left.Files = o.Files;
            var r = Elevate(left, self);
            if (r != null) return r;
            Remember(left.Starters, o);
        }
        // Run once as the person, not as administrator
        if (o.On && !admin) foreach (var s in o.Starters.Where(s => s.Kind != StarterKind.Service).Take(1)) try { Startup.Launch(s); } catch (Exception x) { trouble = new Words(x.Message); }
        if (trouble != null) return trouble;
        if (!o.On && Programs.Read().Any(p => o.Files.Contains(p.Path, StringComparer.OrdinalIgnoreCase) && Programs.Ours(p))) return StillHere;
        return null;
    }
    /// <summary>Only the switch for the next start; what runs now goes on</summary>
    public static Words? Only(Starter s, bool on, string self)
    {
        var o = new Order { On = on, Name = s.Id, Starters = { s }, Later = true };
        if (!IsAdmin) { if (Elevate(o, self) is { } no) return no; } else Startup.Set(s, on);
        Remember(o.Starters, o); return null;
    }
    public static readonly Words StillHere = new("스스로를 지키는 프로그램이라 지금은 남아 있습니다. 다시 시동하면 꺼져 있습니다", "It protects itself, so it stays for now. It is off after a restart");
    public static readonly Words Cancelled = new("취소했습니다", "Cancelled");

    static void Service(Starter s, Order o)
    {
        if (o.Later) { Startup.Set(s, o.On); return; }
        if (!o.On) { Startup.Set(s, false); Startup.StopService(s.Id); return; }
        Startup.Set(s, true);
        // For a visit it is marked off again at once, even if it did not start: a restart in between leaves it off too
        try { Startup.StartService(s.Id); } finally { if (o.Minutes > 0) Startup.Set(s, false); }
    }

    static Words? Elevate(Order o, string self)
    {
        try
        {
            using var p = Process.Start(new ProcessStartInfo(self, "--admin " + Convert.ToBase64String(Encoding.UTF8.GetBytes(Json.Text(o)))) { UseShellExecute = true, Verb = "runas", WindowStyle = ProcessWindowStyle.Hidden });
            // For a visit the helper stays until the time is up; it says when the first part is done
            if (o.Minutes > 0)
            {
                using var ready = new EventWaitHandle(false, EventResetMode.ManualReset, Event("Ready", o.Name));
                int which = WaitHandle.WaitAny(new WaitHandle[] { ready, new Ended(p!) }, 60_000);
                return which != 1 || p!.ExitCode == 0 ? null : new Words("윈도우가 허락하지 않았습니다", "Windows did not allow it");
            }
            if (!p!.WaitForExit(90_000)) return new Words("윈도우가 답하지 않았습니다", "Windows did not answer");
            return p.ExitCode == 0 ? null : new Words("윈도우가 허락하지 않았습니다", "Windows did not allow it");
        }
        catch (System.ComponentModel.Win32Exception x) when (x.NativeErrorCode == 1223) { return Cancelled; }
        catch (Exception x) { return new Words(x.Message); }
    }
    sealed class Ended : WaitHandle { public Ended(Process p) => SafeWaitHandle = new Microsoft.Win32.SafeHandles.SafeWaitHandle(p.Handle, false); }

    static string Event(string what, string name) { uint h = 2166136261; foreach (char c in name.ToLowerInvariant()) h = (h ^ c) * 16777619; return $@"Local\WinCrew.{what}.{h:x}"; }

    /// <summary>The helper that runs as administrator. It believes nothing it is told: it looks up every name again and leaves alone what belongs to Windows.</summary>
    public static int AsAdmin(string text)
    {
        if (!IsAdmin || Json.Parse<Order>(Encoding.UTF8.GetString(Convert.FromBase64String(text))) is not { } asked) return 2;
        var here = Startup.Read();
        var o = new Order { On = asked.On, Minutes = Math.Min(asked.Minutes, 24 * 60), Name = asked.Name, Later = asked.Later, Starters = asked.Starters.Select(a => here.FirstOrDefault(s => s.Kind == a.Kind && s.Id == a.Id)!).Where(s => s != null && !Known.Guarded(s.Program)).ToList(), Files = asked.Files.Where(f => !Known.Guarded(f)).ToList() };
        // Only files of one program: beside what starts it, or all in one folder of their own
        string folder = Paths.Up(o.Starters.Select(s => s.Program).Concat(o.Starters.Count == 0 ? o.Files.OrderBy(f => f.Length) : Enumerable.Empty<string>()).FirstOrDefault() ?? "");
        o.Files = folder.Split('\\').Length < 3 ? new() : o.Files.Where(f => Paths.Below(f, folder)).ToList();
        if (o.Starters.Count < asked.Starters.Count) return 3;
        // A helper of an earlier visit to the same program must not turn off what is asked for now
        using (var end = new EventWaitHandle(false, EventResetMode.ManualReset, Event("End", o.Name))) { end.Set(); Thread.Sleep(200); end.Reset(); }
        int result = 0;
        foreach (var s in o.Starters)
            try { if (s.Kind == StarterKind.Service) Service(s, o); else Startup.Set(s, o.On && o.Minutes == 0); } catch (Exception) { result = 4; }
        if (!o.On && o.Files.Count > 0) Programs.Close(new ProgramUse { Files = new(o.Files, StringComparer.OrdinalIgnoreCase) });
        if (o.On && o.Minutes > 0 && result == 0)
        {
            // With the password of another account this may be refused; the first WinCrew then sees that the helper is still there
            try { using var ready = new EventWaitHandle(false, EventResetMode.ManualReset, Event("Ready", o.Name)); ready.Set(); } catch (UnauthorizedAccessException) { }
            using var end = new EventWaitHandle(false, EventResetMode.ManualReset, Event("End", o.Name));
            Native.Trim();
            if (!end.WaitOne(TimeSpan.FromMinutes(o.Minutes))) foreach (var s in o.Starters.Where(s => s.Kind == StarterKind.Service)) Startup.StopService(s.Id);
        }
        return result;
    }
}
