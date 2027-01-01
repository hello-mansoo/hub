using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Threading;

namespace Crew;

/// <summary>WinCrew --cost: does everything WinCrew does, over and over, and writes down what each costs the PC and whether anything piles up.
/// Nothing is made up here: the real programs, the real disk. It deletes only files it has made itself.</summary>
public static class Cost
{
    [DllImport("user32")] static extern int GetGuiResources(IntPtr p, int kind);
    [DllImport("kernel32")] static extern bool GetProcessIoCounters(IntPtr p, out Io io);
    [DllImport("kernel32")] static extern IntPtr VirtualAlloc(IntPtr at, IntPtr n, uint kind, uint how);
    [DllImport("kernel32")] static extern bool ReadFile(Microsoft.Win32.SafeHandles.SafeFileHandle f, IntPtr to, int n, out int got, ref NativeOverlapped at);
    struct Io { public ulong Reads, Writes, Others, Read, Written, Other; }
    struct State { public double Cpu; public long Memory, Disk, Kept; public int Handles, Gdi, User, Threads, Spare; }

    static readonly Process me = Process.GetCurrentProcess();
    static double Cpu() { me.Refresh(); return me.TotalProcessorTime.TotalMilliseconds; }
    [DllImport("ntdll")] static extern int NtQueryInformationThread(IntPtr thread, int kind, out IntPtr value, int size, IntPtr got);
    [DllImport("kernel32")] static extern IntPtr OpenThread(uint access, bool inherit, int id);
    [DllImport("kernel32")] static extern bool CloseHandle(IntPtr h);
    /// <summary>Whose threads there are: the file their work begins in, what they wait for, and for how long they have been there</summary>
    static string Threads()
    {
        ThreadPool.GetMaxThreads(out int most, out int mostIo); ThreadPool.GetAvailableThreads(out int free, out int freeIo);
        return $"    pool at work {most - free} + {mostIo - freeIo}\n" + string.Join("\n", Each().GroupBy(x => x).OrderByDescending(g => g.Count()).Select(g => $"    {g.Count()} × {g.Key}"));
    }
    /// <summary>A thread of the pool that Windows itself keeps in every program, with nothing to do. Windows lets it go when it likes.</summary>
    static bool Spare(string thread) => thread.StartsWith("ntdll.dll, waits: EventPairLow");
    static List<string> Each()
    {
        me.Refresh(); var files = me.Modules.Cast<ProcessModule>().ToList();
        string One(ProcessThread t)
        {
            try
            {
                IntPtr at = IntPtr.Zero, h = OpenThread(0x40, false, t.Id); if (h != IntPtr.Zero) { NtQueryInformationThread(h, 9, out at, IntPtr.Size, IntPtr.Zero); CloseHandle(h); }
                string file = files.FirstOrDefault(f => (long)at >= (long)f.BaseAddress && (long)at < (long)f.BaseAddress + f.ModuleMemorySize)?.ModuleName ?? "?";
                return $"{file}, {(t.ThreadState == System.Diagnostics.ThreadState.Wait ? "waits: " + t.WaitReason : t.ThreadState.ToString())}, {(DateTime.Now - t.StartTime).TotalMinutes:0} min";
            }
            catch (Exception) { return "gone"; }
        }
        return me.Threads.Cast<ProcessThread>().Select(One).ToList();
    }
    static State Now(bool clean = false)
    {
        if (clean) { GC.Collect(); GC.WaitForPendingFinalizers(); GC.Collect(); }
        me.Refresh(); GetProcessIoCounters(me.Handle, out var io);
        long kept = new DirectoryInfo(Paths.Support).EnumerateFiles("*", SearchOption.AllDirectories).Sum(f => f.Length);
        var threads = clean ? Each() : new List<string>(); int spare = threads.Count(Spare);
        return new State { Cpu = me.TotalProcessorTime.TotalMilliseconds, Memory = me.PrivateMemorySize64, Disk = (long)(io.Read + io.Written), Kept = kept, Handles = me.HandleCount, Gdi = GetGuiResources(me.Handle, 0), User = GetGuiResources(me.Handle, 1), Threads = threads.Count - spare, Spare = spare };
    }

    /// <summary>How long the screen stood still, and how long another program waits for one 4 KB piece of the disk</summary>
    sealed class Watch
    {
        public double Pause, Disk; public volatile bool Quiet; volatile bool run = true; double last; readonly Stopwatch w = Stopwatch.StartNew();
        public Watch()
        {
            var t = new DispatcherTimer(DispatcherPriority.Input) { Interval = TimeSpan.FromMilliseconds(30) };
            t.Tick += (_, _) => { double now = w.Elapsed.TotalMilliseconds; Pause = Math.Max(Pause, now - last - 30); last = now; if (!run) t.Stop(); }; t.Start(); timer = t;
            new Thread(() =>
            {
                string file = Environment.GetFolderPath(Environment.SpecialFolder.System) + @"\shell32.dll"; long pieces = new FileInfo(file).Length / 4096; var any = new Random(7);
                using var f = Native.CreateFile(file, 0x80000000, Native.ShareAll, IntPtr.Zero, Native.OpenExisting, 0x20000000, IntPtr.Zero);  // FILE_FLAG_NO_BUFFERING
                IntPtr to = VirtualAlloc(IntPtr.Zero, (IntPtr)4096, 0x3000, 4);
                while (run) { if (Quiet) { Thread.Sleep(200); continue; } var at = new NativeOverlapped(); long o = (long)(any.NextDouble() * pieces) * 4096; at.OffsetLow = (int)o; at.OffsetHigh = (int)(o >> 32); var s = Stopwatch.StartNew(); if (!ReadFile(f, to, 4096, out _, ref at)) break; Disk = Math.Max(Disk, s.Elapsed.TotalMilliseconds); Thread.Sleep(30); }
            }) { IsBackground = true }.Start();
        }
        readonly DispatcherTimer timer;
        /// <summary>The watching costs something itself (a look at the screen and one at the disk every 30 ms): none of it while nothing should happen</summary>
        public void Rest(bool on) { Quiet = on; if (on) timer.Stop(); else timer.Start(); Again(); }
        public void Again() { Pause = Disk = 0; last = w.Elapsed.TotalMilliseconds; }
        public void End() => run = false;
    }

    public static async void Run(Shell s)
    {
        int bad = 0; double most = 500; var say = new StreamWriter(Console.OpenStandardOutput()) { AutoFlush = true }; var m = s.Model; var watch = new Watch();
        void Say(string name, bool ok) { say.WriteLine((ok ? "✔ " : "✘ ") + name); if (!ok) bad++; }
        Task Idle() => Application.Current.Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ContextIdle).Task;
        async Task Case(string name, int times, Func<int, Task> act, double share = double.MaxValue, bool once = false)
        {
            await Idle(); watch.Again(); var a = Now(); var w = Stopwatch.StartNew();
            // The screen gets its turn after each one. Without that a thousand in a row count as one long pause, or, when the clock of the watch comes too late, as none.
            for (int i = 0; i < times; i++) { await act(i); await Dispatcher.Yield(DispatcherPriority.Background); }
            await Idle(); double took = w.Elapsed.TotalMilliseconds; var b = Now(); double cpu = b.Cpu - a.Cpu;
            // What goes on for ever is there the second time too; something that Windows had it finish is not. The second time counts.
            if (cpu / took >= share && !once) { say.WriteLine($"    {cpu:0} ms of processor in {took / 1000:0} s. Once more:"); await Case(name, times, act, share, true); return; }
            Say($"{name,-46} ×{times,-5} each {took / times,7:0.0} ms, processor {cpu / times,7:0.0} ms | longest pause of the screen {watch.Pause,4:0} ms, of the disk for others {watch.Disk,4:0} ms | disk {(b.Disk - a.Disk) >> 20} MB", (watch.Pause < most || watch.Disk > 200) && cpu / took < share);
        }
        // The very first time, programs load what they need from the disk. And a screen that waits for a disk which keeps everybody waiting is the disk, not WinCrew.
        string place = Path.GetTempPath() + @"wincrew-cost";
        try
        {
            say.WriteLine($"Windows {SelfCheck.System}, {Environment.ProcessorCount} processors, {Native.MemoryGB} GB of memory");
            watch.Again(); await Task.Delay(5000); say.WriteLine($"  this PC by itself, 5 s: longest pause of the screen {watch.Pause:0} ms, of the disk {watch.Disk:0} ms");
            m.Prefs.Watch = true; m.Prefs.TurnedOff.Add(@"C:\nothing\here.exe");  // so that the clock has its full work to do
            async Task All(bool real)
            {
                int N(int n) => real ? n : Math.Max(1, n / 50); most = real ? 500 : 5000;
                if (real) { await Task.Delay(3000); watch.Rest(true); await Case("closed and left alone for 15 s", 1, _ => Task.Delay(15_000), share: 0.004); watch.Rest(false); }
                await Case("the ten-minute clock: a month of it", N(4320), _ => m.Clock());
                await Case("charger and battery messages", N(1000), _ => { m.PowerChanged(null); return Task.CompletedTask; });
                await Case("the picture beside the clock", N(1000), i => { s.Tray.Show(true, i % 2 == 0, "WinCrew " + i); return Task.CompletedTask; });
                await Case("the panel: open, close", N(50), async _ => { s.TogglePanel(); await Idle(); await Task.Delay(50); s.TogglePanel(); await Task.Delay(320); });
                await Case("the window: open, close", N(30), async _ => { s.ShowWindow(); await Idle(); await Task.Delay(50); s.Window?.Close(); await Idle(); });
                s.ShowWindow(); await Task.Delay(2500);
                await Case("the window: from page to page", N(300), async i => { m.Page = (Page)(i % 6); m.Draw(); await Idle(); });
                await Case("what starts by itself", N(50), _ => Task.Run(() => { Startup.Read(); }));
                await Case("which programs use the battery (looks twice)", N(50), _ => Task.Run(() => { Programs.Use(0.1); }));
                m.UsesAt = DateTime.MinValue; m.Go(Page.Battery); for (int i = 0; i < 400 && (m.Looking || m.UsesAt == DateTime.MinValue); i++) await Task.Delay(50);
                Say("the battery page shows the last 2 seconds, not what was counted before", (DateTime.UtcNow - m.UsesAt).TotalSeconds < 5);
                await Case("is there a new version", N(50), async _ => { try { await Task.Run(Updates.Latest); } catch (Exception) { } });
                await Case("writing an error down", N(1000), i => { Problems.Note("cost", "line " + i); return Task.CompletedTask; });
                await Case("making a report", N(50), _ => { Problems.Write(new("x", "x"), "y"); return Task.CompletedTask; });
                await Case("deleting 10,000 files in 500 folders", 1, async _ =>
                {
                    await Task.Run(() => { for (int d = 0; d < 500; d++) { string p = $@"{place}\node_modules\p{d % 25}\lib{d}"; Directory.CreateDirectory(p); for (int f = 0; f < 20; f++) File.WriteAllText($@"{p}\{f}.js", "module.exports = 1"); } });
                    watch.Again(); await Work.Quietly(() => Remover.Remove(place + @"\node_modules"));
                });
                TreeWalker? w = null; DiskReport? r = null;
                await Case(real ? "measuring the whole disk, up to 45 s" : "measuring the disk for 5 s", 1, async _ => { w = Scanner.Full(); var t = Task.Run(() => r = Scanner.Report(w, Surroundings.Here(), new List<string>())); await Task.WhenAny(t, Task.Delay(real ? 45_000 : 5_000)); w.Cancel(); await t; });
                say.WriteLine($"    {w!.FoldersSoFar} folders");
                s.Window?.Close();
                // The measuring that WinCrew began by itself when its window opened
                m.Ending(); for (int i = 0; i < 300 && m.Progress != null; i++) await Task.Delay(200);
                if (m.Progress != null) Say("the measuring ends when it is stopped", false);
                // As a person does it: an idle project, the button, and what WinCrew does afterwards
                string project = Paths.Home + @"\wincrew-cost-project", modules = project + @"\node_modules";
                await Task.Run(() =>
                {
                    for (int d = 0; d < 50; d++) { string p = $@"{modules}\lib{d}"; Directory.CreateDirectory(p); for (int f = 0; f < 20; f++) File.WriteAllBytes($@"{p}\{f}.js", new byte[4096]); }
                    foreach (string f in new[] { "package.json", "package-lock.json" }) File.WriteAllText(project + @"\" + f, "{}");
                    var t = DateTime.UtcNow.AddDays(-90); var top = new DirectoryInfo(project); foreach (var f in top.GetFileSystemInfos("*", SearchOption.AllDirectories)) { f.CreationTimeUtc = t; f.LastWriteTimeUtc = t; } top.CreationTimeUtc = t; top.LastWriteTimeUtc = t;
                });
                var item = new DiskItem { Id = "cost", Title = new Words("cost"), Act = Act.Remove, Paths = { modules }, Places = { modules }, Bytes = 4_096_000 };
                m.Report ??= new DiskReport { At = DateTime.UtcNow, Total = Volume.Now().Total, Free = Volume.Now().Free }; m.Report.Items.Add(item); m.Outcome = null;
                await Case("pressing Delete, and the 3 s after it", 1, async _ => { m.Clean(new() { item }); for (int i = 0; i < 3000 && m.Outcome == null; i++) await Task.Delay(20); await Task.Delay(3000); });
                if (Directory.Exists(modules) || m.Outcome?.Results[0].Ok != true || m.Report.Items.Contains(item)) Say("what was deleted is gone and no longer in the list: " + m.Outcome?.Results[0].Message.En, false);
                if (m.Progress != null) Say("the whole disk is not measured again after a delete", false);
                Directory.Delete(project, true);
                await Task.Delay(3500);
            }
            // Once in small, so that everything is loaded; what comes on top of that in the long run is what piles up
            say.WriteLine("-- once, to have everything loaded"); await All(false); await Task.Delay(2000); var first = Now(true); string threads = Threads();
            say.WriteLine("-- and now in earnest"); await All(true); await Task.Delay(2000); var then = Now(true);

            say.WriteLine("-- what piled up");
            // Windows lets threads that helped with the work go after some idle seconds. One that is forgotten would stay.
            if (then.Threads - first.Threads >= 5) { int now = then.Threads; await Task.Delay(40_000); then = Now(true); say.WriteLine($"  threads right after the work {now}, 40 s later {then.Threads}"); if (then.Threads - first.Threads >= 5) say.WriteLine("  before:\n" + threads + "\n  now:\n" + Threads()); }
            Say($"memory {first.Memory >> 20} → {then.Memory >> 20} MB", then.Memory - first.Memory < 40 << 20);
            Say($"handles {first.Handles} → {then.Handles}, threads {first.Threads} → {then.Threads}, and idle ones in the pool of Windows {first.Spare} → {then.Spare}", then.Handles - first.Handles < 80 && then.Threads - first.Threads < 5 && then.Spare < 60);
            Say($"pictures and brushes {first.Gdi} → {then.Gdi}, windows {first.User} → {then.User}", then.Gdi - first.Gdi < 30 && then.User - first.User < 30);
            Say($"files of its own on the disk {first.Kept >> 10} → {then.Kept >> 10} KB", then.Kept < 5 << 20);
            Say("nothing left of the files it made", !Directory.Exists(place + @"\node_modules"));

            // A page that cannot be drawn: WinCrew must not go round in circles
            double before = Cpu(); int drawn = 0; var broken = new Sheet(() => { drawn++; throw new InvalidOperationException("made on purpose"); }, m) { Width = 200, Height = 100 };
            try { broken.Show(); } catch (InvalidOperationException) { }
            for (int i = 0; i < 6; i++) { m.Draw(); await Task.Delay(500); }
            Say($"a page that cannot be drawn: tried {drawn} times in 3 s, {Cpu() - before:0} ms of processor", drawn < 15 && Cpu() - before < 3000);
            broken.Close();
        }
        catch (Exception x) { Say(x.ToString(), false); }
        finally { m.Prefs.TurnedOff.Remove(@"C:\nothing\here.exe"); m.Save(); try { if (Directory.Exists(place)) Directory.Delete(place, true); if (Directory.Exists(Paths.Home + @"\wincrew-cost-project")) Directory.Delete(Paths.Home + @"\wincrew-cost-project", true); } catch (Exception) { } }
        watch.End(); s.Tray.Dispose(); Environment.Exit(bad == 0 ? 0 : 1);
    }
}
