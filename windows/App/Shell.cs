using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Threading;

namespace Crew;

/// <summary>A window that is drawn again when the model changes: once for many changes at the same moment, and only while somebody can see it.
/// Where a person is, the scrolling and the key focus, stays.</summary>
public class Sheet : System.Windows.Window
{
    readonly Func<UIElement> draw; readonly Model? model; bool waiting;
    public int Draws; public double Slowest;

    public Sheet(Func<UIElement> draw, Model? model = null)
    {
        this.draw = draw; this.model = model;
        Title = Shared.Name; FontFamily = UI.Font; FontSize = UI.Body; UseLayoutRounding = true; ShowActivated = true;
        Language = XmlLanguage.GetLanguage(Words.English ? "en-US" : "ko-KR");
        TextOptions.SetTextFormattingMode(this, TextFormattingMode.Ideal);
        if (model != null) { model.Changed += Later; Closed += (_, _) => model.Changed -= Later; }
        IsVisibleChanged += (_, _) => { if (IsVisible) Now(); };
        SourceInitialized += (_, _) => Frame();
    }

    /// <summary>The title bar follows the theme; Windows 11 takes the exact colour, Windows 10 only light or dark</summary>
    void Frame()
    {
        IntPtr h = new WindowInteropHelper(this).Handle; int dark = UI.Dark ? 1 : 0;
        if (Native.DwmSetWindowAttribute(h, 20, ref dark, 4) != 0) Native.DwmSetWindowAttribute(h, 19, ref dark, 4);
        var c = UI.B("surface").Color; int colour = c.R | c.G << 8 | c.B << 16; Native.DwmSetWindowAttribute(h, 35, ref colour, 4);
        int round = 2; if (WindowStyle == WindowStyle.None) Native.DwmSetWindowAttribute(h, 33, ref round, 4);
    }

    void Later() { if (waiting || !IsVisible) return; waiting = true; Dispatcher.BeginInvoke(DispatcherPriority.Render, new Action(() => { waiting = false; if (IsVisible) Now(); })); }

    public void Now()
    {
        var watch = System.Diagnostics.Stopwatch.StartNew();
        string? name = (FocusManager.GetFocusedElement(this) as DependencyObject) is { } f ? AutomationProperties.GetAutomationId(f) : null;
        Background = UI.B("bg"); Resources[typeof(ScrollBar)] = UI.Slim();
        Content = draw();
        if (!string.IsNullOrEmpty(name)) Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(() => Find(this, name!)?.Focus()));
        Draws++; Slowest = Math.Max(Slowest, watch.Elapsed.TotalMilliseconds);
    }
    public void Retheme() { Frame(); if (IsVisible) Now(); }

    /// <summary>The thing to press that has this name</summary>
    public static ButtonBase? Find(DependencyObject at, string name)
    {
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(at); i++)
        {
            var c = VisualTreeHelper.GetChild(at, i);
            if (c is ButtonBase b && AutomationProperties.GetAutomationId(b) == name) return b;
            if (Find(c, name) is { } found) return found;
        }
        return null;
    }
}

/// <summary>Puts the icon, the panel and the window together</summary>
public sealed class Shell
{
    public readonly Model Model; public readonly Tray Tray; readonly string self;
    public Sheet? Window, Panel; public ContextMenu? Menu;
    DateTime panelClosed;

    public Shell(Model model, string self)
    {
        Model = model; this.self = self; UI.Dark = UI.AppsDark;
        Tray = new Tray(!model.Demo);
        Tray.Clicked += TogglePanel; Tray.MenuAsked += ShowMenu; Tray.ShowAsked += ShowWindow; Tray.QuitAsked += Quit;
        Tray.TenMinutes += model.TenMinutes; Tray.PowerChanged += model.PowerChanged; Tray.Ending += model.Ending;
        Tray.ThemeChanged += () => { UI.Dark = UI.AppsDark; Window?.Retheme(); Panel?.Retheme(); DrawIcon(); };
        model.IconChanged += DrawIcon; model.Tell = Tray.Tell; model.Watched = () => Window is { IsVisible: true } || Panel is { IsVisible: true };
        DrawIcon();
    }

    /// <summary>A blue dot on the alpaca while the PC or the screen is kept awake; the words beside the mouse say which</summary>
    void DrawIcon()
    {
        string label = T($"WinCrew, {Format.Size(Model.Free)} 남음", $"WinCrew, {Format.Size(Model.Free)} free");
        if (Model.LidOn) label += Model.Power.HasLid ? T(" · 덮개를 덮어도 켜짐", " · runs with the lid closed") : T(" · 잠들지 않음", " · does not sleep");
        if (Model.ScreenOn) label += T(" · 화면 켜 둠", " · screen stays on");
        Tray.Show(Model.Prefs.ShowIcon, Model.LidOn || Model.ScreenOn, label);
    }

    public void ShowWindow()
    {
        HidePanel();
        if (Window == null)
        {
            var scroll = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled, Focusable = false };
            var w = Window = new Sheet(() => Pages.Window(Model, scroll), Model) { Width = Model.Prefs.Width, Height = Model.Prefs.Height, MinWidth = 860, MinHeight = 560, WindowStartupLocation = WindowStartupLocation.CenterScreen, Icon = UI.Picture("app.ico") };
            w.Closed += (_, _) => { if (w.WindowState == WindowState.Normal) { Model.Prefs.Width = w.Width; Model.Prefs.Height = w.Height; Model.Save(); } Window = null; Rest(); };
            w.PreviewKeyDown += (_, e) => { if (e.Key == Key.F5) Model.Scan(); };
        }
        Native.Efficient(false);
        Window.Show();
        if (Window.WindowState == WindowState.Minimized) Window.WindowState = WindowState.Normal;
        Window.Activate(); Native.SetForegroundWindow(new WindowInteropHelper(Window).Handle);
        Model.Appeared();
    }

    /// <summary>Nobody is looking: give the memory back, and let Windows run WinCrew on its slow cores</summary>
    void Rest()
    {
        if (Window != null || Panel is { IsVisible: true }) return;
        Panel?.Close(); Panel = null; UI.Forget();
        var t = new DispatcherTimer { Interval = TimeSpan.FromSeconds(2) };
        t.Tick += (_, _) => { t.Stop(); if (Window == null && Panel == null) { Native.Efficient(true); Native.Trim(); } };
        t.Start();
    }

    // ------------------------------------------------------------ the panel

    public void TogglePanel()
    {
        // A click on the icon takes the focus from an open panel, which closes it; the same click must not open it again
        if (Panel is { IsVisible: true }) { HidePanel(); return; }
        if ((DateTime.UtcNow - panelClosed).TotalMilliseconds < 300) return;
        if (Panel == null)
        {
            // One for all drawings: a row that opens must not send the list back to its top
            var scroll = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Focusable = false };
            Panel = new Sheet(() => { scroll.Content = Pages.Popover(Model, ShowWindow); return scroll; }, Model)
            { WindowStyle = WindowStyle.None, ResizeMode = ResizeMode.NoResize, ShowInTaskbar = false, Topmost = true, SizeToContent = SizeToContent.WidthAndHeight, WindowStartupLocation = WindowStartupLocation.Manual, Left = -10000, Top = -10000, BorderBrush = UI.B("border"), BorderThickness = new Thickness(1) };
            Panel.Deactivated += (_, _) => HidePanel();
            Panel.SizeChanged += (_, _) => PlacePanel();
            Panel.PreviewKeyDown += (_, e) => { if (e.Key == Key.Escape && !Model.Confirming) HidePanel(); };
        }
        Native.Efficient(false);
        Panel.Show(); PlacePanel(); Panel.Activate(); Native.SetForegroundWindow(new WindowInteropHelper(Panel).Handle);
        Model.Appeared();
    }
    void HidePanel()
    {
        if (Panel is not { IsVisible: true } p) return;
        panelClosed = DateTime.UtcNow; Model.Confirming = false; p.Hide(); Rest();
    }

    /// <summary>Beside the icon, whole on the screen, whichever edge the taskbar is on. In pixels, because screens may differ in scale.</summary>
    void PlacePanel()
    {
        if (Panel == null) return;
        IntPtr h = new WindowInteropHelper(Panel).Handle; if (h == IntPtr.Zero) return;
        Native.Box at; if (Tray.Place is { } box) at = box; else { Native.GetCursorPos(out var p); at = new Native.Box { Left = p.X, Right = p.X, Top = p.Y, Bottom = p.Y }; }
        var info = new Native.MonitorInfo { Size = System.Runtime.InteropServices.Marshal.SizeOf<Native.MonitorInfo>() };
        Native.GetMonitorInfo(Native.MonitorFromPoint(new Native.Spot { X = (at.Left + at.Right) / 2, Y = (at.Top + at.Bottom) / 2 }, 2), ref info);
        double scale = VisualTreeHelper.GetDpi(Panel).DpiScaleX; int gap = (int)(12 * scale); var room = info.Work;
        Panel.MaxHeight = (room.Bottom - room.Top - 2 * gap) / scale;
        Native.GetWindowRect(h, out var me); int w = me.Right - me.Left, tall = me.Bottom - me.Top;
        int x = Math.Max(room.Left + gap, Math.Min((at.Left + at.Right) / 2 - w / 2, room.Right - w - gap)), y = at.Top < (room.Top + room.Bottom) / 2 ? Math.Max(room.Top + gap, at.Bottom + gap) : Math.Min(room.Bottom - tall - gap, at.Top - tall - gap);
        Native.SetWindowPos(h, IntPtr.Zero, x, Math.Max(room.Top + gap, y), 0, 0, 0x15);  // NOSIZE, NOZORDER, NOACTIVATE
    }

    public void ShowMenu()
    {
        MenuItem Item(string name, Action act) { var i = new MenuItem { Header = name }; i.Click += (_, _) => act(); return i; }
        Menu = new ContextMenu { FontFamily = UI.Font, Placement = PlacementMode.MousePoint, Items = { Item(T("WinCrew 열기", "Open WinCrew"), ShowWindow), new Separator(), Item(T("WinCrew 종료", "Quit WinCrew"), Quit) } };
        // Without this Windows leaves the menu open when a person clicks elsewhere
        Native.SetForegroundWindow(Tray.Handle);
        Menu.IsOpen = true;
    }

    public void Quit() { Model.Ending(); Tray.Dispose(); Application.Current.Shutdown(); }
}
