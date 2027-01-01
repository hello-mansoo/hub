using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace Crew;

/// <summary>Counts what goes wrong within one minute</summary>
public sealed class Brake
{
    public const int Enough = 20;
    DateTime since; int n;
    public int Another(DateTime now) { if ((now - since).TotalSeconds > 60) { since = now; n = 0; } return ++n; }
}

/// <summary>What went wrong, written down where it happens, and made into a mail that the person sees whole before sending it. WinCrew itself sends nothing.</summary>
public static class Problems
{
    public sealed class Mail { public string Subject = "", Body = "", Url = ""; }

    static readonly object door = new();
    static string LogFile => Paths.Support + @"\errors.log";
    static string CrashFile => Paths.Support + @"\crash.txt";

    /// <summary>One line in errors.log. The newest two hundred stay.</summary>
    public static void Note(string topic, string what, string? file = null)
    {
        string line = $"{DateTime.Now:s} {Shared.Version} {topic}: {Regex.Replace(Hide(what), @"\s*[\r\n]+\s*", " | ")}";
        Keep(line.Length > 1500 ? line.Substring(0, 1500) : line, file ?? LogFile);
    }
    /// <summary>One more line at the end of a file that never holds more than the newest two hundred</summary>
    public static void Keep(string line, string file)
    {
        lock (door)
            try
            {
                var old = File.Exists(file) ? File.ReadAllLines(file) : Array.Empty<string>();
                File.WriteAllLines(file, old.Skip(Math.Max(0, old.Length - 199)).Concat(new[] { line }));
            }
            catch (Exception) { }
    }
    public static List<string> Recent(string? file = null) { lock (door) try { return File.ReadAllLines(file ?? LogFile).Reverse().ToList(); } catch (Exception) { return new(); } }

    /// <summary>Takes out what is private: the names of the person, of their folders and files. Folders that every PC has stay readable.</summary>
    public static string Hide(string text, string? home = null, string? user = null)
    {
        home ??= Paths.Home; user ??= Environment.UserName;
        string s = Regex.Replace(text, Regex.Escape(home), "~", RegexOptions.IgnoreCase);
        s = Regex.Replace(s, @"(~|(?<![\w])[A-Za-z]:|\\\\[\w.-]+)\\[^\r\n""“”‘’'<>|:,;()*?]*", m =>
        {
            string[] p = m.Value.Split(new[] { '\\' }, StringSplitOptions.RemoveEmptyEntries); string second = p.Length > 1 ? p[1].ToLowerInvariant() : "";
            int keep = p[0] == "~" && second == "appdata" ? 4 : m.Value[0] != '\\' && p[0] != "~" && (second == "windows" || second.StartsWith("program files")) ? 4 : 1;
            return p.Length <= keep ? m.Value : (m.Value[0] == '\\' ? @"\\" : string.Join("\\", p.Take(keep)) + "\\") + "…";
        });
        s = Regex.Replace(s, @"“[^”\\~\r\n]+”", "“…”");
        s = Regex.Replace(s, @"(?<![\w])(""[^""\\~\r\n]+""|'[^'\\~\r\n]+')(?![\w])", m => m.Value[0] + "…" + m.Value[0]);
        return user.Length < 3 ? s : Regex.Replace(s, @"(?<![\p{L}\d])" + Regex.Escape(user) + @"(?![\p{L}\d])", "…", RegexOptions.IgnoreCase);
    }

    /// <summary>The program, the system and the machine, in one line</summary>
    public static string About => $"WinCrew {Shared.Version} · Windows {SelfCheck.System} · {Environment.GetEnvironmentVariable("PROCESSOR_ARCHITEW6432") ?? Environment.GetEnvironmentVariable("PROCESSOR_ARCHITECTURE")} · {Environment.ProcessorCount} cores · {Native.MemoryGB} GB · {(Words.English ? "en" : "ko")}";

    /// <summary>As many of the newest lines as Windows takes in a link: about two thousand characters</summary>
    public static Mail Write(Words? topic = null, string what = "", IEnumerable<string>? lines = null, int limit = 1950)
    {
        what = Hide(what); string first = what.Split('\r', '\n')[0];
        string Cut(string s, int n) => s.Length > n ? s.Substring(0, n) : s;
        string subject = $"[WinCrew {Shared.Version}] " + (topic == null ? T("문제 알림", "A problem") : first == "" ? topic.Text : $"{topic.Text}: {Cut(first, 80)}");
        string body = T("무엇을 하다가 생긴 일인지 한 줄만 적어 주세요:", "What were you doing when it happened? One line is enough:") + "\n\n\n---\n"
            + T("아래는 원인을 찾는 데 쓰는 기록입니다. 보내기 싫은 줄은 지우세요.", "What follows helps to find the cause. Delete any line you would rather not send.") + "\n\n" + About + "\n";
        string Link(string b) => $"mailto:{Shared.Contact}?subject={Uri.EscapeDataString(subject)}&body={Uri.EscapeDataString(b.Replace("\n", "\r\n"))}";
        if (topic != null) { string add = $"{topic.En}: {Cut(what.Replace("\r", ""), 600)}\n"; while (Link(body + add).Length > limit && add.Length > 40) add = add.Substring(0, add.Length * 3 / 4) + "\n"; body += add; }
        foreach (string line in lines ?? Recent()) { if (Link(body + line + "\n").Length > limit) break; body += line + "\n"; }
        return new Mail { Subject = subject, Body = body, Url = Link(body) };
    }

    /// <summary>WinCrew is about to end by itself: kept for the next start</summary>
    public static void Crashed(string what) { Note("crash", what); try { File.WriteAllText(CrashFile, Hide(what)); } catch (Exception) { } }
    public static string? Crash() { try { if (!File.Exists(CrashFile)) return null; string s = File.ReadAllText(CrashFile); File.Delete(CrashFile); return s; } catch (Exception) { return null; } }
}
