using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using Microsoft.Win32;

namespace Crew;

/// <summary>The look of both apps: colours from shared/theme.json, sizes and pieces the same as Theme.swift. Nothing moves or casts a shadow,
/// so a PC without a proper graphics chip draws it as easily.</summary>
public static class UI
{
    public const double Caption = 12, Body = 13.5, Lede = 14.5, Title = 17, Display = 24;
    public static bool Dark;

    static readonly Dictionary<string, SolidColorBrush> light = Brushes(false), dark = Brushes(true);
    static Dictionary<string, SolidColorBrush> Brushes(bool dark) => Shared.Colours.ToDictionary(c => c.Name, c => { uint v = dark ? c.Dark : c.Light; var b = new SolidColorBrush(Color.FromRgb((byte)(v >> 16), (byte)(v >> 8), (byte)v)); b.Freeze(); return b; });
    public static SolidColorBrush B(string name) => (Dark ? dark : light)[name];
    public static SolidColorBrush Pale(string name, double opacity) { var b = new SolidColorBrush(B(name).Color) { Opacity = opacity }; b.Freeze(); return b; }

    static int Personal(string name) { using var k = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize"); return k?.GetValue(name) is int v ? v : 1; }
    public static bool AppsDark => Personal("AppsUseLightTheme") == 0;
    public static bool TaskbarDark => Personal("SystemUsesLightTheme") == 0;

    public static readonly FontFamily Font = new("Segoe UI Variable Text, Segoe UI, Malgun Gothic");
    static readonly FontFamily symbols = new("Segoe Fluent Icons, Segoe MDL2 Assets");

    static readonly Dictionary<string, BitmapSource> pictures = new();
    public static Stream Resource(string file) => typeof(UI).Assembly.GetManifestResourceStream(file)!;
    public static BitmapSource Picture(string file)
    {
        if (pictures.TryGetValue(file, out var p)) return p;
        using var s = Resource(file);
        p = BitmapFrame.Create(s, BitmapCreateOptions.None, BitmapCacheOption.OnLoad); p.Freeze();
        return pictures[file] = p;
    }
    public static void Forget() { pictures.Clear(); if (icons.Count > 200) icons.Clear(); }

    // ------------------------------------------------------------ pieces

    public static TextBlock Text(string text, double size = Body, bool bold = false, string color = "text", bool wrap = true)
        => new() { Text = wrap ? Whole(text) : text, FontSize = size, FontWeight = bold ? FontWeights.SemiBold : FontWeights.Normal, Foreground = B(color), TextWrapping = wrap ? TextWrapping.Wrap : TextWrapping.NoWrap, TextTrimming = wrap ? TextTrimming.None : TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center, LineHeight = Math.Round(size * 1.42), LineStackingStrategy = LineStackingStrategy.BlockLineHeight };

    /// <summary>Windows would end a line in the middle of a Korean word. A mark without width between its letters keeps the word in one piece.</summary>
    public static string Whole(string text) => between.Replace(text, "\u2060");
    static readonly System.Text.RegularExpressions.Regex between = new("(?<=[가-힣])(?=[가-힣])");

    public static TextBlock Icon(string glyph, double size = 15, string color = "muted") => new() { Text = glyph, FontFamily = symbols, FontSize = size, Foreground = B(color), VerticalAlignment = VerticalAlignment.Center, TextAlignment = TextAlignment.Center };

    public static StackPanel Column(double gap, params UIElement?[] children) => Stack(Orientation.Vertical, gap, children);
    public static StackPanel Line(double gap, params UIElement?[] children) => Stack(Orientation.Horizontal, gap, children);
    static StackPanel Stack(Orientation way, double gap, UIElement?[] children)
    {
        var p = new StackPanel { Orientation = way };
        foreach (var c in children.Where(c => c != null))
        {
            if (p.Children.Count > 0 && c is FrameworkElement f) f.Margin = way == Orientation.Vertical ? new Thickness(f.Margin.Left, f.Margin.Top + gap, f.Margin.Right, f.Margin.Bottom) : new Thickness(f.Margin.Left + gap, f.Margin.Top, f.Margin.Right, f.Margin.Bottom);
            p.Children.Add(c!);
        }
        return p;
    }
    /// <summary>The first child takes the room that is left, the others stand at the end</summary>
    public static Grid Sides(double gap, UIElement main, params UIElement?[] ends)
    {
        var g = new Grid(); g.ColumnDefinitions.Add(new ColumnDefinition()); g.Children.Add(main);
        foreach (var e in ends.Where(e => e != null))
        {
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            Grid.SetColumn(e!, g.ColumnDefinitions.Count - 1); g.Children.Add(e!);
            if (e is FrameworkElement f) { f.Margin = new Thickness(gap, f.Margin.Top, f.Margin.Right, f.Margin.Bottom); if (f.VerticalAlignment == VerticalAlignment.Stretch) f.VerticalAlignment = VerticalAlignment.Center; }
        }
        return g;
    }
    public static T Pad<T>(this T e, double left, double top = 0, double right = 0, double bottom = 0) where T : FrameworkElement { e.Margin = new Thickness(left, top, right, bottom); return e; }

    public static Border Box(UIElement content, string ground, double radius, double padding, string? edge = null) => new() { Child = content, Background = B(ground), CornerRadius = new CornerRadius(radius), Padding = new Thickness(padding), BorderBrush = edge == null ? null : B(edge), BorderThickness = new Thickness(edge == null ? 0 : 1), SnapsToDevicePixels = true };
    /// <summary>A white sheet on the pale ground</summary>
    public static Border Card(UIElement content, double padding = 18) => Box(content, "surface", 14, padding, "border");
    public static Border Chip(string text, string color = "muted", string ground = "soft") { var b = Box(Text(text, Caption, true, color, false), ground, 11, 0); b.Padding = new Thickness(9, 2, 9, 3); b.HorizontalAlignment = HorizontalAlignment.Left; b.VerticalAlignment = VerticalAlignment.Center; return b; }
    public static Border Rule() => new() { Height = 1, Background = B("border"), SnapsToDevicePixels = true };
    public static Image Alpaca(string name, double width) { var i = new Image { Source = Picture(name + ".png"), Width = width, Stretch = Stretch.Uniform, VerticalAlignment = VerticalAlignment.Center }; RenderOptions.SetBitmapScalingMode(i, BitmapScalingMode.HighQuality); return i; }

    /// <summary>A bar that is filled to a part of its width</summary>
    public static FrameworkElement Bar(double share, double height, string color = "accent")
    {
        var g = new Grid { Height = height };
        share = Math.Min(1, Math.Max(0, share));
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(share, GridUnitType.Star), MinWidth = height }); g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1 - share, GridUnitType.Star) });
        var under = new Border { Background = B("soft"), CornerRadius = new CornerRadius(height / 2) }; Grid.SetColumnSpan(under, 2);
        g.Children.Add(under); g.Children.Add(new Border { Background = B(color), CornerRadius = new CornerRadius(height / 2) });
        return g;
    }

    // ------------------------------------------------------------ things to press

    static readonly ControlTemplate bare = (ControlTemplate)XamlReader.Parse("<ControlTemplate xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' TargetType='ButtonBase'><Border Background='Transparent'><ContentPresenter/></Border></ControlTemplate>");
    static readonly Style focus = (Style)XamlReader.Parse("<Style xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation'><Setter Property='Control.Template'><Setter.Value><ControlTemplate><Rectangle Margin='-3' RadiusX='9' RadiusY='9' StrokeThickness='2' Stroke='#3182f6'/></ControlTemplate></Setter.Value></Setter></Style>");

    static T Dress<T>(T b, string name, UIElement content, Action act) where T : ButtonBase
    {
        b.Template = bare; b.Content = content; b.FocusVisualStyle = focus; b.Cursor = Cursors.Hand; b.HorizontalContentAlignment = HorizontalAlignment.Stretch; b.VerticalAlignment = VerticalAlignment.Center;
        AutomationProperties.SetName(b, name); AutomationProperties.SetAutomationId(b, name);
        b.Click += (_, _) => act();
        return b;
    }
    /// <summary>Anything that can be pressed, without a look of its own</summary>
    public static Button Press(string name, UIElement content, Action act) => Dress(new Button(), name, content, act);

    public static Button Primary(string text, Action act, bool enabled = true)
    {
        var box = Box(Text(text, Body, true, enabled ? "onAccent" : "muted", false), enabled ? "accent" : "soft", 10, 0); box.MinHeight = 36; box.Padding = new Thickness(16, 0, 16, 0);
        ((TextBlock)box.Child).HorizontalAlignment = HorizontalAlignment.Center;
        var b = Press(text, box, act); b.IsEnabled = enabled;
        if (!enabled) b.Cursor = Cursors.Arrow;
        b.MouseEnter += (_, _) => box.Opacity = 0.88; b.MouseLeave += (_, _) => box.Opacity = 1;
        return b;
    }
    /// <param name="tall">As high as the blue one it stands beside</param>
    public static Button Quiet(string text, Action act, string tone = "text", string? icon = null, bool enabled = true, bool tall = false)
    {
        FrameworkElement label = Text(text, tall ? Body : Caption, true, enabled ? tone : "borderStrong", false);
        if (icon != null) label = Line(6, Icon(icon, 11, enabled ? tone : "borderStrong"), label);
        label.HorizontalAlignment = HorizontalAlignment.Center;
        var box = Box(label, "surface", tall ? 10 : 8, 0, "border"); box.MinHeight = tall ? 36 : 28; box.Padding = new Thickness(tall ? 16 : 11, 0, tall ? 16 : 11, 1);
        var b = Press(text, box, act); b.IsEnabled = enabled;
        if (!enabled) b.Cursor = Cursors.Arrow;
        b.MouseEnter += (_, _) => box.Background = B("soft"); b.MouseLeave += (_, _) => box.Background = B("surface");
        return b;
    }
    public static Button IconButton(string glyph, string help, Action act, double size = 13)
    {
        var box = new Border { Width = 27, Height = 24, CornerRadius = new CornerRadius(6), Background = System.Windows.Media.Brushes.Transparent, Child = Icon(glyph, size) };
        var b = Press(help, box, act); b.ToolTip = help;
        b.MouseEnter += (_, _) => box.Background = B("soft"); b.MouseLeave += (_, _) => box.Background = System.Windows.Media.Brushes.Transparent;
        return b;
    }

    /// <summary>A switch in the site's blue, whatever accent the PC has</summary>
    public static ToggleButton Switch(bool on, string name, Action<bool> change, bool busy = false)
    {
        var knob = new Ellipse { Width = 19, Height = 19, Fill = B("thumb"), Margin = new Thickness(3, 0, 3, 0), HorizontalAlignment = on ? HorizontalAlignment.Right : HorizontalAlignment.Left };
        var box = new Border { Width = 42, Height = 25, CornerRadius = new CornerRadius(12.5), Background = B(on ? "accent" : "borderStrong"), Child = knob, Opacity = busy ? 0.5 : 1 };
        var b = Dress(new ToggleButton(), name, box, () => change(!on)); b.IsChecked = on; b.IsEnabled = !busy;
        return b;
    }
    public static ToggleButton Tick(bool on, string name, Action change, bool enabled = true, bool some = false)
    {
        var box = new Border { Width = 19, Height = 19, CornerRadius = new CornerRadius(6), Background = B(on ? "accent" : "surface"), BorderBrush = B("borderStrong"), BorderThickness = new Thickness(on ? 0 : 1.5), Child = on ? Icon(some ? "\uE738" : "\uE73E", 11, "onAccent") : null, Opacity = enabled ? 1 : 0.35, Margin = new Thickness(0, 1, 0, 0) };
        var b = Dress(new ToggleButton { IsThreeState = some }, name, box, change); b.IsChecked = some ? null : on; b.IsEnabled = enabled; b.VerticalAlignment = VerticalAlignment.Top;
        return b;
    }

    /// <summary>One row of settings: a name, a line under it, and something at the end</summary>
    public static FrameworkElement Row(string title, string? note, string? icon, params UIElement?[] end)
    {
        var words = Column(1, Text(title, Body, true), string.IsNullOrEmpty(note) ? null : Text(note!, Caption, false, "muted")); words.VerticalAlignment = VerticalAlignment.Center;
        UIElement main = words;
        if (icon != null) { var i = Icon(icon, 16); i.Width = 22; main = new DockPanel { Children = { i, words.Pad(12) } }; }
        return Sides(8, main, end).Pad(0, 9, 0, 9);
    }

    /// <summary>Choices side by side; the chosen one is a raised white piece, as on the blog</summary>
    public static FrameworkElement Segments<V>(IEnumerable<(V Value, string Name)> options, V value, Action<V> choose)
    {
        var row = Line(2);
        foreach (var (v, name) in options)
        {
            bool here = Equals(v, value);
            var box = Box(Text(name, Caption, true, here ? "text" : "muted", false), here ? "surface" : "soft", 8, 0, here ? "border" : null); box.MinHeight = 28; box.Padding = new Thickness(12, 0, 12, 1);
            var b = Dress(new RadioButton(), name, box, () => choose(v)); b.IsChecked = here; b.GroupName = Guid.NewGuid().ToString();
            if (row.Children.Count > 0) b.Margin = new Thickness(2, 0, 0, 0);
            row.Children.Add(b);
        }
        var all = Box(row, "soft", 11, 3, "border"); all.HorizontalAlignment = HorizontalAlignment.Left; all.VerticalAlignment = VerticalAlignment.Center;
        return all;
    }

    /// <summary>A coloured note with an icon</summary>
    public static Border Note(string ground, UIElement content) { var b = Box(content, ground, 12, 12); return b; }

    /// <summary>A slim bar in the colours of the page instead of the grey one of Windows</summary>
    public static Style Slim() => (Style)XamlReader.Parse(@"<Style xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml' TargetType='ScrollBar'><Setter Property='Width' Value='12'/><Setter Property='MinWidth' Value='12'/><Setter Property='Template'><Setter.Value>
        <ControlTemplate TargetType='ScrollBar'><Grid Background='Transparent'><Track x:Name='PART_Track' IsDirectionReversed='True'><Track.Thumb><Thumb><Thumb.Template><ControlTemplate TargetType='Thumb'><Border Margin='3,2' CornerRadius='3' Background='COLOUR'/></ControlTemplate></Thumb.Template></Thumb></Track.Thumb></Track></Grid></ControlTemplate></Setter.Value></Setter></Style>".Replace("COLOUR", B("borderStrong").Color.ToString()));

    static readonly Dictionary<string, ImageSource?> icons = new(StringComparer.OrdinalIgnoreCase);
    /// <summary>The icon of a program file. Each is fetched once.</summary>
    public static ImageSource? IconOf(string path)
    {
        if (icons.TryGetValue(path, out var i)) return i;
        try
        {
            ushort n = 0; IntPtr h = Native.ExtractAssociatedIcon(IntPtr.Zero, new System.Text.StringBuilder(path, 300), ref n);
            if (h != IntPtr.Zero) { i = System.Windows.Interop.Imaging.CreateBitmapSourceFromHIcon(h, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions()); i.Freeze(); Native.DestroyIcon(h); }
        }
        catch (Exception) { }
        return icons[path] = i;
    }
}
