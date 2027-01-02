using System;
using System.Collections.Generic;
using System.Linq;

namespace Crew;

/// <summary>The only places WinCrew may delete from for good (Refusal), and the only ones it may move to the Recycle Bin (BinRefusal).
/// Checked when a list is made and again right before each delete. WinCrew never asks for an administrator to delete,
/// so Windows itself refuses everything that belongs to the system or to another account. Started as administrator by hand, this list still refuses it.</summary>
public sealed class DeleteRules
{
    public readonly string Home;
    /// <summary>Folders with a person's own files, wherever they are (OneDrive moves some of them), and their names</summary>
    public readonly Dictionary<string, Words> Own;

    public DeleteRules(string? home = null, Dictionary<string, Words>? own = null) { Home = home ?? Paths.Home; Own = own ?? (home == null ? OwnFolders() : OwnFolders(home)); }

    static readonly (string Id, string Folder, Words Name)[] own =
    {
        ("B4BFCC3A-DB2C-424C-B029-7FE99A87C641", "Desktop", new Words("바탕 화면", "Desktop")), ("FDD39AD0-238F-46AF-ADB4-6C85480369C7", "Documents", new Words("문서", "Documents")),
        ("374DE290-123F-4565-9164-39C4925E467B", "Downloads", new Words("다운로드", "Downloads")), ("18989B1D-99B5-455B-841C-AB7C74E4DDFC", "Videos", new Words("동영상", "Videos")),
        ("4BD8D571-6D19-48D3-BE97-422220080E43", "Music", new Words("음악", "Music")), ("33E28130-4E1E-4676-835A-98395C3BC3BB", "Pictures", new Words("사진", "Pictures")),
    };
    static Dictionary<string, Words> OwnFolders(string home) => own.ToDictionary(o => home + @"\" + o.Folder, o => o.Name, StringComparer.OrdinalIgnoreCase);
    static Dictionary<string, Words> OwnFolders()
    {
        var found = OwnFolders(Paths.Home);
        foreach (var o in own) if (Native.KnownFolder(o.Id) is { } p && Paths.Below(p, Paths.Home)) found[p] = o.Name;
        return found;
    }

    /// <summary>null when the path may be deleted, otherwise the reason it may not</summary>
    public Words? Refusal(string path) => Check(path, Allowed);
    /// <summary>The same for the Recycle Bin: a person's own files, one folder deep or more</summary>
    public Words? BinRefusal(string path) => Check(path, MayBeRecycled);

    static Words? Check(string path, Func<string, bool> allowed)
    {
        // Only C:\a\b: no \\server, no \\?\, no "..", no second name of a stream (a:b), and nothing Windows would silently shorten ("a ", "a.")
        string[] parts = path.Split('\\');
        bool proper = path.Length > 3 && char.IsLetter(path[0]) && path[1] == ':' && path[2] == '\\' && !path.Contains('/')
            && parts.Skip(1).All(p => p.Length > 0 && p != "." && p != ".." && !p.EndsWith(" ") && !p.EndsWith(".") && p.IndexOfAny(bad) < 0);
        if (!proper) return new Words("경로가 올바르지 않습니다", "Not a proper path");
        if (!allowed(path)) return new Words("지워도 되는 자리가 아닙니다", "Not a place WinCrew may delete from");
        uint about = Native.GetFileAttributes(Paths.Long(path));
        if (about == Native.NoFile) return null;  // gone already
        // OneDrive marks its own files as a kind of link too, but those lead to themselves
        if ((about & Native.IsLink) != 0 && !Paths.Same(Native.RealPath(path) ?? "", path)) return new Words("다른 곳을 가리키는 링크입니다", "A link to another place");
        // A link higher up could lead somewhere else
        string? real = Native.RealPath(Paths.Up(path));
        if (real == null) return new Words("경로를 확인할 수 없습니다", "The path cannot be checked");
        if (!Paths.Same(real, Paths.Up(path))) return new Words("다른 곳으로 이어지는 경로입니다", "The path leads somewhere else");
        return null;
    }
    static readonly char[] bad = { ':', '*', '?', '"', '<', '>', '|', '\0' };

    bool MayBeRecycled(string path)
    {
        // The longest match: Desktop may lie inside OneDrive
        string? root = Own.Keys.Where(o => Paths.Below(path, o)).OrderByDescending(o => o.Length).FirstOrDefault();
        return root != null && !Own.ContainsKey(path) && !Paths.Rest(path, root)!.Any(p => Paths.Same(p, ".git"));
    }

    bool Allowed(string path)
    {
        string name = Paths.Name(path);
        // The hand edits an editor remembers cannot be made again. JetBrains keeps them in LocalHistory, and throws that away by itself once "caches" beside it is gone.
        if (path.IndexOf(@"\LocalHistory", StringComparison.OrdinalIgnoreCase) >= 0) return false;
        if (Paths.Rest(path, Home) is not { } rest) return false;
        if (CacheRule.All.Any(r => r.Paths.Any(p => CacheRule.Matches(p, rest)))) return true;
        if (Paths.Rest(path, Home + @"\AppData\Roaming") is { Length: 2 } app && CacheRule.Electron.Contains(app[1])) return true;
        if (Paths.Rest(path, Home + @"\AppData\Local") is { Length: 1 } local && CacheRule.OnlyUpdates(local[0])) return true;
        if (Paths.Rest(path, Home + @"\AppData\Local\ms-playwright") is { Length: 1 } browser) return CacheRule.TestBrowser(browser[0]);
        if (Paths.Rest(path, Home + @"\AppData\Local\Temp") is { Length: 1 }) return true;
        // In a project of the home folder, never inside AppData or a hidden folder
        return TreeWalker.GeneratedNames.Contains(name) && rest.Length >= 2 && !Paths.Same(rest[0], "AppData") && !rest[0].StartsWith(".");
    }
}
