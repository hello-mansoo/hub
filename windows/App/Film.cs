using System;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Crew;

/// <summary>Takes the pictures of the README from the real pages with the made-up PC: WinCrew --film folder [--dark] [--korean].
/// It draws into memory, so nothing of this PC can get into a picture.</summary>
public static class Film
{
    public static void Run(string folder, bool dark, bool english)
    {
        Directory.CreateDirectory(folder);
        UI.Dark = dark; Words.English = english;
        var m = new Model("", demo: true); int n = 0;

        void Shoot(string name, FrameworkElement page, Size? size)
        {
            var host = new Border { Child = page, Background = UI.B("bg"), UseLayoutRounding = true }; host.Resources[typeof(ScrollBar)] = UI.Slim();
            TextElement.SetFontFamily(host, UI.Font); TextElement.SetFontSize(host, UI.Body);
            host.Measure(size ?? new Size(double.PositiveInfinity, double.PositiveInfinity)); var s = size ?? host.DesiredSize;
            host.Arrange(new Rect(s)); host.UpdateLayout();
            const double scale = 2; var b = new RenderTargetBitmap((int)(s.Width * scale), (int)(s.Height * scale), 96 * scale, 96 * scale, PixelFormats.Pbgra32); b.Render(host);
            var png = new PngBitmapEncoder(); png.Frames.Add(BitmapFrame.Create(b)); using var f = File.Create($@"{folder}\{name}.png"); png.Save(f);
        }
        void Window(string name) => Shoot(name, Pages.Window(m, new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Hidden }), new Size(1040, 740));
        void Step(string name) => Window($"{++n:00}-{name}");

        Shoot("setup", Pages.Setup(null, false, null, true, _ => { }, () => { }, () => { }, () => { }), null);
        Shoot("popover", Pages.Popover(m, () => { }), null);
        m.Page = Page.Home; Step("home");
        m.Prefs.Newest = "9.0.0"; Window("update"); Shoot("update-popover", Pages.Popover(m, () => { }), null); m.Page = Page.Settings; Window("update-settings"); m.Prefs.Newest = null;
        m.Wrong = new Model.Trouble { Topic = new Words("새 버전", "New versions"), Text = Updates.Unreadable.Text }; m.Page = Page.Home; Window("trouble"); Shoot("trouble-popover", Pages.Popover(m, () => { }), null); m.SendReport(); Window("reported"); m.Reported = Model.Told.None; m.Wrong = null;
        void Panel(string name) => Shoot(name, Pages.Popover(m, () => { }), null);
        m.Page = Page.Home; m.Unfolded.Add("idle-modules"); Window("home-open"); Panel("popover-open"); m.Unfolded.Clear(); m.Unfolded.Add("rest"); Panel("popover-rest"); m.Unfolded.Clear();
        m.Confirming = true; Window("home-confirm"); Panel("popover-confirm"); m.Confirming = false;
        m.Page = Page.Disk; Step("disk");
        var projects = m.Items(Tier.Safe).First(i => i.Id == "idle-modules"); m.Unfolded.Add(projects.Id); m.Toggle(projects.Pieces[2], projects); Window("projects");
        m.Unfolded.Clear(); m.Toggle(projects);
        m.Confirming = true; Step("confirm");
        var chosen = m.Chosen; m.Confirming = false; m.Cleaning = chosen[2].Title; m.CleanStep = 3; m.CleanTotal = chosen.Count; Step("cleaning"); Panel("popover-cleaning");
        Demo.Finish(m, chosen); Step("cleaned"); Panel("popover-cleaned");
        m.ShowParts = true; Window("parts"); m.ShowParts = false; m.Tier = Tier.Review; Window("large"); m.Tier = Tier.Safe;
        m.Outcome = null; m.Page = Page.Battery; Step("battery");
        var hungry = m.Uses[0]; m.Question = (T($"{hungry.Name}을(를) 끌까요?", $"Turn {hungry.Name} off?"), T("지금 닫고, 다음부터 저절로 켜지지 않게 합니다. 지우는 것은 아니어서 아래에서 언제든 다시 켤 수 있습니다.", "It closes now and no longer starts by itself. Nothing is deleted: turn it on again below whenever you need it."), T("끄기", "Turn off"), () => { }); Step("battery-ask"); m.Question = null;
        m.Turn(hungry, false); Step("battery-off");
        m.Page = Page.Awake; Step("awake-off");
        m.SetHours(3); m.SetLid(true); Step("awake-on");
        m.Page = Page.Programs; Step("programs");
        m.Page = Page.Settings; Step("settings");
        m.Power.HasLid = m.Power.HasBattery = false; m.Power.Percent = null; m.LidOn = false; m.Page = Page.Awake; Window("awake-desktop");
    }
}
