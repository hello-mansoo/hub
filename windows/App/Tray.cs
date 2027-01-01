using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Interop;

namespace Crew;

/// <summary>The icon in the notification area, and the one hidden window that Windows talks to: clicks, power, the ten-minute clock, a change of theme.
/// WinCrew asks Windows nothing by itself; it sleeps until one of these arrives.</summary>
public sealed class Tray : IDisposable
{
    public event Action? Clicked, MenuAsked, ShowAsked, QuitAsked, TenMinutes, ThemeChanged, Ending;
    /// <summary>The lid (true: closed), or null for the plug and the battery</summary>
    public event Action<bool?>? PowerChanged;

    const uint Callback = 0x8001, Add = 0, Modify = 1, Delete = 2, Version = 4;
    public static readonly uint ShowMessage = Native.RegisterWindowMessage(Shared.Name + ".Show"), QuitMessage = Native.RegisterWindowMessage(Shared.Name + ".Quit");
    static readonly uint taskbarCreated = Native.RegisterWindowMessage("TaskbarCreated");
    static Guid lid = new("BA3E0F4D-B817-4094-A2D1-D56379E6A0F3"), plug = new("5D3E9A59-E9D5-4B00-A6BD-FF34FF516548"), battery = new("A7AD8041-B45A-4CAE-87A3-EECBB468A9E1");
    [DllImport("user32")] static extern UIntPtr SetCoalescableTimer(IntPtr w, UIntPtr id, uint ms, IntPtr f, uint late);

    readonly HwndSource window;
    IntPtr icon; string tip = ""; bool shown, wanted; string picture = "";
    public bool Shown => shown; public string Tip => tip; public string Picture => picture;
    public IntPtr Handle => window.Handle;

    public Tray(bool watch)
    {
        window = new HwndSource(new HwndSourceParameters(Shared.Name) { WindowStyle = unchecked((int)0x80000000), Width = 0, Height = 0, ExtendedWindowStyle = 0x80 });
        window.AddHook(Hook);
        if (!watch) return;
        foreach (var g in new[] { lid, plug, battery }) { var copy = g; Native.RegisterPowerSettingNotification(Handle, ref copy, 0); }
        // Windows may move it by two minutes, so that one waking of the processor serves several programs
        SetCoalescableTimer(Handle, (UIntPtr)1, 600_000, IntPtr.Zero, 120_000);
    }

    public void Show(bool on, bool awake, string text)
    {
        wanted = on;
        if (!on) { if (shown) Do(Delete); shown = false; return; }
        string want = $"tray-{(awake ? "on" : "off")}-{(UI.TaskbarDark ? "dark" : "light")}.ico";
        tip = text;
        if (want != picture) { var old = icon; icon = Load(want); picture = want; if (shown) Do(Modify); if (old != IntPtr.Zero) Native.DestroyIcon(old); }
        if (shown) Do(Modify); else Put();
    }
    /// <summary>Right after the sign-in the taskbar may not be there yet, or too busy to answer: then again a little later, a few times, and after that with the ten-minute clock.
    /// Windows takes no icon from any program while the screens of a first sign-in are open.</summary>
    void Put(int again = 5)
    {
        // A busy taskbar may say no and add it all the same. It refuses a second one, but then the first can be changed.
        shown = Do(Add) || Do(Modify); if (shown) { Do(Version); return; }
        if (again == 0 || !Taskbar) return;  // without a taskbar, its message "TaskbarCreated" is what to wait for
        var t = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromSeconds(3) };
        t.Tick += (_, _) => { t.Stop(); if (wanted && !shown) Put(again - 1); }; t.Start();
    }
    [DllImport("user32", CharSet = CharSet.Unicode)] static extern IntPtr FindWindow(string kind, string? name);
    public static bool Taskbar => FindWindow("Shell_TrayWnd", null) != IntPtr.Zero;
    public void Tell(string title, string text) { var i = Data(0x10); i.InfoTitle = Cut(title, 63); i.Info = Cut(text, 255); i.InfoFlags = 4; i.BalloonIcon = icon; Native.Shell_NotifyIcon(Modify, ref i); }
    static string Cut(string s, int n) => s.Length <= n ? s : s.Substring(0, n - 1) + "…";

    Native.NotifyIcon Data(uint more = 0) => new() { Size = Marshal.SizeOf<Native.NotifyIcon>(), Window = Handle, Id = 1, Flags = 1 | 2 | 4 | 0x80 | more, Message = Callback, Icon = icon, Tip = Cut(tip, 127), Info = "", InfoTitle = "", Version = 4 };
    bool Do(uint what) { var i = Data(); return Native.Shell_NotifyIcon(what, ref i); }

    /// <summary>Where the icon is, in pixels. null when Windows does not show it.</summary>
    public Native.Box? Place { get { var id = new Native.NotifyIconId { Size = Marshal.SizeOf<Native.NotifyIconId>(), Window = Handle, Id = 1 }; return shown && Native.Shell_NotifyIconGetRect(ref id, out var box) == 0 ? box : null; } }

    /// <summary>The picture in the file that fits the size Windows wants here</summary>
    static IntPtr Load(string file)
    {
        using var s = UI.Resource(file); using var m = new MemoryStream(); s.CopyTo(m); byte[] b = m.ToArray();
        int want = Native.GetSystemMetrics(49), best = 0, count = BitConverter.ToUInt16(b, 4);  // SM_CXSMICON
        for (int i = 0; i < count; i++) { int w = b[6 + 16 * i], now = b[6 + 16 * best]; if (w == want || now < want && w > now || now > want && w >= want && w < now) best = i; }
        int size = BitConverter.ToInt32(b, 6 + 16 * best + 8), at = BitConverter.ToInt32(b, 6 + 16 * best + 12); byte[] one = new byte[size]; Array.Copy(b, at, one, 0, size);
        return Native.CreateIconFromResourceEx(one, size, true, 0x30000, want, want, 0);
    }

    unsafe IntPtr Hook(IntPtr w, int message, IntPtr a, IntPtr b, ref bool handled)
    {
        uint m = (uint)message;
        if (m == Callback)
        {
            switch ((uint)(long)b & 0xFFFF)
            {
                case 0x400 or 0x401 or 0x405: Clicked?.Invoke(); break;  // a click, Enter on the icon, a click on a message
                case 0x7B: MenuAsked?.Invoke(); break;
            }
            handled = true;
        }
        else if (m == 0x218)  // WM_POWERBROADCAST
        {
            if ((long)a == 0x8013) { var g = *(Guid*)b; PowerChanged?.Invoke(g == lid ? *(int*)((byte*)b + 20) == 0 : null); }
            else if ((long)a == 0x12) PowerChanged?.Invoke(null);  // awake again
            handled = true; return (IntPtr)1;
        }
        else if (m == 0x113) { if (wanted && !shown) Put(0); TenMinutes?.Invoke(); }
        else if (m == 0x1A && b != IntPtr.Zero && Marshal.PtrToStringUni(b) == "ImmersiveColorSet") ThemeChanged?.Invoke();
        else if (m == 0x16 && a != IntPtr.Zero) Ending?.Invoke();  // signing out or shutting down
        else if (m == taskbarCreated && wanted) Put();  // the taskbar is there now, or Explorer started again
        else if (m == ShowMessage) ShowAsked?.Invoke();
        else if (m == QuitMessage) QuitAsked?.Invoke();
        return IntPtr.Zero;
    }

    public void Dispose() { if (shown) Do(Delete); shown = wanted = false; window.Dispose(); if (icon != IntPtr.Zero) Native.DestroyIcon(icon); icon = IntPtr.Zero; }
}
