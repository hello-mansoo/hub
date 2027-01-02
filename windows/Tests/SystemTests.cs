using System;
using System.CodeDom.Compiler;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.ServiceProcess;
using System.Threading;
using Microsoft.CSharp;
using Microsoft.Win32;
using Xunit;

namespace Crew.Tests;

public class WordsTests
{
    [Fact] public void SizesAreWrittenAsInExplorer()
    {
        Words.English = true;
        Assert.Equal("0MB", Format.Size(0)); Assert.Equal("under 1MB", Format.Size(5000)); Assert.Equal("512MB", Format.Size(512L << 20)); Assert.Equal("1.5GB", Format.Size(3L << 29)); Assert.Equal("476GB", Format.Size(476L << 30)); Assert.Equal("1.0GB", Format.Size((1L << 30) - 100));
        Assert.Equal("1 h 5 min", Format.Span(3900)); Assert.Equal("3 days", Format.Span(3 * 86400 + 50)); Assert.Equal("2 h ago", Format.Ago(DateTime.UtcNow.AddHours(-2.2)));
    }
    [Theory]
    [InlineData("\"C:\\a b\\c.exe\" -x", @"C:\a b\c.exe")] [InlineData(@"C:\a b\c.exe -x", @"C:\a b\c.exe")] [InlineData(@"\??\C:\x\y.exe", @"C:\x\y.exe")] [InlineData("notepad", "notepad")]
    public void ProgramOfACommand(string command, string program) => Assert.Equal(program, Run.ProgramOf(command));
    [Fact] public void ArgumentsSurviveTheCommandLine()
    {
        foreach (string s in new[] { "a b", "x\"y", @"C:\a b\", "", @"\\", "%PATH%" }) Assert.Equal(s, Split("p " + Run.Quote(s))[1]);
    }
    [System.Runtime.InteropServices.DllImport("shell32", CharSet = System.Runtime.InteropServices.CharSet.Unicode)] static extern IntPtr CommandLineToArgvW(string s, out int n);
    static string[] Split(string s) { IntPtr p = CommandLineToArgvW(s, out int n); return Enumerable.Range(0, n).Select(i => System.Runtime.InteropServices.Marshal.PtrToStringUni(System.Runtime.InteropServices.Marshal.ReadIntPtr(p, i * IntPtr.Size))).ToArray(); }
    [Fact] public void WhatIsWrittenIsReadAgain()
    {
        string f = Path.GetTempFileName(); var r = new DiskReport { At = DateTime.UtcNow, Free = 5, Items = { new DiskItem { Id = "a", Title = new Words("가", "a"), Act = Act.Remove, Tier = Tier.Keep, Paths = { @"C:\x" }, Changed = DateTime.UtcNow, Pieces = { new Piece { Name = "p", Bytes = 7 } } } } };
        Json.Write(f, r); Json.Write(f, r); var b = Json.Read<DiskReport>(f)!; File.Delete(f);
        Assert.Equal("가", b.Items[0].Title.Ko); Assert.Equal(Tier.Keep, b.Items[0].Tier); Assert.Equal(7, b.Items[0].Pieces[0].Bytes); Assert.InRange((b.At - r.At).TotalSeconds, -1, 1);
    }
    [Fact] public void ToolsExplainWhatIsWrong()
    {
        Words.English = true; string d = Directory.CreateDirectory(Path.GetTempPath() + @"\wc-tools-" + Guid.NewGuid()).FullName;
        File.WriteAllText(d + @"\a.json", "{\"id\":\"a\",\"name\":\"A\",\"summary\":\"s\",\"start\":[\"C:\\\\Windows\\\\System32\\\\cmd.exe\",\"/c\",\"exit 0\"],\"stop\":[\"%WINDIR%\\\\System32\\\\cmd.exe\",\"/c\",\"exit 3\"],\"status\":[\"%WINDIR%\\\\System32\\\\cmd.exe\",\"/c\",\"exit 0\"]}");
        File.WriteAllText(d + @"\b.json", "{\"id\":\"b\",\"name\":\"B\",\"summary\":\"s\",\"start\":[\"cmd\"]}"); File.WriteAllText(d + @"\c.json", "no");
        var (tools, problems) = Tools.Read(d); Directory.Delete(d, true);
        var t = Assert.Single(tools); Assert.True(Tools.Go(t.Start!).Ok); Assert.Equal(3, Tools.Go(t.Stop!).Status); Assert.True(Tools.IsOn(t)); Assert.Equal(2, problems.Count); Assert.Contains("full path", problems[0]);
    }
}

public class ProgramTests
{
    static Programs.Proc P(int pid, string path, double cpu, double age = 86400) => new() { Pid = pid, Path = path, Cpu = cpu, Age = age };
    static Programs.About About(string path) => path.Contains("Shield") ? new() { Name = path.Contains("tray") ? "Shield Tray" : "Shield Service", Product = "Shield", Maker = "Example" } : path.Contains("Office") ? new() { Name = Paths.Name(path), Product = "Microsoft Office", Maker = "Microsoft Corporation" } : new() { Name = Paths.Name(path), Product = "", Maker = "" };

    [Fact] public void PartsOfOneProgramAreAddedUp()
    {
        var now = new List<Programs.Proc> { P(1, @"C:\Program Files\Shield\svc.exe", 100), P(2, @"C:\Program Files\Shield\tray.exe", 20), P(3, @"C:\Office\WINWORD.EXE", 5), P(4, @"C:\Office\EXCEL.EXE", 5), P(5, "", 9) };
        var before = new List<Programs.Proc> { P(1, @"C:\Program Files\Shield\svc.exe", 98), P(2, @"C:\Program Files\Shield\tray.exe", 20) };
        var all = Programs.ByProgram(now, before, 2, About);
        Assert.Equal(3, all.Count); var s = all[0]; Assert.Equal("Shield", s.Name); Assert.Equal(120, s.Cpu); Assert.Equal(1.0, s.Now!.Value, 3); Assert.Equal(2, s.Files.Count); Assert.EndsWith("svc.exe", s.Path);
        var starters = new List<Starter> { new() { Id = "a", Program = @"C:\program files\shield\SVC.exe", On = true }, new() { Id = "b", Program = @"C:\Other\x.exe", On = true } };
        Programs.WithStarters(all, starters, About); Assert.True(all.Single(u => u.Name == "Shield").AtStart); var off = all.Single(u => u.Name == "x.exe"); Assert.False(off.Running); Assert.True(off.AtStart);
    }
    [Fact] public void SeesEverythingThatRuns()
    {
        var all = Programs.Read(); var me = Process.GetCurrentProcess(); var mine = all.Single(p => p.Pid == me.Id);
        Assert.Equal(me.MainModule.FileName, mine.Path, ignoreCase: true); Assert.InRange(mine.Cpu, me.TotalProcessorTime.TotalSeconds - 2, me.TotalProcessorTime.TotalSeconds + 2);
        Assert.Contains(all, p => p.Path.EndsWith(@"\svchost.exe", StringComparison.OrdinalIgnoreCase) && p.Path.Contains(@":\"));
        var w = Stopwatch.StartNew(); for (int i = 0; i < 10; i++) Programs.Read(); Assert.True(w.ElapsedMilliseconds < 1000, $"{w.ElapsedMilliseconds} ms for ten looks");
    }
    [Fact] public void WindowsItselfCannotBeTurnedOff()
    {
        foreach (string p in new[] { @"C:\Windows\System32\svchost.exe", @"C:\Windows\explorer.exe", "System", @"C:\ProgramData\Microsoft\Windows Defender\Platform\4.18\MsMpEng.exe", @"D:\x\WinCrew.exe", @"C:\Program Files\Common Files\Microsoft Shared\ClickToRun\OfficeClickToRun.exe" }) Assert.True(Known.Guarded(p), p);
        Assert.False(Known.Guarded(@"C:\Program Files\Example\Shield\svc.exe"));
        using var p1 = Waiting(); try { Assert.NotNull(Programs.Close(new ProgramUse { Files = new(StringComparer.OrdinalIgnoreCase) { Ping } })); Assert.False(p1.HasExited); } finally { p1.Kill(); }
        Assert.NotNull(Switch.Do(new Order { Starters = { new Starter { Kind = StarterKind.Service, Id = "Spooler", Program = @"C:\Windows\System32\spoolsv.exe" } } }, App));
    }

    /// <summary>Stand-ins for the programs nobody asked for: a real service and a real startup app outside the Windows folder</summary>
    static string Build(string folder, string name, string code, bool window)
    {
        Directory.CreateDirectory(folder); string exe = $@"{folder}\{name}.exe";
        var o = new CompilerParameters { GenerateExecutable = true, OutputAssembly = exe, CompilerOptions = window ? "/target:winexe" : "" }; foreach (string r in new[] { "System.dll", "System.ServiceProcess.dll", "System.Windows.Forms.dll", "System.Drawing.dll" }) o.ReferencedAssemblies.Add(r);
        var result = new CSharpCodeProvider().CompileAssemblyFromSource(o, "[assembly: System.Reflection.AssemblyProduct(\"" + name + "\")] [assembly: System.Reflection.AssemblyCompany(\"Example\")]" + code); Assert.False(result.Errors.HasErrors, string.Join("\n", result.Errors.Cast<CompilerError>()));
        return exe;
    }
    static ProgramUse Look(string exe) => Programs.WithStarters(Programs.ByProgram(Programs.Read()), Startup.Read()).Single(u => u.Files.Contains(exe));

    [Fact] public void AServiceIsTurnedOffForGoodOnForAWhileAndBack()
    {
        if (!Switch.IsAdmin) return;
        string folder = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles) + @"\Example Shield", sc = Paths.Windows + @"\System32\sc.exe";
        string exe = Build(folder, "ExampleShield", "class S : System.ServiceProcess.ServiceBase { static void Main() { Run(new S()); } }", false);
        try
        {
            Assert.True(Run.Program(sc, new[] { "create", "ExampleShield", "binPath=", "\"" + exe + "\"", "start=", "delayed-auto" }).Ok); Startup.StartService("ExampleShield");
            var u = Look(exe); Assert.True(u.Running && u.AtStart); Assert.False(Known.Guarded(u)); Assert.Equal(StarterKind.Service, Assert.Single(u.Starters).Kind);
            Assert.Null(Switch.Do(Switch.OrderFor(u, false), App));
            u = Look(exe); Assert.False(u.Running); Assert.False(u.AtStart); Assert.Equal(4, StartType());
            // For a while: it runs, yet a restart would leave it off. The helper that is administrator ends it.
            using (var helper = Process.Start(new ProcessStartInfo(App, "--admin " + Convert.ToBase64String(System.Text.Encoding.UTF8.GetBytes(Json.Text(Switch.OrderFor(u, true, 1))))) { UseShellExecute = false })!)
            {
                Until(() => Look(exe).Running, 20, "the service runs for a while"); Until(() => StartType() == 4, 10, "and stays off for the next start");
                Until(() => !Look(exe).Running, 90, "the minute is over"); Assert.True(helper.WaitForExit(10_000)); Assert.Equal(0, helper.ExitCode);
            }
            Assert.Null(Switch.Do(Switch.OrderFor(Look(exe), true), App)); u = Look(exe); Assert.True(u.Running && u.AtStart); Assert.Equal(2, StartType());
            using (var k = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Services\ExampleShield")) Assert.Equal(1, k!.GetValue("DelayedAutostart"));  // a little later, as before
        }
        finally { Startup.StopService("ExampleShield"); Run.Program(sc, new[] { "delete", "ExampleShield" }); Thread.Sleep(500); Remover.Remove(folder); }
        static int StartType() { using var k = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Services\ExampleShield"); return (int)k!.GetValue("Start"); }
    }

    [Fact] public void AStartupAppIsClosedAndNoLongerStarts()
    {
        const string run = @"Software\Microsoft\Windows\CurrentVersion\Run"; string folder = Paths.Local + @"\Programs\Example Launcher";
        string exe = Build(folder, "ExampleLauncher", "class W : System.Windows.Forms.Form { static void Main(string[] a) { System.Windows.Forms.Application.Run(new W { Text = \"Example\" }); } }", true);
        using var key = Registry.CurrentUser.CreateSubKey(run); key.SetValue("ExampleLauncher", $"\"{exe}\" --background");
        try
        {
            Startup.Launch(Startup.Read().Single(s => s.Id == "ExampleLauncher")); Until(() => Native.OpenWindows().Keys.Any(id => Look(exe).Pids.Contains(id)), 15, "its window is there");
            Assert.Null(Switch.Do(Switch.OrderFor(Look(exe), false), App)); var u = Look(exe); Assert.False(u.Running); Assert.False(u.AtStart); Assert.NotNull(key.GetValue("ExampleLauncher"));
            Assert.Null(Switch.Do(Switch.OrderFor(u, true), App)); Assert.True(Look(exe).AtStart); if (!Switch.IsAdmin) Until(() => Look(exe).Running, 10, "it runs again");
            Programs.Close(Look(exe)); Until(() => !Look(exe).Running, 10, "it closes");
        }
        finally { key.DeleteValue("ExampleLauncher", false); using var ok = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\Run", true); ok?.DeleteValue("ExampleLauncher", false); Thread.Sleep(300); Remover.Remove(folder); }
    }

    /// <summary>Somebody else may be signed in on the same PC</summary>
    [Fact] public void ProgramsOfOtherPeopleAreNotOurs()
    {
        int mine = Process.GetCurrentProcess().SessionId; var all = Programs.Read(); Assert.Equal(mine, all.Single(p => p.Pid == Process.GetCurrentProcess().Id).Session); Assert.Contains(all, p => p.Session == 0);
        Assert.True(Programs.Ours(new Programs.Proc { Session = mine })); Assert.False(Programs.Ours(new Programs.Proc { Session = mine + 1 }));
        // In session 0, beside the services, the account decides. The first one is this person, as Windows gives it for a program that runs.
        string me = System.Security.Principal.WindowsIdentity.GetCurrent().User.Value; Assert.Equal(me, Native.OwnerOf(Process.GetCurrentProcess().Id));
        Assert.True(Programs.Ours(me) && Programs.Ours("S-1-5-18") && Programs.Ours("S-1-5-80-1-2-3") && Programs.Ours((string?)null)); Assert.False(Programs.Ours(me + "1") || Programs.Ours("S-1-12-1-2-3-4"));
        Assert.Contains(all, p => p.Session == 0 && Programs.Ours(p));
    }
    /// <summary>A window on another desktop is out of sight, yet a person may have unsaved work in it</summary>
    [Fact] public void AProgramOnAnotherDesktopIsAskedToo()
    {
        string folder = Paths.Local + @"\Programs\Example Notes", exe = Build(folder, "ExampleNotes", "class W : System.Windows.Forms.Form { static void Main() { var w = new W { Text = \"Example Notes\" }; w.FormClosing += (s, e) => e.Cancel = System.Windows.Forms.MessageBox.Show(w, \"Save?\", \"Example Notes\", System.Windows.Forms.MessageBoxButtons.YesNo) != System.Windows.Forms.DialogResult.None; System.Windows.Forms.Application.Run(w); } }", true);
        using var p = Process.Start(new ProcessStartInfo(exe) { UseShellExecute = false })!; bool moved = false;
        try
        {
            Until(() => Native.OpenWindows().ContainsKey(p.Id), 20, "its window is there"); IntPtr w = Native.OpenWindows()[p.Id][0];
            // Some of GitHub's machines take no Ctrl+Win+D. Without a second desktop there is nothing to try.
            int before = Desktops(); bool Away() => DwmGetWindowAttribute(w, 14, out int hidden, 4) == 0 && hidden == 2;
            for (int i = 0; i < 3 && !Away() && Desktops() == before; i++) Keys(0x11, 0x5B, 0x44);
            if (!Away() && Desktops() == before) { if (Environment.GetEnvironmentVariable("GITHUB_STEP_SUMMARY") is { } said) System.IO.File.AppendAllText(said, "NOT TRIED HERE: a program on another desktop. This machine makes no second desktop.\n"); return; }
            moved = true; Until(Away, 15, "the window is on the other desktop");
            Assert.True(Native.OpenWindows().ContainsKey(p.Id)); Assert.NotNull(Programs.Close(Look(exe))); Assert.False(p.HasExited);
        }
        finally { if (!p.HasExited) p.Kill(); p.WaitForExit(); if (moved) Keys(0x11, 0x5B, 0x73); Thread.Sleep(300); Remover.Remove(folder); }
        static int Desktops() { using var k = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Explorer\VirtualDesktops"); return ((k?.GetValue("VirtualDesktopIDs") as byte[])?.Length ?? 16) / 16; }
        static void Keys(params byte[] keys) { foreach (byte k in keys) keybd_event(k, 0, k == 0x5B ? 1u : 0, IntPtr.Zero); Thread.Sleep(80); foreach (byte k in keys.Reverse()) keybd_event(k, 0, k == 0x5B ? 3u : 2, IntPtr.Zero); Thread.Sleep(1500); }
    }
    [System.Runtime.InteropServices.DllImport("user32")] static extern void keybd_event(byte key, byte scan, uint flags, IntPtr x);
    [System.Runtime.InteropServices.DllImport("dwmapi")] static extern int DwmGetWindowAttribute(IntPtr w, int what, out int value, int size);
    [Fact] public void WhatWasOffBeforeStaysOff()
    {
        const string run = @"Software\Microsoft\Windows\CurrentVersion\Run"; string folder = Paths.Local + @"\Programs\Example Pair", exe = Build(folder, "ExamplePair", "class P { static void Main() { } }", false);
        using var key = Registry.CurrentUser.CreateSubKey(run); foreach (string n in new[] { "ExampleOne", "ExampleTwo" }) key.SetValue(n, $"\"{exe}\" {n}");
        bool On(string n) => Startup.Read(false).Single(s => s.Id == n).On;
        try
        {
            Startup.Set(Startup.Read(false).Single(s => s.Id == "ExampleTwo"), false); Assert.True(On("ExampleOne") && !On("ExampleTwo"));
            Assert.Null(Switch.Do(Switch.OrderFor(Look(exe), false), App)); Assert.False(On("ExampleOne") || On("ExampleTwo"));
            Assert.Null(Switch.Do(Switch.OrderFor(Look(exe), true), App)); Assert.True(On("ExampleOne")); Assert.False(On("ExampleTwo"));
        }
        finally
        {
            using var ok = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\Run", true);
            foreach (string n in new[] { "ExampleOne", "ExampleTwo" }) { key.DeleteValue(n, false); ok?.DeleteValue(n, false); }
            Registry.CurrentUser.DeleteSubKeyTree(Switch.Memory, false); Thread.Sleep(300); Remover.Remove(folder);
        }
    }

    [Fact] public void TheHelperEndsOnlyFilesOfTheProgramItWasAskedAbout()
    {
        if (!Switch.IsAdmin) return;
        using var h = new FakeHome(); Directory.CreateDirectory(h[@"a\one"]); Directory.CreateDirectory(h[@"b\two"]); string one = h[@"a\one\one.exe"], two = h[@"b\two\two.exe"]; File.Copy(Ping, one); File.Copy(Ping, two);
        Process Start(string f) => Process.Start(new ProcessStartInfo(f, "-n 60 127.0.0.1") { UseShellExecute = false, CreateNoWindow = true, WorkingDirectory = Paths.Windows })!;
        using var p = Start(one); using var q = Start(two);
        try
        {
            Assert.Equal(0, Switch.AsAdmin(Convert.ToBase64String(System.Text.Encoding.UTF8.GetBytes(Json.Text(new Order { Name = "x", Files = { one, two } })))));
            Assert.True(p.WaitForExit(5000)); Assert.False(q.HasExited);
        }
        finally { if (!p.HasExited) p.Kill(); if (!q.HasExited) q.Kill(); p.WaitForExit(); q.WaitForExit(); }
    }

    [Fact] public void AScheduledJobIsTurnedOffAndOn()
    {
        string tasks = Paths.Windows + @"\System32\schtasks.exe", folder = Paths.Local + @"\Programs\Example Job", exe = Build(folder, "ExampleJob", "class J { static void Main() { } }", false);
        Assert.True(Run.Program(tasks, new[] { "/create", "/f", "/tn", @"Example\Job", "/tr", $"\"{exe}\" --daily", "/sc", "daily", "/st", "03:30" }).Ok);
        try
        {
            Starter Job() => Startup.Read().Single(s => s.Kind == StarterKind.Task && s.Id == @"\Example\Job");
            Assert.True(Job().On); Assert.Equal("daily 03:30", Job().When.En); Assert.Equal(exe, Job().Program, ignoreCase: true);
            Startup.Set(Job(), false); Assert.False(Job().On); Startup.Set(Job(), true); Assert.True(Job().On);
        }
        finally { Run.Program(tasks, new[] { "/delete", "/f", "/tn", @"Example\Job" }); Remover.Remove(folder); }
    }
}

public class AwakeTests
{
    static (uint?, uint?) Lid => (LidAwake.LidAction(true), LidAwake.LidAction(false));
    static void Force(uint v) { var s = Native.ActiveScheme()!.Value; var g = new Guid("4f971e89-eebd-4455-a8de-9e59040e7347"); var l = new Guid("5ca83367-6e45-459f-a27b-476b1d01c936"); Native.WritePower(s, g, l, true, v); Native.WritePower(s, g, l, false, v); Native.PowerSetActiveScheme(IntPtr.Zero, ref s); }
    static bool Once { get { using var k = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\RunOnce"); return k?.GetValue(Shared.Name) != null; } }

    [Fact] public void TheLidSettingGoesBackWhenItIsTurnedOff()
    {
        var was = Lid; if (was.Item1 == null) return;  // this Windows has no lid setting
        Force(1);
        try
        {
            Assert.Null(LidAwake.TurnOn(null, App)); Assert.Equal((0u, 0u), Lid); Assert.True(Once); Assert.False(LidAwake.Orphaned);
            Assert.Contains("WinCrew", Switch.IsAdmin ? Run.Program(Paths.Windows + @"\System32\powercfg.exe", new[] { "/requests" }).Out : "WinCrew");
            LidAwake.Restore(); Assert.Equal((1u, 1u), Lid); Assert.Null(LidAwake.Current); Assert.False(Once);
        }
        finally { LidAwake.Restore(); Force(was.Item1 ?? 1); }
    }
    [Fact] public void WithoutTheSecondWinCrewNothingStaysChanged()
    {
        var was = Lid; if (was.Item1 == null) return;
        Force(1);
        try { Assert.NotNull(LidAwake.TurnOn(null, @"C:\nowhere\WinCrew.exe")); Assert.Equal((1u, 1u), Lid); Assert.Null(LidAwake.Current); Assert.False(Once); }
        finally { LidAwake.Restore(); Force(was.Item1 ?? 1); }
    }
    [Fact] public void TheLidSettingGoesBackWhenWinCrewIsGone()
    {
        var was = Lid; if (was.Item1 == null) return;
        Force(2); using var stand = Waiting();
        try
        {
            Assert.Null(LidAwake.TurnOn(DateTime.UtcNow.AddHours(1), App, stand.Id)); Assert.Equal((0u, 0u), Lid);
            Thread.Sleep(1500); Assert.Equal((0u, 0u), Lid);
            stand.Kill(); stand.WaitForExit(); Until(() => Lid == (2u, 2u), 10, "the second WinCrew puts the setting back"); Until(() => LidAwake.Current == null, 5, "and forgets it");
        }
        finally { LidAwake.Restore(); Force(was.Item1 ?? 1); }
    }
    [Fact] public void ARecordThatAnotherProgramHoldsIsNotLost()
    {
        var was = Lid; if (was.Item1 == null) return;
        Force(2); using var stand = Waiting();
        try
        {
            Assert.Null(LidAwake.TurnOn(DateTime.UtcNow.AddHours(1), App, stand.Id)); Assert.Equal((0u, 0u), Lid);
            using (new FileStream(LidAwake.File, FileMode.Open, FileAccess.Read, FileShare.None))
            {
                // Turning it on again would write down "does nothing" as what was there before
                Assert.NotNull(LidAwake.TurnOn(null, App)); Assert.False(LidAwake.Restore());
                stand.Kill(); stand.WaitForExit(); Thread.Sleep(3000); Assert.Equal((0u, 0u), Lid);
            }
            Until(() => Lid == (2u, 2u), 20, "the second WinCrew puts the setting back once it can read"); Until(() => !File.Exists(LidAwake.File), 5, "and forgets it");
        }
        finally { LidAwake.Restore(); Force(was.Item1 ?? 1); }
    }
    [Fact] public void WhatSomebodyChangedMeanwhileStays()
    {
        var was = Lid; if (was.Item1 == null) return;
        Force(1); try { Assert.Null(LidAwake.TurnOn(null, App)); Force(3); LidAwake.Restore(); Assert.Equal((3u, 3u), Lid); } finally { LidAwake.Restore(); Force(was.Item1 ?? 1); }
    }
}
