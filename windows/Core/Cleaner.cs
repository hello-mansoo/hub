using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;

namespace Crew;

public sealed class CleanResult
{
    public string Id { get; set; } = "";
    public Words Title { get; set; } = new();
    public bool Ok { get; set; }
    public Words Message { get; set; } = new();
}

public sealed class CleanSummary
{
    public DateTime At { get; set; }
    public List<CleanResult> Results { get; set; } = new();
    public long FreeBefore { get; set; }
    public long FreeAfter { get; set; }
    /// <summary>What the disk really gained. Other programs write at the same time, so it can differ from the sum of the items.</summary>
    public long Gained => FreeAfter - FreeBefore;
}

public sealed class Cleaner
{
    readonly DeleteRules rules; readonly Func<HashSet<string>?> running; readonly Func<string, Words?> recycle; readonly string? log; readonly Surroundings around;

    /// <param name="running">Program files running now. null when Windows does not say: then nothing is deleted.</param>
    public Cleaner(DeleteRules? rules = null, Func<HashSet<string>?>? running = null, Func<string, Words?>? recycle = null, string? log = null, Surroundings? around = null)
    {
        this.rules = rules ?? new DeleteRules(); this.running = running ?? (() => Programs.RunningFiles() is { Count: > 0 } r ? r : null); this.recycle = recycle ?? Native.Recycle; this.log = log;
        this.around = around ?? new Surroundings { Home = this.rules.Home };
    }

    public CleanSummary Clean(IEnumerable<DiskItem> items, Action<DiskItem>? progress = null)
    {
        var s = new CleanSummary { At = DateTime.UtcNow, FreeBefore = Volume.Now().Free };
        foreach (var i in items)
        {
            progress?.Invoke(i);
            var (ok, message) = (false, InUse);
            try { (ok, message) = Clean(i); } catch (Exception x) { Problems.Note("clean", x.ToString()); message = new Words(x.Message); }
            s.Results.Add(new CleanResult { Id = i.Id, Title = i.Title, Ok = ok, Message = message });
        }
        s.FreeAfter = Volume.Now().Free;
        if (log != null) Problems.Keep(Json.Text(s), log);
        return s;
    }

    (bool, Words) Clean(DiskItem item)
    {
        // Asked again here: a program may have been opened since the list was made
        if (running() is not { } open) return (false, new Words("지금 켜진 프로그램을 알 수 없어 그대로 두었습니다", "Windows does not say what is open, so nothing was touched"));
        if (open.Overlaps(item.CloseFirst)) return (false, new Words("앱이 켜져 있어 그대로 두었습니다", "The app is open, so nothing was touched"));
        switch (item.Act)
        {
            case Act.DockerBuildCache or Act.DockerDanglingImages:
                if (Docker.Path is not { } docker) return (false, new Words("Docker를 찾지 못했습니다", "Docker was not found"));
                if (!Docker.Here(docker)) return (false, new Words("Docker가 다른 컴퓨터를 보고 있어 그대로 두었습니다", "Docker works on another computer now, so nothing was touched"));
                bool done = Run.Program(docker, item.Act == Act.DockerBuildCache ? new[] { "builder", "prune", "-f" } : new[] { "image", "prune", "-f" }, 180).Ok;
                return (done, done ? new Words("비웠습니다", "Cleared") : new Words("Docker가 응답하지 않았습니다", "Docker did not answer"));
            case Act.EmptyBin:
                bool empty = Native.EmptyRecycleBin(Path.GetPathRoot(rules.Home));
                return (empty, empty ? new Words("비웠습니다", "Cleared") : new Words("일부 파일을 지우지 못했습니다", "Some files could not be deleted"));
            case Act.Remove:
                if (item.Tier != Tier.Safe) return (false, new Words("지워도 되는 항목이 아닙니다", "Not on the list of things that may go"));
                var failed = new List<Words>();
                foreach (string path in item.Paths)
                {
                    if (rules.Refusal(path) is { } why) failed.Add(why);
                    // Somebody has come back to the project since the list was made
                    else if (TreeWalker.GeneratedNames.Contains(Paths.Name(path)) && Directory.Exists(path) && !Catalog.IdleProject(path, around)) failed.Add(InUse);
                    else if (Paths.Same(Paths.Up(path), rules.Home + @"\AppData\Local\Temp") && Directory.Exists(path) && (!Catalog.StaleTemp(path, around) || (around.Now - Remover.Newest(path)).TotalDays <= 7)) failed.Add(InUse);
                    else if (Remover.Remove(path) is { } left) failed.Add(left);
                }
                if (failed.Count == 0) return (true, new Words("지웠습니다", "Deleted"));
                if (failed.Count == item.Paths.Count) return (false, failed[0]);
                return (true, new Words($"{failed.Count}곳은 남았습니다: {failed[0].Ko}", $"{failed.Count} left: {failed[0].En}"));
            case Act.Recycle:
                var stayed = item.Paths.Select(p => around.InUse(p) ? InUse : rules.BinRefusal(p) ?? recycle(p)).Where(w => w != null).ToList();
                bool forGood = stayed.RemoveAll(w => w!.Equals(Native.ForGood)) > 0;
                if (stayed.Count == 0) return (true, forGood ? Native.ForGood : new Words("휴지통으로 옮겼습니다", "Moved to the Recycle Bin"));
                return (false, !stayed[0]!.Equals(Native.NotMoved) && stayed.All(w => w!.Equals(stayed[0]!)) ? stayed[0]! : new Words($"{stayed.Count}개를 옮기지 못했습니다", $"{stayed.Count} could not be moved"));
            default:
                return (false, new Words("지우는 항목이 아닙니다", "Nothing to delete here"));
        }
    }
    public static readonly Words InUse = new("쓰는 중이라 그대로 두었습니다", "In use, so nothing was touched");
}

/// <summary>What became of one thing that was asked to go</summary>
public sealed class Gone
{
    public DiskItem Item = new();
    /// <summary>Of its places those that are still there, and how large they are now</summary>
    public Dictionary<string, long> Left = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Looks only at the places that were asked to go. What nothing happened to is not in the answer.</summary>
    public static List<Gone> Look(IEnumerable<DiskItem> asked, CleanSummary summary)
    {
        var ok = new HashSet<string>(summary.Results.Where(r => r.Ok).Select(r => r.Id)); var found = new List<Gone>();
        foreach (var i in asked)
        {
            if (!i.ByPath) { if (ok.Contains(i.Id)) found.Add(new Gone { Item = i }); continue; }
            var here = i.Paths.Where(p => Native.GetFileAttributes(Paths.Long(p)) != Native.NoFile).ToList();
            if (here.Count == i.Paths.Count && !ok.Contains(i.Id)) continue;
            var g = new Gone { Item = i }; foreach (string p in here) g.Left[p] = Size(p);
            found.Add(g);
        }
        return found;
    }
    internal static long Size(string path)
    {
        try { if (!Directory.Exists(path)) return new FileInfo(path).Length; } catch (Exception) { return 0; }
        return new TreeWalker(new[] { new TreeWalker.Root(path, 0) }, threads: 2).Go().Sizes.TryGetValue(path, out var t) ? t.Bytes : 0;
    }
}

public static class Settling
{
    /// <summary>Takes out of the list what was deleted, so that the whole disk need not be measured again. Right as well for a result that
    /// was measured while something was being deleted: what it did not see is not subtracted a second time.</summary>
    public static void Settle(this DiskReport r, IEnumerable<Gone> gone, long free, DiskItem? bin = null)
    {
        r.Free = free;
        foreach (var g in gone)
        {
            int at = r.Items.FindIndex(x => x.Id == g.Item.Id); if (at < 0) continue;
            var i = r.Items[at]; long before = i.Bytes;
            if (!g.Item.ByPath || !i.ByPath) { r.Items.RemoveAt(at); Subtract(r, before, null, i.Id); continue; }
            var asked = new HashSet<string>(g.Item.Paths, StringComparer.OrdinalIgnoreCase);
            bool Stays(string p) => !asked.Contains(p) || g.Left.ContainsKey(p);
            long Size(IEnumerable<string> paths) => paths.Sum(p => g.Left.TryGetValue(p, out long b) ? b : 0);
            var stay = i.Paths.Where(Stays).ToList(); long bytes = before; var pieces = new List<Piece>();
            if (i.Pieces.Count == 0)
            {
                if (i.Paths.All(asked.Contains)) bytes = Size(stay);
                else if (stay.Count < i.Paths.Count) bytes = Math.Max(0, before - Math.Max(0, g.Item.Bytes - Size(asked)));
                Subtract(r, before - bytes, i.Paths.FirstOrDefault(), i.Id);
            }
            else
            {
                foreach (var p in i.Pieces)
                {
                    var left = p.Paths.Where(Stays).ToList(); long now = left.Count == 0 ? 0 : p.Paths.All(asked.Contains) ? Size(p.Paths) : p.Bytes;
                    Subtract(r, p.Bytes - now, p.Paths.FirstOrDefault(), i.Id);
                    if (left.Count > 0) pieces.Add(new Piece { Name = p.Name, Place = p.Place, Changed = p.Changed, Paths = left, Bytes = now });
                }
                bytes = pieces.Sum(p => p.Bytes);
            }
            if (stay.Count == 0 || bytes < 1_000_000) r.Items.RemoveAt(at);
            else { i.Paths = stay; i.Places = i.Places.Where(Stays).ToList(); i.Pieces = pieces; i.Bytes = bytes; }
        }
        if (bin != null)
        {
            r.Items.RemoveAll(x => x.Id == bin.Id); r.Items.Add(bin);
            if (r.Parts.FirstOrDefault(p => p.Id == bin.Id) is { } part) part.Bytes = bin.Bytes; else if (r.Parts.Count > 0) r.Parts.Add(Catalog.BinPart(bin.Bytes));
        }
        // What the folders do not explain
        if (r.Parts.FirstOrDefault(p => p.Id == Catalog.Unseen) is { } rest) rest.Bytes = Math.Max(0, r.Used - r.Parts.Where(p => p != rest).Sum(p => p.Bytes));
        r.Parts.RemoveAll(p => p.Bytes <= 0);
    }

    static void Subtract(DiskReport r, long bytes, string? path, string id)
    {
        if (bytes <= 0) return;
        // The Recycle Bin by its name; otherwise the part with the nearest folder above
        var part = r.Parts.FirstOrDefault(p => p.Id == id); int nearest = 0;
        if (part == null && path != null) foreach (var p in r.Parts) foreach (string root in p.Roots) if (root.Length > nearest && Paths.AtOrBelow(path, root)) { part = p; nearest = root.Length; }
        if (part == null) return;
        part.Bytes = Math.Max(0, part.Bytes - bytes);
        if (path != null && part.Children.FirstOrDefault(c => Paths.AtOrBelow(path, c.Path)) is { } child) child.Bytes -= bytes;
        part.Children.RemoveAll(c => c.Bytes < 50_000_000);
    }
}

/// <summary>Deletes a folder that DeleteRules allowed. First it gets another name: Windows refuses that while any program has anything inside open,
/// so a folder in use stays whole instead of losing half of its files. Programs and libraries that run are not "open" for Windows, so they are asked one by one.
/// What was begun is written down, and ended at the next start if the PC was switched off meanwhile.</summary>
public static unsafe class Remover
{
    const string Mark = ".wincrew-removing";

    /// <summary>null when everything is gone, otherwise what happened</summary>
    public static Words? Remove(string path)
    {
        string aside = path + Mark;
        if (!End(aside)) return Some;
        uint about = Native.GetFileAttributes(Paths.Long(path));
        if (about == Native.NoFile) { Forget(path); return null; }
        if (Loaded(path, about)) return Cleaner.InUse;
        Note(path);
        if (!Native.MoveFileEx(Paths.Long(path), Paths.Long(aside), 0))
        {
            int error = Marshal.GetLastWin32Error(); Forget(path);
            return error == 2 || error == 3 ? null : Cleaner.InUse;
        }
        if (Delete(aside, about)) { Forget(path); return null; }
        // What could not go gets its name back, so that the next look at the disk finds it again. If a program has made a new one meanwhile, the rest goes next time.
        if (Native.MoveFileEx(Paths.Long(aside), Paths.Long(path), 0)) Forget(path);
        return Some;
    }
    static readonly Words Some = new("일부 파일을 지우지 못했습니다", "Some files could not be deleted");

    /// <summary>What was begun and not ended, one path in a line</summary>
    public static string Notes => Paths.Support + @"\removing.txt";
    static string[] Begun() { try { return File.Exists(Notes) ? File.ReadAllLines(Notes) : Array.Empty<string>(); } catch (Exception x) when (x is IOException or UnauthorizedAccessException) { return Array.Empty<string>(); } }
    // On a disk without a free byte there is no note. Deleting is what helps then, and the next delete of the same folder ends one that was cut short.
    static void Note(string path) { try { using var f = new FileStream(Notes, FileMode.Append); byte[] b = Encoding.UTF8.GetBytes(path + "\r\n"); f.Write(b, 0, b.Length); f.Flush(true); } catch (Exception x) when (x is IOException or UnauthorizedAccessException) { } }
    static void Forget(string path)
    {
        string[] all = Begun(), left = all.Where(p => p != path).ToArray();
        if (left.Length < all.Length) try { if (left.Length == 0) File.Delete(Notes); else File.WriteAllLines(Notes, left); } catch (Exception x) when (x is IOException or UnauthorizedAccessException) { }
    }
    static bool End(string aside) { uint about = Native.GetFileAttributes(Paths.Long(aside)); return about == Native.NoFile || Delete(aside, about); }
    /// <summary>Ends what an earlier WinCrew began. The same rules decide again.</summary>
    public static void Continue(DeleteRules rules)
    {
        foreach (string path in Begun().Distinct())
            if (rules.Refusal(path) == null && Paths.Same(Native.RealPath(Paths.Up(path)) ?? "", Paths.Up(path)) && !End(path + Mark)) continue;
            else Forget(path);
    }

    /// <summary>Does a program or a library in here run? Windows does not let those be opened for writing.</summary>
    static bool Loaded(string path, uint about, int depth = 0)
    {
        if ((about & Native.IsLink) != 0 || depth > TreeWalker.Deepest) return false;
        if ((about & Native.IsFolder) != 0) return List(path).Any(x => Loaded(path + @"\" + x.Name, x.About, depth + 1));
        if (!code.Contains(Path.GetExtension(path))) return false;
        using var h = Native.CreateFile(Paths.Long(path), Native.WriteData, Native.ShareAll, IntPtr.Zero, Native.OpenExisting, Native.OpenLink, IntPtr.Zero);
        return h.IsInvalid && Marshal.GetLastWin32Error() == 32;  // ERROR_SHARING_VIOLATION
    }
    static readonly HashSet<string> code = new(StringComparer.OrdinalIgnoreCase) { ".exe", ".dll", ".pyd", ".node", ".ocx", ".cpl", ".scr", ".com" };

    /// <summary>The newest change of any file inside</summary>
    /// <param name="skip">Names of folders that say nothing</param>
    public static DateTime Newest(string path, Func<string, bool>? skip = null)
    {
        long newest = 0;
        void Look(string folder, int depth = 0) { if (depth <= TreeWalker.Deepest) foreach (var x in List(folder)) if ((x.About & Native.IsFolder) == 0) newest = Math.Max(newest, x.Changed); else if ((x.About & Native.IsLink) == 0 && skip?.Invoke(x.Name) != true) Look(folder + @"\" + x.Name, depth + 1); }
        Look(path); return DateTime.FromFileTimeUtc(Math.Max(0, newest));
    }

    static bool Delete(string path, uint about, int depth = 0)
    {
        if (depth > TreeWalker.Deepest) return false;
        string p = Paths.Long(path);
        if ((about & Native.IsReadOnly) != 0) Native.SetFileAttributes(p, about & ~Native.IsReadOnly);
        if ((about & Native.IsFolder) == 0) return Native.DeleteFile(p) || Marshal.GetLastWin32Error() == 2;
        bool all = true;
        // Of a link only the link goes, never what it leads to (pnpm fills node_modules with them)
        if ((about & Native.IsLink) == 0)
            foreach (var (name, a, _) in List(path)) all &= Delete(path + @"\" + name, a, depth + 1);
        return (Native.RemoveDirectory(p) || Marshal.GetLastWin32Error() == 2) && all;
    }

    static List<(string Name, uint About, long Changed)> List(string path)
    {
        var all = new List<(string, uint, long)>();
        // Opened as what it is: a folder that somebody has just swapped for a link leads nowhere
        using var h = Native.OpenFolder(path, Native.ListFolder, Native.OpenLink);
        if (h.IsInvalid) return all;
        const int size = 64 * 1024;
        byte* buffer = (byte*)Marshal.AllocHGlobal(size);
        try
        {
            while (Native.GetFileInformationByHandleEx(h, 10, buffer, size))
                for (byte* e = buffer; ; e += *(uint*)e)
                {
                    string name = new((char*)(e + 104), 0, *(int*)(e + 60) / 2);
                    if (name != "." && name != "..") all.Add((name, *(uint*)(e + 56), *(long*)(e + 24)));
                    if (*(uint*)e == 0) break;
                }
        }
        finally { Marshal.FreeHGlobal((IntPtr)buffer); }
        return all;
    }
}

public static class Docker
{
    public static string? Path => new[] { Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles) + @"\Docker\Docker\resources\bin\docker.exe" }.FirstOrDefault(File.Exists);

    /// <summary>Docker can be set to work on another computer (a context, DOCKER_HOST). What lies there is not on this disk and not ours to clear.</summary>
    public static bool Here(string docker) => Here(Environment.GetEnvironmentVariable("DOCKER_HOST") ?? "", Run.Program(docker, new[] { "context", "show" }, 5).Out.Trim());
    public static bool Here(string host, string context) => (host == "" || host.StartsWith("npipe:")) && context is ("default" or "desktop-linux" or "desktop-windows" or "rancher-desktop");

    /// <summary>What "docker system df" says may go: build cache and unnamed images. null when Docker is off.</summary>
    public static (long Build, long Dangling)? Reclaimable()
    {
        if (Path is not { } docker || !Here(docker)) return null;
        var r = Run.Program(docker, new[] { "system", "df", "--format", "{{.Type}}\t{{.Reclaimable}}" }, 12);
        if (!r.Ok) return null;
        long build = Lines(r.Out).Select(l => l.Split('\t')).Where(c => c.Length == 2 && c[0] == "Build Cache").Sum(c => Parse(c[1]));
        return (build, Lines(Run.Program(docker, new[] { "images", "-f", "dangling=true", "--format", "{{.Size}}" }, 12).Out).Sum(Parse));
    }
    static IEnumerable<string> Lines(string s) => s.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);

    /// <summary>"1.24GB (30%)" → bytes</summary>
    public static long Parse(string text)
    {
        string t = text.Split(' ')[0];
        foreach (var (unit, by) in new[] { ("TB", 1e12), ("GB", 1e9), ("MB", 1e6), ("kB", 1e3), ("B", 1.0) })
            if (t.EndsWith(unit)) return double.TryParse(t.Substring(0, t.Length - unit.Length), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out double n) ? (long)(n * by) : 0;
        return 0;
    }
}
