using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.Serialization.Json;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace Crew;

public static class Format
{
    /// <summary>Sizes the way Explorer writes them: 1GB is 1024 × 1024 × 1024 bytes.</summary>
    public static string Size(long bytes)
    {
        double k = Math.Max(0, bytes) / 1024.0, m = k / 1024, g = m / 1024;
        if (g >= 99.95) return g.ToString("0", CultureInfo.InvariantCulture) + "GB";
        if (m >= 999.5) return g.ToString("0.0", CultureInfo.InvariantCulture) + "GB";
        if (m >= 1) return m.ToString("0", CultureInfo.InvariantCulture) + "MB";
        return bytes <= 0 ? "0MB" : T("1MB 미만", "under 1MB");
    }

    public static string Ago(DateTime at, DateTime? now = null)
    {
        long s = (long)((now ?? DateTime.UtcNow) - at.ToUniversalTime()).TotalSeconds;
        if (s < 60) return T("방금", "just now");
        if (s < 3600) return T($"{s / 60}분 전", $"{s / 60} min ago");
        if (s < 86400) return T($"{s / 3600}시간 전", $"{s / 3600} h ago");
        if (s < 86400 * 60) return T($"{s / 86400}일 전", $"{s / 86400} d ago");
        return T($"{s / 86400 / 30}달 전", $"{s / 86400 / 30} mo ago");
    }

    public static string Span(double seconds)
    {
        long m = (long)(seconds / 60);
        if (m < 1) return T("1분 미만", "under a minute");
        if (m < 60) return T($"{m}분", $"{m} min");
        if (m < 60 * 48) return m % 60 == 0 ? T($"{m / 60}시간", $"{m / 60} h") : T($"{m / 60}시간 {m % 60}분", $"{m / 60} h {m % 60} min");
        return T($"{m / 1440}일", $"{m / 1440} days");
    }

    public static string Clock(DateTime t) => t.ToLocalTime().ToString("t", CultureInfo.GetCultureInfo(Words.English ? "en-US" : "ko-KR"));
}

/// <summary>Paths are plain strings with \ between the names. These helpers never touch the disk.</summary>
public static class Paths
{
    public static readonly string Home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
    public static readonly string Windows = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
    public static readonly string Local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);

    /// <summary>What WinCrew keeps: its settings, the last list, its log</summary>
    public static string Support { get { string p = Local + @"\" + Shared.Name; Directory.CreateDirectory(p); return p; } }

    public static string Name(string path) => path.Substring(path.LastIndexOf('\\') + 1);
    public static string Up(string path) { int i = path.LastIndexOf('\\'); return i < 0 ? "" : path.Substring(0, i); }
    public static bool Below(string path, string root) => path.Length > root.Length + 1 && path[root.Length] == '\\' && path.StartsWith(root, StringComparison.OrdinalIgnoreCase);
    public static bool AtOrBelow(string path, string root) => Same(path, root) || Below(path, root);
    public static bool Same(string a, string b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);
    /// <summary>The names below a folder, or null when the path is not below it</summary>
    public static string[]? Rest(string path, string root) => Below(path, root) ? path.Substring(root.Length + 1).Split('\\') : null;
    /// <summary>A path as a person reads it: the home folder is ~</summary>
    public static string Short(string path) => AtOrBelow(path, Home) ? "~" + path.Substring(Home.Length) : path;
    /// <summary>In the OneDrive folder (OneDrive, or OneDrive - Company): what goes from there goes from every device</summary>
    public static bool InCloud(string path) => Rest(path, Home) is { } r && r[0].StartsWith("OneDrive", StringComparison.OrdinalIgnoreCase);
    /// <summary>For calls into Windows: no limit of 260 characters, and nothing in the path is read as anything but a name</summary>
    public static string Long(string path) => path.StartsWith(@"\\", StringComparison.Ordinal) ? path : @"\\?\" + path;
}

public sealed class RunResult
{
    public int Status; public string Out = "", Err = "";
    public bool Ok => Status == 0;
}

public static class Run
{
    /// <summary>Runs a program without a window and without a shell. Stops it after the time is up (status 124).</summary>
    public static RunResult Program(string path, IEnumerable<string> args, double timeout = 20)
    {
        var r = new RunResult();
        try
        {
            using var p = new Process();
            p.StartInfo = new ProcessStartInfo(path, string.Join(" ", args.Select(Quote))) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true, RedirectStandardInput = true, StandardOutputEncoding = Encoding.UTF8, StandardErrorEncoding = Encoding.UTF8 };
            var o = new StringBuilder(); var e = new StringBuilder();
            using var outDone = new ManualResetEventSlim(); using var errDone = new ManualResetEventSlim();
            p.OutputDataReceived += (_, a) => { if (a.Data == null) Set(outDone); else lock (o) o.AppendLine(a.Data); };
            p.ErrorDataReceived += (_, a) => { if (a.Data == null) Set(errDone); else lock (e) e.AppendLine(a.Data); };
            p.Start();
            p.StandardInput.Close();
            p.BeginOutputReadLine(); p.BeginErrorReadLine();
            if (!p.WaitForExit((int)(timeout * 1000))) { try { p.Kill(); } catch (Exception) { } return new RunResult { Status = 124 }; }
            // A program it left behind may hold the pipe open; its words are not ours to wait for
            outDone.Wait(2000); errDone.Wait(500);
            r.Status = p.ExitCode;
            lock (o) r.Out = o.ToString(); lock (e) r.Err = e.ToString();
        }
        catch (Exception x) { r.Status = 127; r.Err = x.Message; }
        return r;
        static void Set(ManualResetEventSlim s) { try { s.Set(); } catch (ObjectDisposedException) { } }
    }

    /// <summary>One argument as programs take a command line apart again (CommandLineToArgvW)</summary>
    public static string Quote(string a)
    {
        if (a.Length > 0 && a.IndexOfAny(new[] { ' ', '\t', '"' }) < 0) return a;
        var s = new StringBuilder("\""); int back = 0;
        foreach (char c in a)
        {
            if (c == '\\') { back++; continue; }
            s.Append('\\', c == '"' ? back * 2 + 1 : back); back = 0; s.Append(c);
        }
        return s.Append('\\', back * 2).Append('"').ToString();
    }

    /// <summary>The program file of a command line as it stands in the registry: "C:\a b\c.exe" -x, C:\a\c.exe -x, or C:\a b\c.exe without quotes</summary>
    public static string ProgramOf(string command)
    {
        command = Environment.ExpandEnvironmentVariables(command).Trim();
        if (command.StartsWith(@"\??\")) command = command.Substring(4);
        if (command.StartsWith("\"")) { int q = command.IndexOf('"', 1); return q > 0 ? command.Substring(1, q - 1) : command.Trim('"'); }
        int exe = command.IndexOf(".exe", StringComparison.OrdinalIgnoreCase);
        if (exe > 0) return command.Substring(0, exe + 4);
        int space = command.IndexOf(' ');
        return space > 0 ? command.Substring(0, space) : command;
    }
}

public static class Work
{
    /// <summary>On a thread of its own that lets every other program go first, at the processor and at the disk</summary>
    public static Task<T> Quietly<T>(Func<T> work)
    {
        var done = new TaskCompletionSource<T>(TaskCreationOptions.RunContinuationsAsynchronously);
        new Thread(() => { Native.GiveWay(true); try { done.SetResult(work()); } catch (Exception x) { done.SetException(x); } }) { IsBackground = true, Name = "work" }.Start();
        return done.Task;
    }
}

/// <summary>Small files of our own. The reader is part of Windows; a file that cannot be read is the same as none.
/// Another program (one that looks for viruses, a backup) may hold a file for a moment. Then it is tried again, for a short time.</summary>
public static class Json
{
    public static T? Read<T>(string path, int tries = 5) where T : class
    {
        Load<T>(path, tries, out var found); return found;
    }
    /// <summary>false when there is a file that somebody holds. For what must not be lost that is not the same as none.</summary>
    public static bool Load<T>(string path, int tries, out T? found) where T : class
    {
        found = null;
        for (int i = 1; ; i++)
            try { using var f = File.OpenRead(path); found = (T)new DataContractJsonSerializer(typeof(T)).ReadObject(f); return true; }
            catch (Exception x) when (x is FileNotFoundException or DirectoryNotFoundException) { return true; }
            catch (Exception x) when (x is IOException or UnauthorizedAccessException) { if (i >= tries) return false; Thread.Sleep(50); }
            catch (Exception) { return true; }  // not one of ours, or broken: nothing can be learned from it
    }
    public static string Text<T>(T value)
    {
        using var m = new MemoryStream(); new DataContractJsonSerializer(typeof(T)).WriteObject(m, value!); return Encoding.UTF8.GetString(m.ToArray());
    }
    public static T? Parse<T>(string text) where T : class
    {
        try { using var m = new MemoryStream(Encoding.UTF8.GetBytes(text)); return (T)new DataContractJsonSerializer(typeof(T)).ReadObject(m); } catch (Exception) { return null; }
    }
    /// <summary>Whole or not at all: a reader never sees half a file, and a crash never leaves one</summary>
    public static void Write<T>(string path, T value)
    {
        string next = path + ".new"; int i = 1;
        again: try
        {
            // On the disk before it takes the place of the older one, so that a power cut does not leave an empty file
            using (var f = new FileStream(next, FileMode.Create)) { byte[] b = Encoding.UTF8.GetBytes(Text(value)); f.Write(b, 0, b.Length); f.Flush(true); }
            if (File.Exists(path)) File.Replace(next, path, null); else File.Move(next, path);
        }
        catch (IOException) when (i++ < 20) { Thread.Sleep(50); goto again; }
    }
}
