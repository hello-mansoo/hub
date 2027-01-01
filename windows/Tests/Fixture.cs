global using static Crew.Tests.Helpers;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using Xunit;

// The tests use the real disk, the real power plan and real programs, one after the other
[assembly: CollectionBehavior(DisableTestParallelization = true)]

namespace Crew.Tests;

/// <summary>A made-up home folder on the real disk</summary>
public sealed class FakeHome : IDisposable
{
    public readonly string Home;
    public readonly Surroundings Around;
    public FakeHome()
    {
        string temp = Native.RealPath(Path.GetTempPath().TrimEnd('\\'))!;
        Home = temp + @"\wc-" + Guid.NewGuid().ToString("N").Substring(0, 8);
        Directory.CreateDirectory(Home);
        Around = new Surroundings { Home = Home };
    }
    public string this[string path] => Home + @"\" + path;
    public string Put(string path, int bytes = 1000, double daysAgo = 0)
    {
        string p = this[path]; Directory.CreateDirectory(Path.GetDirectoryName(p)); File.WriteAllBytes(p, new byte[bytes]); File.SetLastWriteTimeUtc(p, DateTime.UtcNow.AddDays(-daysAgo)); return p;
    }
    public void Age(string path, double days)
    {
        var d = new DirectoryInfo(this[path]); var t = DateTime.UtcNow.AddDays(-days);
        foreach (var f in d.GetFileSystemInfos("*", SearchOption.AllDirectories)) { f.CreationTimeUtc = t; f.LastWriteTimeUtc = t; }
        d.CreationTimeUtc = t; d.LastWriteTimeUtc = t;
    }
    /// <summary>A project with a lock file that nobody touched for some days</summary>
    public string Project(string path, double days, int bytes = 30_000_000, bool locked = true)
    {
        Put(path + @"\package.json", 100); if (locked) Put(path + @"\package-lock.json", 100); Put(path + @"\src\index.js", 100); Put(path + @"\node_modules\lib\index.js", bytes);
        Age(path, days); return this[path];
    }
    public TreeWalker.Result Walk(int threads = 4) => new TreeWalker(new[] { new TreeWalker.Root(Home) }, Catalog.Interest(Home), Privacy.Places(Home), threads: threads, gentle: false).Go();
    public List<DiskItem> Items() => Catalog.Items(Walk(), Around);
    public DeleteRules Rules => new(Home);
    public Cleaner Cleaner(params string[] running) => new(Rules, () => new(running, StringComparer.OrdinalIgnoreCase), around: Around);
    public void Dispose() { Remover.Remove(Home); }
}

public static class Helpers
{
    public static void Junction(string from, string to) { var r = Run.Program(Paths.Windows + @"\System32\cmd.exe", new[] { "/c", "mklink", "/J", from, to }); Assert.True(r.Ok, r.Err); }
    public static void Until(Func<bool> ok, double seconds, string what) { var w = Stopwatch.StartNew(); while (!ok()) { Assert.True(w.Elapsed.TotalSeconds < seconds, "waited in vain: " + what); System.Threading.Thread.Sleep(100); } }
    public static string App => typeof(Model).Assembly.Location;
    public static string Ping => Paths.Windows + @"\System32\PING.EXE";
    /// <summary>A program that only waits</summary>
    public static Process Waiting(string? folder = null) => Process.Start(new ProcessStartInfo(Ping, "-n 120 127.0.0.1") { UseShellExecute = false, CreateNoWindow = true, WorkingDirectory = folder ?? Paths.Windows });
}
