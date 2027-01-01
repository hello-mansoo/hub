using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using Microsoft.Win32;

namespace Crew;

/// <summary>Installing is one click and no questions: the program copies itself to the place for programs of one person, where no administrator
/// is needed, and puts itself into the Start menu and into the list of apps in Settings, where it can be removed again.</summary>
public static class Installer
{
    public static string Folder => Paths.Local + @"\Programs\" + Shared.Name;
    public static string Program => Folder + @"\" + Shared.Name + ".exe";
    public static string Self => Process.GetCurrentProcess().MainModule.FileName;
    static string Link => Environment.GetFolderPath(Environment.SpecialFolder.Programs) + @"\" + Shared.Name + ".lnk";
    const string Uninstall = @"Software\Microsoft\Windows\CurrentVersion\Uninstall\";

    public static bool Here => Paths.Same(Self, Program);
    public static string? InstalledVersion { get { try { return File.Exists(Program) ? FileVersionInfo.GetVersionInfo(Program).FileVersion is { } v ? string.Join(".", v.Split('.').Take(3)) : null : null; } catch (Exception) { return null; } } }

    /// <summary>Puts this program file in its place, over an older one if there is one. quit asks a running WinCrew to end.</summary>
    public static void Install(Action quit)
    {
        quit();
        Directory.CreateDirectory(Folder);
        for (int i = 0; ; i++)
            try { File.Copy(Self, Program, true); break; }
            catch (IOException) when (i < 20) { Thread.Sleep(250); }  // the older one is still ending
        // The person has just said yes to it, so Windows need not ask about the copy again
        Native.DeleteFile(Program + ":Zone.Identifier");
        dynamic shell = Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell"));
        dynamic link = shell.CreateShortcut(Link); link.TargetPath = Program; link.WorkingDirectory = Folder; link.Save();
        using var k = Registry.CurrentUser.CreateSubKey(Uninstall + Shared.Name);
        k.SetValue("DisplayName", Shared.Name); k.SetValue("DisplayVersion", Shared.Version); k.SetValue("DisplayIcon", Program); k.SetValue("Publisher", "hello-mansoo"); k.SetValue("URLInfoAbout", Shared.Page);
        k.SetValue("InstallLocation", Folder); k.SetValue("UninstallString", $"\"{Program}\" --uninstall"); k.SetValue("QuietUninstallString", $"\"{Program}\" --uninstall --quiet");
        k.SetValue("EstimatedSize", (int)(new FileInfo(Program).Length / 1024), RegistryValueKind.DWord); k.SetValue("NoModify", 1, RegistryValueKind.DWord); k.SetValue("NoRepair", 1, RegistryValueKind.DWord);
    }

    /// <summary>Takes away everything Install and WinCrew itself wrote. What was turned off with it stays off.</summary>
    public static void Remove(Action quit)
    {
        quit();
        if (LidAwake.Current != null) LidAwake.Restore();
        Startup.OpenAtLogin(false, Program);
        try { File.Delete(Link); } catch (Exception) { }
        Registry.CurrentUser.DeleteSubKeyTree(Uninstall + Shared.Name, false);
        Registry.CurrentUser.DeleteSubKeyTree(Switch.Memory, false);
        // The tools folder holds what the person wrote, so it stays unless it is empty
        try
        {
            var ours = new DirectoryInfo(Paths.Local + @"\" + Shared.Name);
            foreach (var f in ours.GetFiles()) f.Delete();
            foreach (var d in ours.GetDirectories()) if (!Paths.Same(d.Name, "tools")) d.Delete(true); else if (d.GetFileSystemInfos().Length == 0) d.Delete();
            if (ours.GetFileSystemInfos().Length == 0) ours.Delete();
        }
        catch (Exception) { }
        // A program cannot delete its own file while it runs; a moment later cmd does
        Process.Start(new ProcessStartInfo(Paths.Windows + @"\System32\cmd.exe", $"/d /c ping -n 3 127.0.0.1 >nul & del /q \"{Program}\" & rmdir \"{Folder}\"") { UseShellExecute = false, CreateNoWindow = true, WorkingDirectory = Path.GetTempPath() })?.Dispose();
    }
}
