using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Microsoft.Win32;

namespace Crew;

public enum CheckResult { Good, Look, Bad }

/// <summary>Tries everything WinCrew leans on in Windows, for the day after an update. Changes nothing outside a folder of its own.</summary>
public sealed class Check { public Words Name = new(), Note = new(); public CheckResult Result; }

public static class SelfCheck
{
    /// <summary>Such as "11 24H2 (26100.2605)"</summary>
    public static string System
    {
        get
        {
            using var k = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows NT\CurrentVersion");
            int build = int.TryParse(k?.GetValue("CurrentBuildNumber") as string, out int b) ? b : 0;
            string name = (k?.GetValue("InstallationType") as string) == "Server" ? "Server" : build >= 22000 ? "11" : "10";
            return $"{name} {k?.GetValue("DisplayVersion") ?? k?.GetValue("ReleaseId")} ({build}.{k?.GetValue("UBR")})";
        }
    }

    public static List<Check> Go()
    {
        var all = new List<Check>();
        void Add(Words name, bool ok, Words good, Words bad, CheckResult or = CheckResult.Bad) => all.Add(new Check { Name = name, Result = ok ? CheckResult.Good : or, Note = ok ? good : bad });

        // Sizes: a folder of our own, with files of a known size
        string temp = Paths.Home + @"\AppData\Local\Temp", own = temp + @"\wincrew-check";
        try { Directory.Delete(own, true); } catch (Exception) { }
        Directory.CreateDirectory(own + @"\a\b");
        for (int i = 1; i <= 5; i++) File.WriteAllBytes($@"{own}\a\b\{i}", new byte[i * 100_000]);
        long size = new TreeWalker(new[] { new TreeWalker.Root(own) }).Go().Sizes[own].Bytes;
        Add(new Words("크기 재기", "Measuring"), size >= 1_500_000 && size < 1_700_000, new Words("아는 크기와 같습니다", "Agrees with a known size"), new Words($"아는 크기와 다릅니다 ({size})", $"Differs from a known size ({size})"));

        // Deleting: first while a file in it is open, then for good, through the same way as everything else
        bool kept;
        using (File.Open(own + @"\a\b\3", FileMode.Open, FileAccess.Read, FileShare.Read)) kept = Remover.Remove(own) != null && File.Exists(own + @"\a\b\1") && File.Exists(own + @"\a\b\5");
        Add(new Words("쓰는 폴더 지키기", "Keeping folders in use"), kept, new Words("열려 있는 폴더는 통째로 남겼습니다", "A folder in use stayed whole"), new Words("열려 있는 폴더를 지키지 못했습니다", "A folder in use was not kept"));
        bool allowed = new DeleteRules().Refusal(own) == null, gone = Remover.Remove(own) == null && !Directory.Exists(own);
        Add(new Words("지우기", "Deleting"), allowed && gone, new Words("시험 폴더를 지웠습니다", "Removed the test folder"), new Words("시험 폴더를 지우지 못했습니다", "Could not remove the test folder"));

        var programs = Programs.Read(); int known = programs.Count(p => p.Path.Contains('\\'));
        Add(new Words("프로그램 보기", "Seeing programs"), known > 10 && programs.Any(p => p.Pid == Native.GetCurrentProcessId() && p.Cpu > 0), new Words($"{known}개를 봤습니다", $"Saw {known}"), new Words("실행 중인 프로그램을 읽지 못합니다", "What runs cannot be read"));
        Add(new Words("덮개 상태 읽기", "Reading the lid setting"), Native.ActiveScheme() != null, LidAwake.LidAction(true) != null ? new Words("윈도우가 답합니다", "Windows answers") : new Words("이 PC에는 덮개 설정이 없습니다", "This PC has no lid setting"), new Words("시스템 값을 읽지 못합니다", "The system value cannot be read"));

        var screen = new ScreenAwake(); screen.Set(true); bool held = screen.On; screen.Set(false);
        Add(new Words("화면 켜 두기", "Keeping the screen on"), held && !screen.On, new Words("시스템이 요청을 받았습니다", "The system took the request"), new Words("시스템이 요청을 받지 않습니다", "The system did not take the request"));

        bool tasks = true; try { dynamic s = Activator.CreateInstance(Type.GetTypeFromProgID("Schedule.Service")); s.Connect(); _ = s.GetFolder(@"\").Path; } catch (Exception) { tasks = false; }
        Add(new Words("자동 작업 읽기", "Reading scheduled jobs"), tasks, new Words($"작업 스케줄러가 답합니다 ({Startup.Read().Count}개)", $"Task Scheduler answers ({Startup.Read().Count})"), new Words("작업 스케줄러가 답하지 않습니다", "Task Scheduler does not answer"));
        return all;
    }
}
