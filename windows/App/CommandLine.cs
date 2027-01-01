using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;

namespace Crew;

/// <summary>What the same program does from a terminal, such as WinCrew --scan. Reads only, except for the parts that WinCrew starts itself.</summary>
public static class CommandLine
{
    /// <summary>The exit code, or null when the screens should open</summary>
    public static int? Go(string[] a)
    {
        string? After(string name) { int i = Array.IndexOf(a, name); return i >= 0 && i + 1 < a.Length ? a[i + 1] : null; }
        if (After("--admin") is { } order) return Switch.AsAdmin(order);
        if (After("--guard") is { } pid) { LidAwake.Guard(int.Parse(pid)); return 0; }
        if (a.Contains("--restore")) { if (LidAwake.Orphaned) LidAwake.Restore(); return 0; }
        if (a.Contains("--scan") || a.Contains("--check") || a.Contains("--battery") || a.Contains("--starters")) Talk();
        if (After("--pace") is { } counts)
        {
            Talk();
            foreach (string n in counts.Split(','))
            {
                var w = Scanner.Full(gentle: n.EndsWith("g"), threads: int.Parse(n.TrimEnd('g'))); var clock = Stopwatch.StartNew(); double cpu = Process.GetCurrentProcess().TotalProcessorTime.TotalSeconds;
                using (new System.Threading.Timer(_ => w.Cancel(), null, 15_000, -1)) w.Go();
                var me = Process.GetCurrentProcess(); Console.WriteLine($"{n} threads: {w.FoldersSoFar:N0} folders, {Format.Size(w.BytesSoFar)} in {clock.Elapsed.TotalSeconds:0} s, processor {me.TotalProcessorTime.TotalSeconds - cpu:0.0} s");
            }
            return 0;
        }
        if (a.Contains("--scan")) { Scan(a.Contains("--quick"), a.Contains("--places")); return 0; }
        if (a.Contains("--check"))
        {
            var all = SelfCheck.Go();
            Console.WriteLine($"Windows {SelfCheck.System}");
            foreach (var c in all) Console.WriteLine($"{(c.Result == CheckResult.Good ? "✔" : c.Result == CheckResult.Look ? "!" : "✘")} {c.Name.Text} · {c.Note.Text}");
            return a.Contains("--strict") && all.Any(c => c.Result == CheckResult.Bad) ? 1 : 0;
        }
        if (a.Contains("--battery"))
        {
            var watch = Stopwatch.StartNew(); var all = Programs.WithStarters(Programs.Use(), Startup.Read());
            foreach (var u in all.Where(u => u.Running).OrderByDescending(u => u.Now).Take(20)) Console.WriteLine($"{Math.Round((u.Now ?? 0) * 100)}%\t{Format.Span(u.PerDay)}\t{u.Name}\t{Known.About(u)?.Text}{(Known.Guarded(u) ? "" : " [x]")}{(u.AtStart ? " [starts by itself]" : "")}");
            Console.WriteLine($"{watch.ElapsedMilliseconds - 2000} ms besides the two seconds");
            return 0;
        }
        if (a.Contains("--starters")) { foreach (var s in Startup.Read()) Console.WriteLine($"{(s.On ? "on " : "off")} {s.Kind} {s.Id} · {s.When.En} · {s.Program}"); return 0; }
        return null;
    }

    /// <summary>A program with windows has no console of its own; this borrows the one it was started from, unless its words go to a file</summary>
    static void Talk()
    {
        if (!Console.IsOutputRedirected) Native.AttachConsole(-1);
        Console.SetOut(new StreamWriter(Console.OpenStandardOutput(), new UTF8Encoding(false)) { AutoFlush = true });
    }

    static void Scan(bool quick, bool places)
    {
        var around = Surroundings.Here(); var walker = quick ? Scanner.Quick() : Scanner.Full(gentle: false); var watch = Stopwatch.StartNew();
        using var clock = new System.Threading.Timer(_ => Console.WriteLine($"… {Format.Size(walker.BytesSoFar)} after {watch.Elapsed.TotalSeconds:0} s"), null, 20_000, 20_000);
        var r = Scanner.Report(walker, around, null, quick);
        Console.WriteLine($"{Format.Size(r.Used)} of {Format.Size(r.Total)} used · {Format.Size(r.Free)} free · {r.Seconds:0.0} s · {r.Denied} folders shut");
        foreach (var (tier, title) in new[] { (Tier.Safe, "May go"), (Tier.Review, "Look first"), (Tier.Keep, "Kept") })
        {
            var items = r.Of(tier); Console.WriteLine($"\n{title}  {Format.Size(items.Sum(i => i.Bytes))}");
            foreach (var i in items) { Console.WriteLine($"  {Format.Size(i.Bytes)}\t{i.Title.Text}{(i.Ticked ? " [x]" : "")}\t{i.Why.Text}"); if (places) foreach (string p in i.Paths.Take(40)) Console.WriteLine("    " + Paths.Short(p)); }
        }
        Console.WriteLine("\nEverything");
        foreach (var p in r.Parts) Console.WriteLine($"  {Format.Size(p.Bytes)}\t{p.Name.Text}\t{string.Join(", ", p.Children.Take(4).Select(c => Paths.Short(c.Path) + " " + Format.Size(c.Bytes)))}");
    }
}
