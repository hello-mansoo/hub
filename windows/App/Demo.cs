using System;
using System.Collections.Generic;
using System.Linq;

namespace Crew;

/// <summary>A made-up PC for pictures and for trying the screens. It reads and deletes nothing.</summary>
public static class Demo
{
    static long GB(double n) => (long)(n * (1L << 30));

    public static void Fill(Model m)
    {
        DiskItem Rule(string id, double size) { var r = CacheRule.All.First(x => x.Id == id); return new DiskItem { Id = id, Tier = r.Pinned ? Tier.Keep : Tier.Safe, Title = r.Title, Why = r.Why, After = r.After, Bytes = GB(size), Places = { "demo" }, Act = Act.Remove, CloseFirst = r.Close.ToList() }; }
        DiskItem File(string name, Words place, double size, double days) => new() { Id = name, Tier = Tier.Review, Title = new Words(name), Why = place, After = Catalog.ToBin, Bytes = GB(size), Places = { "demo" }, Act = Act.Recycle, Changed = DateTime.UtcNow.AddDays(-days), Ticked = false };
        var modules = new DiskItem { Id = "idle-modules", Title = new Words("오래 안 쓴 프로젝트의 node_modules", "node_modules of idle projects"), Why = new Words("한 달 넘게 손대지 않은 프로젝트 6개. 코드와 잠금 파일은 그대로 둡니다", "6 projects untouched for a month. Code and lock files stay"), After = new Words("다시 쓸 때 npm install을 한 번 합니다", "Run npm install once when you come back"), Bytes = GB(9.9), Places = { "demo" }, Act = Act.Remove };
        modules.Pieces = new[] { ("shop-admin", 3.4, 14.0), ("weather-app", 2.6, 9), ("portfolio-2024", 1.6, 22), ("chat-prototype", 1.1, 5), ("landing-page", 0.7, 3), ("todo-tutorial", 0.5, 27) }
            .Select(p => new Piece { Name = p.Item1, Place = @"~\work", Paths = { p.Item1 }, Bytes = GB(p.Item2), Changed = DateTime.UtcNow.AddDays(-p.Item3 * 30.4) }).ToList();
        var temp = new DiskItem { Id = "temp", Title = new Words("임시 파일", "Temporary files"), Why = new Words("프로그램이 잠깐 쓰고 남긴 폴더 214개. 일주일 넘게 바뀌지 않은 것만", "214 folders programs left behind. Only those unchanged for a week"), After = new Words("쓰는 프로그램이 없습니다", "Nothing uses them"), Bytes = GB(4.3), Places = { "demo" }, Act = Act.Remove };
        var bin = new DiskItem { Id = "trash", Title = new Words("휴지통", "Recycle Bin"), Why = new Words("직접 버린 파일 31개", "31 things you threw away"), After = new Words("비우면 되돌릴 수 없습니다", "Cannot be undone"), Bytes = GB(1.4), Places = { "demo" }, Act = Act.EmptyBin, Ticked = false };
        var items = new List<DiskItem> { modules, Rule("chrome", 5.8), temp, Rule("gradle", 2.7), Rule("nuget", 2.2), Rule("edge", 1.9), bin, Rule("packages", 0.7), Rule("npm", 1.1), Rule("pip", 0.4),
            File("summer-photos.zip", new Words("다운로드", "Downloads"), 4.2, 210), File("conference-talk.mp4", new Words("바탕 화면 › 영상", "Desktop › Video"), 3.6, 800), File("screen-recording.mp4", new Words("동영상", "Videos"), 1.8, 95) };
        DiskPart Part(string id, string ko, string en, double size) => new() { Id = id, Name = new Words(ko, en), Bytes = GB(size) };
        m.Report = new DiskReport
        {
            At = DateTime.UtcNow, Seconds = 41, Total = GB(476), Free = GB(36.4), Items = items,
            Parts = { Part("own", "내 파일", "My files", 128), Part("apps", "앱", "Apps", 84), Part("work", "작업 폴더와 그 밖", "Projects and the rest", 71), Part("appdata", "앱 데이터", "App data", 52), Part("windows", "윈도우", "Windows", 38.5), Part("caches", "캐시", "Caches", 21), Part("swap", "스왑 (가상 메모리)", "Swap (page file)", 9.2), Part("hibernate", "최대 절전 파일", "Hibernation file", 6.4), Part("temp", "임시 파일", "Temporary files", 5.1), Part("trash", "휴지통", "Recycle Bin", 1.4), Part(Catalog.Unseen, "재지 않은 곳", "Not measured", 23) },
        };
        m.Ticked = new(items.Where(i => i.Ticked).Select(i => i.Id));
        m.Swap = GB(9.2);
        m.Power = new PowerState { HasLid = true, HasBattery = true, OnBattery = true, Percent = 82 };
        ProgramUse Use(string name, string maker, double now, double hours, double days, StarterKind? start = null, bool windows = false)
        {
            string path = (windows ? Paths.Windows + @"\System32\" : @"C:\Program Files\" + name + @"\") + (windows ? name : name + ".exe");
            var u = new ProgramUse { Id = name, Name = windows ? name.Replace(".exe", "") : name, Maker = maker, Path = path, Files = { path }, Pids = { 1 }, Cpu = hours * 3600, Age = days * 86400, Now = now };
            if (start is { } k) u.Starters.Add(new Starter { Kind = k, Id = name, Label = name, Program = path, On = true, When = k == StarterKind.Service ? new Words("윈도우가 켜질 때", "with Windows") : new Words("로그인할 때", "at login"), Own = k == StarterKind.Run });
            return u;
        }
        m.Uses = new()
        {
            Use("Web Shield Service", "Example Security", 0.23, 11.5, 6, StarterKind.Service), Use("dwm.exe", "Microsoft", 0.14, 9, 6, windows: true), Use("Video Call", "Example Meet", 0.12, 3.1, 2), Use("Browser", "Example Web", 0.09, 6.4, 6),
            Use("Game Launcher", "Example Games", 0.07, 4.9, 6, StarterKind.Run), Use("Keyboard Guard", "Example Security", 0.05, 3.4, 6, StarterKind.Service), Use("Code Editor", "Example Tools", 0.04, 4.2, 6), Use("Cloud Sync", "Example Cloud", 0.02, 1.2, 6, StarterKind.Run),
        };
        m.Starters = m.Uses.SelectMany(u => u.Starters).ToList();
        m.Starters.Add(new Starter { Kind = StarterKind.Task, Id = @"\nightly-report", Label = "nightly-report", Program = "demo", On = true, When = new Words("매일 02:00", "daily 02:00"), Own = true });
        m.Tools = new() { new Tool { Id = "backup", Name = T("사진 백업", "Photo backup"), Summary = T("사진을 외장 디스크로 복사", "Copies photos to the external disk"), Start = new() { "demo" }, Stop = new() { "demo" }, Status = new() { "demo" } } };
        m.ToolOn = new() { ["backup"] = true };
        m.AtLogin = true;
    }

    public static void Finish(Model m, List<DiskItem> items)
    {
        long bytes = items.Sum(i => i.Bytes), before = m.Report!.Free; var ids = new HashSet<string>(items.Select(i => i.Id));
        m.Cleaning = null; m.Report.Items.RemoveAll(i => ids.Contains(i.Id)); m.Report.Free += bytes;
        m.Outcome = new CleanSummary { At = DateTime.UtcNow, FreeBefore = before, FreeAfter = before + bytes, Results = items.Select(i => new CleanResult { Id = i.Id, Title = i.Title, Ok = true, Message = i.Act == Act.Recycle ? new Words("휴지통으로 옮겼습니다", "Moved to the Recycle Bin") : new Words("지웠습니다", "Deleted") }).ToList() };
        m.Draw();
    }
}
