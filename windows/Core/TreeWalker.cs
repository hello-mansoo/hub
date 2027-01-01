using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;

namespace Crew;

/// <summary>Sums of one folder with everything below it</summary>
public sealed class Totals
{
    public long Bytes; public int Files;
    /// <summary>Folders that could not be opened</summary>
    public int Denied;
    /// <summary>Newest change inside (FILETIME)</summary>
    public long Newest;
    public void Add(Totals o) { Bytes += o.Bytes; Files += o.Files; Denied += o.Denied; Newest = Math.Max(Newest, o.Newest); }
    public DateTime Changed => DateTime.FromFileTimeUtc(Newest);
}

public sealed class BigFile { public string Path = ""; public long Bytes; public DateTime Modified; }

/// <summary>Holds the walk back on a disk that falls behind.
///
/// Giving way by priority is not enough: a slow disk works through its queue in order, and every other program waits behind our questions.
/// So a slow answer is followed by a break, and after a real pause of the disk the walk asks less often, then slowly more often again.
/// A quick disk never notices any of this. macOS does the same by itself for work at a low priority, so the Mac app has nothing like it.</summary>
public sealed class Pace
{
    readonly double most; readonly object door = new(); double gap, last = -1000;
    /// <param name="most">The longest break between two folders (ms)</param>
    public Pace(double most = 20) { this.most = most; }

    /// <summary>How long to rest (ms) after a folder that took so long</summary>
    /// <param name="now">A clock in ms</param>
    /// <param name="first">One thread rests less, so that the walk goes on</param>
    /// <param name="debt">Short breaks of this thread, kept until they are worth a rest</param>
    public int Rest(double took, double now, bool first, ref double debt)
    {
        lock (door)
        {
            if (took <= 50) gap = gap < 0.3 ? 0 : gap * 0.9995;
            else if (now - last > 300) { gap = Math.Min(most, Math.Max(2, gap * 2)); last = now; }
            debt += gap;
        }
        double rest = took > 4 ? Math.Min(1500, took * (first ? 1 : 8)) : 0;
        if (debt >= 16) { rest += debt; debt = 0; }
        return (int)rest;
    }
}

/// <summary>Walks folders once and keeps the size of every folder somebody will ask about.
///
/// One call answers name, kind and size on the disk for many files at once, so nothing is opened or read. Links and mounted disks are not
/// followed, files that live only in the cloud are not downloaded, and a file with two names (the Windows folder is full of them) counts once.
/// The threads give way to every other program, and there is only one of them on a disk with moving parts.</summary>
public sealed unsafe class TreeWalker
{
    public sealed class Result
    {
        public Dictionary<string, Totals> Sizes = new(StringComparer.OrdinalIgnoreCase);
        /// <summary>Folders a build or an install makes again (node_modules, .next …), outermost only</summary>
        public Dictionary<string, Totals> Generated = new(StringComparer.OrdinalIgnoreCase);
        public List<BigFile> BigFiles = new();
        /// <summary>Folders Windows did not let us open</summary>
        public List<string> Shut = new();
    }
    public static readonly HashSet<string> GeneratedNames = new(StringComparer.OrdinalIgnoreCase) { "node_modules", ".next", ".next-e2e", ".turbo", ".venv", "venv" };

    /// <summary>No real folder lies this deep. A copy that ran wild can (folders in folders, thousands of them), and going down all the way would use up the stack and end WinCrew.</summary>
    public const int Deepest = 400;

    /// <summary>A place to start. Every folder down to Keep levels below it is recorded.</summary>
    public readonly struct Root { public readonly string Path; public readonly int Keep; public Root(string path, int keep = 3) { Path = path; Keep = keep; } }

    sealed class Node
    {
        public readonly string Path; public readonly Node? Parent; public readonly int Depth, Keep; public readonly bool Made, Linked;
        public readonly Totals Totals = new(); public int Pending = 1;
        public Node(string path, Node? parent, int depth, int keep, bool made, bool linked) { Path = path; Parent = parent; Depth = depth; Keep = keep; Made = made; Linked = linked; }
        public bool Top => Parent is { Made: false } && GeneratedNames.Contains(Paths.Name(Path));
    }
    /// <summary>A folder on the way down inside one thread. It becomes a Node only when other threads take over a part of it.</summary>
    sealed class Step
    {
        public readonly string Path; public readonly Step? Up; public readonly Node From; public readonly int Depth; public readonly bool Made, Linked; public Node? Node;
        public Step(string path, Step? up, Node from, int depth, bool made, bool linked) { Path = path; Up = up; From = from; Depth = depth; Made = made; Linked = linked; }
    }

    readonly Root[] roots; readonly HashSet<string> interest, skip; readonly long big; readonly int threads; readonly bool gentle;
    readonly object door = new(); readonly Stack<Node> queue = new(); readonly HashSet<long> linked = new(); readonly Result result = new();
    int open, waiting, started; long walked, seen; volatile bool stopped;
    readonly Pace pace; readonly Stopwatch clock = Stopwatch.StartNew(); [ThreadStatic] static double debt; [ThreadStatic] static bool first;

    public TreeWalker(IEnumerable<Root> roots, IEnumerable<string>? interest = null, IEnumerable<string>? skip = null, long bigFileBytes = 300_000_000, int threads = 0, bool gentle = true)
    {
        this.roots = roots.ToArray(); this.gentle = gentle; big = bigFileBytes;
        this.interest = new(interest ?? Array.Empty<string>(), StringComparer.OrdinalIgnoreCase); this.skip = new(skip ?? Array.Empty<string>(), StringComparer.OrdinalIgnoreCase);
        this.threads = threads > 0 ? threads : Volume.Turning ? 1 : Math.Min(4, Math.Max(1, Environment.ProcessorCount / 2));
        pace = new Pace(this.threads == 1 ? 5 : 20);
    }

    public long BytesSoFar => Interlocked.Read(ref walked);
    public long FoldersSoFar => Interlocked.Read(ref seen);
    public void Cancel() { lock (door) { stopped = true; queue.Clear(); Monitor.PulseAll(door); } }

    public Result Go()
    {
        foreach (var r in roots) queue.Push(new Node(r.Path, null, 0, r.Keep, false, HasLinks(r.Path)));
        open = queue.Count;
        var all = Enumerable.Range(0, threads).Select(_ => new Thread(Work, 4 << 20) { IsBackground = true, Name = "walk" }).ToList();
        all.ForEach(t => t.Start()); all.ForEach(t => t.Join());
        result.BigFiles.Sort((a, b) => b.Bytes.CompareTo(a.Bytes));
        return result;
    }

    /// <summary>Places where one file commonly has several names</summary>
    static bool HasLinks(string path) => Paths.Same(path, Paths.Windows) || Paths.Name(path).Equals("pnpm", StringComparison.OrdinalIgnoreCase);

    void Work()
    {
        Native.GiveWay(gentle); first = Interlocked.Increment(ref started) == 1; debt = 0;
        const int size = 128 * 1024;
        byte* buffer = (byte*)Marshal.AllocHGlobal(size);
        try
        {
            while (true)
            {
                Node node;
                lock (door)
                {
                    while (queue.Count == 0 && open > 0 && !stopped) { waiting++; Monitor.Wait(door); waiting--; }
                    if (stopped || queue.Count == 0) { Monitor.PulseAll(door); return; }
                    node = queue.Pop();
                }
                var local = new Result();
                var sum = List(node.Path, node.Linked || node.Made, buffer, size, local, out var folders);
                // A piece of work is one folder near the top. Further in, a thread takes everything below by itself.
                bool split = node.Depth < 6;
                var children = new List<Node>();
                foreach (string name in folders)
                {
                    string path = node.Path + @"\" + name;
                    if (skip.Contains(path)) continue;
                    bool made = GeneratedNames.Contains(name);
                    if (split) children.Add(new Node(path, node, node.Depth + 1, node.Keep, node.Made || made, node.Linked || HasLinks(path)));
                    else sum.Add(Descend(new Step(path, null, node, node.Depth + 1, node.Made || made, node.Linked || HasLinks(path)), buffer, size, local, made && !node.Made));
                }
                Finish(node, sum, children, local);
            }
        }
        finally { Marshal.FreeHGlobal((IntPtr)buffer); }
    }

    /// <summary>Everything below one folder. Returns what the caller has to add: nothing once the folder was shared, Finish adds it then.</summary>
    Totals Descend(Step step, byte* buffer, int size, Result local, bool top)
    {
        if (stopped || step.Depth > Deepest) return new Totals();
        var sum = List(step.Path, step.Linked || step.Made, buffer, size, local, out var folders);
        folders.RemoveAll(n => skip.Contains(step.Path + @"\" + n));
        while (folders.Count > 0)
        {
            // Other threads have nothing to do: they get the folders that are left here.
            // Otherwise the last deep folder keeps one thread busy for minutes while the others wait.
            if (Share(step, folders)) break;
            string name = folders[folders.Count - 1]; folders.RemoveAt(folders.Count - 1);
            bool made = GeneratedNames.Contains(name); string path = step.Path + @"\" + name;
            sum.Add(Descend(new Step(path, step, step.From, step.Depth + 1, step.Made || made, step.Linked || HasLinks(path)), buffer, size, local, made && !step.Made));
        }
        if (step.Node != null) { Finish(step.Node, sum, new(), new()); return new Totals(); }
        if (top) local.Generated[step.Path] = sum;
        if (interest.Contains(step.Path)) local.Sizes[step.Path] = sum;
        return sum;
    }

    bool Share(Step step, List<string> names)
    {
        lock (door)
        {
            if (waiting == 0 || queue.Count > 0 || stopped) return false;
            // The folder and the ones above it wait for the shared part before their sums are complete
            Node Make(Step s)
            {
                if (s.Node != null) return s.Node;
                var up = s.Up != null ? Make(s.Up) : s.From;
                up.Pending++; open++;
                return s.Node = new Node(s.Path, up, s.Depth, s.From.Keep, s.Made, s.Linked);
            }
            var parent = Make(step);
            parent.Pending += names.Count; open += names.Count;
            foreach (string n in names) { string path = step.Path + @"\" + n; queue.Push(new Node(path, parent, step.Depth + 1, step.From.Keep, step.Made || GeneratedNames.Contains(n), step.Linked || HasLinks(path))); }
            Monitor.PulseAll(door);
            return true;
        }
    }

    void Finish(Node node, Totals sum, List<Node> children, Result local)
    {
        lock (door)
        {
            foreach (var s in local.Sizes) result.Sizes[s.Key] = s.Value;
            foreach (var s in local.Generated) result.Generated[s.Key] = s.Value;
            result.BigFiles.AddRange(local.BigFiles); result.Shut.AddRange(local.Shut);
            node.Totals.Add(sum);
            node.Pending += children.Count - 1; open += children.Count;
            foreach (var c in children) queue.Push(c);
            for (Node? n = node; n is { Pending: 0 };)
            {
                open--;
                if (n.Depth <= n.Keep || interest.Contains(n.Path)) result.Sizes[n.Path] = n.Totals;
                if (n.Top) result.Generated[n.Path] = n.Totals;
                if (n.Parent == null) break;
                n.Parent.Totals.Add(n.Totals); n.Parent.Pending--;
                n = n.Parent;
            }
            Monitor.PulseAll(door);
        }
    }

    /// <summary>One folder, and a rest when the disk needs it</summary>
    Totals List(string path, bool links, byte* buffer, int size, Result local, out List<string> folders)
    {
        double from = clock.Elapsed.TotalMilliseconds;
        var sum = Look(path, links, buffer, size, local, out folders);
        double now = clock.Elapsed.TotalMilliseconds; int rest = gentle ? pace.Rest(now - from, now, first, ref debt) : 0;
        if (rest > 0 && !stopped) Thread.Sleep(rest);
        return sum;
    }

    /// <summary>One folder: the sum of its files, and the names of the folders inside</summary>
    Totals Look(string path, bool links, byte* buffer, int size, Result local, out List<string> folders)
    {
        var sum = new Totals(); folders = new();
        using var h = Native.OpenFolder(path);
        if (h.IsInvalid)
        {
            int error = Marshal.GetLastWin32Error();
            if (error != 2 && error != 3 && error != 267) { sum.Denied = 1; local.Shut.Add(path); }
            return sum;
        }
        // FILE_ID_BOTH_DIR_INFO: next 0, changed 24, size on the disk 48, attributes 56, length of the name 60, kind of link 64, file id 96, name 104
        while (!stopped && Native.GetFileInformationByHandleEx(h, 10, buffer, size))
        {
            for (byte* e = buffer; ; e += *(uint*)e)
            {
                uint about = *(uint*)(e + 56); int length = *(int*)(e + 60) / 2; char* name = (char*)(e + 104);
                if ((about & Native.IsFolder) != 0)
                {
                    bool dots = length == 1 && name[0] == '.' || length == 2 && name[0] == '.' && name[1] == '.';
                    // A link or a mounted disk leads elsewhere (the name surrogate bit); a folder of OneDrive is a reparse point too, but it is the folder itself
                    bool elsewhere = (about & Native.IsLink) != 0 && (*(uint*)(e + 64) & 0x20000000) != 0;
                    if (!dots && !elsewhere && (about & Native.RecallOnOpen) == 0) folders.Add(new string(name, 0, length));
                }
                else
                {
                    bool first = true;
                    if (links) { long id = *(long*)(e + 96); lock (linked) first = linked.Add(id); }
                    if (first)
                    {
                        long bytes = *(long*)(e + 48), changed = *(long*)(e + 24);
                        sum.Files++; sum.Bytes += bytes; sum.Newest = Math.Max(sum.Newest, changed);
                        if (bytes >= big) local.BigFiles.Add(new BigFile { Path = path + @"\" + new string(name, 0, length), Bytes = bytes, Modified = DateTime.FromFileTimeUtc(Math.Max(0, changed)) });
                    }
                }
                if (*(uint*)e == 0) break;
            }
        }
        Interlocked.Add(ref walked, sum.Bytes); Interlocked.Increment(ref seen);
        return sum;
    }
}
