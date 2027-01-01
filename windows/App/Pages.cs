using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using static Crew.UI;

namespace Crew;

/// <summary>The same pages as Pages.swift. Each is drawn from the model in one go; when the model changes, it is drawn again.</summary>
public static class Pages
{
    public static FrameworkElement Head(string title, string note, FrameworkElement? end = null)
    {
        var words = Column(4, Text(title, Display, true), Text(note, Lede, false, "muted"));
        if (end != null) end.VerticalAlignment = VerticalAlignment.Bottom;
        return Sides(12, words, end);
    }

    /// <summary>A question inside the page instead of a window on top of it</summary>
    public static FrameworkElement? Question(Model m)
    {
        if (m.Question is not { } q) return null;
        void Close() { m.Question = null; m.Draw(); }
        var no = Quiet(T("취소", "Cancel"), Close); no.IsCancel = true;
        var yes = Primary(q.Yes, () => { m.Question = null; q.Do(); m.Draw(); });
        return Box(Sides(8, Column(3, Text(q.Title, Body, true), Text(q.Text, Caption, false, "muted")), no, yes), "surface", 14, 14, "accent");
    }

    public static FrameworkElement Window(Model m, ScrollViewer scroll)
    {
        FrameworkElement Side(Page page, string icon, string name, string? count)
        {
            bool here = m.Page == page;
            var box = new Border { Height = 36, CornerRadius = new CornerRadius(9), Padding = new Thickness(10, 0, 8, 0), Background = here ? B("accentSoft") : Brushes.Transparent };
            var i = Icon(icon, 15, here ? "accentText" : "text"); i.Width = 20;
            box.Child = Sides(4, new DockPanel { Children = { i, Text(name, Body, here, here ? "accentText" : "text", false).Pad(9) } }, count == null ? null : Chip(count, here ? "accentText" : "muted", here ? "surface" : "soft"));
            var b = Press(name, box, () => { m.Page = page; m.Confirming = false; m.Question = null; scroll.ScrollToTop(); m.Draw(); }); b.Margin = new Thickness(0, 0, 0, 2);
            if (!here) { b.MouseEnter += (_, _) => box.Background = B("soft"); b.MouseLeave += (_, _) => box.Background = Brushes.Transparent; }
            return b;
        }
        var safe = m.Items(Tier.Safe); int programs = m.Tools.Count + m.Starters.Count(s => s.Kind != StarterKind.Service);
        var top = Column(0, Line(9, Alpaca("icon", 34), Text(Shared.Name, Title, true, "text", false)).Pad(8, 0, 8, 14),
            Side(Page.Home, "\uE80F", T("한눈에", "Overview"), null),
            Side(Page.Disk, "\uEDA2", T("디스크 정리", "Clean up"), safe.Count == 0 ? null : Format.Size(safe.Sum(i => i.Bytes))),
            Side(Page.Battery, "\uE83F", T("배터리", "Battery"), m.Power.Percent is { } p ? $"{p}%" : null),
            Side(Page.Awake, m.LidOn ? "\uEC32" : "\uE708", T("깨어 있기", "Stay awake"), m.LidOn || m.ScreenOn ? T("켜짐", "On") : null),
            Side(Page.Programs, "\uE71D", T("프로그램", "Programs"), programs.ToString()));
        var foot = Side(Page.Settings, "\uE713", T("설정과 점검", "Settings and check"), m.SystemChanged ? "!" : null);
        var side = new DockPanel { Width = 226, Background = B("surface"), LastChildFill = false }; DockPanel.SetDock(top, Dock.Top); DockPanel.SetDock(foot, Dock.Bottom);
        top.Margin = new Thickness(12, 18, 12, 0); foot.Margin = new Thickness(12, 0, 12, 14); side.Children.Add(top); side.Children.Add(foot);

        FrameworkElement page = m.Page switch { Page.Home => Home(m), Page.Disk => DiskViews.DiskPage(m), Page.Battery => BatteryViews.BatteryPage(m), Page.Awake => Awake(m), Page.Programs => Programs(m), _ => Settings(m) };
        if (TroubleNote(m) is { } wrong) page = Column(14, wrong, page);
        page.Margin = new Thickness(28, 24, 28, 28); page.MaxWidth = 804;
        scroll.Content = page;
        var main = new DockPanel { Background = B("bg") };
        if (DiskViews.DiskFoot(m) is { } bar) { DockPanel.SetDock(bar, Dock.Bottom); main.Children.Add(bar); }
        if (scroll.Parent is Panel old) old.Children.Remove(scroll);
        main.Children.Add(scroll);
        var edge = new Border { Width = 1, Background = B("border") };
        DockPanel.SetDock(side, Dock.Left); DockPanel.SetDock(edge, Dock.Left);
        return new DockPanel { Children = { side, edge, main } };
    }

    /// <summary>Dots behind the alpaca only, so they never run under the words (the cover of the wiki)</summary>
    sealed class Dots : FrameworkElement
    {
        protected override void OnRender(DrawingContext d)
        {
            for (double x = ActualWidth * 0.58; x < ActualWidth; x += 22)
            {
                var b = Pale("dots", Math.Min(1, (x / ActualWidth - 0.58) * 5));
                for (double y = 12; y < ActualHeight; y += 22) d.DrawEllipse(b, null, new Point(x, y), 1.2, 1.2);
            }
        }
    }

    static FrameworkElement Home(Model m)
    {
        var safe = m.Items(Tier.Safe); long bytes = safe.Sum(i => i.Bytes); double share = m.Report is { } q ? m.Free / (double)Math.Max(1, q.Total) : 1;
        string head = m.Report == null ? T("PC를 돌볼 준비가 됐습니다", "Ready to look after your PC") : share < 0.08 ? T("디스크가 거의 찼습니다", "The disk is almost full") : share < 0.15 ? T("디스크가 좁아지고 있습니다", "The disk is getting tight") : T("디스크에 여유가 있습니다", "There is room on the disk");
        string line = m.Report == null ? T("무엇이 자리를 차지하는지 재고, 지워도 되는 것부터 보여 줍니다.", "WinCrew measures what takes the space and shows first what may go.")
            : bytes == 0 ? T("지금 지울 것이 없습니다.", "Nothing to delete right now.") : T($"지금 {Format.Size(bytes)}는 지워도 됩니다. 필요해지면 앱이 다시 만듭니다.", $"{Format.Size(bytes)} may go now. Apps make it again when they need it.");
        var words = Column(10, Text(head, Display, true), Text(line, Lede, false, "muted"), Line(8, Chip(T("남은 공간 ", "Free ") + Format.Size(m.Free), "text"), Chip(T("지워도 됨 ", "May go ") + Format.Size(bytes), "accentText", "accentSoft"))); words.VerticalAlignment = VerticalAlignment.Center;
        var cover = Box(new Grid { Children = { new Dots(), Sides(0, words, Alpaca(m.LidOn ? "awake" : "broom", 168)).Pad(24, 20, 24, 20) } }, "surface", 20, 0, "border");
        FrameworkElement disk = DiskViews.EmptyDisk(m);
        if (m.Report is { } r)
        {
            var list = Column(0, Sides(8, Text(T("디스크", "Disk"), Title, true), DiskViews.ScanLine(m)).Pad(0, 0, 0, 12), DiskViews.DiskBar(m, r).Pad(0, 0, 0, 14), Text(T("지워도 되는 캐시와 남은 파일", "Caches and leftovers that may go"), Caption, true, "muted").Pad(0, 0, 0, 6));
            list.Children.Add(safe.Count == 0 ? Text(T("지금 지울 것이 없습니다", "Nothing to delete right now"), Body, false, "muted").Pad(0, 8, 0, 8) : DiskViews.ItemList(m, safe));
            if (safe.Count > 0 || m.Cleaning != null || m.Outcome != null) list.Children.Add(DiskViews.CleanBar(m, m.ChosenSafe, true).Pad(0, 8));
            if (DiskViews.LargeFilesLink(m) is { } link) list.Children.Add(link.Pad(0, 12));
            disk = Card(list);
        }
        return Column(14, cover, UpdateNote(m), SystemChanged(m), m.ProgramNote is { } n ? Note("tintOrange", Text(n, Caption, false, "orange")) : null, disk, BatteryViews.HungryNote(m), Card(AwakeSwitches(m)));
    }

    /// <summary>With a lid: what closing it does. Without one: whether the PC falls asleep while nobody is there.</summary>
    static FrameworkElement AwakeSwitches(Model m)
    {
        bool lid = m.Power.HasLid;
        string name = lid ? T("덮개를 덮어도 PC가 잠들지 않기", "Keep running with the lid closed") : T("자리를 비워도 PC가 잠들지 않기", "Keep running while you are away"), screen = lid ? T("덮개를 열어 둔 동안 화면 끄지 않기", "Keep the screen on while the lid is open") : T("화면 끄지 않기", "Keep the screen on");
        string note = m.AwakeNote ?? (lid ? T("꺼짐 · 덮으면 잠듭니다", "Off · the PC sleeps when the lid closes") : T("꺼짐 · 윈도우가 정한 시간이 지나면 잠듭니다", "Off · the PC sleeps when Windows says so"));
        if (m.LidOn)
        {
            string end = m.Until is { } at ? T($"{Format.Clock(at)}까지", $"until {Format.Clock(at)}") : T("끌 때까지", "until you turn it off");
            note = m.Power.HasBattery ? T($"켜짐 · {end} · 배터리 {m.Prefs.Floor}%가 되면 꺼집니다", $"On · {end} · stops at {m.Prefs.Floor}% battery") : T($"켜짐 · {end}", $"On · {end}");
        }
        return Column(0, UI.Row(name, note, lid ? "\uE7F8" : "\uE770", UI.Switch(m.LidOn, name, v => m.SetLid(v), m.AwakeBusy)), Rule(),
            UI.Row(screen, lid ? T("위 설정과 따로 켭니다. 덮개를 덮으면 효과가 없습니다", "Works on its own. No effect once the lid is closed") : T("위 설정과 따로 켭니다", "Works on its own"), "\uE706", UI.Switch(m.ScreenOn, screen, m.SetScreen)));
    }

    static FrameworkElement Awake(Model m)
    {
        bool lid = m.Power.HasLid;
        var rows = Column(0, UI.Row(T("얼마나", "For how long"), T("켜 둔 채로 바꿔도 됩니다", "Change it while on, if you like"), "\uE823", Segments(new[] { (0.0, T("끌 때까지", "Until off")), (1.0, T("1시간", "1 h")), (3.0, T("3시간", "3 h")), (8.0, T("8시간", "8 h")) }, m.Prefs.Hours, m.SetHours)));
        if (m.Power.HasBattery)
        {
            rows.Children.Add(Rule());
            rows.Children.Add(UI.Row(T("배터리가 이만큼 남으면 끄기", "Stop at this battery level"), T("충전 중에는 끄지 않습니다", "Not while charging") + (m.Power.Percent is { } p ? T($" · 지금 {p}%", $" · now {p}%") : ""), "\uE850", Segments(new[] { (10, "10%"), (20, "20%"), (40, "40%") }, m.Prefs.Floor, v => m.Set(() => m.Prefs.Floor = v))));
        }
        if (lid)
        {
            rows.Children.Add(Rule());
            rows.Children.Add(UI.Row(T("덮으면 화면은 끄기", "Turn the screen off when closed"), T("PC는 계속 일하고 화면만 쉽니다", "The PC works on, only the screen rests"), "\uE708", UI.Switch(m.Prefs.DarkOnClose, T("덮으면 화면은 끄기", "Turn the screen off when closed"), v => m.Set(() => m.Prefs.DarkOnClose = v))));
        }
        return Column(14, Head(T("깨어 있기", "Stay awake"), T("오래 걸리는 작업을 두고 자리를 비울 때 켭니다", "For leaving long work running while you are away"), Alpaca(m.LidOn ? "awake" : "asleep", 120)), Card(AwakeSwitches(m)),
            Text(lid ? T("덮개를 덮었을 때", "With the lid closed") : T("자리를 비웠을 때", "While you are away"), Title, true).Pad(0, 6), Card(rows),
            Text(T("비밀번호는 묻지 않습니다. 윈도우의 전원 설정을 잠시 바꾸고, 끌 때, 시간이 다 됐을 때, 배터리가 부족할 때, WinCrew가 꺼졌을 때 원래대로 돌려놓습니다.", "No password is needed. It changes the power settings of Windows for a while, and puts them back when you turn it off, the time is up, the battery is low or WinCrew is gone.")
                + (lid ? " " + T("켜 둔 PC를 가방에 넣지 마세요. 열이 빠지지 않습니다.", "Do not put a PC that is kept awake into a bag: the heat cannot leave.") : ""), Caption, false, "muted"));
    }

    static FrameworkElement Programs(Model m)
    {
        FrameworkElement Section(string title, string note) => new DockPanel { Children = { Text(title, Title, true, "text", false), Text(note, Caption, false, "muted").Pad(8, 3) } }.Pad(0, 6);
        var tools = Column(0);
        foreach (var t in m.Tools)
        {
            tools.Children.Add(UI.Row(t.Name, t.Summary, "\uE90F", t.Log is { } log ? Quiet(T("기록", "Log"), () => m.Go(log)) : null, t.Open is { } open ? Quiet(T("열기", "Open"), () => m.Go(open)) : null, t.Start == null ? null : UI.Switch(m.ToolOn.TryGetValue(t.Id, out bool on) && on, t.Name, v => m.SetTool(t, v))));
            tools.Children.Add(Rule());
        }
        foreach (string p in m.ToolProblems) tools.Children.Add(Text(p, Caption, false, "red").Pad(0, 5, 0, 5));
        var add = Quiet(T("도구 폴더 열기", "Open the tools folder"), () => m.Go(Crew.Tools.Folder), icon: "\uE710"); add.HorizontalAlignment = HorizontalAlignment.Left; add.Margin = new Thickness(0, m.Tools.Count == 0 ? 0 : 10, 0, 0); tools.Children.Add(add);

        FrameworkElement List(List<Starter> starters, bool run)
        {
            var c = Column(0);
            foreach (var s in starters)
            {
                if (c.Children.Count > 0) c.Children.Add(Rule());
                string busy = s.Kind + s.Id; var about = m.Demo ? new Crew.Programs.About { Maker = "" } : Crew.Programs.Describe(s.Program);
                c.Children.Add(UI.Row(s.Label, s.When.Text + (about.Maker.Length > 0 ? " · " + about.Maker : "") + (s.On ? "" : " · " + T("꺼 둠", "Turned off")), run ? "\uE823" : "\uE7B5", Quiet(run ? T("지금 실행", "Run now") : T("지금 켜기", "Open now"), () => m.Launch(s)),
                    UI.Switch(s.On, s.Label, v => { if (v) m.SetStarter(s, true); else { m.Question = (T("이 작업을 끌까요?", "Turn this job off?"), T($"{s.Label}\n{s.When.Text}에 더는 실행되지 않습니다. 파일은 그대로 두며 다시 켤 수 있습니다.", $"{s.Label}\nIt will no longer run ({s.When.Text}). The file stays and you can turn it on again."), T("끄기", "Turn off"), () => m.SetStarter(s, false)); m.Draw(); } }, m.Turning == busy)));
            }
            if (c.Children.Count == 0) c.Children.Add(Text(T("여기에는 아무것도 없습니다", "Nothing here"), Body, false, "muted"));
            return Card(c, 14);
        }
        return Column(14, Head(T("프로그램", "Programs"), T("작업 표시줄에서 사라져도 여기서 켜고 끕니다", "Turn them on and off here, even when they are gone from the taskbar"), Quiet(T("새로 고침", "Refresh"), m.RefreshPrograms, icon: "\uE72C")), Question(m),
            m.ProgramNote is { } n ? Note("tintOrange", Text(n, Caption, false, "orange")) : null,
            Section(T("내 도구", "My tools"), T("JSON 파일 하나를 넣으면 여기에 나타납니다", "Put in one JSON file and it appears here")), Card(tools, 14),
            Section(T("시작 프로그램", "Startup apps"), T("로그인하면 저절로 켜지는 앱", "Open by themselves when you sign in")), List(m.Starters.Where(s => s.Kind is not (StarterKind.Task or StarterKind.Service)).ToList(), false),
            Section(T("자동 작업", "Scheduled jobs"), T("로그인하거나 정한 시각에 저절로 실행되는 것", "Run by themselves at login or at a set time")), List(m.Starters.Where(s => s.Kind == StarterKind.Task).ToList(), true));
    }

    static FrameworkElement? SystemChanged(Model m) => !m.SystemChanged ? null
        : Note("accentSoft", Sides(8, Text(T($"윈도우가 {m.Prefs.CheckedSystem}에서 {SelfCheck.System}(으)로 바뀌었습니다. 모두 잘 되는지 점검해 보세요.", $"Windows went from {m.Prefs.CheckedSystem} to {SelfCheck.System}. Check that everything still works.")), Quiet(T("점검하기", "Check"), () => { m.Page = Page.Settings; m.Check(); }, "accentText")));

    /// <summary>Something went wrong: what, and a button that puts it into a mail</summary>
    static FrameworkElement? TroubleNote(Model m)
    {
        if (m.Reported != Model.Told.None)
            return Note("accentSoft", Sides(8, new DockPanel { Children = { Icon("\uE715", 15, "accentText"), Text(m.Reported == Model.Told.Copied ? T($"복사했습니다. 이 주소로 보내 주세요: {Shared.Contact}", $"Copied. Send it to {Shared.Contact}") : T($"메일 창을 열었습니다. 안 열리면 복사해서 이 주소로 보내 주세요: {Shared.Contact}", $"A mail is open. If not, copy the text and send it to {Shared.Contact}")).Pad(9) } },
                Line(8, m.Reported == Model.Told.Opened ? Quiet(T("내용 복사하기", "Copy the text"), () => m.SendReport(true)) : null, IconButton("\uE711", T("닫기", "Close"), () => { m.Reported = Model.Told.None; m.Wrong = null; m.Draw(); }, 11))));
        if (m.Wrong is not { } p) return null;
        string text = p.Text.Length > 220 ? p.Text.Substring(0, 220) + "…" : p.Text;
        return Note("tintOrange", Sides(8, new DockPanel { Children = { Icon("\uE7BA", 15, "orange"), Column(2,
                Text(p.Crash ? T("지난번에 WinCrew가 갑자기 꺼졌습니다", "WinCrew ended by itself last time") : T($"문제가 생겼습니다: {p.Topic.Text}", $"Something went wrong: {p.Topic.Text}"), Body, true),
                Text(p.Crash ? T("어디서 꺼졌는지 적어 두었습니다. 알려 주시면 고칠 수 있습니다", "Where it happened is written down. Report it and it can be fixed") : text, Caption, false, "muted")).Pad(9) } },
            Line(8, Quiet(T("문제 알리기", "Report"), () => m.SendReport(), "accentText"), IconButton("\uE711", T("닫기", "Close"), () => { m.Wrong = null; m.Draw(); }, 11))));
    }

    /// <summary>A newer WinCrew is out, or has just taken the place of the older one</summary>
    /// <param name="narrow">In the panel there is room for one button only</param>
    static FrameworkElement? UpdateNote(Model m, bool narrow = false)
    {
        if (m.Updating == Model.UpdateStep.Updated)
            return Note("tintGreen", Sides(8, new DockPanel { Children = { Icon("\uEC61", 15, "green"), Text(T($"업데이트했습니다. 지금 버전은 {Shared.Version}입니다", $"Updated. This is {Shared.Version}"), Body, true).Pad(9) } },
                Line(8, narrow ? null : Quiet(T("바뀐 점", "What is new"), () => m.ShowChanges(Shared.Version)), IconButton("\uE711", T("닫기", "Close"), () => { m.Updating = Model.UpdateStep.Idle; m.Draw(); }, 11))));
        if (m.Newer is not { } v) return null;
        string line = m.Updating == Model.UpdateStep.Failed ? m.UpdateProblem ?? "" : m.Updating == Model.UpdateStep.Fetching ? T("받고 있습니다. 곧 새 버전으로 다시 열립니다", "On its way. The new version opens in a moment")
            : m.LidOn || m.ScreenOn ? T("받아서 바꾸고 다시 엽니다. 깨어 있기는 꺼지니 다시 켜세요", "Fetches it, replaces this one and opens again. Stay awake goes off: turn it on again")
            : T("받아서 바꾸고 다시 엽니다. 설정은 그대로 남습니다", "Fetches it, replaces this one and opens again. Your settings stay");
        return Note("accentSoft", Sides(8, Column(2, Text(T($"새 버전이 나왔습니다: {v}", $"A new version is out: {v}"), Body, true), Text(line, Caption, false, "muted")), Line(8, narrow ? null : Quiet(T("바뀐 점", "What is new"), () => m.ShowChanges(v)), UpdateButton(m))));
    }
    static Button UpdateButton(Model m) => Primary(m.Updating == Model.UpdateStep.Fetching ? T("받는 중", "Fetching") : T("업데이트", "Update"), m.Update, m.Updating != Model.UpdateStep.Fetching && m.Cleaning == null);
    static FrameworkElement NewVersions(Model m)
    {
        bool failed = m.Updating == Model.UpdateStep.Failed, looking = m.Updating == Model.UpdateStep.Looking;
        string about = m.Newer is { } v ? T($"새 버전이 나왔습니다: {v}", $"A new version is out: {v}") : failed ? m.UpdateProblem ?? "" : m.Updating == Model.UpdateStep.Current ? T($"지금 버전은 {Shared.Version}이고, 가장 새 버전입니다", $"This is {Shared.Version}, the newest one") : T($"지금 버전은 {Shared.Version}입니다", $"This is {Shared.Version}");
        return UI.Row(T("새 버전", "New versions"), about, "\uE896", Line(8, failed ? Quiet(T("받는 곳 열기", "Open the page"), () => m.Go(Shared.Page + "#install")) : null,
            m.Newer != null ? UpdateButton(m) : Quiet(looking ? T("확인 중", "Looking") : T("확인하기", "Look now"), () => m.LookForNew(true), enabled: !looking)));
    }

    static FrameworkElement Settings(Model m)
    {
        var rows = Column(0,
            UI.Row(T("작업 표시줄에 아이콘 두기", "Icon in the taskbar"), T("꺼도 앱을 열면 이 창에서 모두 쓸 수 있습니다", "Without it, open the app: this window does everything"), "\uE90E", UI.Switch(m.Prefs.ShowIcon, T("작업 표시줄 아이콘", "Taskbar icon"), m.SetIcon)), Rule(),
            UI.Row(T("아이콘을 늘 보이게 하기", "Keep the icon in sight"), T("윈도우는 새 아이콘을 ^ 안에 숨깁니다. 작업 표시줄 설정의 ‘다른 시스템 트레이 아이콘’에서 WinCrew를 켜세요", "Windows hides new icons behind ^. Turn WinCrew on under “Other system tray icons” in the taskbar settings"), "\uE7B3", Quiet(T("설정 열기", "Open Settings"), () => m.Go("ms-settings:taskbar"))), Rule(),
            UI.Row(T("로그인할 때 열기", "Open at login"), T("창 없이 작업 표시줄에서 시작합니다", "Starts in the taskbar, without a window"), "\uE7E8", UI.Switch(m.AtLogin, T("로그인할 때 열기", "Open at login"), m.SetLogin)), Rule(),
            UI.Row(T("언어", "Language"), null, "\uE774", Segments(new[] { (false, "한국어"), (true, "English") }, Words.English, m.SetEnglish)), Rule(),
            NewVersions(m), Rule(),
            UI.Row(T("새 버전이 나오면 알려 주기", "Tell me about new versions"), T("한 시간에 한 번 GitHub에서 버전 번호만 읽습니다", "Reads nothing but the version number on GitHub, once an hour"), "\uEA8F", UI.Switch(m.Prefs.TellNew, T("새 버전이 나오면 알려 주기", "Tell me about new versions"), v => m.Set(() => m.Prefs.TellNew = v))), Rule(),
            UI.Row(T("문제 알리기", "Report a problem"), T("메일 창에 버전과 최근 오류를 채워 둡니다. 보내기 전에 보고 고칠 수 있습니다", "Fills a mail with the version and the latest errors. You see all of it before you send it"), "\uE715",
                Line(8, Quiet(T("내용 복사하기", "Copy the text"), () => m.SendReport(true)), Quiet(T("메일 쓰기", "Write a mail"), () => m.SendReport()))));
        var checks = Column(0, Text(T("WinCrew가 쓰는 시스템 기능을 하나씩 실제로 해 봅니다.", "Tries each part of Windows that WinCrew uses."), Caption, false, "muted"));
        foreach (var c in m.Checks)
        {
            if (checks.Children.Count == 1) checks.Children.Add(new Border { Height = 8 });
            var name = Text(c.Name.Text, Body, true); name.Width = 190;
            checks.Children.Add(Rule());
            checks.Children.Add(new DockPanel { Children = { Icon(c.Result == CheckResult.Good ? "\uEC61" : c.Result == CheckResult.Look ? "\uE7BA" : "\uEB90", 15, c.Result == CheckResult.Good ? "green" : c.Result == CheckResult.Look ? "orange" : "red"), name.Pad(10), Text(c.Note.Text, Caption, false, "muted").Pad(10) } }.Pad(0, 8, 0, 8));
        }
        return Column(14, Head(T("설정과 점검", "Settings and check"), $"{Shared.Name} {Shared.Version} · Windows {(m.Demo ? "11" : SelfCheck.System)}"), Card(rows),
            Sides(8, Text(T("윈도우 업데이트 뒤 점검", "After a Windows update"), Title, true), Quiet(m.Checking ? T("점검 중", "Checking") : T("점검하기", "Check"), m.Check, "accentText", enabled: !m.Checking)).Pad(0, 6), Card(checks));
    }

    /// <summary>The panel above the notification area</summary>
    public static FrameworkElement Popover(Model m, Action open)
    {
        var safe = m.Items(Tier.Safe); string bytes = Format.Size(safe.Sum(i => i.Bytes));
        var words = Column(1, Text(T($"{Format.Size(m.Free)} 남음", $"{Format.Size(m.Free)} free"), Title, true, "text", false), Text(T($"지워도 되는 것 {bytes}", $"{bytes} may go"), Caption, false, "muted", false)); words.VerticalAlignment = VerticalAlignment.Center;
        var all = Column(12, Sides(8, new DockPanel { Children = { Alpaca("icon", 36), words.Pad(10) } }, Quiet(T("창으로 열기", "Open window"), open, icon: "\uE8A7")));
        void Add(FrameworkElement? e) { if (e == null) return; e.Margin = new Thickness(0, 12, 0, 0); all.Children.Add(e); }
        Add(TroubleNote(m)); Add(UpdateNote(m, true));
        if (m.Report is { } r)
        {
            Add(DiskViews.DiskBar(m, r));
            if (safe.Count > 0) Add(DiskViews.ItemList(m, safe));
            if (safe.Count > 0 || m.Cleaning != null || m.Outcome != null) Add(DiskViews.CleanBar(m, m.ChosenSafe, open: open));
        }
        var line = DiskViews.ScanLine(m); line.HorizontalAlignment = HorizontalAlignment.Right; Add(DiskViews.LargeFilesLink(m, open) is { } large ? Sides(8, large, line) : line);
        Add(BatteryViews.HungryNote(m, open));
        var awake = Box(AwakeSwitches(m), "surface", 12, 0, "border"); awake.Padding = new Thickness(12, 0, 12, 0); Add(awake);
        return new Border { Background = B("bg"), Padding = new Thickness(16), Width = 404, Child = all };
    }

    /// <summary>The first thing somebody sees who opened the downloaded file</summary>
    public static FrameworkElement Setup(string? older, bool working, string? trouble, bool atLogin, Action<bool> setLogin, Action install, Action once, Action report)
    {
        string head = older == null ? T("WinCrew를 설치할까요?", "Install WinCrew?") : T("새 버전으로 바꿀까요?", "Replace the older version?");
        string note = older == null ? T("디스크를 비우고, 배터리를 많이 쓰는 프로그램을 끄고, 덮개를 덮어도 PC를 깨워 둡니다. 관리자 권한은 필요 없습니다.", "Frees the disk, turns off programs that drain the battery, and keeps the PC awake with the lid closed. No administrator needed.")
            : T($"{older}이 설치되어 있습니다. {Shared.Version}으로 바꿉니다. 설정은 그대로 남습니다.", $"{older} is installed. This is {Shared.Version}. Your settings stay.");
        var picture = Alpaca("broom", 150); picture.HorizontalAlignment = HorizontalAlignment.Center;
        var title = Text(head, Display, true); title.TextAlignment = TextAlignment.Center; var line = Text(note, Lede, false, "muted"); line.TextAlignment = TextAlignment.Center;
        var go = Primary(working ? T("설치하는 중", "Installing") : older == null ? T("설치", "Install") : T("바꾸기", "Replace"), install, !working); go.IsDefault = true;
        var try1 = Quiet(T("설치하지 않고 열기", "Open without installing"), once, "muted", enabled: !working); try1.HorizontalAlignment = HorizontalAlignment.Center;
        return new Border { Background = B("bg"), Width = 440, Padding = new Thickness(28, 24, 28, 24), Child = Column(14, picture, title, line, trouble == null ? null : Note("tintOrange", Sides(8, Text(trouble, Caption, false, "orange"), Quiet(T("문제 알리기", "Report"), report, "accentText"))), Card(UI.Row(T("로그인할 때 열기", "Open at login"), T("창 없이 작업 표시줄에서 시작합니다", "Starts in the taskbar, without a window"), "\uE7E8", UI.Switch(atLogin, T("로그인할 때 열기", "Open at login"), setLogin)), 10), go, try1) };
    }
}
