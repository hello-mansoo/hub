using System;
using System.IO;
using System.Linq;
using Xunit;

namespace Crew.Tests;

public class ProblemTests
{
    static string Hide(string s) => Problems.Hide(s, @"C:\Users\jordan", "jordan");

    [Theory]
    [InlineData(@"Could not find a part of the path 'C:\Users\Jordan\Documents\divorce papers\letter.pdf'.", @"Could not find a part of the path '~\…'.")]
    [InlineData(@"C:\Users\jordan\AppData\Local\Example\secret\x.db", @"~\AppData\Local\Example\…")]
    [InlineData(@"Access to the path 'D:\private\tax 2026.xlsx' is denied.", @"Access to the path 'D:\…' is denied.")]
    [InlineData(@"C:\Windows\System32\schtasks.exe failed", @"C:\Windows\System32\schtasks.exe failed")]
    [InlineData(@"\\server\jordans share\a.txt", @"\\…")]
    [InlineData("Could not load file or assembly 'my diary' now", "Could not load file or assembly '…' now")]
    [InlineData("started by Jordan", "started by …")]
    [InlineData("The download could not be read (404)", "The download could not be read (404)")]
    public void PrivateNamesDoNotLeaveThePc(string said, string sent) => Assert.Equal(sent, Hide(said));

    [Fact] public void RealErrorsOfWindowsAreHiddenToo()
    {
        foreach (Action act in new Action[] { () => File.ReadAllText(Paths.Home + @"\secret-folder\secret-name.txt"), () => File.ReadAllText(@"C:\secret-folder\secret-name.txt"), () => Directory.GetFiles(@"Q:\secret-folder") })
        {
            string s = Problems.Hide(Record.Exception(act).ToString());
            Assert.DoesNotContain("secret", s); Assert.DoesNotContain(Environment.UserName, s, StringComparison.OrdinalIgnoreCase);
        }
    }

    [Fact] public void AFileOfLinesStaysSmall()
    {
        using var h = new FakeHome(); string file = h["errors.log"];
        for (int i = 1; i <= 450; i++) Problems.Note("test", $"number {i}\r\nsecond line", file);
        var all = Problems.Recent(file);
        Assert.Equal(200, all.Count); Assert.EndsWith("test: number 450 | second line", all[0]); Assert.Contains("number 251", all[199]);
        Problems.Note("test", new string('x', 100_000), file); Assert.Equal(1500, Problems.Recent(file)[0].Length);
    }

    [Fact] public void TheMailHoldsTheErrorAndFitsIntoALink()
    {
        foreach (bool english in new[] { true, false })
        {
            Words.English = english;
            var lines = Enumerable.Range(1, 400).Select(i => $"2027-01-01T10:00:00 1.0.0 disk: 번호 {i}");
            var m = Problems.Write(new Words("디스크 정리", "Clean up"), "'my file.zip' is in use & cannot go", lines);
            Assert.StartsWith($"[WinCrew {Shared.Version}] ", m.Subject); Assert.Contains("'…' is in use & cannot go", m.Subject);
            Assert.True(m.Url.Length <= 1950, $"{m.Url.Length}"); Assert.StartsWith($"mailto:{Shared.Contact}?subject=", m.Url);
            Assert.Contains(Problems.About, m.Body); Assert.DoesNotContain(Environment.UserName, Problems.About); Assert.DoesNotContain(Environment.MachineName, Problems.About);
            string body = Uri.UnescapeDataString(m.Url.Substring(m.Url.IndexOf("&body=") + 6)); Assert.Equal(m.Body.Replace("\n", "\r\n"), body);
            // Something endless still makes a mail that opens
            Assert.True(Problems.Write(new Words("x", "x"), new string('가', 100_000), lines).Url.Length <= 1950);
        }
        Words.English = true;
    }

    [Fact] public void FailingOverAndOverIsNoticed()
    {
        var b = new Brake(); var t = new DateTime(2027, 1, 1);
        Assert.Equal(Enumerable.Range(1, 20), Enumerable.Range(0, 20).Select(i => b.Another(t.AddSeconds(i))));
        Assert.Equal(1, b.Another(t.AddMinutes(5)));
    }

    [Fact] public void ADiskThatFallsBehindGetsBreaks()
    {
        var p = new Pace(); double debt = 0, now = 0;
        int Folder(double took) { now += took; return p.Rest(took, now, ref debt); }
        Assert.All(Enumerable.Range(0, 10_000), _ => Assert.Equal(0, Folder(0.2)));  // a quick disk never waits
        Assert.Equal(0, Folder(40));  // a big folder is no pause
        for (int i = 0; i < 20; i++) { now += 400; Folder(60); }
        Assert.InRange(Enumerable.Range(0, 100).Sum(_ => Folder(0.2)), 700, 820);  // at most 8 ms for each folder, however often it falls behind
        Assert.All(Enumerable.Range(0, 10_000).Select(_ => Folder(0.2)).ToList().Skip(5000), r => Assert.Equal(0, r));  // and it ends again
    }

    /// <summary>Closing WinCrew may stop the measuring at any moment: it must end then, and not hang</summary>
    [Fact] public async System.Threading.Tasks.Task MeasuringEndsWheneverItIsStopped()
    {
        using var h = new FakeHome(); for (int i = 0; i < 400; i++) h.Put($@"a{i % 9}\b{i % 7}\c{i % 5}\d{i % 3}\e\f\g\{i}.txt", 10);
        for (int round = 0; round < 300; round++)
        {
            var w = new TreeWalker(new[] { new TreeWalker.Root(h.Home) }, threads: 4); var go = System.Threading.Tasks.Task.Run(() => w.Go());
            if (round % 10 > 0) System.Threading.Thread.SpinWait(round * 2000);
            w.Cancel(); Assert.Same(go, await System.Threading.Tasks.Task.WhenAny(go, System.Threading.Tasks.Task.Delay(10_000)));
        }
    }

    /// <summary>A copy that ran wild: folders in folders, far deeper than WinCrew goes down</summary>
    [Fact] public void ThousandsOfFoldersInFoldersAreNoTrouble()
    {
        using var h = new FakeHome(); h.Put(@"node_modules\a\x.js", 100_000);
        string p = @"\\?\" + h["node_modules"]; int deep = 0;
        while (deep < 1500 && CreateDirectoryW(p + @"\d", IntPtr.Zero)) { p += @"\d"; deep++; }
        Assert.True(deep == 1500, $"{deep} deep");
        Assert.InRange(h.Walk().Generated[h["node_modules"]].Bytes, 100_000, 200_000);
        Assert.Null(Record.Exception(() => { Remover.Newest(h["node_modules"]); }));
        Assert.NotNull(Remover.Remove(h["node_modules"]));  // says that something is left, and lives
        Assert.True(Directory.Exists(h["node_modules"]));
        // Away with it, from the bottom up
        for (; deep > 0; deep--, p = p.Substring(0, p.Length - 2)) RemoveDirectoryW(p);
    }
    [System.Runtime.InteropServices.DllImport("kernel32", CharSet = System.Runtime.InteropServices.CharSet.Unicode)] static extern bool CreateDirectoryW(string p, IntPtr s);
    [System.Runtime.InteropServices.DllImport("kernel32", CharSet = System.Runtime.InteropServices.CharSet.Unicode)] static extern bool RemoveDirectoryW(string p);
}
