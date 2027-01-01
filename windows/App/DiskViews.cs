using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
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

    /// <summary>One thing on the disk. compact is the notification area; the window adds where it is and what may be done.</summary>
    public static FrameworkElement ItemRow(Model m, DiskItem i, bool compact = false)
    {
        bool open = m.Open(i), blocked = m.Blocked(i), on = m.Ticked.Contains(i.Id);
        int left = i.Pieces.Count(p => m.LeftOut.Contains(p.Id));
        UIElement? under = null;
        if (i.Busy != null) under = Text(i.Busy.Text, Caption, false, "orange");
        else if (open) under = Line(5, Text(T("앱을 닫으면 지울 수 있습니다", "Close the app first"), Caption, false, "orange", false), Press(T("닫기", "Close it"), Text(T("닫기", "Close it"), Caption, true, "accentText", false), () => m.Quit(i)));
        else if (!compact) under = Text(i.Why.Text, Caption, false, "muted");
        string after = (i.After.Text.Length > 0 ? "→ " + i.After.Text : "") + (i.Changed is { } d ? (i.After.Text.Length > 0 ? "  · " : "") + T("마지막 변경 ", "changed ") + Format.Ago(d) : "");
        var words = Column(1, Text(i.Title.Text, Body, true, "text", false), under, compact || after.Length == 0 ? null : Text(after, Caption, false, "muted"), !compact && i.Pieces.Count > 0 ? Fold(m, i, on ? left : 0) : null);

        var tick = i.Tier == Tier.Keep || i.Act == Act.None ? null : Tick(on && !blocked, i.Title.Text, () => m.Toggle(i), !blocked, left > 0 && on);
        UIElement main = tick == null ? words : new DockPanel { Children = { tick, words.Pad(11) } };
        var size = Text(Format.Size(i.Bytes), compact ? Body : 15, true, "text", false); size.VerticalAlignment = VerticalAlignment.Top;
        StackPanel? buttons = null;
        if (!compact)
        {
            buttons = Line(2, i.Page != null ? IconButton("\uE713", T("윈도우 설정에서 열기", "Open in Windows Settings"), () => m.Go(i.Page)) : null,
                i.Places.Count > 0 ? IconButton("\uE8B7", T("탐색기에서 보기", "Show in File Explorer"), () => m.Reveal(i.Places)) : null,
                i.Tier == Tier.Safe || i.Tier == Tier.Keep && i.Act != Act.None ? IconButton(i.Tier == Tier.Keep ? "\uE840" : "\uE718", i.Tier == Tier.Keep ? T("남겨 두기 풀기", "Stop keeping") : T("늘 남겨 두기", "Always keep"), () => m.Pin(i)) : null);
            buttons.HorizontalAlignment = HorizontalAlignment.Right; buttons.VerticalAlignment = VerticalAlignment.Top; buttons.Width = 58; buttons.FlowDirection = FlowDirection.RightToLeft;
        }
        var row = Sides(11, main, size, buttons).Pad(0, compact ? 6 : 10, 0, compact ? 6 : 10);
        if (compact || !m.Unfolded.Contains(i.Id)) return row;
        var pieces = new StackPanel(); foreach (var p in i.Pieces) pieces.Children.Add(PieceRow(m, i, p));
        var sheet = Box(pieces, "soft", 10, 5).Pad(30, 0, 0, 12);
        return Column(0, row, sheet);
    }

    static UIElement Fold(Model m, DiskItem i, int left)
    {
        int n = i.Pieces.Count; bool unfolded = m.Unfolded.Contains(i.Id); string chosen = Format.Size(i.Without(m.LeftOut)?.Bytes ?? 0);
        string text = left > 0 ? T($"{n}개 중 {n - left}개 고름 · {chosen}", $"{n - left} of {n} chosen · {chosen}") : unfolded ? T("접기", "Hide the list") : T($"{n}개 펼쳐 보기", $"Show all {n}");
        var b = Press(i.Title.Text + ", " + text, Line(5, Text(text, Caption, true, "accentText", false), Icon(unfolded ? "\uE70E" : "\uE70D", 9, "accentText")), () => { if (!m.Unfolded.Remove(i.Id)) m.Unfolded.Add(i.Id); m.Draw(); });
        b.HorizontalAlignment = HorizontalAlignment.Left; b.Margin = new Thickness(0, 2, 0, 0);
        return b;
    }

    /// <summary>One project, or one folder, inside a row</summary>
    static FrameworkElement PieceRow(Model m, DiskItem i, Piece p)
    {
        bool blocked = m.Blocked(i);
        var words = Column(0, Text(p.Name, Caption, true, "text", false), Text(p.Place + (p.Changed is { } d ? " · " + T("마지막 작업 ", "last worked on ") + Format.Ago(d) : ""), Caption, false, "muted", false));
        UIElement main = i.Tier == Tier.Keep ? words : new DockPanel { Children = { Middle(Tick(m.IsOn(p, i) && !blocked, p.Name, () => m.Toggle(p, i), !blocked)), words.Pad(10) } };
        return Sides(8, main, Text(Format.Size(p.Bytes), Caption, true, "text", false), IconButton("\uE8B7", T("탐색기에서 보기", "Show in File Explorer"), () => m.Reveal(p.Paths), 12)).Pad(11, 4, 11, 4);
    }
    static T1 Middle<T1>(T1 e) where T1 : FrameworkElement { e.VerticalAlignment = VerticalAlignment.Center; return e; }

    /// <summary>The button that deletes, its question, and what came of it</summary>
    public static FrameworkElement CleanBar(Model m, List<DiskItem> items)
    {
        long bytes = items.Sum(i => i.Bytes); bool good = items.All(i => i.Tier == Tier.Safe); string size = Format.Size(bytes);
        if (m.Cleaning is { } c) { var t = Text(T("지우는 중: ", "Deleting: ") + c.Text, Body, false, "text", false); t.MinHeight = 36; t.Padding = new Thickness(0, 9, 0, 0); return t; }
        if (!m.Confirming || items.Count == 0)
            return Primary(items.Count == 0 ? T("지울 것을 고르세요", "Choose what may go") : good ? T($"고른 {size} 지우기", $"Delete {size}") : T($"고른 {size} 휴지통으로", $"Move {size} to the Recycle Bin"), () => { m.Confirming = true; m.Draw(); }, items.Count > 0);
        var ask = Text(good ? T($"{items.Count}가지, {size}를 완전히 지웁니다. 다시 만들어지거나 내려받는 것들입니다.", $"{items.Count} things, {size}, will be deleted for good. They are made or downloaded again.")
            : T($"{items.Count}가지, {size}를 휴지통으로 옮깁니다. 휴지통을 비워야 공간이 늘어납니다.", $"{items.Count} things, {size}, go to the Recycle Bin. Space comes back when you empty it."));
        var cancel = Quiet(T("취소", "Cancel"), () => { m.Confirming = false; m.Draw(); }); cancel.IsCancel = true;
        var go = Primary(good ? T("지우기", "Delete") : T("휴지통으로", "Move to the Recycle Bin"), () => m.Clean(items)); go.Margin = new Thickness(8, 0, 0, 0);
        return Column(10, ask, items.Any(i => i.Id == "trash") ? Text(T("휴지통을 비우면 되돌릴 수 없습니다.", "Emptying the Recycle Bin cannot be undone."), Caption, true, "red") : null, new DockPanel { Children = { cancel, go } });
    }

    public static FrameworkElement? OutcomeNote(Model m)
    {
        if (m.Outcome is not { } o) return null;
        var bad = o.Results.Where(r => !r.Ok).ToList(); bool binned = o.Results.Any(r => r.Ok && r.Message.En.StartsWith("Moved"));
        var words = Column(2, Text(binned ? T("휴지통으로 옮겼습니다. 비우면 공간이 늘어납니다", "Moved to the Recycle Bin. Empty it to get the space") : T($"빈 공간이 {Format.Size(o.Gained)} 늘었습니다", $"{Format.Size(o.Gained)} more free space"), Body, true));
        foreach (var b in bad) words.Children.Add(Text($"{b.Title.Text}: {b.Message.Text}", Caption, false, "muted"));
        var icon = Icon(bad.Count == 0 ? "\uEC61" : "\uE7BA", 15, bad.Count == 0 ? "green" : "orange"); icon.VerticalAlignment = VerticalAlignment.Top; icon.Margin = new Thickness(0, 2, 0, 0);
        return Note(bad.Count == 0 ? "tintGreen" : "tintOrange", Sides(8, new DockPanel { Children = { icon, words.Pad(9) } }, IconButton("\uE711", T("닫기", "Close"), () => { m.Outcome = null; m.Draw(); }, 11)));
    }

    /// <summary>Follows the measuring by itself, so that the rest of the screen stays as it is</summary>
    public static FrameworkElement ScanLine(Model m)
    {
        if (m.Progress == null)
            return Line(8, m.Report is { } r ? Text(T($"{Format.Ago(r.At)}에 쟀습니다", $"Measured {Format.Ago(r.At)}"), Caption, false, "muted", false) : null, Quiet(T("다시 재기", "Measure again"), m.Scan, icon: "\uE72C"));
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
        Add(Card(DiskBar(m, r))); Add(OutcomeNote(m));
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

    /// <summary>Stays at the foot of the window, so a long list never hides the button</summary>
    public static FrameworkElement? DiskFoot(Model m)
    {
        if (m.Page != Page.Disk || m.ShowParts || m.Tier == Tier.Keep || m.Items(m.Tier).Count == 0 && m.Cleaning == null) return null;
        var b = Box(CleanBar(m, m.Chosen), "surface", 18, 14, "borderStrong"); b.MaxWidth = 560; b.Margin = new Thickness(28, 8, 28, 16);
        return b;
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
