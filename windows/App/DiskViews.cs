using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Documents;
using static Crew.UI;

namespace Crew;

/// <summary>The same pieces as DiskViews.swift</summary>
public static class DiskViews
{
    /// <summary>The disk as one bar: what may go (blue), large files to look at (pale blue), the rest in use (grey), free (empty)</summary>
    public static FrameworkElement DiskBar(Model m, DiskReport r)
    {
        long safe = r.Of(Tier.Safe).Sum(i => i.Bytes), review = r.Of(Tier.Review).Sum(i => i.Bytes), rest = Math.Max(0, r.Used - safe - review);
        var bar = new Grid { Height = 14 };
        void Piece(long bytes, System.Windows.Media.Brush b, double least = 0)
        {
            bar.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(Math.Max(0, bytes), GridUnitType.Star), MinWidth = least });
            int n = bar.ColumnDefinitions.Count - 1; var part = new Border { Background = b, Margin = new Thickness(n == 0 ? 0 : 1, 0, 1, 0), CornerRadius = new CornerRadius(n == 0 ? 6 : 0, n == 3 ? 6 : 0, n == 3 ? 6 : 0, n == 0 ? 6 : 0) };
            Grid.SetColumn(part, n); bar.Children.Add(part);
        }
        Piece(safe, B("accent"), 4); Piece(review, Pale("accent", 0.35)); Piece(rest, B("borderStrong")); Piece(r.Free, B("soft"));
        FrameworkElement Key(System.Windows.Media.Brush b, string name, long bytes) => Line(5, new Border { Width = 10, Height = 10, CornerRadius = new CornerRadius(3), Background = b, BorderBrush = B("border"), BorderThickness = new Thickness(1), VerticalAlignment = VerticalAlignment.Center }, Text(name, 11.5, false, "muted", false), Text(Format.Size(bytes), 11.5, true, "text", false)).Pad(0, 0, 14, 0);
        var keys = new WrapPanel { Children = { Key(B("accent"), T("지워도 됨", "May go"), safe), Key(Pale("accent", 0.35), T("큰 파일·폴더", "Large files"), review), Key(B("borderStrong"), T("쓰는 중", "In use"), rest), Key(B("soft"), T("빈 공간", "Free"), r.Free) } };
        TextBlock? swap = null;
        if (m.Swap >= 500_000_000)
        {
            swap = Text("", 11.5, false, "muted");
            swap.Inlines.Add(Whole(T("‘쓰는 중’에 스왑 ", "“In use” includes "))); swap.Inlines.Add(new Run2(Format.Size(m.Swap)));
            swap.Inlines.Add(Whole(T("가 들어 있습니다. 메모리가 모자랄 때 디스크를 대신 쓰는 자리이고, 크기는 윈도우가 정합니다.", " of swap: disk used in place of memory. Windows chooses its size.")));
        }
        return Column(9, bar, keys, swap);
    }
    sealed class Run2 : System.Windows.Documents.Run { public Run2(string s) : base(s) { FontWeight = FontWeights.SemiBold; Foreground = B("text"); } }

    /// <summary>One thing on the disk. Pressing the row opens it where it stands: what it is, what happens afterwards, what is in it, and what may be done with it.</summary>
    /// <param name="compact">The panel and the first page: the name alone until somebody asks</param>
    public static FrameworkElement ItemRow(Model m, DiskItem i, bool compact = false)
    {
        bool blocked = m.Blocked(i), on = m.Ticked.Contains(i.Id) && !blocked; int n = i.Pieces.Count, left = on ? i.Pieces.Count(p => m.LeftOut.Contains(p.Id)) : 0;
        string about = i.Why.Text + (i.Changed is { } d ? " · " + T("마지막 변경 ", "changed ") + Format.Ago(d) : "");
        var words = Column(2, Fold(m, i.Id, i.Title.Text, n == 0 ? "" : left > 0 ? T($"{n}개 중 {n - left}개", $"{n - left} of {n}") : T($"{n}개", $"{n}"), i.Bytes, compact ? "" : about),
            i.Busy != null ? Text(i.Busy.Text, Caption, false, "orange") : m.Open(i) ? Line(5, Text(T("앱을 닫으면 지울 수 있습니다", "Close the app first"), Caption, false, "orange", false), Press(T("닫기", "Close it"), Text(T("닫기", "Close it"), Caption, true, "accentText", false), () => m.Quit(i))) : null);
        UIElement main = i.Tier == Tier.Keep ? words : new DockPanel { Children = { Tick(on, i.Title.Text, () => m.Toggle(i), !blocked && i.Act != Act.None, left > 0), words.Pad(11) } };
        var row = new Border { Child = main }.Pad(0, compact ? 7 : 10, 0, compact ? 7 : 10);
        if (!m.Unfolded.Contains(i.Id)) return row;

        var inside = Column(9, compact || i.After.Text.Length > 0 ? Column(2, compact ? Text(about, Caption, false, "muted") : null, i.After.Text.Length > 0 ? Text("→ " + i.After.Text, Caption, false, "muted") : null) : null);
        void Add(FrameworkElement e) { if (inside.Children.Count > 0) e.Margin = new Thickness(0, 9, 0, 0); inside.Children.Add(e); }
        if (n > 0) { var pieces = new StackPanel(); foreach (var p in i.Pieces) pieces.Children.Add(PieceRow(m, i, p)); Add(pieces); }
        bool canPin = i.Tier == Tier.Safe || i.Tier == Tier.Keep && i.Act != Act.None;
        if (i.Page != null || i.Places.Count > 0 || canPin)
            Add(Line(6, i.Page != null ? Quiet(T("윈도우 설정에서 열기", "Open in Windows Settings"), () => m.Go(i.Page), icon: "\uE713") : null, i.Places.Count > 0 ? Quiet(T("탐색기에서 보기", "Show in File Explorer"), () => m.Reveal(i.Places), icon: "\uE8B7") : null,
                canPin ? Quiet(i.Tier == Tier.Keep ? T("남겨 두기 풀기", "Stop keeping") : T("늘 남겨 두기", "Always keep"), () => m.Pin(i), icon: i.Tier == Tier.Keep ? "\uE77A" : "\uE718") : null));
        return Column(0, row, Box(inside, "soft", 10, 11).Pad(i.Tier == Tier.Keep ? 0 : 30, 0, 0, 10));
    }

    /// <summary>Name, size and the small arrow: the whole line opens and closes what is under it</summary>
    static FrameworkElement Fold(Model m, string id, string name, string count, long bytes, string note = "")
    {
        bool unfolded = m.Unfolded.Contains(id);
        var title = Text(name, Body, true, "text", false); title.TextTrimming = TextTrimming.CharacterEllipsis;
        // The number stands right behind the name and stays whole when the name is cut
        var head = new Grid { ColumnDefinitions = { new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) } } }; var both = new DockPanel { HorizontalAlignment = HorizontalAlignment.Left };
        if (count != "") { var c = Text(count, Caption, false, "muted", false).Pad(7, 0, 4); c.VerticalAlignment = VerticalAlignment.Center; DockPanel.SetDock(c, Dock.Right); both.Children.Add(c); }
        both.Children.Add(title); head.Children.Add(both);
        var arrow = Icon(unfolded ? "\uE70E" : "\uE70D", 9); arrow.Width = 14;
        var line = Sides(7, head, Text(Format.Size(bytes), Body, true, "text", false), arrow); line.MinHeight = 20;
        TextBlock? under = note == "" ? null : Text(note, Caption, false, "muted", unfolded); if (under != null) under.TextTrimming = TextTrimming.CharacterEllipsis;
        var b = Press(name, Column(2, line, under), () => { if (!m.Unfolded.Remove(id)) m.Unfolded.Add(id); m.Draw(); }); AutomationProperties.SetItemStatus(b, $"{count} {Format.Size(bytes)}, {(unfolded ? T("펼침", "open") : T("접힘", "closed"))}");
        return b;
    }

    /// <summary>The largest few, and the rest as one more row with its sum, so that nothing turns up that was not there before</summary>
    public static StackPanel ItemList(Model m, List<DiskItem> items, int limit = 5)
    {
        var first = items.Count > limit + 1 ? items.Take(limit).ToList() : items; var rest = items.Skip(first.Count).ToList(); var list = Column(0);
        foreach (var i in first) { list.Children.Add(Rule()); list.Children.Add(ItemRow(m, i, true)); }
        if (rest.Count == 0) return list;
        var dots = Icon("\uE712", 12); dots.Width = 19;
        list.Children.Add(Rule()); list.Children.Add(new DockPanel { Children = { dots, Fold(m, "rest", T($"그 밖의 {rest.Count}가지", $"{rest.Count} more"), "", rest.Sum(i => i.Bytes)).Pad(11) } }.Pad(0, 7, 0, 7));
        if (m.Unfolded.Contains("rest")) { var more = Column(0); foreach (var i in rest) { more.Children.Add(Rule()); more.Children.Add(ItemRow(m, i, true)); } list.Children.Add(more.Pad(30)); }
        return list;
    }

    /// <summary>Where to go on once the caches are gone</summary>
    public static FrameworkElement? LargeFilesLink(Model m, Action? open = null)
    {
        var items = m.Items(Tier.Review); if (items.Count == 0) return null;
        string size = Format.Size(items.Sum(i => i.Bytes)), text = T($"큰 파일·폴더 {size} 보기", $"See large files, {size}");
        var b = Press(text, Line(5, Text(text, Caption, true, "accentText", false), Icon("\uE76C", 9, "accentText")), () => ToLargeFiles(m, open)); b.HorizontalAlignment = HorizontalAlignment.Left;
        return b;
    }
    static void ToLargeFiles(Model m, Action? open) { m.Outcome = null; m.Confirming = false; m.Tier = Tier.Review; m.ShowParts = false; m.Page = Page.Disk; m.Draw(); open?.Invoke(); }

    /// <summary>One project, or one folder, inside a row</summary>
    static FrameworkElement PieceRow(Model m, DiskItem i, Piece p)
    {
        bool blocked = m.Blocked(i);
        var words = Column(0, Text(p.Name, Caption, true, "text", false), Text(p.Place + (p.Changed is { } d ? " · " + T("마지막 작업 ", "used ") + Format.Ago(d) : ""), Caption, false, "muted", false));
        UIElement main = i.Tier == Tier.Keep ? words : new DockPanel { Children = { Middle(Tick(m.IsOn(p, i) && !blocked, p.Name, () => m.Toggle(p, i), !blocked)), words.Pad(10) } };
        return Sides(8, main, Text(Format.Size(p.Bytes), Caption, true, "text", false), IconButton("\uE8B7", T("탐색기에서 보기", "Show in File Explorer"), () => m.Reveal(p.Paths), 12)).Pad(11, 4, 11, 4);
    }
    static T1 Middle<T1>(T1 e) where T1 : FrameworkElement { e.VerticalAlignment = VerticalAlignment.Center; return e; }

    /// <summary>The button that deletes, its question, how far it is, and what came of it: always in the same place, because that is where the eyes are</summary>
    /// <param name="wide">The window: words on the left, buttons on the right. The panel: one above the other.</param>
    public static FrameworkElement CleanBar(Model m, List<DiskItem> items, bool wide = false, Action? open = null)
    {
        string bytes = Format.Size(items.Sum(i => i.Bytes)); bool good = items.All(i => i.Tier == Tier.Safe);
        FrameworkElement Bar(string? icon, string title, string note, string? warning, string tone, string ground, params FrameworkElement?[] ends)
        {
            var under = Text(note, Caption, false, "muted"); var words = Column(2, Text(title, Body, true), under, warning == null ? null : Text(warning, Caption, true, "red")); words.VerticalAlignment = VerticalAlignment.Center;
            FrameworkElement main = words;
            if (icon != null) { var i = Icon(icon, 15, tone); i.VerticalAlignment = VerticalAlignment.Top; i.Margin = new Thickness(0, 2, 0, 0); main = new DockPanel { Children = { i, words.Pad(9) } }; }
            main.MinHeight = 36;
            if (wide) return Box(Sides(14, main, Line(8, ends)), ground, 12, 12);
            // The last one takes the room that is left
            var row = new DockPanel(); var all = ends.Where(e => e != null).ToList(); foreach (var e in all) { if (row.Children.Count > 0) e!.Margin = new Thickness(8, 0, 0, 0); row.Children.Add(e!); }
            return Box(Column(10, main, row), ground, 12, 12);
        }
        if (m.Cleaning is { } now)
        {
            var bar = UI.Bar(Math.Max(0, m.CleanStep - 1) / (double)Math.Max(1, m.CleanTotal), 5); if (wide) bar.Width = 180;
            return Bar(null, T($"지우는 중 {m.CleanStep}/{m.CleanTotal}", $"Deleting {m.CleanStep} of {m.CleanTotal}"), now.Text, null, "text", "accentSoft", bar);
        }
        if (m.Outcome is { } o)
        {
            var bad = o.Results.Where(r => !r.Ok).ToList(); bool binned = o.Results.Any(r => r.Ok && r.Message.En.StartsWith("Moved")), fine = bad.Count == 0;
            bool more = !binned && m.Items(Tier.Review).Count > 0 && !(m.Page == Page.Disk && m.Tier == Tier.Review && !m.ShowParts);
            return Bar(fine ? "\uEC61" : "\uE7BA", bad.Count == o.Results.Count ? T("지우지 않았습니다", "Nothing was deleted") : binned ? T("휴지통으로 옮겼습니다", "Moved to the Recycle Bin") : o.Gained < 1_000_000 ? T("지웠습니다", "Deleted") : T($"빈 공간이 {Format.Size(o.Gained)} 늘었습니다", $"{Format.Size(o.Gained)} more free space"),
                !fine ? string.Join("\n", bad.Select(b => $"{b.Title.Text}: {b.Message.Text}")) : binned ? T("휴지통을 비우면 공간이 늘어납니다", "Empty the Recycle Bin to get the space") : T($"지금 {Format.Size(m.Free)} 비어 있습니다", $"{Format.Size(m.Free)} is free now"),
                null, fine ? "green" : "orange", fine ? "tintGreen" : "tintOrange",
                binned ? Quiet(T("휴지통 열기", "Open the Recycle Bin"), () => m.Reveal(new[] { "shell:RecycleBinFolder" }), tall: true) : more ? Quiet(T("큰 파일·폴더 보기", "See large files"), () => ToLargeFiles(m, open), tall: true) : null,
                Quiet(T("확인", "Done"), () => { m.Outcome = null; m.Draw(); }, tall: true));
        }
        if (!m.Confirming || items.Count == 0)
            return Bar(null, items.Count == 0 ? T("고른 것이 없습니다", "Nothing chosen") : T($"{items.Count}가지 골랐습니다", $"{items.Count} chosen"),
                items.Count == 0 ? T("지울 것 앞의 칸을 누르세요", "Tick what may go") : good ? T("눌러도 한 번 더 묻습니다", "You are asked once more") : T("지우지 않고 휴지통으로 옮깁니다", "Goes to the Recycle Bin, not away"), null, "text", "soft",
                Primary(items.Count == 0 ? T("지우기", "Delete") : good ? T($"{bytes} 지우기", $"Delete {bytes}") : T($"{bytes} 휴지통으로", $"Move {bytes} to the Recycle Bin"), () => { m.Ask(); }, items.Count > 0));
        string names = string.Join(", ", items.Take(2).Select(i => i.Title.Text)); if (items.Count > 2) names = T($"{names} 외 {items.Count - 2}가지", $"{names} and {items.Count - 2} more");
        var cancel = Quiet(T("취소", "Cancel"), () => { m.Confirming = false; m.Draw(); }, tall: true); cancel.IsCancel = true;
        return Bar(null, good ? T($"{bytes}를 지울까요?", $"Delete {bytes}?") : T($"{bytes}를 휴지통으로 옮길까요?", $"Move {bytes} to the Recycle Bin?"),
            names + ". " + (good ? T("필요해지면 앱이 다시 만들거나 내려받습니다", "Apps make or download them again when needed") : T("휴지통에서 되돌릴 수 있습니다", "You can put them back from the Recycle Bin")),
            items.Any(i => i.Id == "trash") ? T("휴지통을 비우면 되돌릴 수 없습니다", "Emptying the Recycle Bin cannot be undone") : items.Any(i => i.Act == Act.Recycle && i.Paths.Any(Paths.InCloud)) ? T("OneDrive에 있는 것은 다른 기기에서도 사라집니다", "What is in OneDrive leaves your other devices too") : null, "text", "accentSoft",
            cancel, Primary(good ? T("지우기", "Delete") : T("휴지통으로", "Move to the Recycle Bin"), () => m.Clean(items)));
    }

    /// <summary>Follows the measuring by itself, so that the rest of the screen stays as it is</summary>
    public static FrameworkElement ScanLine(Model m)
    {
        if (m.Progress == null)
            return Line(8, m.Report is { } r ? Text(T($"{Format.Ago(r.At)} 쟀습니다", $"Measured {Format.Ago(r.At)}"), Caption, false, "muted", false) : null, Quiet(T("다시 재기", "Measure again"), m.Scan, icon: "\uE72C"));
        var text = Text("", Caption, false, "muted", false); var place = new Border { Width = 90, VerticalAlignment = VerticalAlignment.Center };
        void Show() { if (m.Progress is not { } p) return; text.Text = T($"재는 중 {(int)(p * 100)}%", $"Measuring {(int)(p * 100)}%"); place.Child = Bar(p, 5); }
        var line = Line(8, place, text); line.VerticalAlignment = VerticalAlignment.Center;
        line.Loaded += (_, _) => { m.Progressed -= Show; m.Progressed += Show; }; line.Unloaded += (_, _) => m.Progressed -= Show; Show();
        return line;
    }

    public static FrameworkElement EmptyDisk(Model m)
    {
        var words = Text(m.Progress == null ? T("아직 재지 않았습니다", "Nothing measured yet") : T("디스크를 둘러보는 중입니다. 1분쯤 걸립니다", "Looking around the disk. About a minute"), Lede, false, "muted");
        var all = Column(12, Alpaca("broom", 130), words, m.Progress == null ? Primary(T("지금 재기", "Measure now"), m.Scan) : ScanLine(m)); all.HorizontalAlignment = HorizontalAlignment.Center; words.TextAlignment = TextAlignment.Center;
        foreach (FrameworkElement e in all.Children) e.HorizontalAlignment = HorizontalAlignment.Center;
        return Card(all.Pad(0, 16, 0, 16));
    }

    public static FrameworkElement DiskPage(Model m)
    {
        var page = Column(14, Pages.Head(T("디스크 정리", "Clean up"), T("캐시처럼 지워도 되는 것부터, 큰 순서로 보여 줍니다", "Caches and other things that may go come first, largest at the top"), ScanLine(m)));
        void Add(UIElement? e) { if (e == null) return; ((FrameworkElement)e).Margin = new Thickness(0, 14, 0, 0); page.Children.Add(e); }
        if (m.Report is not { } r) { Add(EmptyDisk(m)); return page; }
        Add(Card(DiskBar(m, r)));
        string Sum(Tier t) => Format.Size(m.Items(t).Sum(i => i.Bytes));
        Add(Segments(new[] { ("safe", T("지워도 됨 ", "May go ") + Sum(Tier.Safe)), ("review", T("큰 파일·폴더 ", "Large files ") + Sum(Tier.Review)), ("keep", T("남겨 둠 ", "Kept ") + Sum(Tier.Keep)), ("parts", T("전체 구성", "Everything")) },
            m.ShowParts ? "parts" : m.Tier.ToString().ToLowerInvariant(), v => { m.ShowParts = v == "parts"; if (Enum.TryParse(v, true, out Tier t)) m.Tier = t; m.Confirming = false; m.Draw(); }));
        if (m.ShowParts) { Add(PartsList(m, r)); return page; }
        var items = m.Items(m.Tier);
        var list = Column(0, Text(m.Tier switch
        {
            Tier.Safe => T("앱이나 도구가 다시 만들거나 내려받는 것입니다. 바로 지웁니다. 무엇인지 확실히 아는 것만 미리 골라 두었습니다.", "Apps and tools make or download these again. They are deleted at once. Only what is known for certain is ticked for you."),
            Tier.Review => T("용량이 큰 파일과 폴더입니다. 직접 만든 것일 수 있어 지우지 않고 휴지통으로 옮깁니다.", "The largest files and folders. They may be your own work, so they go to the Recycle Bin, not away."),
            _ => T("지우지 않도록 정한 것입니다. 핀을 풀면 ‘지워도 됨’으로 돌아갑니다.", "Kept on purpose. Take the pin off to move one back."),
        }, Caption, false, "muted").Pad(0, 0, 0, 6));
        if (items.Count == 0) list.Children.Add(Text(T("여기에는 아무것도 없습니다", "Nothing here"), Body, false, "muted").Pad(0, 18, 0, 18));
        foreach (var i in items) { list.Children.Add(Rule()); list.Children.Add(ItemRow(m, i)); }
        Add(Card(list));
        return page;
    }

    /// <summary>A strip under the list, as wide as the page, so that it covers no row and a long list never hides the button</summary>
    public static FrameworkElement? DiskFoot(Model m)
    {
        bool listed = !m.ShowParts && m.Tier != Tier.Keep && m.Items(m.Tier).Count > 0;
        if (m.Page != Page.Disk || !listed && m.Cleaning == null && m.Outcome == null) return null;
        var b = CleanBar(m, m.Chosen, true); b.MaxWidth = 804; b.Margin = new Thickness(28, 12, 28, 12);
        return Column(0, Rule(), new Border { Background = B("surface"), Child = b });
    }

    /// <summary>Every byte in use, by kind. A row opens to its largest folders.</summary>
    static FrameworkElement PartsList(Model m, DiskReport r)
    {
        double most = Math.Max(1, r.Parts.Select(p => p.Bytes).DefaultIfEmpty(1).Max());
        var list = Column(0, Text(r.Parts.Count == 0 ? T("전체를 재는 중입니다", "Measuring everything") : T($"쓰고 있는 {Format.Size(r.Used)}가 모두 들어 있습니다. 눌러서 큰 폴더를 봅니다.", $"All {Format.Size(r.Used)} in use. Press a row for its largest folders."), Caption, false, "muted").Pad(0, 0, 0, 8));
        foreach (var p in r.Parts)
        {
            bool open = m.OpenParts.Contains(p.Id), any = p.Children.Count > 0;
            var arrow = Icon(open ? "\uE70E" : "\uE70D", 10); arrow.Opacity = any ? 1 : 0;
            var name = Text(p.Name.Text, Body, true, "text", false); var note = Text(p.Note.Text, Caption, false, "muted", false).Pad(8);
            var row = Column(6, Sides(10, new DockPanel { Children = { name, note } }, Text(Format.Size(p.Bytes), Body, true, "text", false), arrow), Bar(p.Bytes / most, 6, p.Id == Catalog.Unseen ? "borderStrong" : "accent")).Pad(0, 10, 0, 10);
            list.Children.Add(Rule());
            if (!any) { list.Children.Add(row); continue; }
            list.Children.Add(Press(p.Name.Text, row, () => { if (!m.OpenParts.Remove(p.Id)) m.OpenParts.Add(p.Id); m.Draw(); }));
            if (open) foreach (var c in p.Children) list.Children.Add(Press(c.Path, Sides(10, Text(Paths.Short(c.Path), Caption, false, "muted", false), Text(Format.Size(c.Bytes), Caption, false, "muted", false)).Pad(14, 0, 0, 5), () => m.Reveal(new[] { c.Path })));
        }
        return Card(list);
    }
}
