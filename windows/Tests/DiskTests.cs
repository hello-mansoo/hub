using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using Xunit;

namespace Crew.Tests;

public class WalkerTests
{
    [Fact] public void SumsAreRightHoweverManyThreads()
    {
        using var h = new FakeHome(); long want = 0; var random = new Random(1);
        for (int i = 0; i < 300; i++) { int n = random.Next(5000, 90_000); h.Put($@"a{i % 7}\b{i % 5}\c{i % 3}\d{i % 4}\e\f\g{i % 2}\h\{i}.bin", n); want += n; }
        var one = h.Walk(1); var four = h.Walk(4);
        long got = one.Sizes[h.Home].Bytes;
        Assert.InRange(got, want, want + 300 * 70_000);  // whole clusters, whatever their size is here
        Assert.Equal(got, four.Sizes[h.Home].Bytes); Assert.Equal(300, four.Sizes[h.Home].Files);
        foreach (var s in one.Sizes) Assert.Equal(s.Value.Bytes, four.Sizes[s.Key].Bytes);
        Assert.Equal(got, Enumerable.Range(0, 7).Sum(i => four.Sizes[h[$"a{i}"]].Bytes));
    }
    [Fact] public void LinksAreNotFollowedAndOneFileCountsOnce()
    {
        using var h = new FakeHome();
        h.Put(@"real\big.bin", 3_000_000); Junction(h["link"], h["real"]);
        string file = h.Put(@"node_modules\a\x.js", 2_000_000); Directory.CreateDirectory(h[@"node_modules\b"]);
        Assert.True(Run.Program(Paths.Windows + @"\System32\fsutil.exe", new[] { "hardlink", "create", h[@"node_modules\b\x.js"], file }).Ok);
        var w = h.Walk();
        Assert.InRange(w.Sizes[h.Home].Bytes, 5_000_000, 5_200_000);
        Assert.InRange(w.Generated[h["node_modules"]].Bytes, 2_000_000, 2_100_000);
        Assert.False(w.Sizes.ContainsKey(h[@"link"]));
    }
    [Fact] public void OnlyTheOutermostGeneratedFolderIsKept()
    {
        using var h = new FakeHome();
        h.Put(@"p\node_modules\a\node_modules\b\x.js"); h.Put(@"p\.next\cache\y"); h.Put(@"deep\1\2\3\4\5\6\7\8\node_modules\z.js");
        Assert.Equal(new[] { h[@"deep\1\2\3\4\5\6\7\8\node_modules"], h[@"p\.next"], h[@"p\node_modules"] }, h.Walk().Generated.Keys.OrderBy(k => k, StringComparer.Ordinal));
    }
    [Fact] public void PrivatePlacesAreNeverEntered()
    {
        using var h = new FakeHome();
        h.Put(@".ssh\id", 9_000_000); h.Put(@"AppData\Local\Microsoft\Outlook\mail.ost", 9_000_000); h.Put(@"AppData\Roaming\Microsoft\Protect\key", 9_000_000);
        Assert.InRange(h.Walk().Sizes[h.Home].Bytes, 0, 100_000);
    }
    [Fact] public void PathsLongerThan260LettersAreMeasuredAndDeleted()
    {
        using var h = new FakeHome(); string path = h["node_modules"];
        for (int i = 0; i < 12; i++) path += @"\a-folder-with-a-rather-long-name";
        Directory.CreateDirectory(Paths.Long(path)); File.WriteAllBytes(Paths.Long(path + @"\x.js"), new byte[1_000_000]);
        Assert.InRange(h.Walk().Generated[h["node_modules"]].Bytes, 1_000_000, 1_100_000);
        Assert.Null(Remover.Remove(h["node_modules"])); Assert.False(Directory.Exists(h["node_modules"]));
    }
}

public class RemoverTests
{
    const string Left = ".wincrew-removing";
    [Fact] public void WhatAnEarlierWinCrewBeganIsEnded()
    {
        using var h = new FakeHome(); string a = h[@"AppData\Local\Temp\one"], b = h[@"AppData\Local\Temp\two"], private_ = h[@"Documents\mine"];
        h.Put(@"AppData\Local\Temp\one" + Left + @"\x"); h.Put(@"AppData\Local\Temp\two" + Left + @"\x"); h.Put(@"AppData\Local\Temp\two\new"); h.Put(@"Documents\mine" + Left + @"\x");
        // Without a note: the next delete of the same folder takes the rest along
        Assert.Null(Remover.Remove(b)); Assert.False(Directory.Exists(b) || Directory.Exists(b + Left));
        File.WriteAllLines(Remover.Notes, new[] { a, private_ }); Remover.Continue(h.Rules);
        Assert.False(Directory.Exists(a + Left)); Assert.True(Directory.Exists(private_ + Left), "the rules decide again"); Assert.False(File.Exists(Remover.Notes));
    }
    /// <summary>A disk without a free byte takes no note, and that is when somebody needs to delete</summary>
    [Fact] public void DeletesWithoutANoteToo()
    {
        using var h = new FakeHome(); h.Put(@"old\x"); Directory.CreateDirectory(Remover.Notes);
        try { Assert.Null(Remover.Remove(h["old"])); Assert.False(Directory.Exists(h["old"])); Remover.Continue(h.Rules); } finally { Directory.Delete(Remover.Notes); }
    }
    [Fact] public void AFolderWithAProgramThatRunsStaysWhole()
    {
        using var h = new FakeHome(); h.Put(@"tool\data.txt"); h.Put(@"tool\bin\other.dll"); File.Copy(Ping, h[@"tool\bin\tool.exe"]);
        using (var p = Process.Start(new ProcessStartInfo(h[@"tool\bin\tool.exe"], "-n 60 127.0.0.1") { UseShellExecute = false, CreateNoWindow = true, WorkingDirectory = Paths.Windows })!)
        {
            Assert.NotNull(Remover.Remove(h["tool"])); Assert.True(File.Exists(h[@"tool\data.txt"]) && File.Exists(h[@"tool\bin\other.dll"])); Assert.False(File.Exists(Remover.Notes));
            p.Kill(); p.WaitForExit();
        }
        Until(() => Remover.Remove(h["tool"]) == null, 5, "it goes once the program has ended"); Assert.False(Directory.Exists(h["tool"]));
    }
    [Fact] public void ALibraryThatAProgramElsewhereUsesKeepsItsFolder()
    {
        using var h = new FakeHome(); h.Put(@"unpacked\data.txt"); File.Copy(Paths.Windows + @"\System32\version.dll", h[@"unpacked\lib.dll"]);
        IntPtr lib = LoadLibrary(h[@"unpacked\lib.dll"]); Assert.NotEqual(IntPtr.Zero, lib);
        try { Assert.NotNull(Remover.Remove(h["unpacked"])); Assert.True(File.Exists(h[@"unpacked\data.txt"])); } finally { FreeLibrary(lib); }
        Assert.Null(Remover.Remove(h["unpacked"]));
    }
    [System.Runtime.InteropServices.DllImport("kernel32", CharSet = System.Runtime.InteropServices.CharSet.Unicode)] static extern IntPtr LoadLibrary(string path);
    [System.Runtime.InteropServices.DllImport("kernel32")] static extern bool FreeLibrary(IntPtr h);

    [Fact] public void ATemporaryFolderThatChangedDeepInsideStays()
    {
        using var h = new FakeHome(); string path = h[@"AppData\Local\Temp\job"]; h.Put(@"AppData\Local\Temp\job\a\b\notes.txt"); h.Age(@"AppData\Local\Temp\job", 20);
        CleanResult Go() => h.Cleaner().Clean(new[] { new DiskItem { Id = "temp", Tier = Tier.Safe, Act = Act.Remove, Paths = { path } } }).Results.Single();
        // Edited in place: the folders above keep their dates
        File.WriteAllText(path + @"\a\b\notes.txt", "new"); foreach (string d in new[] { path + @"\a\b", path + @"\a", path }) Directory.SetLastWriteTimeUtc(d, DateTime.UtcNow.AddDays(-20));
        Assert.False(Go().Ok); Assert.True(Directory.Exists(path));
        h.Age(@"AppData\Local\Temp\job", 20); Assert.True(Go().Ok); Assert.False(Directory.Exists(path));
    }
    [Fact] public void NothingIsDeletedWhileWindowsDoesNotSayWhatIsOpen()
    {
        using var h = new FakeHome(); h.Put(@"AppData\Local\npm-cache\_cacache\x");
        var s = new Cleaner(h.Rules, () => null, around: h.Around).Clean(new[] { new DiskItem { Id = "npm", Tier = Tier.Safe, Act = Act.Remove, Paths = { h[@"AppData\Local\npm-cache\_cacache"] } } });
        Assert.False(s.Results.Single().Ok); Assert.True(File.Exists(h[@"AppData\Local\npm-cache\_cacache\x"]));
    }
}

public class RulesTests
{
    [Fact] public void OnlyKnownPlacesMayBeDeleted()
    {
        var r = new DeleteRules(@"C:\Users\me");
        foreach (string ok in new[] { @"AppData\Local\Google\Chrome\User Data\Default\Cache", @"AppData\Local\Google\Chrome\User Data\Profile 2\Code Cache", @"AppData\Local\Microsoft\Edge\User Data\Default\Cache", @"AppData\Roaming\Code\CachedData", @"AppData\Roaming\Slack\Cache",
            @"AppData\Local\Temp\abc", @"AppData\Local\slack-updater", @"AppData\Local\ms-playwright\chromium-1100", @"AppData\Local\npm-cache\_cacache", @".gradle\caches", @"work\shop\node_modules", @"work\shop\.next", @"AppData\Local\JetBrains\IntelliJIdea2026.2\index" })
            Assert.True(r.Refusal(@"C:\Users\me\" + ok) == null, ok);
        foreach (string no in new[] { @"C:\Users\me", @"C:\Users\me\AppData", @"C:\Users\me\AppData\Local", @"C:\Users\me\AppData\Local\Temp", @"C:\Users\me\AppData\Local\Google\Chrome\User Data", @"C:\Users\me\AppData\Local\Google\Chrome\User Data\Default", @"C:\Users\me\AppData\Local\Google\Chrome\User Data\Default\Login Data",
            @"C:\Users\me\AppData\Local\ms-playwright\mcp-chrome-1a2b3c4", @"C:\Users\me\AppData\Local\ms-playwright\mcp-chrome-1234567", @"C:\Users\me\AppData\Local\ms-playwright",
            @"C:\Users\me\AppData\Roaming\Slack", @"C:\Users\me\AppData\Roaming\Slack\storage", @"C:\Users\me\AppData\Local\Something", @"C:\Users\me\AppData\Roaming\npm\node_modules", @"C:\Users\me\.vscode\extensions\x\node_modules", @"C:\Users\me\node_modules",
            @"C:\Users\me\AppData\Local\JetBrains\IntelliJIdea2026.2\LocalHistory", @"C:\Users\me\AppData\Local\JetBrains\IntelliJIdea2026.2\caches", @"C:\Users\me\AppData\Local\JetBrains\IntelliJIdea2026.2", @"C:\Users\me\AppData\Local\Google\AndroidStudio2026.1\caches", @"C:\Users\me\Documents\thesis.docx", @"C:\Windows\Temp\x", @"C:\Users\you\AppData\Local\Temp\x", @"C:\Program Files\x\node_modules" })
            Assert.True(r.Refusal(no) != null, no);
    }
    [Fact] public void TricksInAPathAreRefused()
    {
        var r = new DeleteRules(@"C:\Users\me");
        foreach (string no in new[] { @"C:\Users\me\AppData\Local\Temp\..\..\x", @"C:\Users\me\AppData\Local\Temp\a\..\b", @"\\?\C:\Users\me\AppData\Local\Temp\a", @"\\server\share\node_modules", @"C:/Users/me/AppData/Local/Temp/a", @"C:\Users\me\AppData\Local\Temp\a.", @"C:\Users\me\AppData\Local\Temp\a ",
            @"C:\Users\me\AppData\Local\Temp\a:b", @"C:\Users\me\AppData\Local\Temp\", @"C:\Users\me\\AppData\Local\Temp\a", @"C:\Users\me\AppData\Local\Temp\*", "", "C:", @"AppData\Local\Temp\a" })
            Assert.True(r.Refusal(no) != null, no);
    }
    [Fact] public void OnlyAPersonsOwnFilesGoToTheBin()
    {
        var r = new DeleteRules(@"C:\Users\me");
        Assert.Null(r.BinRefusal(@"C:\Users\me\Downloads\film.mp4")); Assert.Null(r.BinRefusal(@"C:\Users\me\Videos\2024\a.mkv"));
        foreach (string no in new[] { @"C:\Users\me\Downloads", @"C:\Users\me\x.zip", @"C:\Users\me\AppData\Local\x", @"C:\Users\me\Documents\code\.git", @"C:\Windows\explorer.exe" }) Assert.NotNull(r.BinRefusal(no));
        var moved = new DeleteRules(@"C:\Users\me", new(StringComparer.OrdinalIgnoreCase) { [@"C:\Users\me\OneDrive\Desktop"] = new Words("Desktop") });
        Assert.Null(moved.BinRefusal(@"C:\Users\me\OneDrive\Desktop\a.zip")); Assert.NotNull(moved.BinRefusal(@"C:\Users\me\OneDrive\Desktop")); Assert.NotNull(moved.BinRefusal(@"C:\Users\me\OneDrive\a.zip"));
    }
    [Fact] public void WhatLiesInOneDriveIsKnown()
    {
        foreach (string p in new[] { @"\OneDrive\Desktop\a.zip", @"\OneDrive - Example\Documents\b" }) Assert.True(DiskItem.Cloud(Paths.Home + p), p);
        foreach (string p in new[] { @"\Downloads\a.zip", @"\Documents\OneDrive\b", "" }) Assert.False(DiskItem.Cloud(Paths.Home + p), p);
    }
    [Fact] public void ALinkAnywhereOnTheWayIsRefused()
    {
        using var h = new FakeHome();
        h.Put(@"elsewhere\node_modules\x.js"); Directory.CreateDirectory(h["work"]);
        Junction(h[@"work\shop"], h["elsewhere"]); Junction(h[@"work\node_modules"], h[@"elsewhere\node_modules"]);
        Assert.NotNull(h.Rules.Refusal(h[@"work\shop\node_modules"])); Assert.NotNull(h.Rules.Refusal(h[@"work\node_modules"])); Assert.Null(h.Rules.Refusal(h[@"elsewhere\node_modules"]));
    }
}

public class CatalogTests
{
    static FakeHome Full()
    {
        var h = new FakeHome();
        h.Put(@"AppData\Local\Google\Chrome\User Data\Default\Cache\Cache_Data\f", 30_000_000); h.Put(@"AppData\Local\Google\Chrome\User Data\Profile 1\Code Cache\f", 30_000_000); h.Put(@"AppData\Local\Google\Chrome\User Data\Default\History", 30_000_000);
        h.Put(@"AppData\Roaming\Slack\Cache\f", 60_000_000); h.Put(@"AppData\Roaming\Slack\storage\f", 60_000_000);
        h.Put(@"AppData\Local\figma-updater\pending\setup.exe", 60_000_000);
        foreach (int n in new[] { 900, 1000, 1100 }) h.Put($@"AppData\Local\ms-playwright\chromium-{n}\chrome.exe", 15_000_000);
        foreach (string n in new[] { "1111111", "2222222" }) h.Put($@"AppData\Local\ms-playwright\mcp-chrome-{n}\Cookies", 15_000_000);  // signed in there
        h.Put(@"AppData\Local\Temp\old\f", 30_000_000); h.Age(@"AppData\Local\Temp\old", 20); h.Put(@"AppData\Local\Temp\new\f", 30_000_000);
        h.Put(@"AppData\Local\Temp\unpacked\f", 30_000_000, daysAgo: 900);  // what an installer unpacked just now carries old dates
        h.Put(@"AppData\Local\npm-cache\_cacache\f", 30_000_000);
        h.Project(@"work\old-shop", 90); h.Project(@"work\older", 400); h.Project(@"work\today", 1); h.Project(@"work\unlocked", 90, locked: false);
        return h;
    }
    [Fact] public void FindsWhatMayGoAndNothingElse()
    {
        using var h = Full(); var items = h.Items(); var by = items.ToDictionary(i => i.Id);
        Assert.Equal(new[] { "app:Slack", "chrome", "idle-modules", "playwright", "temp", "update:figma-updater" }, items.Where(i => i.Tier == Tier.Safe).Select(i => i.Id).OrderBy(i => i, StringComparer.Ordinal));
        Assert.Equal(Tier.Keep, by["npm"].Tier);
        Assert.Equal(new[] { h[@"AppData\Local\Google\Chrome\User Data\Default\Cache"], h[@"AppData\Local\Google\Chrome\User Data\Profile 1\Code Cache"] }, by["chrome"].Paths);
        Assert.Equal(new[] { h[@"AppData\Local\Temp\old"] }, by["temp"].Paths);
        Assert.Equal(new[] { h[@"AppData\Local\ms-playwright\chromium-900"], h[@"AppData\Local\ms-playwright\chromium-1000"] }.OrderBy(p => p, StringComparer.OrdinalIgnoreCase), by["playwright"].Paths); Assert.False(by["playwright"].Ticked);
        Assert.Equal(new[] { h[@"work\old-shop\node_modules"], h[@"work\older\node_modules"] }, by["idle-modules"].Paths); Assert.Equal(2, by["idle-modules"].Pieces.Count);
        // Whatever is offered must pass the last check before deleting
        foreach (var i in items.Where(i => i.Act == Act.Remove)) foreach (string p in i.Paths) Assert.True(h.Rules.Refusal(p) == null, p);
    }
    [Fact] public void EveryRuleOfTheTablePassesTheLastCheck()
    {
        var r = new DeleteRules(@"C:\Users\me");
        foreach (var rule in CacheRule.All) foreach (string p in rule.Paths) Assert.True(r.Refusal(@"C:\Users\me\" + p.Replace("*", "x").Replace('/', '\\')) == null, p);
    }
    [Fact] public void AProjectSomebodyWorksInStays()
    {
        using var h = new FakeHome(); h.Project(@"work\shop", 90, 60_000_000); h.Project(@"work\blog", 90, 60_000_000);
        using var p = Waiting(h[@"work\shop\src"]);
        try { Assert.Equal(new[] { h[@"work\blog\node_modules"] }, h.Items().Single(i => i.Id == "idle-modules").Paths); } finally { p.Kill(); p.WaitForExit(); }
        Until(() => h.Items().Single(i => i.Id == "idle-modules").Paths.Count == 2, 5, "the project is free again");
    }
    /// <summary>A file edited in place changes no folder above it</summary>
    [Fact] public void AProjectEditedDeepInsideIsNotIdle()
    {
        using var h = new FakeHome(); h.Project(@"work\idle", 90, 60_000_000); h.Project(@"work\alive", 90, 60_000_000); h.Put(@"work\alive\src\a\b\page.js", 10); h.Age(@"work\alive", 90);
        File.WriteAllText(h[@"work\alive\src\a\b\page.js"], "new"); foreach (string d in new[] { @"work\alive\src\a\b", @"work\alive\src\a", @"work\alive\src", @"work\alive" }) Directory.SetLastWriteTimeUtc(h[d], DateTime.UtcNow.AddDays(-90));
        Assert.Equal(new[] { h[@"work\idle\node_modules"] }, h.Items().Single(i => i.Id == "idle-modules").Paths);
        Assert.False(h.Cleaner().Clean(new[] { new DiskItem { Id = "idle-modules", Act = Act.Remove, Paths = { h[@"work\alive\node_modules"] } } }).Results[0].Ok); Assert.True(Directory.Exists(h[@"work\alive\node_modules"]));
    }
    [Fact] public void ACacheOfAnUnknownProgramIsNotTicked()
    {
        using var h = new FakeHome(); h.Put(@"AppData\Roaming\Chat\Cache\f", 60_000_000); h.Put(@"AppData\Roaming\Chat\Local State", 10); h.Put(@"AppData\Roaming\Tool\Cache\f", 60_000_000);
        var by = h.Items().ToDictionary(i => i.Id); Assert.True(by["app:Chat"].Ticked); Assert.False(by["app:Tool"].Ticked);
    }
    [Fact] public void APieceCanBeLeftOut()
    {
        using var h = Full(); var i = h.Items().Single(x => x.Id == "idle-modules"); var keep = i.Pieces.Single(p => p.Name == "older");
        var rest = i.Without(new[] { keep.Id })!;
        Assert.Equal(new[] { h[@"work\old-shop\node_modules"] }, rest.Paths); Assert.Equal(i.Bytes - keep.Bytes, rest.Bytes); Assert.Equal(2, i.Paths.Count);
        Assert.Null(i.Without(i.Pieces.Select(p => p.Id).ToList()));
    }
    [Fact] public void LargeFilesAndFoldersAreForAPersonToDecide()
    {
        using var h = new FakeHome(); var w = new TreeWalker.Result();
        void Size(string p, long b) => w.Sizes[h[p]] = new Totals { Bytes = b, Files = 9, Newest = DateTime.UtcNow.ToFileTimeUtc() };
        Size(@"Videos", 9_000_000_000); Size(@"Videos\2024", 5_000_000_000); Size(@"Videos\2024\trip", 4_000_000_000); Size(@"Videos\small", 100); Size(@"AppData\Local\Thing", 9_000_000_000);
        w.BigFiles.Add(new BigFile { Path = h[@"Downloads\film.mkv"], Bytes = 2_000_000_000, Modified = DateTime.UtcNow }); w.BigFiles.Add(new BigFile { Path = h[@"AppData\Local\x\big.bin"], Bytes = 2_000_000_000, Modified = DateTime.UtcNow });
        var items = Catalog.Items(w, h.Around).Where(i => i.Tier == Tier.Review).ToList();
        Assert.Equal(new[] { "file:" + h[@"Downloads\film.mkv"], "folder:" + h[@"Videos\2024\trip"] }, items.Select(i => i.Id).OrderBy(i => i));
        Assert.All(items, i => { Assert.Equal(Act.Recycle, i.Act); Assert.False(i.Ticked); });
    }
    [Fact] public void ThePartsAddUpToTheDisk()
    {
        using var h = Full(); var w = h.Walk(); long used = 2_000_000_000; var parts = Catalog.Parts(w, h.Around, used);
        Assert.True(parts.Sum(p => p.Bytes) >= used - 500_000_000); Assert.True(parts.All(p => p.Bytes > 0)); Assert.Contains(parts, p => p.Id == "caches"); Assert.Contains(parts, p => p.Id == "work");
        long home = w.Sizes[h.Home].Bytes, mine = parts.Where(p => p.Id is not ("swap" or "hibernate" or "trash" or Catalog.Unseen)).Sum(p => p.Bytes);
        Assert.InRange(mine, home - 1_000_000, home);
    }
}

public class CleanerTests
{
    static DiskItem Item(params string[] paths) => new() { Id = "x", Title = new Words("x"), Act = Act.Remove, Paths = paths.ToList() };

    [Fact] public void DeletesWholeFoldersWithReadOnlyFilesAndLeavesWhatALinkLeadsTo()
    {
        using var h = new FakeHome(); h.Project(@"work\shop", 90, 100_000); string precious = h.Put(@"precious\photo.jpg");
        Junction(h[@"work\shop\node_modules\linked"], h["precious"]); h.Age(@"work\shop", 90); File.SetAttributes(h[@"work\shop\node_modules\lib\index.js"], FileAttributes.ReadOnly);
        var s = h.Cleaner().Clean(new[] { Item(h[@"work\shop\node_modules"]) });
        Assert.True(s.Results[0].Ok, s.Results[0].Message.En); Assert.False(Directory.Exists(h[@"work\shop\node_modules"])); Assert.True(File.Exists(precious)); Assert.True(File.Exists(h[@"work\shop\package.json"]));
        Assert.DoesNotContain(Directory.GetFileSystemEntries(h[@"work\shop"]), p => p.Contains("removing"));
    }
    [Fact] public void AFolderWithAnOpenFileStaysWhole()
    {
        using var h = new FakeHome(); for (int i = 0; i < 20; i++) h.Put($@"AppData\Local\Temp\busy\{i}", 1000); h.Age(@"AppData\Local\Temp\busy", 30);
        using (File.Open(h[@"AppData\Local\Temp\busy\7"], FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
        {
            var s = h.Cleaner().Clean(new[] { Item(h[@"AppData\Local\Temp\busy"]) });
            Assert.False(s.Results[0].Ok); Assert.Equal(20, Directory.GetFiles(h[@"AppData\Local\Temp\busy"]).Length);
        }
        Assert.True(h.Cleaner().Clean(new[] { Item(h[@"AppData\Local\Temp\busy"]) }).Results[0].Ok);
    }
    [Fact] public void AnythingElseIsLeftAlone()
    {
        using var h = new FakeHome(); string file = h.Put(@"Documents\thesis.docx"); h.Project(@"work\today", 1, 1000); h.Put(@"AppData\Local\Temp\fresh\f");
        foreach (string p in new[] { file, h[@"work\today\node_modules"], h["Documents"], h[@"AppData\Local\Temp\fresh"] }) Assert.False(h.Cleaner().Clean(new[] { Item(p) }).Results[0].Ok, p);
        var review = Item(h[@"AppData\Local\Temp\fresh"]); review.Tier = Tier.Review; Assert.False(h.Cleaner().Clean(new[] { review }).Results[0].Ok);
        Assert.True(File.Exists(file)); Assert.True(Directory.Exists(h[@"work\today\node_modules"])); Assert.True(Directory.Exists(h[@"AppData\Local\Temp\fresh"]));
    }
    [Fact] public void NothingIsDeletedWhileItsProgramIsOpen()
    {
        using var h = new FakeHome(); string cache = @"AppData\Local\Google\Chrome\User Data\Default\Cache"; h.Put(cache + @"\f"); var i = Item(h[cache]); i.CloseFirst.Add("chrome.exe");
        Assert.False(h.Cleaner("CHROME.EXE").Clean(new[] { i }).Results[0].Ok); Assert.True(Directory.Exists(h[cache]));
        Assert.True(h.Cleaner("other.exe").Clean(new[] { i }).Results[0].Ok); Assert.False(Directory.Exists(h[cache]));
    }
    [Fact] public void TheRealRecycleBinTakesAFileAndGivesItsSize()
    {
        string root = Path.GetPathRoot(Paths.Home), folder = Native.KnownFolder("374DE290-123F-4565-9164-39C4925E467B") ?? Paths.Home + @"\Downloads", file = folder + @"\wincrew-test.bin";
        Directory.CreateDirectory(folder); File.WriteAllBytes(file, new byte[2_000_000]); var before = Native.RecycleBin(root);
        var s = new Cleaner(running: () => new()).Clean(new[] { new DiskItem { Id = "f", Tier = Tier.Review, Act = Act.Recycle, Paths = { file } } });
        Assert.True(s.Results[0].Ok, s.Results[0].Message.En); Assert.False(File.Exists(file)); var after = Native.RecycleBin(root);
        Assert.Equal(before.Count + 1, after.Count); Assert.InRange(after.Bytes - before.Bytes, 2_000_000, 2_100_000);
    }
    /// <summary>A bin that is switched off, or too small, would mean deleted for good. Then a file stays where it is, and WinCrew says so.</summary>
    [Fact] public void WhatTheRecycleBinCannotTakeStays()
    {
        string root = Path.GetPathRoot(Paths.Home), downloads = Native.KnownFolder("374DE290-123F-4565-9164-39C4925E467B") ?? Paths.Home + @"\Downloads", file = downloads + @"\wincrew-test.bin", folder = downloads + @"\wincrew-test";
        var name = new System.Text.StringBuilder(80); Assert.True(GetVolumeNameForVolumeMountPoint(root, name, 80)); string id = name.ToString(); id = id.Substring(id.IndexOf('{')).TrimEnd('\\');
        using var bin = Microsoft.Win32.Registry.CurrentUser.CreateSubKey(@"Software\Microsoft\Windows\CurrentVersion\Explorer\BitBucket\Volume\" + id); object? limit = bin.GetValue("MaxCapacity"), off = bin.GetValue("NukeOnDelete");
        void Put(string key, object? value) { if (value == null) bin.DeleteValue(key, false); else bin.SetValue(key, value, Microsoft.Win32.RegistryValueKind.DWord); }
        CleanResult Move(params string[] paths) => new Cleaner(running: () => new()).Clean(new[] { new DiskItem { Id = "f", Tier = Tier.Review, Act = Act.Recycle, Paths = paths.ToList() } }).Results[0];
        try
        {
            Directory.CreateDirectory(folder); foreach (string f in new[] { file, folder + @"\1", folder + @"\2" }) File.WriteAllBytes(f, new byte[30 << 20]);
            foreach (var (most, none) in new[] { ((object?)null, 1), (20, 0) })
            {
                Put("MaxCapacity", most); Put("NukeOnDelete", none); var before = Native.RecycleBin(root);
                foreach (string p in new[] { file, folder }) { var r = Move(p); Assert.False(r.Ok); Assert.Equal(Native.NoBin, r.Message); }
                Assert.True(File.Exists(file) && File.Exists(folder + @"\1") && File.Exists(folder + @"\2")); Assert.Equal(before, Native.RecycleBin(root));
            }
            // Room for one of the two: the second one stays, and the first one is not pushed out
            var was = Native.RecycleBin(root); int full = (int)(was.Bytes >> 20); Put("MaxCapacity", full + 75); Put("NukeOnDelete", 0);
            Assert.True(Move(file).Ok); var second = Move(folder); Assert.False(second.Ok); Assert.Equal(Native.NoRoom, second.Message); Assert.True(File.Exists(folder + @"\1")); Assert.Equal(was.Count + 1, Native.RecycleBin(root).Count);
            File.WriteAllBytes(file, new byte[30 << 20]); Put("MaxCapacity", full + 500); was = Native.RecycleBin(root); var ok = Move(file, folder); Assert.True(ok.Ok, ok.Message.En); Assert.Equal("Moved to the Recycle Bin", ok.Message.En); Assert.False(File.Exists(file) || Directory.Exists(folder)); Assert.Equal(was.Count + 2, Native.RecycleBin(root).Count);
        }
        finally { Put("MaxCapacity", limit); Put("NukeOnDelete", off); File.Delete(file); if (Directory.Exists(folder)) Directory.Delete(folder, true); }
    }
    [System.Runtime.InteropServices.DllImport("kernel32", CharSet = System.Runtime.InteropServices.CharSet.Unicode)] static extern bool GetVolumeNameForVolumeMountPoint(string at, System.Text.StringBuilder name, int size);
    [Fact] public void DockerSizes() { Assert.Equal(1_240_000_000, Docker.Parse("1.24GB (30%)")); Assert.Equal(512_000, Docker.Parse("512kB")); Assert.Equal(0, Docker.Parse("?")); }
}

/// <summary>What a person chose holds after the next look at the disk, and after a restart</summary>
public class ChoiceTests
{
    static DiskReport List(params DiskItem[] items) => new() { Items = items.ToList() };
    static DiskItem Row(string id, bool ticked = true, Act act = Act.Remove, Tier tier = Tier.Safe) => new() { Id = id, Ticked = ticked, Act = act, Tier = tier, Bytes = 50_000_000 };
    static readonly string[] none = { };

    [Fact] public void APinHoldsOnAResultThatIsOlder()
    {
        var r = List(Row("temp"), Row("npm", tier: Tier.Keep), Row("docker", false, Act.None, Tier.Keep), Row("film", false, Act.Recycle, Tier.Review)); r.Pin(new[] { "temp" });
        Assert.Equal(new[] { Tier.Keep, Tier.Safe, Tier.Keep, Tier.Review }, r.Items.Select(i => i.Tier)); Assert.Equal(new[] { "npm" }, r.Ticks(null, none, none));
    }
    [Fact] public void WhatWasUntickedStaysUnticked()
    {
        var r = List(Row("temp"), Row("chrome"), Row("trash", false, Act.EmptyBin));
        Assert.Equal(new[] { "chrome" }, r.Ticks(null, none, new[] { "temp" }));  // after a restart
        Assert.Equal(new[] { "temp" }, r.Ticks(List(Row("temp"), Row("chrome")), new[] { "temp" }, none));  // after another look at the disk
    }
    [Fact] public void ABinThatGotSomethingNewIsNotTicked()
    {
        var emptied = List(Row("chrome")); var again = List(Row("chrome"), Row("trash", false, Act.EmptyBin)); var ticked = new[] { "chrome", "trash", "temp" };
        Assert.Equal(new[] { "chrome" }, emptied.TicksAfter(ticked, false)); Assert.Equal(new[] { "chrome" }, again.TicksAfter(ticked, true)); Assert.Contains("trash", again.TicksAfter(ticked, false));
    }
    [Fact] public void DockerOnAnotherComputerIsLeftAlone()
    {
        Assert.True(Docker.Here("", "default") && Docker.Here("npipe:////./pipe/docker_engine", "default") && Docker.Here("", "desktop-linux"));
        Assert.False(Docker.Here("tcp://10.0.0.5:2375", "default") || Docker.Here("ssh://me@server", "desktop-linux") || Docker.Here("", "server") || Docker.Here("", ""));
    }
}

/// <summary>After deleting only what was deleted is looked at again</summary>
public class SettlingTests
{
    const long MB = 1_000_000;
    static CleanSummary Said(bool ok, params DiskItem[] asked) => new() { Results = asked.Select(i => new CleanResult { Id = i.Id, Ok = ok }).ToList() };
    static DiskReport Made(FakeHome h)
    {
        h.Project(@"work\old", 90, 60_000_000); h.Project(@"work\older", 90, 70_000_000); h.Put(@"AppData\Local\Temp\left\a", 80_000_000); h.Age(@"AppData\Local\Temp\left", 30);
        return Report(h, 700 * MB);
    }
    static DiskReport Report(FakeHome h, long free) { var w = h.Walk(); return new DiskReport { Total = 1000 * MB, Free = free, Items = Catalog.Items(w, h.Around), Parts = Catalog.Parts(w, h.Around, 1000 * MB - free).Where(p => p.Id is not ("swap" or "hibernate")).ToList() }; }
    static long Of(DiskReport r, string part) => r.Parts.FirstOrDefault(p => p.Id == part)?.Bytes ?? 0;

    [Fact] public void WhatIsGoneLeavesTheListAndTheParts()
    {
        using var h = new FakeHome(); var r = Made(h); var modules = r.Items.Single(i => i.Id == "idle-modules"); var temp = r.Items.Single(i => i.Id == "temp");
        var keep = modules.Pieces.Single(p => p.Name == "old"); long other = modules.Pieces.Single(p => p.Name == "older").Bytes, rest = r.Parts.Where(p => p.Roots.Any(x => Paths.AtOrBelow(h["work"], x))).Single().Bytes, old = Of(r, "temp");
        var asked = new[] { modules.Without(new[] { keep.Id })!, temp }; string part = r.Parts.Single(p => p.Roots.Any(x => Paths.AtOrBelow(h["work"], x))).Id;
        foreach (string p in asked.SelectMany(i => i.Paths)) Directory.Delete(p, true);
        r.Settle(Gone.Look(asked, Said(true, asked)), 850 * MB);
        var left = r.Items.Single(i => i.Id == "idle-modules"); Assert.Equal("old", left.Pieces.Single().Name); Assert.Equal(keep.Paths, left.Paths); Assert.Equal(keep.Bytes, left.Bytes);
        Assert.DoesNotContain(r.Items, i => i.Id == "temp"); Assert.Equal(850 * MB, r.Free); Assert.Equal(rest - other, Of(r, part)); Assert.Equal(old - temp.Bytes, Of(r, "temp"));
        // The same as measuring again
        var again = Report(h, 850 * MB).Items.Single(i => i.Id == "idle-modules"); Assert.Equal(again.Bytes, left.Bytes); Assert.Equal(again.Paths, left.Paths);
    }
    [Fact] public void WhatCouldNotGoStays()
    {
        using var h = new FakeHome(); var r = Made(h); var temp = r.Items.Single(i => i.Id == "temp"); int n = r.Items.Count;
        Assert.Empty(Gone.Look(new[] { temp }, Said(false, temp)));
        // Half of it went: the rest is looked at, and only that
        File.Delete(h[@"AppData\Local\Temp\left\a"]); h.Put(@"AppData\Local\Temp\left\b", 30_000_000);
        r.Settle(Gone.Look(new[] { temp }, Said(true, temp)), 750 * MB); Assert.Equal(n, r.Items.Count); Assert.InRange(r.Items.Single(i => i.Id == "temp").Bytes, 30_000_000, 30_100_000);
    }
    [Fact] public void AResultMeasuredMeanwhileDoesNotBringItBack()
    {
        using var h = new FakeHome(); var early = Made(h); var modules = early.Items.Single(i => i.Id == "idle-modules"); foreach (string p in modules.Paths) Directory.Delete(p, true);
        var gone = Gone.Look(new[] { modules }, Said(true, modules)); early.Settle(gone, 830 * MB); Assert.DoesNotContain(early.Items, i => i.Id == "idle-modules");
        // Measured after the delete: nothing is subtracted a second time
        var late = Report(h, 830 * MB); string before = Json.Text(late); late.Settle(gone, 830 * MB); Assert.Equal(before, Json.Text(late));
    }
    [Fact] public void TheRecycleBinFillsAndEmpties()
    {
        using var h = new FakeHome(); string file = h.Put(@"Videos\trip.mp4", 80_000_000); var r = Report(h, 700 * MB);
        var film = new DiskItem { Id = "f", Tier = Tier.Review, Act = Act.Recycle, Paths = { file }, Places = { file }, Bytes = 80_000_000 }; r.Items = new() { film }; File.Delete(file);
        var bin = Catalog.Bin((80_000_000, 1))!; r.Settle(Gone.Look(new[] { film }, Said(true, film)), 700 * MB, bin); Assert.Same(bin, r.Items.Single()); Assert.Equal(80_000_000, Of(r, "trash"));
        r.Settle(Gone.Look(new[] { bin }, Said(false, bin)), 700 * MB); Assert.Single(r.Items);
        r.Settle(Gone.Look(new[] { bin }, Said(true, bin)), 780 * MB); Assert.Empty(r.Items); Assert.Equal(0, Of(r, "trash"));
    }
    [Fact] public void AResultOfAnOlderVersionCanBeRead()
    {
        var r = Json.Parse<DiskReport>("{\"Free\":5,\"Parts\":[{\"Id\":\"work\",\"Bytes\":9,\"Children\":[]}],\"Items\":[]}")!; Assert.Empty(r.Parts.Single().Roots); r.Settle(new List<Gone>(), 6); Assert.Equal(6, r.Free);
    }
}
