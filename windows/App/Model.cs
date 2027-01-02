using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Threading;

namespace Crew;

public enum Page { Home, Disk, Battery, Awake, Programs, Settings }

/// <summary>What is remembered between two starts</summary>
public sealed class Prefs
{
    public List<string>? Kept { get; set; }
    public List<string> LeftOut { get; set; } = new();
    /// <summary>Rows a person unticked although their rule ticks them</summary>
    public List<string> Unticked { get; set; } = new();
    public double Hours { get; set; }
    public int Floor { get; set; } = 20;
    public bool DarkOnClose { get; set; } = true;
    public bool ShowIcon { get; set; } = true;
    public bool? English { get; set; }
    public string? CheckedSystem { get; set; }
    /// <summary>The newest version, as of the last look</summary>
    public string? Newest { get; set; }
    /// <summary>The version the person was told about</summary>
    public string? ToldNew { get; set; }
    public bool TellNew { get; set; } = true;
    /// <summary>Say so when a program that was turned off runs again</summary>
    public bool Watch { get; set; } = true;
    /// <summary>Turned off here (program files); running anyway means something started them</summary>
    public List<string> TurnedOff { get; set; } = new();
    public double Width { get; set; } = 1040;
    public double Height { get; set; } = 740;
}

/// <summary>Everything the screens show and do. Lives on the thread of the screens; long work goes to another one.</summary>
public sealed class Model
{
    public readonly bool Demo;
    public readonly Prefs Prefs;
    readonly string self;
    readonly Dispatcher ui = Dispatcher.CurrentDispatcher;

    public Page Page = Page.Home;
    public Tier Tier = Tier.Safe;
    public bool ShowParts;
    // disk
    public DiskReport? Report;
    public double? Progress;
    public HashSet<string> Ticked = new();
    public readonly HashSet<string> Kept, LeftOut;
    public bool Confirming;
    DateTime asked;
    public void Ask()
    {
        // All that is in the bin goes, so the question gives its size of this moment
        if (!Demo && Chosen.Any(i => i.Act == Crew.Act.EmptyBin) && Catalog.Bin(Native.RecycleBin(Path.GetPathRoot(Paths.Home))) is { } bin) Report!.Settle(new List<Gone>(), Free, bin);
        Confirming = true; asked = DateTime.UtcNow; Draw();
    }
    /// <summary>How many of the chosen things are done, for the line that says so</summary>
    public int CleanStep, CleanTotal;
    public Words? Cleaning;
    public CleanSummary? Outcome;
    public HashSet<string> Running = new(StringComparer.OrdinalIgnoreCase);
    public long Swap;
    /// <summary>Rows that show their pieces</summary>
    public readonly HashSet<string> Unfolded = new();
    public readonly HashSet<string> OpenParts = new();
    // awake
    public PowerState Power;
    public bool LidOn, AwakeBusy, ScreenOn;
    public string? AwakeNote;
    public DateTime? Until;
    // battery
    public List<ProgramUse> Uses = new();
    public bool Looking, ByDay, AllUses, AllStarters;
    public string? Turning;
    public Words? TurnNote;
    public readonly Dictionary<string, DateTime> Visits = new();
    /// <summary>A question that waits for an answer: what it asks, what the button says, what it does</summary>
    public (string Title, string Text, string Yes, Action Do)? Question;
    // programs
    public List<Starter> Starters = new();
    public List<Tool> Tools = new();
    public Dictionary<string, bool> ToolOn = new();
    public List<string> ToolProblems = new();
    public string? ProgramNote;
    // problems
    public sealed class Trouble { public Words Topic = new Words(""); public string Text = ""; public bool Crash; }
    public enum Told { None, Opened, Copied }
    public Trouble? Wrong;
    public Told Reported;
    // new versions
    public enum UpdateStep { Idle, Looking, Current, Fetching, Failed, Updated }
    public UpdateStep Updating;
    public string? UpdateProblem;
    DateTime? triedForNew;
    /// <summary>Is a window or the panel open?</summary>
    public Func<bool> Watched = () => false;
    // settings
    public bool AtLogin, Checking;
    public List<Check> Checks = new();

    /// <summary>Draw everything again; only the line of the measuring; the icon; a message from the notification area</summary>
    public event Action? Changed, Progressed, IconChanged;
    public Action<string, string> Tell = (_, _) => { };

    readonly ScreenAwake screen = new();
    TreeWalker? walker;
    DispatcherTimer? end;
    bool lidClosed;
    string ReportFile => Paths.Support + @"\report.json";
    string PrefsFile => Paths.Support + @"\settings.json";

    public Model(string self, bool demo = false)
    {
        this.self = self; Demo = demo;
        Prefs = demo ? new Prefs { English = Words.English } : Json.Read<Prefs>(PrefsFile, 40) ?? new Prefs();
        if (Prefs.English is { } e) Words.English = e;
        Kept = new(Prefs.Kept ?? Catalog.KeptAtFirst.ToList()); LeftOut = new(Prefs.LeftOut);
        if (demo) { Crew.Demo.Fill(this); return; }
        // The first start remembers the version, so that the next one is noticed
        if (Prefs.CheckedSystem == null) { Prefs.CheckedSystem = SelfCheck.System; Save(); }
        // An earlier WinCrew ended without putting the lid setting back
        if (LidAwake.Orphaned) LidAwake.Restore();
        if (Json.Read<DiskReport>(ReportFile) is { } old) Take(old);
        AtLogin = Startup.OpensAtLogin;
        if (Problems.Crash() is { } c) Wrong = new Trouble { Topic = new Words("갑자기 꺼짐", "Crash"), Text = c, Crash = true };
        Tick();
    }

    public void Draw() => Changed?.Invoke();
    public void Save()
    {
        if (Demo) return;
        Prefs.Kept = Kept.ToList(); Prefs.LeftOut = LeftOut.ToList();
        try { Json.Write(PrefsFile, Prefs); } catch (Exception) { }
    }
    /// <summary>Small changes of what is on the screen: change, remember, draw</summary>
    public void Set(Action change) { change(); Save(); Draw(); }

    // ------------------------------------------------------------ disk

    /// <summary>Free bytes now, without measuring anything</summary>
    public long Free => Demo ? Report?.Free ?? 0 : Volume.Now().Free;
    public List<DiskItem> Items(Tier tier) => Report?.Of(tier) ?? new();
    public bool Open(DiskItem i) => Running.Overlaps(i.CloseFirst);
    public bool Blocked(DiskItem i) => i.Busy != null || Open(i);
    public List<DiskItem> Chosen => ChosenOf(Tier == Tier.Review && Page == Page.Disk ? Tier.Review : Tier.Safe);
    public List<DiskItem> ChosenSafe => ChosenOf(Tier.Safe);
    List<DiskItem> ChosenOf(Tier tier) => Items(tier).Where(i => Ticked.Contains(i.Id) && !Blocked(i)).Select(i => i.Without(LeftOut)).Where(i => i != null).ToList()!;
    public bool IsOn(Piece p, DiskItem of) => Ticked.Contains(of.Id) && !LeftOut.Contains(p.Id);

    /// <summary>Opened by a person: what it shows should be from today</summary>
    public void Appeared()
    {
        if (Demo) return;
        Running = Crew.Programs.RunningFiles();
        // News of a while ago would stand where the button belongs
        if (Outcome is { } o && (DateTime.UtcNow - o.At).TotalSeconds > 60) Outcome = null;
        Tick(); RefreshPrograms(); LookAtUse(); LookForNew(); Draw();
        // Measuring reads a million names. On battery a person decides when to do it again.
        // What could not be measured is not tried again with every opening, but an hour later, or when a person asks.
        if ((Report == null || Report.Partial || (DateTime.UtcNow - Report.At).TotalDays > 1 && !Power.OnBattery) && (DateTime.UtcNow - triedToMeasure).TotalHours > 1) Scan();
    }

    DateTime triedToMeasure;
    public async void Scan()
    {
        if (Progress != null || Demo) return;
        Progress = 0; triedToMeasure = DateTime.UtcNow; Draw();
        bool first = Report == null; var kept = Kept.ToList();
        var w = walker = await Task.Run(() => Scanner.Full()); double used = Math.Max(1, Volume.Now() is var v ? v.Total - v.Free : 1);
        var watch = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(500) };
        watch.Tick += (_, _) => { Progress = Math.Min(0.97, w.BytesSoFar / used); Progressed?.Invoke(); };
        watch.Start();
        try
        {
            var around = await Task.Run(() => { Remover.Continue(new DeleteRules()); return Surroundings.Here(); });
            if (first) Take(await Task.Run(() => Scanner.Report(Scanner.Quick(), around, kept, true)));
            var r = await Task.Run(() => Scanner.Report(w, around, kept));
            Progress = null; Take(r); deletedMeanwhile.Clear();
            SaveReport();
        }
        catch (Exception x) { Log(x); }
        finally { watch.Stop(); walker = null; Progress = null; Draw(); await Task.Run(GC.Collect); }
    }

    /// <summary>Put into words here, where nobody changes it meanwhile</summary>
    void SaveReport() { try { Json.Write(ReportFile, Report!); } catch (Exception x) { Log(x); } }
    /// <summary>Deleted while the disk was being measured: the result may still have it</summary>
    readonly List<(List<Gone> Gone, DiskItem? Bin)> deletedMeanwhile = new();

    void Take(DiskReport r)
    {
        foreach (var (gone, bin) in deletedMeanwhile) r.Settle(gone, r.Free, bin);
        r.Pin(Kept); Ticked = r.Ticks(Report, Ticked, Prefs.Unticked);
        // A question that stands on the screen was about the list before this one
        Confirming = false;
        Report = r; Running = Crew.Programs.RunningFiles(); Swap = Catalog.Swap(Paths.Home);
        Draw(); IconChanged?.Invoke();
    }

    /// <summary>Some of it ticked → all of it → nothing</summary>
    public void Toggle(DiskItem i)
    {
        Outcome = null;
        var some = i.Pieces.Where(p => LeftOut.Contains(p.Id)).Select(p => p.Id).ToList();
        Prefs.Unticked.Remove(i.Id);
        if (!Ticked.Contains(i.Id)) { Ticked.Add(i.Id); if (some.Count == i.Pieces.Count) LeftOut.ExceptWith(some); }
        else if (some.Count == 0) { Ticked.Remove(i.Id); Prefs.Unticked.Add(i.Id); }
        else LeftOut.ExceptWith(some);
        Save(); Draw();
    }
    public void Toggle(Piece p, DiskItem of)
    {
        Outcome = null;
        if (IsOn(p, of)) LeftOut.Add(p.Id);
        else if (Ticked.Contains(of.Id)) LeftOut.Remove(p.Id);
        else { LeftOut.UnionWith(of.Pieces.Select(x => x.Id)); LeftOut.Remove(p.Id); Ticked.Add(of.Id); Prefs.Unticked.Remove(of.Id); }
        if (of.Without(LeftOut) == null) { Ticked.Remove(of.Id); Prefs.Unticked.Add(of.Id); }
        Save(); Draw();
    }
    /// <summary>The pin: keep it from now on, or let it go again</summary>
    public void Pin(DiskItem i)
    {
        if (i.Tier == Tier.Keep) { Kept.Remove(i.Id); i.Tier = Tier.Safe; } else { Kept.Add(i.Id); i.Tier = Tier.Keep; Ticked.Remove(i.Id); }
        Save(); Draw();
    }

    public async void Clean(List<DiskItem> items)
    {
        // The second press of a double click is not an answer
        if (Confirming && (DateTime.UtcNow - asked).TotalMilliseconds < 350) return;
        Confirming = false;
        if (Cleaning != null || items.Count == 0) return;
        Cleaning = items[0].Title; Outcome = null; CleanStep = 1; CleanTotal = items.Count; Draw();
        if (Demo) { await Task.Delay(1200); Crew.Demo.Finish(this, items); return; }
        var s = await Work.Quietly(() => new Cleaner(log: Paths.Support + @"\cleanup-log.jsonl").Clean(items, i => ui.BeginInvoke(new Action(() => { Cleaning = i.Title; CleanStep = items.FindIndex(x => x.Id == i.Id) + 1; Draw(); }))));
        var (left, full) = await Work.Quietly(() => (Gone.Look(items, s), items.Any(i => i.Act == Crew.Act.Recycle) ? Catalog.Bin(Native.RecycleBin(Path.GetPathRoot(Paths.Home))) : null));
        Cleaning = null; Outcome = s;
        if (s.Results.FirstOrDefault(r => r.Message.En.Contains("could not be")) is { } stayed) Fail(new Words("디스크 정리", "Clean up"), $"{stayed.Title.Text}: {stayed.Message.Text}");
        // Only what was deleted is looked at again. Measuring everything after each delete would be minutes of work for numbers that are known.
        Report!.Settle(left, s.FreeAfter, full); Ticked = Report!.TicksAfter(Ticked, full != null); if (Progress != null) deletedMeanwhile.Add((left, full));
        Draw(); IconChanged?.Invoke(); SaveReport();
    }

    public void Reveal(IEnumerable<string> paths)
    {
        if (Demo) return;
        string p = paths.First();
        if (p.StartsWith("shell:")) Go(p);
        else if (File.Exists(p) || Directory.Exists(p)) Process.Start(Paths.Windows + @"\explorer.exe", $"/select,\"{p}\"")?.Dispose();
    }
    public async void Quit(DiskItem i)
    {
        if (Demo) { Running.ExceptWith(i.CloseFirst); Draw(); return; }
        var said = await Task.Run(() => { var all = Crew.Programs.ByProgram(Crew.Programs.Read()); return all.Where(u => u.Files.Any(f => i.CloseFirst.Contains(Paths.Name(f), StringComparer.OrdinalIgnoreCase))).Select(Crew.Programs.Close).FirstOrDefault(w => w != null); });
        Running = Crew.Programs.RunningFiles(); ProgramNote = said?.Text; Draw();
    }

    // ------------------------------------------------------------ awake

    /// <param name="limit">The time or the battery ended it, not the person</param>
    public async void SetLid(bool on, bool limit = false)
    {
        if (AwakeBusy) return;
        AwakeNote = null;
        DateTime? until = on && Prefs.Hours > 0 ? DateTime.UtcNow.AddHours(Prefs.Hours) : null;
        if (Demo) { LidOn = on; Until = until; Draw(); IconChanged?.Invoke(); return; }
        AwakeBusy = true; Draw();
        var failure = await Task.Run(() => { try { return on ? LidAwake.TurnOn(until, self) : LidAwake.Restore() ? null : new Words("윈도우가 설정을 되돌리지 못했습니다. 한 번 더 꺼 보세요", "Windows did not take the setting back. Turn it off once more"); } catch (Exception x) { return new Words(x.Message); } });
        AwakeBusy = false; if (failure != null || !limit) AwakeNote = failure?.Text; if (failure != null) Fail(new Words("깨어 있기", "Stay awake"), failure.Text); LidOn = failure == null ? on : LidAwake.Current != null; Until = !LidOn ? null : on ? until : Until;  // not taken back yet: the end stays, for the next try
        // The lid was closed long ago, so Windows would not notice it any more
        if (limit && !LidOn && lidClosed && LidAwake.LidAction(!Power.OnBattery) is { } act and (1 or 2)) Native.Rest(act == 2);
        Plan(); Draw(); IconChanged?.Invoke();
    }
    public void SetHours(double hours)
    {
        Prefs.Hours = hours;
        if (LidOn) { Until = hours > 0 ? DateTime.UtcNow.AddHours(hours) : null; if (!Demo) LidAwake.Change(Until); Plan(); }
        Save(); Draw();
    }
    public void SetScreen(bool on) { if (!Demo) screen.Set(on); ScreenOn = Demo ? on : screen.On; Draw(); IconChanged?.Invoke(); }

    /// <summary>One clock for the end, only while there is one. When Windows did not take the setting back, it is tried again every ten minutes, never at once.</summary>
    void Plan()
    {
        end?.Stop(); end = null;
        if (!LidOn || Until is not { } at || Demo) return;
        end = new DispatcherTimer { Interval = at > DateTime.UtcNow ? at - DateTime.UtcNow + TimeSpan.FromSeconds(1) : TimeSpan.FromMinutes(10) };
        end.Tick += (_, _) => Tick(); end.Start();
    }

    /// <summary>Windows says that the lid, the plug or the battery changed</summary>
    public void PowerChanged(bool? closed)
    {
        bool was = lidClosed; lidClosed = closed ?? lidClosed;
        Tick();
        // The lid is shut and the PC stays up: the screen behind it may rest. A newer PC would fall asleep with its screen, so there it is left to Windows.
        if (lidClosed && !was && LidOn && Prefs.DarkOnClose && !Native.PowerCapabilities().Modern)
            Native.SendMessageTimeout((IntPtr)0xFFFF, 0x112, (IntPtr)0xF170, (IntPtr)2, 2, 500, out _);  // WM_SYSCOMMAND, SC_MONITORPOWER, off
        Draw();
    }

    public void Tick()
    {
        if (Demo) return;
        Power = PowerState.Read(lidClosed);
        if (!LidOn || AwakeBusy) return;
        if (Until is { } at && at <= DateTime.UtcNow) { SetLid(false, true); AwakeNote = T("시간이 다 되어 껐습니다", "Turned off because the time was up"); }
        else if (Power.OnBattery && Power.Percent <= Prefs.Floor) { int p = Power.Percent ?? 0; SetLid(false, true); AwakeNote = T($"배터리가 {p}%라서 껐습니다", $"Turned off at {p}% battery"); }
    }

    /// <summary>The only clock WinCrew has. Windows joins it with others, and it takes a few milliseconds.</summary>
    public async void TenMinutes() => await Clock();
    public async Task Clock()
    {
        Tick(); IconChanged?.Invoke(); LookForNew();
        if (!Prefs.Watch || Prefs.TurnedOff.Count == 0) return;
        var off = Prefs.TurnedOff.ToList(); var visiting = Visits.Where(v => v.Value > DateTime.UtcNow).Select(v => v.Key).ToList();
        var back = await Task.Run(() => Crew.Programs.Read().Where(p => off.Contains(p.Path, StringComparer.OrdinalIgnoreCase) && Crew.Programs.Ours(p)).Select(p => p.Path).Distinct(StringComparer.OrdinalIgnoreCase).Select(p => (Path: p, About: Crew.Programs.Describe(p))).Where(x => !visiting.Contains(Crew.Programs.Key(x.Path, x.About))).ToList());
        if (back.Count == 0) return;
        Tell(T("꺼 둔 프로그램이 다시 켜졌습니다", "A program you turned off is running again"), string.Join(", ", back.Select(x => x.About.Name).Distinct()));
    }

    // ------------------------------------------------------------ battery

    public DateTime UsesAt;
    /// <summary>A person goes to a page. The battery page says "the last 2 seconds", so what was counted when the window opened is not good enough for it.</summary>
    public void Go(Page to)
    {
        Page = to; Confirming = false; Question = null; Draw();
        if (to == Page.Battery && (DateTime.UtcNow - UsesAt).TotalSeconds > 5) LookAtUse();
    }
    public async void LookAtUse()
    {
        if (Looking || Demo) return;
        Looking = true; Draw();
        try { Uses = await Task.Run(() => Crew.Programs.WithStarters(Crew.Programs.Use(), Startup.Read())); } catch (Exception x) { Log(x); }
        UsesAt = DateTime.UtcNow; Looking = false; Draw();
    }
    /// <summary>Programs that start by themselves, or that were turned off here, the hungriest first</summary>
    public List<ProgramUse> Selfmade => Uses.Where(u => u.Starters.Count > 0 && !Known.Guarded(u) && (u.AtStart || u.Running || WasTurnedOff(u))).OrderByDescending(u => u.Cpu).ThenBy(u => u.Name).ToList();
    public bool WasTurnedOff(ProgramUse u) => u.Files.Any(f => Prefs.TurnedOff.Contains(f, StringComparer.OrdinalIgnoreCase));
    /// <summary>What a person sees in the notification area and on the first page: programs that were not asked for and use the most</summary>
    public List<ProgramUse> Hungry => Selfmade.Where(u => u.Running && u.AtStart && u.PerDay >= 1800).ToList();

    public async void Close(ProgramUse u)
    {
        if (Demo) { Uses.Remove(u); Draw(); return; }
        Turning = u.Id; TurnNote = null; Draw();
        TurnNote = await Task.Run(() => Crew.Programs.Close(u));
        Turning = null; LookAtUse();
    }
    public async void Turn(ProgramUse u, bool on, int minutes = 0)
    {
        if (Turning != null) return;
        if (Demo) { foreach (var s in u.Starters) s.On = on && minutes == 0; u.Pids = on ? new() { 1 } : new(); if (!on) { u.Cpu = 0; u.Now = 0; Prefs.TurnedOff.AddRange(u.Files); } if (minutes > 0) Visits[u.Id] = DateTime.UtcNow.AddMinutes(minutes); else Visits.Remove(u.Id); Draw(); return; }
        Turning = u.Id; TurnNote = null; Draw();
        var failure = await Task.Run(() => { try { return Crew.Switch.Do(Crew.Switch.OrderFor(u, on, minutes), self); } catch (Exception x) { return new Words(x.Message); } });
        Turning = null; TurnNote = failure == Crew.Switch.Cancelled ? null : failure; if (TurnNote is { } why) Fail(new Words("배터리", "Battery"), why.Text);
        if (failure == null || failure == Crew.Switch.StillHere)
        {
            Prefs.TurnedOff.RemoveAll(f => u.Files.Contains(f));
            if (!on || minutes > 0) Prefs.TurnedOff.AddRange(u.Files);
            if (on && minutes > 0) Visit(u, minutes); else Visits.Remove(u.Id);
            Save();
        }
        LookAtUse();
    }
    /// <summary>A service is stopped by the helper; a program of this person by WinCrew itself</summary>
    void Visit(ProgramUse u, int minutes)
    {
        var at = Visits[u.Id] = DateTime.UtcNow.AddMinutes(minutes);
        var t = new DispatcherTimer { Interval = TimeSpan.FromMinutes(minutes) };
        t.Tick += async (_, _) =>
        {
            t.Stop();
            if (!Visits.TryGetValue(u.Id, out var now) || now != at) return;
            Visits.Remove(u.Id); await Task.Run(() => Crew.Programs.Close(u)); Draw();
        };
        t.Start();
    }

    // ------------------------------------------------------------ programs

    public async void RefreshPrograms()
    {
        if (Demo) return;
        try
        {
            var (starters, found, on) = await Task.Run(() => { var f = Crew.Tools.Read(); return (Startup.Read(), f, f.Tools.Where(t => t.Status != null).ToDictionary(t => t.Id, t => Crew.Tools.IsOn(t) == true)); });
            Starters = starters; Tools = found.Tools; ToolProblems = found.Problems; ToolOn = on; AtLogin = Startup.OpensAtLogin; Draw();
        }
        catch (Exception x) { Log(x); }
    }
    public async void SetStarter(Starter s, bool on)
    {
        if (Demo) { s.On = on; Draw(); return; }
        ProgramNote = null; Turning = s.Kind + s.Id; Draw();
        var said = await Task.Run(() =>
        {
            try { if (!Startup.NeedsAdmin(s)) { Startup.Set(s, on); return null; } } catch (UnauthorizedAccessException) { } catch (Exception x) { return new Words(x.Message); }
            return Crew.Switch.Only(s, on, self);
        });
        Turning = null; ProgramNote = said == Crew.Switch.Cancelled ? null : said?.Text; if (ProgramNote is { } why) Fail(new Words("프로그램", "Programs"), why); RefreshPrograms(); Draw();
    }
    public void Launch(Starter s) => Act(() => Startup.Launch(s));
    public void SetTool(Tool t, bool on) => Act(() => { var r = Crew.Tools.Go((on ? t.Start : t.Stop)!); if (!r.Ok) throw new InvalidOperationException((r.Err.Length > 0 ? r.Err : r.Out).Trim()); });
    async void Act(Action work)
    {
        if (Demo) return;
        ProgramNote = await Task.Run(() => { try { work(); return null; } catch (Exception x) { return x.Message; } }); if (ProgramNote is { } why) Fail(new Words("프로그램", "Programs"), why);
        await Task.Delay(900); RefreshPrograms(); Draw();
    }
    /// <summary>A page, a file or a folder, with the program Windows has for it</summary>
    public void Go(string what)
    {
        if (Demo) return;
        try { Process.Start(new ProcessStartInfo(Tool.Expand(what)) { UseShellExecute = true })?.Dispose(); } catch (Exception x) { ProgramNote = x.Message; Draw(); }
    }

    // ------------------------------------------------------------ settings

    public void SetLogin(bool on) { if (!Demo) Startup.OpenAtLogin(on, self); AtLogin = on; Draw(); }
    public void SetIcon(bool on) { Prefs.ShowIcon = on; Save(); Draw(); IconChanged?.Invoke(); }
    public void SetEnglish(bool on) { Words.English = on; Prefs.English = on; Save(); Draw(); IconChanged?.Invoke(); }

    // ------------------------------------------------------------ problems

    /// <summary>Written down, and shown with a button to report it</summary>
    public void Fail(Words topic, string text)
    {
        if (Demo) return;
        Problems.Note(topic.En, text); Wrong = new Trouble { Topic = topic, Text = text }; Reported = Told.None; Draw();
    }
    /// <summary>No network is nothing to report</summary>
    void NotUpdated(Exception x) { if (x is System.Net.WebException) Problems.Note("New versions", x.Message); else Fail(new Words("새 버전", "New versions"), x.Message); }
    /// <summary>Opens a mail with everything in it; the person reads it and sends it</summary>
    public void SendReport(bool copy = false)
    {
        if (!Demo)
        {
            var m = Problems.Write(Wrong?.Topic, Wrong?.Text ?? "");
            if (!copy) try { Process.Start(new ProcessStartInfo(m.Url) { UseShellExecute = true })?.Dispose(); } catch (Exception) { copy = true; }  // no mail program here
            // Text that is copied has no limit, so it holds all the lines there are
            if (copy) { m = Problems.Write(Wrong?.Topic, Wrong?.Text ?? "", limit: 60_000); try { Clipboard.SetText(m.Subject + "\r\n\r\n" + m.Body.Replace("\n", "\r\n")); } catch (Exception x) { Log(x); } }
        }
        Reported = copy ? Told.Copied : Told.Opened; Draw();
    }

    // ------------------------------------------------------------ new versions

    public string? Newer => Prefs.Newest is { } v && Updates.Newer(v, Shared.Version) ? v : null;
    /// <summary>Asked by the person; or because WinCrew was opened or its clock came round: then at most once an hour, and silent when there is no network</summary>
    public async void LookForNew(bool asked = false)
    {
        if (Demo || Updating is UpdateStep.Looking or UpdateStep.Fetching) return;
        if (!asked && (!Prefs.TellNew || Updates.Soon(triedForNew, DateTime.UtcNow))) return;
        triedForNew = DateTime.UtcNow;
        var was = Updating; Updating = UpdateStep.Looking; if (asked) Draw();
        try { Prefs.Newest = (await Task.Run(Updates.Latest)).Version; Save(); Updating = was == UpdateStep.Updated ? was : asked && Newer == null ? UpdateStep.Current : UpdateStep.Idle; if (!asked) SayNew(); }
        catch (Exception x) { Updating = asked ? UpdateStep.Failed : was; if (asked) { UpdateProblem = x.Message; NotUpdated(x); } }
        Draw();
        // The network brought parts of Windows into memory that are of no use for the next hour
        if (!Watched()) Native.Trim();
    }
    /// <summary>Once for each version, and only when nobody is looking at WinCrew: on its screens there is a note already</summary>
    void SayNew()
    {
        if (Newer is not { } v || Prefs.ToldNew == v) return;
        Prefs.ToldNew = v; Save();
        if (!Watched()) Tell(T($"새 버전이 나왔습니다: {v}", $"A new version is out: {v}"), T("눌러서 열고 ‘업데이트’를 누르세요", "Click to open it, then press Update"));
    }
    public void ShowChanges(string v) { if (!Demo) Go(Updates.Changes(v)); }
    public async void Update()
    {
        if (Demo || Cleaning != null || Updating == UpdateStep.Fetching) return;
        Updating = UpdateStep.Fetching; Draw();
        try
        {
            // By now there may be one that is newer still
            var (version, signature) = await Task.Run(Updates.Latest); Prefs.Newest = version; Save();
            if (Newer == null) Updating = UpdateStep.Current;
            else await Task.Run(() => Updates.Start(Updates.Fetch(version, signature)));  // it asks this one to end
        }
        catch (Exception x) { Updating = UpdateStep.Failed; UpdateProblem = x.Message; NotUpdated(x); }
        Draw();
    }

    /// <summary>Windows changed since everything was last tried</summary>
    public bool SystemChanged => !Demo && Prefs.CheckedSystem is { } s && s.Split('(')[0] != SelfCheck.System.Split('(')[0];
    public async void Check()
    {
        if (Checking) return;
        Checking = true; Draw();
        try { Checks = await Task.Run(SelfCheck.Go); } catch (Exception x) { Log(x); }
        if (Checks.Where(c => c.Result == CheckResult.Bad).Select(c => $"{c.Name.Text}: {c.Note.Text}").ToList() is { Count: > 0 } bad) Fail(new Words("점검", "Check"), string.Join("\n", bad));
        Checking = false; Prefs.CheckedSystem = SelfCheck.System; Save(); Draw();
    }

    public void Ending() { walker?.Cancel(); if (!Demo) LidAwake.Restore(); }

    /// <summary>What went wrong, for somebody who wants to report it. Stays on this PC.</summary>
    public static void Log(Exception x) => Problems.Note("code", x.ToString());
}
