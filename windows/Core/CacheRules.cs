using System;
using System.Collections.Generic;
using System.Linq;

namespace Crew;

/// <summary>A cache WinCrew knows by name. To teach it another one, add it to shared/caches.json, for the Mac too: the list, the last check
/// before deleting and the test that compares the two all read this table.</summary>
public sealed class CacheRule
{
    public readonly string Id; public readonly Words Title, Why, After;
    /// <summary>Below the home folder, with / between the names. * stands for one folder name.</summary>
    public readonly string[] Paths;
    /// <summary>Programs that must be closed first</summary>
    public readonly string[] Close;
    /// <summary>Left alone until the owner lets it go (the pin on the row)</summary>
    public readonly bool Pinned;
    public CacheRule(string id, Words title, Words why, Words after, string[] paths, string[] close, bool pinned) { Id = id; Title = title; Why = why; After = after; Paths = paths; Close = close; Pinned = pinned; }

    public static CacheRule[] All => Shared.Caches;

    /// <summary>Folders with the same four caches inside every Electron app</summary>
    public static readonly HashSet<string> Electron = new(StringComparer.OrdinalIgnoreCase) { "Cache", "Code Cache", "GPUCache", "CachedData" };

    /// <summary>Made with Electron for certain: Chromium leaves these beside its "Cache". Any other program may call a folder "Cache" too, and then a person decides.</summary>
    public static bool Chromium(string app) => System.IO.File.Exists(app + @"\Local State") || System.IO.Directory.Exists(app + @"\Code Cache") || System.IO.Directory.Exists(app + @"\GPUCache");

    /// <summary>Whole folders that hold nothing but updates (electron-updater, Squirrel)</summary>
    public static bool OnlyUpdates(string folder) => folder.EndsWith("-updater", StringComparison.OrdinalIgnoreCase) || Crew.Paths.Same(folder, "SquirrelTemp");

    /// <summary>A browser Playwright downloaded, such as chromium_headless_shell-1208. Beside them lie profiles of other tools (mcp-chrome-…) in which a person is signed in.</summary>
    public static bool TestBrowser(string folder) => System.Text.RegularExpressions.Regex.IsMatch(folder, "^(chromium|firefox|webkit|ffmpeg|winldd|android)(_[a-z0-9_]+)?-[0-9]+$");

    public static bool Matches(string pattern, string[] path)
    {
        string[] p = pattern.Split('/');
        return p.Length == path.Length && p.Zip(path, (a, b) => a.EndsWith("*") ? b.StartsWith(a.Substring(0, a.Length - 1), StringComparison.OrdinalIgnoreCase) : Crew.Paths.Same(a, b)).All(x => x);
    }
}
