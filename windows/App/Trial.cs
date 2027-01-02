using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Threading;

namespace Crew;

/// <summary>WinCrew --try: the real icon, panel and window with the made-up PC, and how much they cost. --measure also measures the real disk meanwhile.</summary>
public static class Trial
{
    /// <summary>--no-icons: a Windows that is known to take none. GitHub's Windows 11 stands in the screens of the first sign-in for ever.</summary>
    static bool Icon(Shell s) => s.Tray.Shown || !Tray.Taskbar || Array.IndexOf(Environment.GetCommandLineArgs(), "--no-icons") >= 0;

    public static async void Run(Shell s, bool measure)
    {
        int bad = 0; var say = new System.IO.StreamWriter(Console.OpenStandardOutput()) { AutoFlush = true };
        void Say(string name, bool ok) { say.WriteLine((ok ? "✔ " : "✘ ") + name); if (!ok) bad++; }
        Task Rest(double seconds = 0.6) => Task.Delay((int)(seconds * 1000));
        void Send(uint what) => Native.PostMessage(s.Tray.Handle, 0x8001, IntPtr.Zero, (IntPtr)what);
        bool Real(Window? w) => w is { IsVisible: true } && new WindowInteropHelper(w).Handle is var h && Native.GetWindowRect(h, out var b) && b.Right > b.Left;
        // Windows 11 keeps a new icon behind the ^ and then does not say where it is
        string Where() => s.Tray.Place is { } b ? $" ({b.Left}, {b.Top}, {b.Right - b.Left} wide)" : " (behind the ^)";
        var me = Process.GetCurrentProcess();
        double Cpu() { me.Refresh(); return me.TotalProcessorTime.TotalMilliseconds; }
        try
        {
            say.WriteLine($"Windows {SelfCheck.System}, {Environment.ProcessorCount} processors, drawing tier {System.Windows.Media.RenderCapability.Tier >> 16}, {(Environment.Is64BitProcess ? 64 : 32)} bit");
            var start = DateTime.Now - me.StartTime; s.ShowWindow(); await Rest(1);
            Say($"the window is open ({start.TotalMilliseconds:0} ms after the start)", Real(s.Window));
            Say(Tray.Taskbar ? "the icon is beside the clock" + Where() : "this Windows runs without a taskbar, so there is no icon", Icon(s));
            // Explorer says this when it starts; the icon must come back by itself
            Native.PostMessage(s.Tray.Handle, Native.RegisterWindowMessage("TaskbarCreated"), IntPtr.Zero, IntPtr.Zero); await Rest(0.3); Say("it is still there after Explorer started again", Icon(s));

            foreach (Page p in Enum.GetValues(typeof(Page))) { var w = s.Window!; s.Model.Page = p; double slow = 0; for (int i = 0; i < 2 && (i == 0 || slow >= 250); i++) { if (i > 0) say.WriteLine($"  {slow:0} ms. Once more:"); w.Slowest = 0; s.Model.Draw(); await Rest(0.2); w.UpdateLayout(); slow = w.Slowest; } Say($"the page {p} is drawn in {slow:0} ms", slow < 250); }
            s.Model.Page = Page.Battery; s.Model.Draw(); await Rest(0.2);
            string guard = T("끄기", "Turn off"); Say("a service has a button to turn it off", Sheet.Find(s.Window!, "Web Shield Service, " + guard) == null && Sheet.Find(s.Window!, guard) != null);

            Send(0x400); await Rest(); Say("a click on the icon opens the panel", Real(s.Panel));
            if (s.Panel is { } panel && Native.GetWindowRect(new WindowInteropHelper(panel).Handle, out var box)) { var area = SystemParameters.WorkArea; Say($"the panel is whole on the screen ({box.Left}, {box.Top}, {box.Right - box.Left} × {box.Bottom - box.Top})", box.Left >= 0 && box.Top >= 0 && box.Right - box.Left > 300 && box.Bottom - box.Top > 300); }
            Send(0x400); await Rest(); Say("the next click closes it", s.Panel is not { IsVisible: true });
            Send(0x400); await Rest(); Say("and opens it again", Real(s.Panel)); Send(0x400); await Rest();
            Send(0x7B); await Rest(); Say("a right click opens the menu", s.Menu is { IsOpen: true, Items.Count: 3 }); if (s.Menu != null) s.Menu.IsOpen = false; await Rest(0.3);
            s.Window?.Close(); await Rest(); Say("closing the window leaves WinCrew running", s.Window == null && Application.Current != null);
            s.Model.SetLid(true); s.Model.SetScreen(true); await Rest(0.3); Say($"while awake the icon says so: {s.Tray.Tip}", s.Tray.Picture.StartsWith("tray-on") && s.Tray.Tip.Split('·').Length == 3);
            s.Model.SetLid(false); s.Model.SetScreen(false); await Rest(0.3); Say("and no longer when both are off", s.Tray.Picture.StartsWith("tray-off") && !s.Tray.Tip.Contains('·'));
            s.Model.SetIcon(false); await Rest(0.3); Say("the icon can be hidden", !s.Tray.Shown);
            Native.PostMessage(s.Tray.Handle, Tray.ShowMessage, IntPtr.Zero, IntPtr.Zero); await Rest(); Say("opening the app again brings the window", Real(s.Window));
            s.Model.SetIcon(true); await Rest(0.6); Say("the icon comes back" + Where(), Icon(s));

            for (int round = 0; measure && round < 2; round++)
            {
                // The screens must stay quick while the whole disk is measured
                double worst = 0; int beats = 0, late = 0; var beat = Stopwatch.StartNew(); double last = 0;
                // A thread that does nothing but look at the clock, more urgent than the screen: when it stands still too, the whole machine does
                double stood = 0, machine = 0, doing = 0; bool on = true; string where = "";
                new Thread(() => { double was = beat.Elapsed.TotalMilliseconds; while (Volatile.Read(ref on)) { Thread.Sleep(10); double now = beat.Elapsed.TotalMilliseconds; stood = Math.Max(stood, now - was - 10); was = now; } }) { IsBackground = true, Priority = ThreadPriority.Highest }.Start();
                var clock = new DispatcherTimer(DispatcherPriority.Input) { Interval = TimeSpan.FromMilliseconds(30) }; clock.Tick += (_, _) => { double now = beat.Elapsed.TotalMilliseconds, wait = now - last - 30; if (wait > worst) { worst = wait; machine = stood; where = $"{s.Model.Page}, drawing it took {doing:0} ms"; } stood = 0; beats++; if (now - last - 30 > 100) late++; last = now; }; clock.Start();
                var walker = Scanner.Full(); var done = Task.Run(walker.Go); var watch = Stopwatch.StartNew(); int page = 0;
                while (!done.IsCompleted && watch.Elapsed.TotalSeconds < 45) { s.Model.Page = (Page)(page++ % 6); double from = beat.Elapsed.TotalMilliseconds; s.Model.Draw(); doing = beat.Elapsed.TotalMilliseconds - from; await Rest(0.25); }
                clock.Stop(); Volatile.Write(ref on, false); bool whole = done.IsCompleted; var stop = Stopwatch.StartNew(); walker.Cancel(); await Task.WhenAny(done, Task.Delay(5000));
                Say($"{(whole ? "the whole disk" : "a part of the disk")} measured in {watch.Elapsed.TotalSeconds:0} s: {walker.FoldersSoFar:N0} folders, {Format.Size(walker.BytesSoFar)}", walker.FoldersSoFar > 1000);
                // GitHub's ARM machines stand still for a second now and then, and everything in them. Then the same is done once more, and that counts.
                if (worst >= 1000 && machine > worst / 2 && round == 0) { say.WriteLine($"  the screen waited {worst:0} ms, a thread that does nothing stood still for {machine:0} ms of it: the machine did. Once more:"); continue; }
                Say($"meanwhile the screen waits {worst:0} ms at most, and more than 100 ms {late} times in {beats}", worst < 1000 && late * 50 <= beats);
                say.WriteLine($"  the longest wait was on the page {where}; a thread that does nothing stood still for {machine:0} ms of it");
                Say($"it stops {stop.ElapsedMilliseconds} ms after it is told to", done.IsCompleted); break;
            }

            s.Window?.Close(); await Rest(4);
            // Windows counts in steps of 16 ms, so waking up four times is 63 ms already: once in twenty tries on ARM. What matters is what goes on, so then it is looked at once more.
            double before, used; Stopwatch idle; int look = 0;
            do { before = Cpu(); idle = Stopwatch.StartNew(); await Task.Delay(15_000); used = Cpu() - before; if (used >= 60 && look == 0) say.WriteLine($"  closed and left alone it used {used:0} ms of processor in 15 s. Once more:"); } while (used >= 60 && look++ == 0);
            me.Refresh();
            Say($"closed and left alone it uses {used:0} ms of processor in {idle.Elapsed.TotalSeconds:0} s, and {me.WorkingSet64 >> 20} MB of memory ({me.PrivateMemorySize64 >> 20} MB its own)", used < 60);
        }
        catch (Exception x) { Say(x.ToString(), false); }
        s.Tray.Dispose(); Environment.Exit(bad == 0 ? 0 : 1);
    }
}
