using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;

namespace Crew;

/// <summary>A newer WinCrew: looked for on the page of this project, and put in the place of this one. Nothing is sent. The number of
/// the newest version is read once an hour, by the clock that looks at the free space every ten minutes anyway, and when somebody opens WinCrew. What was fetched is started only if it carries the signature made with the key
/// of the releases. The public half of that key is in this program; the other half is on the owner's Mac only, not on GitHub.</summary>
public static class Updates
{
    public sealed class Problem : Exception { public readonly Words Words; public Problem(Words w) : base(w.Text) => Words = w; }

    /// <summary>Tests look in a folder and have a key of their own</summary>
    public static string Page = Shared.Page, Key = Shared.UpdateKey;
    public static string Changes(string v) => Shared.Page + "/releases/tag/v" + v;
    static string Folder => Paths.Support + @"\update";

    /// <summary>The last look was less than an hour ago. The clock comes a little early or late, so a minute less is an hour too.</summary>
    public static bool Soon(DateTime? last, DateTime now) => last is { } t && (now - t).TotalSeconds is >= 0 and < 3540;

    static Version? Numbers(string v) => Regex.IsMatch(v, "^[0-9]{1,5}([.][0-9]{1,5}){2}$") ? new Version(v) : null;
    public static bool Newer(string a, string than) => Numbers(a) is { } x && Numbers(than) is { } y && x > y;

    /// <summary>update.txt: the newest version, and the signature of its WinCrew.exe</summary>
    public static (string Version, byte[] Signature) Latest()
    {
        string[] lines = Encoding.UTF8.GetString(Get("/releases/latest/download/update.txt")).Split('\n').Select(l => l.Trim()).ToArray();
        try { if (lines.Length > 1 && Numbers(lines[0]) != null) return (lines[0], Convert.FromBase64String(lines[1])); } catch (FormatException) { }
        throw new Problem(Unreadable);
    }
    public static readonly Words Unreadable = new Words("받은 파일을 읽지 못했습니다. 잠시 뒤 다시 해 보세요", "The download could not be read. Try again in a while");

    /// <summary>Fetches that version and checks it. The result is a program that may be started.</summary>
    public static string Fetch(string version, byte[] signature)
    {
        Forget();
        byte[] all = Get($"/releases/download/v{version}/{Shared.Name}.exe");
        string file = Folder + @"\" + Shared.Name + ".exe";
        if (Signed(all, signature))
        {
            Directory.CreateDirectory(Folder); File.WriteAllBytes(file, all);
            // An older one has a good signature too
            if (FileVersionInfo.GetVersionInfo(file).FileVersion == version + ".0") return file;
            Forget();
        }
        throw new Problem(new Words("서명이 지금 앱과 달라서 바꾸지 않았습니다. 받는 곳에서 새로 받으세요", "Its signature is not that of this app, so nothing was changed. Download it from the page instead"));
    }
    static bool Signed(byte[] data, byte[] signature)
    {
        using var key = RSA.Create(); key.ImportParameters(new RSAParameters { Modulus = Convert.FromBase64String(Key), Exponent = new byte[] { 1, 0, 1 } });
        return key.VerifyData(data, signature, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
    }

    /// <summary>The new one installs itself: it asks this one to end, takes its place and opens from there</summary>
    public static void Start(string file) => Process.Start(new ProcessStartInfo(file, "--install --updated" + (Startup.OpensAtLogin ? "" : " --not-at-login")) { UseShellExecute = false })!.Dispose();
    /// <summary>What was fetched is of no use any more</summary>
    public static void Forget() { try { if (Directory.Exists(Folder)) Directory.Delete(Folder, true); } catch (Exception) { } }

    sealed class Client : WebClient { protected override WebRequest GetWebRequest(Uri u) { var r = base.GetWebRequest(u); r.Timeout = 20_000; if (r is HttpWebRequest h) { h.ReadWriteTimeout = 60_000; h.KeepAlive = false; } return r; } }
    static byte[] Get(string path)
    {
        try { using var c = new Client(); return c.DownloadData(Page + path); }
        catch (WebException x) when (x.Response is HttpWebResponse h) { throw new Problem(new Words($"받는 곳이 답하지 않습니다 ({(int)h.StatusCode})", $"The page does not answer ({(int)h.StatusCode})")); }
    }
}
