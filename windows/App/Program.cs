using System;
using System.Diagnostics;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Interop;

namespace Crew;

public static class Entry
{
    static Mutex? only;
    /// <summary>One WinCrew is enough: two icons confuse, and two would both look after the lid</summary>
    static bool Alone(int wait = 0)
    {
        only ??= new Mutex(false, @"Local\" + Shared.Name);
        try { return only.WaitOne(wait); } catch (AbandonedMutexException) { return true; }
    }
    static void Call(uint message) { Native.AllowSetForegroundWindow(-1); Native.PostMessage((IntPtr)0xFFFF, message, IntPtr.Zero, IntPtr.Zero); }
    /// <summary>Asks a running WinCrew to end, so that it can put the lid setting back first</summary>
    static void QuitOther() { if (Alone()) return; Call(Tray.QuitMessage); Alone(10_000); }

    [STAThread]
    public static int Main(string[] args)
    {
        string self = Installer.Self;
        try { if (CommandLine.Go(args) is { } code) return code; }
        catch (Exception x) { Model.Log(x); Console.Error.WriteLine(x); return 1; }
        Native.SetCurrentProcessExplicitAppUserModelID(Shared.Name);
        // Windows turns the code of a program into that of the processor at every start; from the second start on it knows what will be needed
        try { System.IO.Directory.CreateDirectory(Paths.Support); System.Runtime.ProfileOptimization.SetProfileRoot(Paths.Support); System.Runtime.ProfileOptimization.StartProfile("start.profile"); } catch (Exception) { }

        int film = Array.IndexOf(args, "--film");
        if (film >= 0) { Film.Run(System.IO.Path.GetFullPath(args[film + 1]), args.Contains("--dark"), !args.Contains("--korean")); return 0; }
        bool quiet = args.Contains("--quiet");
        if (args.Contains("--uninstall"))
        {
            if (!quiet && MessageBox.Show(T("WinCrew를 지울까요?\n\nWinCrew로 꺼 둔 프로그램은 꺼진 채로 남습니다. 다시 켜려면 지우기 전에 WinCrew에서 켜세요.", "Remove WinCrew?\n\nPrograms you turned off with it stay off. To turn them on again, do that in WinCrew first."), Shared.Name, MessageBoxButton.OKCancel, MessageBoxImage.Question) != MessageBoxResult.OK) return 0;
            Installer.Remove(QuitOther); return 0;
        }
        bool updated = args.Contains("--updated");
        if (args.Contains("--install"))
        {
            // After a failed update the older one is opened again, and says so
            try { Installer.Install(QuitOther); } catch (Exception x) when (updated) { Model.Log(x); Open("--not-updated"); return 1; }
            Startup.OpenAtLogin(!args.Contains("--not-at-login"), Installer.Program); if (!quiet) Open(updated ? "--updated" : ""); return 0;
        }

        var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        // Work that starts before app.Run must come back to this thread too, not to any other
        SynchronizationContext.SetSynchronizationContext(new System.Windows.Threading.DispatcherSynchronizationContext(app.Dispatcher));
        Model? shown = null; Shell? shell = null;
        var trouble = new Brake();
        app.DispatcherUnhandledException += (_, e) =>
        {
            e.Handled = true; int n = trouble.Another(DateTime.UtcNow);
            // Showing it draws. When the drawing is what goes wrong, that would go round for ever: so it is shown twice and then only written down, and a WinCrew that cannot stop failing ends.
            if (n <= 2 && shown != null) shown.Fail(new Words("프로그램 오류", "Error in the program"), e.Exception.ToString()); else if (n <= 5) Model.Log(e.Exception);
            if (n == Brake.Enough) { Problems.Crashed(e.Exception.ToString()); if (shell != null) shell.Quit(); else app.Shutdown(); }
        };
        AppDomain.CurrentDomain.UnhandledException += (_, e) => Problems.Crashed(e.ExceptionObject.ToString());
        bool trying = args.Contains("--try"), demo = trying || args.Contains("--demo");
        bool cost = args.Contains("--cost");
        if (!demo && !cost)
        {
            if (!Installer.Here && !quiet && !args.Contains("--portable"))
            {
                // The same version is there already: open that one and ask nothing
                if (Installer.InstalledVersion == Shared.Version) { Open(); return 0; }
                if (!Setup()) return 0;
            }
            if (!Alone()) { Call(Tray.ShowMessage); return 0; }
        }
        var model = shown = new Model(self, demo);
        if (updated) { model.Updating = Model.UpdateStep.Updated; Task.Delay(5000).ContinueWith(_ => Updates.Forget()); }
        if (args.Contains("--not-updated")) { model.Updating = Model.UpdateStep.Failed; model.Fail(new Words("새 버전", "New versions"), model.UpdateProblem = T("바꾸지 못했습니다. 지금 버전은 그대로 있습니다", "It could not be replaced. This version is still here")); }
        shell = new Shell(model, self);
        if (cost) { Cost.Run(shell); return app.Run(); }
        if (trying) { Trial.Run(shell, args.Contains("--measure")); return app.Run(); }
        // Opened by Windows at the sign-in: stay beside the clock. Opened by a person: show the window, icon or no icon.
        if (!quiet) shell.ShowWindow(); else { Native.Efficient(true); app.Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.ApplicationIdle, new Action(Native.Trim)); }
        return app.Run();
    }

    static void Open(string with = "") => Process.Start(new ProcessStartInfo(Installer.Program, with) { UseShellExecute = false })?.Dispose();

    /// <summary>true: open from here, without installing</summary>
    static bool Setup()
    {
        UI.Dark = UI.AppsDark; bool once = false, login = true, working = false; string? trouble = null, older = Installer.InstalledVersion; Sheet? w = null;
        if (older != null) login = Startup.OpensAtLogin;
        async void Install()
        {
            working = true; trouble = null; w!.Now();
            try { await Task.Run(() => Installer.Install(() => { })); }
            catch (Exception x) { Model.Log(x); trouble = T("설치하지 못했습니다: ", "Could not install: ") + x.Message; working = false; w.Now(); return; }
            Startup.OpenAtLogin(login, Installer.Program); Open(); w.Close();
        }
        w = new Sheet(() => Pages.Setup(older, working, trouble, login, v => { login = v; w!.Now(); }, () => { if (older != null) { QuitOther(); only!.ReleaseMutex(); } Install(); }, () => { once = true; w!.Close(); }, () => { try { Process.Start(new ProcessStartInfo(Problems.Write(new Words("설치", "Install"), trouble ?? "").Url) { UseShellExecute = true })?.Dispose(); } catch (Exception) { } }))
        { SizeToContent = SizeToContent.WidthAndHeight, ResizeMode = ResizeMode.NoResize, WindowStartupLocation = WindowStartupLocation.CenterScreen, Icon = UI.Picture("app.ico") };
        w.ShowDialog();
        return once;
    }
}
