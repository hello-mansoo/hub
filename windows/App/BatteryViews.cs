using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using static Crew.UI;

namespace Crew;

/// <summary>The same page as BatteryViews.swift. The Mac app knows the bank programs by name; here any program that uses much can be turned off.</summary>
public static class BatteryViews
{
    public static FrameworkElement BatteryPage(Model m)
    {
        string line = (m.Power.Percent is { } p ? $"{p}% · " : "") + (m.Power.OnBattery ? T("배터리로 쓰는 중", "On battery") : T("충전기에 연결됨", "Plugged in"));
        var page = Column(14, Pages.Head(T("배터리", "Battery"), line, Quiet(m.Looking ? T("보는 중", "Looking") : T("다시 보기", "Look again"), m.LookAtUse, icon: "\uE72C", enabled: !m.Looking)), Pages.Question(m),
            m.TurnNote is { } n ? Note("tintOrange", Text(n.Text, Caption, false, "orange")) : null, UseCard(m), StarterCard(m),
            Text(T("CPU를 오래 쓸수록 배터리가 빨리 닳습니다. WinCrew는 이 목록을 계속 지켜보지 않습니다. 화면을 열 때만 한 번 세고, 평소에는 10분에 한 번 수 밀리초만 깨어납니다.", "The longer a program uses the CPU, the faster the battery drains. WinCrew does not watch all the time: it counts when you open it, and otherwise wakes for a few milliseconds every ten minutes."), Caption, false, "muted"));
        return page;
    }

    static FrameworkElement UseCard(Model m)
    {
        double Value(ProgramUse u) => m.ByDay ? u.PerDay : u.Now ?? 0;
        var head = Sides(12, Column(2, Text(T("배터리를 많이 쓰는 것", "What uses the battery"), Title, true),
            Text(m.ByDay ? T("켜진 뒤로 쓴 CPU 시간을 하루 평균으로 나눈 것입니다", "CPU time since it started, for each day") : T("방금 2초 동안 CPU를 쓴 비율. 100%는 코어 하나를 다 쓴 것입니다", "Share of CPU over the last 2 seconds. 100% is one whole core"), Caption, false, "muted")),
            Segments(new[] { (false, T("지금", "Now")), (true, T("하루 평균", "A day")) }, m.ByDay, v => { m.ByDay = v; m.Draw(); })).Pad(0, 0, 0, 10);
        var list = Column(0, head);
        var sorted = m.Uses.Where(u => u.Running).OrderByDescending(Value).ToList(); var shown = sorted.Take(m.AllUses ? 30 : 8).ToList();
        if (shown.Count == 0) list.Children.Add(Text(T("보는 중입니다", "Looking"), Body, false, "muted").Pad(0, 14, 0, 14));
        double most = Math.Max(0.001, shown.Select(Value).DefaultIfEmpty(1).Max());
        foreach (var u in shown) { list.Children.Add(Rule()); list.Children.Add(Row(m, u, Value(u) / most)); }
        if (sorted.Count > 8) { list.Children.Add(Rule()); var b = Quiet(m.AllUses ? T("줄이기", "Show fewer") : T("더 보기", "Show more"), () => { m.AllUses = !m.AllUses; m.Draw(); }); b.HorizontalAlignment = HorizontalAlignment.Left; b.Margin = new Thickness(0, 10, 0, 0); list.Children.Add(b); }
        return Card(list);
    }

    static UIElement Picture(Model m, ProgramUse u)
    {
        var icon = m.Demo ? null : IconOf(u.Path);
        return icon != null ? new Image { Source = icon, Width = 24, Height = 24, VerticalAlignment = VerticalAlignment.Center } : new Border { Width = 24, Child = Icon(Known.InWindows(u.Path) ? "\uE713" : "\uECAA", 17, "borderStrong"), VerticalAlignment = VerticalAlignment.Center };
    }

    static FrameworkElement Row(Model m, ProgramUse u, double share)
    {
        var names = new DockPanel { Children = { Text(u.Name, Body, true, "text", false) } };
        if (Known.About(u) is { } about) names.Children.Add(Text(about.Text, Caption, false, "muted", false).Pad(6));
        var words = Column(4, names, Bar(share, 5)); words.VerticalAlignment = VerticalAlignment.Center;
        var number = Column(0, Text(m.ByDay ? Format.Span(u.PerDay) : $"{Math.Round((u.Now ?? 0) * 100)}%", Body, true, "text", false), Text(T("켜진 지 ", "up ") + Format.Span(u.Age), 11, false, "muted", false)); number.Width = 104;
        foreach (TextBlock t in number.Children) t.HorizontalAlignment = HorizontalAlignment.Right;
        FrameworkElement end = new Border { Width = 74 };
        if (!Known.Guarded(u))
        {
            var b = u.AtStart ? Quiet(T("끄기", "Turn off"), () => AskOff(m, u), enabled: m.Turning == null) : Quiet(T("닫기", "Close"), () => AskClose(m, u), enabled: m.Turning == null);
            b.HorizontalAlignment = HorizontalAlignment.Right; System.Windows.Automation.AutomationProperties.SetName(b, u.Name + ", " + (u.AtStart ? T("끄기", "Turn off") : T("닫기", "Close")));
            end = new Border { Width = 74, Child = b };
        }
        return Sides(11, new DockPanel { Children = { Picture(m, u), words.Pad(11) } }, number, end).Pad(0, 8, 0, 8);
    }

    static void AskClose(Model m, ProgramUse u) { m.Question = (T($"{u.Name}을(를) 닫을까요?", $"Close {u.Name}?"), T("창이 열린 앱은 저장하지 않은 것이 있으면 먼저 물어봅니다. 창이 없는 프로그램은 바로 꺼집니다.", "An app with a window asks first if something is not saved. A program without one ends at once."), T("닫기", "Close"), () => m.Close(u)); m.Draw(); }
    static void AskOff(Model m, ProgramUse u)
    {
        m.Question = (T($"{u.Name}을(를) 끌까요?", $"Turn {u.Name} off?"),
            T("지금 닫고, 다음부터 저절로 켜지지 않게 합니다. 지우는 것은 아니어서 아래에서 언제든 다시 켤 수 있습니다.", "It closes now and no longer starts by itself. Nothing is deleted: turn it on again below whenever you need it.")
            + (u.Starters.Any(Startup.NeedsAdmin) ? " " + T("윈도우가 관리자 허락을 묻습니다.", "Windows will ask for an administrator.") : ""), T("끄기", "Turn off"), () => m.Turn(u, false));
        m.Draw();
    }

    static FrameworkElement? StarterCard(Model m)
    {
        var all = m.Selfmade;
        if (all.Count == 0) return null;
        var on = all.Where(u => u.Running && u.AtStart).ToList();
        string summary = on.Count == 0 ? T("모두 꺼져 있습니다", "All off") : T($"{on.Count}개가 켜져 있고, 지금까지 CPU를 {Format.Span(on.Sum(u => u.Cpu))} 썼습니다", $"{on.Count} running, {Format.Span(on.Sum(u => u.Cpu))} of CPU so far");
        var list = Column(0, Column(3, Text(T("저절로 켜지는 프로그램", "Programs that start by themselves"), Title, true), Text(summary, Caption, false, "muted")).Pad(0, 0, 0, 8));
        foreach (var u in all.Take(m.AllStarters ? 60 : 8))
        {
            bool busy = m.Turning == u.Id, off = !u.AtStart && !u.Running;
            var visit = m.Visits.TryGetValue(u.Id, out var until) && until > DateTime.UtcNow ? until : (DateTime?)null;
            list.Children.Add(Rule());
            list.Children.Add(UI.Row(u.Name, (u.Maker.Length > 0 && u.Maker != u.Name ? u.Maker + " · " : "") + State(u, visit), null,
                off ? Quiet(T("1시간만 켜기", "On for 1 hour"), () => m.Turn(u, true, 60), enabled: m.Turning == null) : null, UI.Switch(u.AtStart || u.Running, u.Name, v => { if (v) m.Turn(u, true); else AskOff(m, u); }, busy)));
        }
        if (all.Count > 8) { list.Children.Add(Rule()); var b = Quiet(m.AllStarters ? T("줄이기", "Show fewer") : T("더 보기", "Show more"), () => { m.AllStarters = !m.AllStarters; m.Draw(); }); b.HorizontalAlignment = HorizontalAlignment.Left; b.Margin = new Thickness(0, 10, 0, 10); list.Children.Add(b); }
        list.Children.Add(Rule());
        list.Children.Add(UI.Row(T("다시 켜지면 알려 주기", "Tell me when one comes back"), T("꺼 둔 것이 저절로 켜졌는지 10분에 한 번 봅니다", "Looks every ten minutes whether something started one you turned off"), "\uEA8F", UI.Switch(m.Prefs.Watch, T("다시 켜지면 알려 주기", "Tell me when one comes back"), v => m.Set(() => m.Prefs.Watch = v))));
        list.Children.Add(Text(T("끄면 다시 시동해도 켜지지 않습니다. 지우는 것은 아니어서 언제든 켤 수 있습니다. 은행 사이트가 설치하라고 하면 ‘1시간만 켜기’를 누르고 페이지를 새로 고치세요. 백신과 윈도우의 일부는 이 목록에 없습니다.", "Turned off, they stay off after a restart. Nothing is deleted. When a bank asks you to install one, press “On for 1 hour” and reload the page. Antivirus programs and parts of Windows are not on this list."), Caption, false, "muted").Pad(0, 8));
        return Card(list);
    }

    static string State(ProgramUse u, DateTime? visit)
    {
        if (visit is { } at) return T($"{Format.Clock(at)}에 저절로 꺼집니다", $"Off again at {Format.Clock(at)}");
        if (!u.Running) return u.AtStart ? T("지금은 꺼짐 · 다시 시동하면 켜집니다", "Off now · starts at the next restart") : T("꺼짐", "Off");
        return T($"켜진 지 {Format.Span(u.Age)} · CPU {Format.Span(u.Cpu)}", $"up {Format.Span(u.Age)} · CPU {Format.Span(u.Cpu)}") + (u.AtStart ? T(" · 저절로 켜짐", " · starts by itself") : "");
    }

    /// <summary>A line in the panel and on the first page while programs nobody asked for use much</summary>
    public static FrameworkElement? HungryNote(Model m, Action? open = null)
    {
        var all = m.Hungry;
        if (all.Count == 0) return null;
        var words = Column(1, Text(T($"저절로 켜진 프로그램 {all.Count}개가 배터리를 많이 씁니다", all.Count == 1 ? "1 program that started by itself uses much battery" : $"{all.Count} programs that started by themselves use much battery"), Body, true), Text(string.Join(", ", all.Take(3).Select(u => u.Name)), Caption, false, "muted", false));
        return Note("tintOrange", Sides(10, new DockPanel { Children = { Icon("\uE83F", 17, "orange"), words.Pad(10) } }, Quiet(T("보기", "See"), () => { m.Go(Page.Battery); open?.Invoke(); })));
    }
}
