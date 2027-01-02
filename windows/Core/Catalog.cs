using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace Crew;

/// <summary>Everything the rules look at besides the sizes, so a test can hand in a made-up PC</summary>
public sealed class Surroundings
{
    public string Home = Paths.Home;
    public DateTime Now = DateTime.UtcNow;
    public (long Build, long Dangling)? Docker;
    public (long Bytes, long Count) Bin;
    public Dictionary<string, Words>? Own;
    /// <summary>Somebody works in this folder now</summary>
    public Func<string, bool> Held = Native.Held;

    /// <summary>A program has the folder, or one right inside it, as its current folder</summary>
    public bool InUse(string path)
    {
        if (Held(path)) return true;
        try { return Directory.Exists(path) && Directory.EnumerateDirectories(Paths.Long(path)).Take(200).Any(d => Held(path + @"\" + Paths.Name(d))); } catch (Exception) { return false; }
    }
    public static Surroundings Here() => new() { Docker = Crew.Docker.Reclaimable(), Bin = Native.RecycleBin(Path.GetPathRoot(Paths.Home)) };
}

/// <summary>Turns sizes into a list a person can decide on. To teach WinCrew a new place, add it here and to DeleteRules.</summary>
public static class Catalog
{
    const long MB = 1_000_000;
    /// <summary>Left alone until the owner lets them go</summary>
    public static readonly HashSet<string> KeptAtFirst = new(CacheRule.All.Where(r => r.Pinned).Select(r => r.Id));

    static IEnumerable<string> Children(string folder) { try { return Directory.EnumerateFileSystemEntries(folder).ToList(); } catch (Exception) { return Array.Empty<string>(); } }
    static IEnumerable<string> Expand(string home, string pattern) => pattern.Split('/').Aggregate((IEnumerable<string>)new[] { home }, (found, part) =>
        part.EndsWith("*") ? found.SelectMany(Children).Where(p => Paths.Name(p).StartsWith(part.TrimEnd('*'), StringComparison.OrdinalIgnoreCase)) : found.Select(f => f + @"\" + part));

    /// <summary>Folders deeper than the walker records by itself</summary>
    public static HashSet<string> Interest(string home)
    {
        var all = new HashSet<string>(CacheRule.All.SelectMany(r => r.Paths).SelectMany(p => Expand(home, p)), StringComparer.OrdinalIgnoreCase);
        foreach (string app in Children(home + @"\AppData\Roaming")) foreach (string c in CacheRule.Electron) all.Add(app + @"\" + c);
        foreach (string p in Children(home + @"\AppData\Local\ms-playwright").Concat(Children(home + @"\AppData\Local\Temp")).Concat(PhoneBackups(home))) all.Add(p);
        return all;
    }

    public static List<DiskItem> Items(TreeWalker.Result w, Surroundings s, ICollection<string>? kept = null)
    {
        kept ??= KeptAtFirst;
        var items = Safe(w, s).Concat(Review(w, s)).Concat(Keep(w, s)).ToList();
        foreach (var i in items) if (kept.Contains(i.Id)) i.Tier = Tier.Keep;
        return items.OrderByDescending(i => i.Bytes).ToList();
    }

    // ------------------------------------------------------------ may go

    static List<DiskItem> Safe(TreeWalker.Result w, Surroundings s)
    {
        string local = s.Home + @"\AppData\Local", roaming = s.Home + @"\AppData\Roaming";
        long Size(string p) => w.Sizes.TryGetValue(p, out var t) ? t.Bytes : 0;
        List<string> Inside(string p) => w.Sizes.Keys.Where(k => Paths.Rest(k, p) is { Length: 1 }).ToList();
        var items = new List<DiskItem>();
        void Add(string id, Words title, Words why, Words after, IEnumerable<string> from, IEnumerable<string>? close = null, long least = 20 * MB, bool ticked = true, bool open = true)
        {
            var paths = from.Where(p => Size(p) > 0).OrderBy(p => p, StringComparer.OrdinalIgnoreCase).ToList();
            long bytes = paths.Sum(Size);
            if (bytes < least) return;
            var item = new DiskItem { Id = id, Tier = Tier.Safe, Title = title, Why = why, After = after, Bytes = bytes, Places = paths, Paths = paths, Act = Act.Remove, CloseFirst = (close ?? Array.Empty<string>()).ToList(), Ticked = ticked };
            if (open && paths.Count > 1) item.Pieces = Largest(paths.Select(p => new Piece { Name = Paths.Name(p), Place = Place(p, s), Paths = { p }, Bytes = Size(p) }));
            items.Add(item);
        }

        var below = w.Sizes.Keys.Select(k => (Path: k, Parts: Paths.Rest(k, s.Home))).Where(x => x.Parts != null).ToList();
        foreach (var rule in CacheRule.All) Add(rule.Id, rule.Title, rule.Why, rule.After, below.Where(x => rule.Paths.Any(p => CacheRule.Matches(p, x.Parts!))).Select(x => x.Path), rule.Close);

        // Every browser kind keeps its newest build: projects of today test with it
        var old = Inside(local + @"\ms-playwright").Where(p => CacheRule.TestBrowser(Paths.Name(p))).GroupBy(p => Paths.Name(p).Split('-') is var n ? string.Join("-", n.Take(n.Length - 1)) : "").SelectMany(g => g.OrderBy(Revision).Take(g.Count() - 1)).ToList();
        Add("playwright", new Words($"예전 테스트용 브라우저 {old.Count}개", $"{old.Count} old test browsers"), new Words("Playwright가 새 판을 받으면서 남긴 옛 판. 종류마다 최신 판은 남깁니다", "Older Playwright builds. The newest of each kind stays"),
            new Words("옛 판을 쓰는 프로젝트는 npx playwright install로 다시 받습니다", "A project pinned to one gets it back with npx playwright install"), old, ticked: false);

        foreach (string app in w.Sizes.Keys.Select(k => Paths.Rest(k, roaming)).Where(r => r != null).Select(r => r![0]).Distinct(StringComparer.OrdinalIgnoreCase).ToList())
            Add("app:" + app, new Words($"{app} 앱 캐시", $"{app} app cache"), new Words("앱이 화면을 빨리 띄우려고 쌓아 둔 사본", "Copies the app keeps to start faster"), new Words("앱을 열면 다시 만듭니다", "Made again when the app opens"),
                CacheRule.Electron.Select(c => roaming + @"\" + app + @"\" + c), new[] { app + ".exe" }, 50 * MB, ticked: CacheRule.Chromium(roaming + @"\" + app), open: false);

        foreach (string folder in Inside(local).Where(p => CacheRule.OnlyUpdates(Paths.Name(p))))
        {
            string name = Paths.Name(folder), title = name.EndsWith("-updater", StringComparison.OrdinalIgnoreCase) ? name.Substring(0, name.Length - 8) : name;
            Add("update:" + name, new Words($"{title} 업데이트 파일", $"{title} updates"), new Words("앱이 스스로 업데이트하려고 내려받은 설치 파일. 앱에 저장한 내용은 들어 있지 않습니다", "New versions the app downloaded to update itself. Nothing you saved in the app"),
                new Words("새 버전이 있으면 다시 받습니다", "Downloaded again if there is a newer version"), new[] { folder }, new[] { title + ".exe" }, 50 * MB);
        }

        // As the disk clean-up of Windows does it: only what nobody changed for a week. What a program still has open stays by itself.
        string temp = local + @"\Temp";
        var stale = w.Sizes.Where(x => Paths.Rest(x.Key, temp) is { Length: 1 } && x.Value.Newest > 0 && (s.Now - x.Value.Changed).TotalDays > 7 && StaleTemp(x.Key, s)).Select(x => x.Key).ToList();
        Add("temp", new Words("임시 파일", "Temporary files"), new Words($"프로그램이 잠깐 쓰고 남긴 폴더 {stale.Count}개. 일주일 넘게 바뀌지 않은 것만", $"{stale.Count} folders programs left behind. Only those unchanged for a week"), new Words("쓰는 프로그램이 없습니다", "Nothing uses them"), stale, open: false);

        var idle = w.Generated.Select(g => (Path: g.Key, g.Value.Bytes, Touched: LastTouched(g.Key, s))).Where(x => x.Touched is { } t && IsIdle(t, s)).ToList();
        long idleBytes = idle.Sum(x => x.Bytes);
        if (idleBytes >= 50 * MB)
        {
            var pieces = Projects(idle, s); var paths = idle.Select(x => x.Path).OrderBy(p => p, StringComparer.OrdinalIgnoreCase).ToList();
            items.Add(new DiskItem
            {
                Id = "idle-modules", Tier = Tier.Safe, Title = new Words("오래 안 쓴 프로젝트의 node_modules", "node_modules of idle projects"),
                Why = new Words($"한 달 넘게 손대지 않은 프로젝트 {pieces.Count}개. 코드와 잠금 파일은 그대로 둡니다", $"{pieces.Count} projects untouched for a month. Code and lock files stay"),
                After = new Words("다시 쓸 때 npm install을 한 번 합니다", "Run npm install once when you come back"), Bytes = idleBytes, Places = paths, Paths = paths, Act = Act.Remove, Pieces = pieces,
            });
        }
        if (Bin(s.Bin) is { } bin) items.Add(bin);
        if (s.Docker is { } d)
        {
            if (d.Build >= 50 * MB) items.Add(new DiskItem { Id = "docker-build", Tier = Tier.Safe, Title = new Words("Docker 빌드 캐시", "Docker build cache"), Why = new Words("이미지를 만들며 남은 중간 단계", "Steps left over from building images"), After = new Words("다음 빌드가 한 번 느려집니다", "The next build is slower once"), Bytes = d.Build, Act = Act.DockerBuildCache });
            if (d.Dangling >= 50 * MB) items.Add(new DiskItem { Id = "docker-images", Tier = Tier.Safe, Title = new Words("이름 없는 Docker 이미지", "Unnamed Docker images"), Why = new Words("새로 빌드하면서 이름을 잃은 옛 이미지. 데이터(볼륨)는 건드리지 않습니다", "Old images that lost their name to a newer build. Volumes are not touched"), After = new Words("쓰는 곳이 없습니다", "Nothing uses them"), Bytes = d.Dangling, Act = Act.DockerDanglingImages });
        }
        return items;
    }

    static int Revision(string path) => int.TryParse(path.Split('-').Last(), out int n) ? n : 0;
    static List<Piece> Largest(IEnumerable<Piece> pieces) => pieces.OrderByDescending(p => p.Bytes).ThenBy(p => p.Name, StringComparer.OrdinalIgnoreCase).ToList();
    static string Place(string path, Surroundings s) { string up = Paths.Up(path); return Paths.AtOrBelow(up, s.Home) ? "~" + up.Substring(s.Home.Length) : up; }

    /// <summary>One piece for each project: its node_modules and .next go together</summary>
    static List<Piece> Projects(IEnumerable<(string Path, long Bytes, DateTime? Touched)> found, Surroundings s) =>
        Largest(found.GroupBy(x => Paths.Up(x.Path), StringComparer.OrdinalIgnoreCase).Select(g => new Piece { Name = Paths.Name(g.Key), Place = Place(g.Key, s), Paths = g.Select(x => x.Path).OrderBy(p => p, StringComparer.OrdinalIgnoreCase).ToList(), Bytes = g.Sum(x => x.Bytes), Changed = g.Max(x => x.Touched) }));

    /// <summary>The folder itself is a week old too. What an installer unpacked a minute ago often carries dates of years ago.</summary>
    /// <summary>The dates of the folder itself; what lies deeper is looked at when it is deleted (Remover.Newest)</summary>
    public static bool StaleTemp(string path, Surroundings s) { try { return Math.Min((s.Now - Directory.GetCreationTimeUtc(path)).TotalDays, (s.Now - Directory.GetLastWriteTimeUtc(path)).TotalDays) > 7; } catch (Exception) { return false; } }

    static bool IsIdle(DateTime touched, Surroundings s) => (s.Now - touched).TotalDays > 30;
    /// <summary>node_modules or .next of a project with a lock file that nobody touched for a month</summary>
    public static bool IdleProject(string path, Surroundings s) => LastTouched(path, s) is { } t && IsIdle(t, s);

    static readonly string[] locks = { "package-lock.json", "yarn.lock", "pnpm-lock.yaml", "bun.lockb", "bun.lock" };

    /// <summary>When somebody last changed the project around this node_modules or .next. null when it must stay: in use, or nothing to install it again from.</summary>
    public static DateTime? LastTouched(string path, Surroundings s)
    {
        string name = Paths.Name(path), project = Paths.Up(path), top = project;
        if (!(Paths.Same(name, "node_modules") || Paths.Same(name, ".next")) || !Paths.Below(path, s.Home) || new DeleteRules(s.Home, s.Own).Refusal(path) != null) return null;
        try
        {
            if (!File.Exists(project + @"\package.json")) return null;
            bool locked = false;
            for (int i = 0; i < 4 && top.Length > s.Home.Length && !(locked = locks.Any(l => File.Exists(top + @"\" + l))); i++) top = Paths.Up(top);
            if (!locked || s.InUse(project) || s.InUse(top)) return null;
            var touched = new[] { project, top }.Distinct().SelectMany(Children).Where(p => !TreeWalker.GeneratedNames.Contains(Paths.Name(p))).Concat(new[] { top + @"\.git\index", top + @"\.git\HEAD" })
                .Select(File.GetLastWriteTimeUtc).DefaultIfEmpty(DateTime.MinValue).Max();
            // A file that was only edited, somewhere deep, leaves the folders above it as they were. Seen from here such a project looks idle, so look inside before saying so.
            if (IsIdle(touched, s) && Remover.Newest(project, n => TreeWalker.GeneratedNames.Contains(n) || Paths.Same(n, ".git")) is var deep && deep > touched) touched = deep;
            return touched;
        }
        catch (Exception) { return null; }
    }

    // ------------------------------------------------------------ look first

    public static readonly Words ToBin = new("휴지통으로 옮깁니다", "Goes to the Recycle Bin");
    static IEnumerable<string> PhoneBackups(string home) => new[] { home + @"\AppData\Roaming\Apple Computer\MobileSync", home + @"\Apple\MobileSync" };

    static List<DiskItem> Review(TreeWalker.Result w, Surroundings s)
    {
        var items = new List<DiskItem>(); var rules = new DeleteRules(s.Home, s.Own); var files = w.BigFiles.Where(f => f.Bytes >= 500 * MB).ToList();
        (Words Name, string[] Parts)? Where(string path)
        {
            string? root = rules.Own.Keys.Where(o => Paths.Below(path, o)).OrderByDescending(o => o.Length).FirstOrDefault();
            return root == null ? null : (rules.Own[root], Paths.Rest(path, root)!);
        }
        Words Trail(Words first, string[] rest) => new(string.Join(" › ", new[] { first.Ko }.Concat(rest.Take(rest.Length - 1))), string.Join(" › ", new[] { first.En }.Concat(rest.Take(rest.Length - 1))));
        Words? Busy(string path) => s.InUse(path) ? new Words("쓰는 중입니다", "In use") : null;
        // A folder that is large by its many files: the innermost one, so that a whole part of somebody's life is never one tick.
        // One that is large by a few huge files shows those instead.
        var large = w.Sizes.Where(x => x.Value.Bytes >= 1000 * MB && Where(x.Key) != null && rules.BinRefusal(x.Key) == null && files.Where(f => Paths.Below(f.Path, x.Key)).Sum(f => f.Bytes) < x.Value.Bytes / 2).ToList();
        var whole = large.Where(x => !large.Any(y => Paths.Below(y.Key, x.Key))).ToList();
        foreach (var x in whole)
        {
            var (first, rest) = Where(x.Key)!.Value;
            items.Add(new DiskItem { Id = "folder:" + x.Key, Tier = Tier.Review, Title = new Words(rest.Last()), Why = new Words("폴더 · ", "Folder · ") + Trail(first, rest) + new Words($" · 파일 {x.Value.Files}개", $" · {x.Value.Files} files"), After = ToBin, Bytes = x.Value.Bytes, Places = { x.Key }, Paths = { x.Key }, Act = Act.Recycle, Busy = Busy(x.Key), Changed = x.Value.Changed, Ticked = false });
        }
        foreach (var f in files)
        {
            if (Where(f.Path) is not { } at || rules.BinRefusal(f.Path) != null || whole.Any(x => Paths.Below(f.Path, x.Key))) continue;
            items.Add(new DiskItem { Id = "file:" + f.Path, Tier = Tier.Review, Title = new Words(at.Parts.Last()), Why = Trail(at.Name, at.Parts), After = ToBin, Bytes = f.Bytes, Places = { f.Path }, Paths = { f.Path }, Act = Act.Recycle, Changed = f.Modified, Ticked = false });
        }
        foreach (string phone in PhoneBackups(s.Home))
            if (w.Sizes.TryGetValue(phone, out var t) && t.Bytes >= 100 * MB)
                items.Add(new DiskItem { Id = "phone-backup", Tier = Tier.Review, Title = new Words("아이폰·아이패드 백업", "iPhone and iPad backups"), Why = new Words("PC에 저장한 기기 백업. Apple 기기 앱이나 iTunes의 ‘백업 관리’에서 고릅니다", "Choose Manage Backups in the Apple Devices app or in iTunes"), Bytes = t.Bytes, Places = { phone }, Ticked = false });
        // Only Windows itself can take these away, so the row leads to its own page
        string drive = Path.GetPathRoot(s.Home);
        foreach (var (id, folder, title, why) in new[] {
            ("windows-old", drive + "Windows.old", new Words("예전 윈도우 (Windows.old)", "The Windows before this one (Windows.old)"), new Words("큰 업데이트 뒤에 남은 이전 윈도우. 되돌릴 생각이 없으면 윈도우의 저장소 설정에서 지웁니다", "Left by a large update. If you will not go back, Storage settings removes it")),
            ("windows-update", Paths.Windows + @"\SoftwareDistribution", new Words("윈도우 업데이트가 받은 파일", "Files Windows Update downloaded"), new Words("윈도우의 저장소 설정에서 지웁니다", "Storage settings removes them")) })
            if (w.Sizes.TryGetValue(folder, out var t) && t.Bytes >= 500 * MB) items.Add(new DiskItem { Id = id, Tier = Tier.Review, Title = title, Why = why, Bytes = t.Bytes, Page = "ms-settings:storagerecommendations", Ticked = false });

        var installers = rules.Own.Where(o => o.Value.En == "Downloads").SelectMany(o => Children(o.Key)).Where(IsInstaller).Select(p => { try { return new FileInfo(p); } catch (Exception) { return null; } })
            .Where(f => f is { Exists: true } && f.Length < 500 * MB && (s.Now - f.LastWriteTimeUtc).TotalDays > 30).ToList();
        if (installers.Sum(f => f!.Length) >= 50 * MB)
        {
            var paths = installers.Select(f => f!.FullName).ToList();
            items.Add(new DiskItem { Id = "installers", Tier = Tier.Review, Title = new Words($"예전 설치 파일 {paths.Count}개", $"{paths.Count} old installers"), Why = new Words("다운로드에 남은 설치 프로그램. 설치가 끝났으면 필요 없습니다", "Setup files left in Downloads"), After = ToBin, Bytes = installers.Sum(f => f!.Length), Places = paths, Paths = paths, Act = Act.Recycle, Ticked = false,
                Pieces = Largest(installers.Select(f => new Piece { Name = f!.Name, Place = Place(f.FullName, s), Paths = { f.FullName }, Bytes = f.Length })) });
        }
        return items;
    }

    /// <summary>A plain .exe in Downloads may be a program somebody uses from there, so its name must say that it installs something</summary>
    static bool IsInstaller(string path)
    {
        string n = Paths.Name(path).ToLowerInvariant();
        return n.EndsWith(".msi") || n.EndsWith(".msix") || n.EndsWith(".iso") || n.EndsWith(".exe") && (n.Contains("setup") || n.Contains("install"));
    }

    // ------------------------------------------------------------ stays

    static IEnumerable<DiskItem> Keep(TreeWalker.Result w, Surroundings s)
    {
        string local = s.Home + @"\AppData\Local";
        foreach (var (id, title, why, places) in new[] {
            ("docker", new Words("Docker"), new Words("프로젝트의 데이터베이스가 들어 있습니다", "Holds the databases of your projects"), new[] { local + @"\Docker" }),
            ("wsl", new Words("리눅스 (WSL)", "Linux (WSL)"), new Words("리눅스에 저장한 파일이 모두 들어 있습니다", "Holds every file you saved in Linux"), LinuxFolders(w, local).ToArray()),
            ("ai-records", new Words("Claude·Codex 대화 기록", "Claude and Codex transcripts"), new Words("지우면 예전 작업을 다시 찾을 수 없습니다", "Without them earlier work cannot be found again"), new[] { s.Home + @"\.claude", s.Home + @"\.codex" }) })
        {
            var here = places.Where(w.Sizes.ContainsKey).ToList(); long bytes = here.Sum(p => w.Sizes[p].Bytes);
            if (bytes >= 50 * MB) yield return new DiskItem { Id = id, Tier = Tier.Keep, Title = title, Why = why, Bytes = bytes, Places = here, Ticked = false };
        }
    }
    static IEnumerable<string> LinuxFolders(TreeWalker.Result w, string local) => w.BigFiles.Where(f => Paths.Same(Paths.Name(f.Path), "ext4.vhdx")).Select(f => Paths.Rest(f.Path, local)).Where(r => r is { Length: >= 2 } && !Paths.Same(r[0], "Docker"))
        .Select(r => Paths.Same(r![0], "Packages") ? local + @"\Packages\" + r[1] : local + @"\" + r[0]).Distinct(StringComparer.OrdinalIgnoreCase);

    public static DiskItem? Bin((long Bytes, long Count) bin) => bin.Bytes < MB ? null
        : new DiskItem { Id = "trash", Tier = Tier.Safe, Title = new Words("휴지통", "Recycle Bin"), Why = new Words($"직접 버린 파일 {bin.Count}개", $"{bin.Count} things you threw away"), After = new Words("비우면 되돌릴 수 없습니다", "Cannot be undone"), Bytes = bin.Bytes, Places = { "shell:RecycleBinFolder" }, Act = Act.EmptyBin, Ticked = false };
    public static DiskPart BinPart(long bytes) => new() { Id = "trash", Name = new Words("휴지통", "Recycle Bin"), Note = new Words("비우면 바로 늘어나는 자리", "Free again as soon as it is emptied"), Bytes = bytes };

    // ------------------------------------------------------------ what the disk is made of

    public const string Unseen = "unseen";

    /// <summary>used is the whole disk; what the folders do not explain is "not measured"</summary>
    public static List<DiskPart> Parts(TreeWalker.Result w, Surroundings s, long used)
    {
        string home = s.Home, local = home + @"\AppData\Local", drive = Path.GetPathRoot(home).TrimEnd('\\');
        long Size(string p) => w.Sizes.TryGetValue(p, out var t) ? t.Bytes : 0;
        List<string> Inside(string p) => w.Sizes.Keys.Where(k => Paths.Rest(k, p) is { Length: 1 }).ToList();
        var parts = new List<DiskPart>(); var counted = new List<string>();
        // Each folder belongs to the first part that names it; a later part that holds it leaves it out
        void Part(string id, Words name, Words note, IEnumerable<string> from, bool open = true)
        {
            var roots = from.Where(w.Sizes.ContainsKey).Where(r => !counted.Any(c => Paths.AtOrBelow(r, c))).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
            roots = roots.Where(r => !roots.Any(o => Paths.Below(r, o))).ToList();
            var minus = counted.Where(c => roots.Any(r => Paths.Below(c, r))).ToList();
            long bytes = roots.Sum(Size) - minus.Sum(Size);
            var kids = (open && roots.Count < 3 ? roots.SelectMany(Inside) : roots).SelectMany(k => minus.Any(m => Paths.Below(m, k)) ? Inside(k) : new List<string> { k }).Where(k => !minus.Any(m => Paths.AtOrBelow(k, m)));
            counted.AddRange(roots);
            if (bytes > 0) parts.Add(new DiskPart { Id = id, Name = name, Note = note, Bytes = bytes, Children = kids.Select(k => new DiskPart.Child { Path = k, Bytes = Size(k) }).Where(c => c.Bytes > 50 * MB).OrderByDescending(c => c.Bytes).Take(8).ToList(), Roots = roots });
        }
        var own = new DeleteRules(home, s.Own).Own.Keys;
        Part("caches", new Words("캐시", "Caches"), new Words("앱과 개발 도구가 다시 만들 수 있는 사본", "Copies apps and tools can make again"), w.Sizes.Keys.Where(k => Paths.Rest(k, home) is { } r && CacheRule.All.Any(c => c.Paths.Any(p => CacheRule.Matches(p, r)))).Concat(new[] { home + @"\.gradle", home + @"\.cache", home + @"\.nuget", local + @"\ms-playwright" }).ToList(), false);
        Part("temp", new Words("임시 파일", "Temporary files"), new Words("작업 중에 잠깐 쓰는 자리", "Used for a while during work"), new[] { local + @"\Temp" }, false);
        Part("ai", new Words("AI 대화 기록", "AI transcripts"), new Words("Claude와 Codex", "Claude and Codex"), new[] { home + @"\.claude", home + @"\.codex" }, false);
        Part("docker", new Words("Docker와 리눅스", "Docker and Linux"), new Words("컨테이너, 데이터베이스, WSL", "Containers, databases, WSL"), new[] { local + @"\Docker" }.Concat(LinuxFolders(w, local)), false);
        Part("own", new Words("내 파일", "My files"), new Words("바탕 화면, 문서, 다운로드, 동영상, 사진", "Desktop, Documents, Downloads, Videos, Pictures"), own);
        Part("apps", new Words("앱", "Apps"), new Words("설치한 프로그램", "Installed programs"), new[] { drive + @"\Program Files", drive + @"\Program Files (x86)", local + @"\Programs" });
        Part("appdata", new Words("앱 데이터", "App data"), new Words("앱이 저장한 내용. Docker와 캐시는 따로 셉니다", "What apps saved. Docker and caches are counted apart"), new[] { home + @"\AppData", drive + @"\ProgramData" });
        Part("work", new Words("작업 폴더와 그 밖", "Projects and the rest"), new Words("프로젝트, 개발 도구, 직접 만든 폴더", "Projects, developer tools, folders of your own"), Inside(home).Concat(w.Sizes.Keys.Where(k => Paths.Up(k) == drive && !Paths.Same(k, Paths.Windows))));
        Part("windows", new Words("윈도우", "Windows"), new Words("시스템과 업데이트 준비 파일", "The system and prepared updates"), new[] { Paths.Windows });
        foreach (var (id, file, name, note) in new[] {
            ("swap", "pagefile.sys", new Words("스왑 (가상 메모리)", "Swap (page file)"), new Words("메모리가 모자랄 때 디스크를 대신 쓰는 자리. 크기는 윈도우가 정합니다", "Disk used in place of memory. Windows chooses its size")),
            ("hibernate", "hiberfil.sys", new Words("최대 절전 파일", "Hibernation file"), new Words("잠들 때 메모리를 적어 두는 자리", "Where memory is written when the PC hibernates")) })
            if (SystemFile(drive + @"\" + file) is var bytes and > 0) parts.Add(new DiskPart { Id = id, Name = name, Note = note, Bytes = bytes + (id == "swap" ? SystemFile(drive + @"\swapfile.sys") : 0) });
        if (s.Bin.Bytes > 0) parts.Add(BinPart(s.Bin.Bytes));
        parts = parts.OrderByDescending(p => p.Bytes).ToList();
        long rest = used - parts.Sum(p => p.Bytes);
        if (rest > 500 * MB) parts.Add(new DiskPart { Id = Unseen, Name = new Words("재지 않은 곳", "Not measured"), Note = new Words("다른 사용자와 시스템의 폴더, 비밀번호와 메일처럼 일부러 열지 않는 곳", "Folders of the system and of other users, or never opened on purpose: passwords, mail"), Bytes = rest });
        return parts;
    }

    /// <summary>The size of a file nobody may open, such as pagefile.sys: the list of its folder tells it</summary>
    static long SystemFile(string path) { try { return new DirectoryInfo(Paths.Up(path) + @"\").GetFiles(Paths.Name(path)).Sum(f => f.Length); } catch (Exception) { return 0; } }
    public static long Swap(string home) { string d = Path.GetPathRoot(home).TrimEnd('\\'); return SystemFile(d + @"\pagefile.sys") + SystemFile(d + @"\swapfile.sys"); }
}

public static class Scanner
{
    /// <summary>The home folder in detail, and every other folder of its disk in one or two lines</summary>
    public static TreeWalker Full(string? at = null, bool gentle = true, int threads = 0)
    {
        string home = at ?? Paths.Home, drive = Path.GetPathRoot(home), users = Paths.Up(home);
        var roots = new List<TreeWalker.Root> { new(home) };
        foreach (string folder in Folders(drive).Where(f => !Paths.AtOrBelow(home, f)).Concat(Folders(users).Where(f => !Paths.Same(f, home)))) roots.Add(new(folder, 1));
        var skip = Privacy.Places(home); skip.Add(drive + "$Recycle.Bin"); skip.Add(drive + "System Volume Information");
        return new TreeWalker(roots.Where(r => !skip.Contains(r.Path)), Catalog.Interest(home).Concat(new[] { Paths.Windows + @"\SoftwareDistribution" }), skip, threads: threads, gentle: gentle);
    }
    /// <summary>Real folders: a link such as "Documents and Settings" leads to one that is counted already</summary>
    static IEnumerable<string> Folders(string at)
    {
        try { return new DirectoryInfo(at.EndsWith(@"\") ? at : at + @"\").GetDirectories().Where(d => (d.Attributes & FileAttributes.ReparsePoint) == 0).Select(d => d.FullName.TrimEnd('\\')).ToList(); } catch (Exception) { return Array.Empty<string>(); }
    }

    /// <summary>Only the places of caches: the first list is there within seconds while the rest is measured</summary>
    public static TreeWalker Quick(string? at = null)
    {
        string home = at ?? Paths.Home;
        var places = Catalog.Interest(home).Where(p => Directory.Exists(p)).OrderBy(p => p, StringComparer.OrdinalIgnoreCase).ToList();
        // One below another would be counted twice
        var roots = new List<string>();
        foreach (string p in places) if (!roots.Any(r => Paths.AtOrBelow(p, r))) roots.Add(p);
        return new TreeWalker(roots.Select(r => new TreeWalker.Root(r, 0)), places, Privacy.Places(home), gentle: false);
    }

    public static DiskReport Report(TreeWalker walker, Surroundings around, ICollection<string>? kept, bool partial = false)
    {
        var watch = System.Diagnostics.Stopwatch.StartNew();
        var w = walker.Go(); var v = Volume.Now(around.Home);
        return new DiskReport { At = DateTime.UtcNow, Total = v.Total, Free = v.Free, Items = Catalog.Items(w, around, kept), Parts = partial ? new() : Catalog.Parts(w, around, v.Total - v.Free), Denied = w.Shut.Count(p => Paths.Below(p, around.Home)), Partial = partial, Seconds = watch.Elapsed.TotalSeconds };
    }
}
