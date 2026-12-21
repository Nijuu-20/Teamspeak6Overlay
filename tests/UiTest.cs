using System;
using System.Collections.Generic;
using System.Text.Json;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Teamspeak6Overlay.Core;
using Forms = System.Windows.Forms;

namespace Teamspeak6Overlay.Tests;

internal static partial class Program
{
    private sealed class TestHost : ISettingsHost
    {
        public Options Prefs { get; private set; } = new();
        public Snapshot Data { get; private set; } = Demo.Create(DateTimeOffset.Now);
        public string StatusLabel => L.T("Ready");
        public string OutputStatus => L.T(Prefs.Output switch
        {
            OutputMode.Browser => "BrowserListening", OutputMode.Rtss => "RTSSStandby", _ => "DesktopReady"
        });
        public string? BrowserLink => "http://127.0.0.1/";
        public (int Width, int Height) BrowserSize => (420, 460);
        public void RenewLink() { }
        public LinkStatus Status => LinkStatus.Ready;
        public bool KeyProblem => false;
        public bool SaveFailed => false;
        public string Conflicts => "";
        public ulong? Pin => null;
        public event Action? Updated;
        public void Change(Options prefs)
        {
            if (prefs.Language != Prefs.Language)
            {
                L.Select(prefs.Language);
                Data = Demo.Create(DateTimeOffset.Now);
            }
            Prefs = prefs;
            Updated?.Invoke();
        }
        public void Preview() { }
        public void SelectServer(ulong? id) { }
        public void Reconnect() { }
        public void ExitApp() { }
    }

    private static void SaveImage(FrameworkElement view, string name, int scale = 1)
    {
        view.UpdateLayout();
        var bmp = new RenderTargetBitmap((int)Math.Ceiling(view.ActualWidth * scale), (int)Math.Ceiling(view.ActualHeight * scale),
            96 * scale, 96 * scale, PixelFormats.Pbgra32);
        bmp.Render(view);
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(bmp));
        Directory.CreateDirectory("artifacts");
        using var file = File.Create(Path.Combine("artifacts", name + ".png"));
        encoder.Save(file);
    }

    private static void PreviewModes()
    {
        var canvas = new Grid { Width = 1124, Height = 470, Background = new SolidColorBrush(Color.FromRgb(19,21,30)) };
        canvas.ColumnDefinitions.Add(new());
        canvas.ColumnDefinitions.Add(new());
        foreach (var mode in Enum.GetValues<VoiceMode>())
        {
            bool all = mode == VoiceMode.Everyone;
            var box = new StackPanel { Margin = all ? new(9,19,22,21) : new(22,19,9,21) };
            Grid.SetColumn(box, (int)mode);
            var title = new TextBlock
            {
                Text = all ? "模式 2    全频道" : "模式 1    仅说话者",
                FontWeight = FontWeights.SemiBold, FontSize = 19, Margin = new(2,0,0,14),
                FontFamily = new FontFamily("Microsoft YaHei UI"), Foreground = Brushes.White
            };
            box.Children.Add(title);
            box.Children.Add(new Scene { Height = 390, Preferences = new Options { Mode = mode } });
            canvas.Children.Add(box);
        }
        canvas.Measure(new(1124,470));
        canvas.Arrange(new Rect(0,0,1124,470));
        SaveImage(canvas, "modes", 2);
    }

    private static void BrowserDemo()
    {
        // No client connection or local settings. This is a separate, synthetic test feed.
        using var feed = new BrowserFeed(Convert.ToHexString(System.Security.Cryptography.RandomNumberGenerator.GetBytes(24)), 0);
        L.Select("zh-CN");
        var state = Demo.Create(Time);
        var prefs = new Options { Mode = VoiceMode.Everyone, FineTune = true, VoiceX = 26, ChatY = -8 };
        var display = Display.Select(state, prefs, Time, false);
        Console.WriteLine(feed.Link);
        var deadline = DateTime.UtcNow.AddMinutes(6);
        (int, int) previous = default;
        while (DateTime.UtcNow < deadline && !File.Exists("artifacts/stop-browser-demo"))
        {
            var next = feed.Size;
            if (previous != next)
            {
                var layout = HudPainter.Compose(display, prefs, state.Current!.Channel, false, new Size(next.Width, next.Height));
                feed.Publish(GameOutput.Encode(layout));
                previous = next;
            }
            System.Threading.Thread.Sleep(100);
        }
    }

    private static IEnumerable<FrameworkElement> Children(DependencyObject item)
    {
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(item); ++i)
        {
            var child = VisualTreeHelper.GetChild(item, i);
            if (child is FrameworkElement { Visibility: not Visibility.Visible }) continue;
            if (child is FrameworkElement e) yield return e;
            foreach (var desc in Children(child)) yield return desc;
        }
    }

    private static void Inspect(FrameworkElement root, string label)
    {
        foreach (var block in Children(root).OfType<TextBlock>())
        {
            if (block.ActualWidth < 1 || block.Text.Length == 0 || block.Name is "Folder" or "RoomName") continue;
            var copy = new TextBlock
            {
                Text = block.Text, FontSize = block.FontSize, FontFamily = block.FontFamily, FontWeight = block.FontWeight,
                FontStretch = block.FontStretch, TextWrapping = block.TextWrapping, LineHeight = block.LineHeight,
                FontStyle = block.FontStyle, Language = block.Language, UseLayoutRounding = block.UseLayoutRounding
            };
            TextOptions.SetTextFormattingMode(copy, TextOptions.GetTextFormattingMode(block));
            copy.Measure(new(block.TextWrapping == TextWrapping.NoWrap ? double.PositiveInfinity : block.ActualWidth + .5, double.PositiveInfinity));
            var text = copy.DesiredSize;
            if (text.Width > block.ActualWidth + 2 || text.Height > block.ActualHeight + 4)
                Console.WriteLine($"Layout review {label} {text.Width:0}×{text.Height:0}/{block.ActualWidth:0}×{block.ActualHeight:0} {block.Text}");
        }
    }

    private static void RunUi(bool windows)
    {
        var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        var host = new TestHost();
        host.Change(host.Prefs with { Language = "zh-CN" });
        var settings = new SettingsWindow(host);
        var content = (FrameworkElement)settings.Content;
        void LayoutUi()
        {
            content.Measure(new(928, 652));
            content.Arrange(new(new Point(), new Size(928, 652)));
            content.UpdateLayout();
            Dispatcher.CurrentDispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);
        }
        LayoutUi();
        Check(settings.HudPage.IsVisible || settings.HudPage.Visibility == Visibility.Visible, "default page");
        SaveImage(content, "speakers");
        settings.Everyone.IsChecked = true;
        LayoutUi();
        Check(host.Prefs.Mode == VoiceMode.Everyone && settings.IdleRow.IsEnabled, "mode selected from UI");
        SaveImage(content, "everyone");
        settings.IdleBar.Value = 50;
        settings.Chat3.IsChecked = true;
        settings.Voice1.IsChecked = true;
        Check(host.Prefs is { IdlePercent: 50, TextCorner: Corner.BottomRight, VoiceCorner: Corner.TopRight }, "slider and corners");
        settings.ChatNav.IsChecked = true;
        LayoutUi();
        Check(settings.ChatPage.Visibility == Visibility.Visible && settings.MessageItems.Children.Count == 2, "text and timestamp");
        SaveImage(content, "chat");
        settings.ConnectNav.IsChecked = true;
        LayoutUi();
        SaveImage(content, "connection");
        Check(settings.ServerList.Items.Count == 2, "auto/pin choices");
        settings.AdvancedNav.IsChecked = true;
        LayoutUi();
        Check(!settings.Offsets.IsEnabled && host.Prefs.Output == OutputMode.Desktop, "opt-in output and offsets");
        settings.TuneBox.IsChecked = true;
        settings.TuneBox.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
        settings.VoiceXBox.Field.Text = "-92";
        settings.VoiceXBox.Field.RaiseEvent(new System.Windows.Input.KeyboardFocusChangedEventArgs(
            System.Windows.Input.Keyboard.PrimaryDevice, 0, settings.VoiceXBox.Field, settings.ChatXBox.Field)
            { RoutedEvent = System.Windows.Input.Keyboard.LostKeyboardFocusEvent });
        Check(host.Prefs.VoiceX == -92 && host.Prefs.FineTune && settings.Offsets.IsEnabled, "edit signed offset");
        host.Change(host.Prefs with { VoiceCorner = Corner.TopLeft, TextCorner = Corner.BottomLeft,
            VoiceX = 84, VoiceY = 48, ChatX = 18, ChatY = -32 });
        settings.RtssMode.IsChecked = true;
        LayoutUi();
        Check(host.Prefs.Output == OutputMode.Rtss && settings.BrowserActions.Visibility == Visibility.Collapsed, "RTSS selector");
        Check(settings.LaunchRtssBox.Visibility == Visibility.Visible && !RtssLauncher.Enabled(host.Prefs),
            "RTSS launch is opt-in");
        SaveImage(content, "advanced");
        settings.LaunchRtssBox.IsChecked = true;
        settings.LaunchRtssBox.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
        Check(RtssLauncher.Enabled(host.Prefs), "RTSS launch selection");
        settings.BrowserMode.IsChecked = true;
        LayoutUi();
        Check(host.Prefs.Output == OutputMode.Browser && settings.BrowserActions.Visibility == Visibility.Visible, "browser selector");
        Check(!RtssLauncher.Enabled(host.Prefs) && settings.LaunchRtssBox.Visibility == Visibility.Collapsed, "no RTSS startup in Steam");
        SaveImage(content, "steam");
        host.Change(host.Prefs with { FineTune = false });
        settings.Draft.Text = "keep my draft";
        foreach (var (code, _) in L.Languages)
        {
            int index = 1 + Array.FindIndex(L.Languages, lang => lang.Code == code);
            settings.LanguageList.SelectedIndex = index;
            LayoutUi();
            Check(L.Current == code && host.Prefs.Language == code && settings.LanguageList.SelectedIndex == index &&
                settings.Draft.Text == "keep my draft" && host.Prefs.VoiceX == 84, "live language change preserves data " + code);
            foreach (var nav in new[] { settings.HudNav, settings.ChatNav, settings.ConnectNav, settings.AdvancedNav })
            {
                nav.IsChecked = true;
                LayoutUi();
                Check(settings.ChatNav.Content?.ToString() == L.T("ChatNav") &&
                    settings.PreviewLabel.Text == L.T("PreviewBtn") && settings.ServerList.Items[0]?.ToString() == L.T("AutoServer"),
                    "localization on " + code + " " + nav.Name);
                Inspect(content, code + " " + nav.Name);
                SaveImage(content, code + "-" + nav.Name);
                if (nav == settings.AdvancedNav)
                {
                    settings.RtssMode.IsChecked = true;
                    LayoutUi();
                    Inspect(content, code + " RTSS");
                    Check(settings.LaunchRtssBox.Content.ToString() == L.T("LaunchRtss") &&
                        settings.OutputHelp.Text == L.T("RTSSHint"), "RTSS language " + code);
                    SaveImage(content, code + "-Rtss");
                    settings.BrowserMode.IsChecked = true;
                    LayoutUi();
                }
            }
        }
        settings.LanguageList.SelectedIndex = 0;
        Check(host.Prefs.Language == "", "system language restored");
        L.Select("zh-CN");
        settings.Close();
        PreviewModes();

        var sample = Demo.Create(Time);
        var display = Display.Select(sample, new Options { Mode = VoiceMode.Everyone }, Time, false);
        TestRtssFrames(display);
        var render = HudPainter.Compose(display, new(), sample.Current!.Channel, false, new(460, 390));
        using (var frame = JsonDocument.Parse(GameOutput.Encode(render)))
        {
            foreach (var layer in new[] { "voice", "chat" })
            {
                var png = frame.RootElement.GetProperty(layer).GetProperty("png").GetBytesFromBase64();
                Check(png.Length > 128 && png[0] == 0x89 && png[1] == 'P', "browser renders actual " + layer + " PNG");
            }
        }
        var baseline = HudPainter.Compose(display, new(), "", false, new(1600, 900));
        var fine = new Options { VoiceX = 127, VoiceY = -6, ChatX = 39, ChatY = -74 };
        var disabled = HudPainter.Compose(display, fine, "", false, new(1600, 900));
        Check(disabled.Voice!.Bounds == baseline.Voice!.Bounds && disabled.Chat!.Bounds == baseline.Chat!.Bounds, "disabled offsets have no effect");
        var adjusted = HudPainter.Compose(display, fine with { FineTune = true }, "", false, new(1600, 900));
        Check(adjusted.Voice!.Bounds.X == baseline.Voice.Bounds.X + fine.VoiceX &&
            adjusted.Voice.Bounds.Y == baseline.Voice.Bounds.Y + fine.VoiceY &&
            adjusted.Chat!.Bounds.X == baseline.Chat!.Bounds.X + fine.ChatX &&
            adjusted.Chat.Bounds.Y == baseline.Chat.Bounds.Y + fine.ChatY, "precise independent positions");
        foreach (var size in new[] { new Size(1920, 1080), new(810, 1440), new(1366, 768), new(1024, 768) })
        foreach (var a in Enum.GetValues<Corner>())
        foreach (var b in Enum.GetValues<Corner>())
        {
            var options = new Options { Mode = VoiceMode.Everyone, VoiceCorner = a, TextCorner = b };
            var layout = HudPainter.Compose(display, options, sample.Current!.Channel, false, size);
            var rect = new Rect(size);
            Check(rect.Contains(layout.Voice!.Bounds) && rect.Contains(layout.Chat!.Bounds) &&
                  !layout.Voice.Bounds.IntersectsWith(layout.Chat.Bounds), "safe layout " + size + a + b);
        }
        var many = Enumerable.Range(0, 40).Select(i => new Member((ulong)i, i + " · 漫长长长长长长长长长长名字", i is 1 or 39)).ToArray();
        var crowded = HudPainter.Compose(new(many, [], []), new(), "", false, new(1920, 1080));
        Check(crowded.Voice?.Bounds.Width > 300 && crowded.Voice.Bounds.Height < 1080, "large roster wraps to columns");
        var longText = new string('中', 250) + "🔊";
        var extreme = new Display(many,
            [new("甲", true, Time), new("𫠜", false, Time), new("🇨🇳", true, Time)],
            Enumerable.Range(1, 8).Select(n => new ChatLine("NOVA", longText, Time)).ToArray());
        foreach (var size in new[] { new Size(1366,768), new(800,600), new(810,1440), new(1920,1080), new(420,319) })
        foreach (var a in Enum.GetValues<Corner>())
        foreach (var b in Enum.GetValues<Corner>())
        {
            var options = new Options { Mode = VoiceMode.Everyone, VoiceCorner = a, TextCorner = b, Scale = 165, Margin = 160 };
            var layout = HudPainter.Compose(extreme, options, "赛车小组", true, size);
            var aBox = layout.Voice!.Bounds;
            var bBox = layout.Chat!.Bounds;
            var rect = new Rect(size);
            Check(rect.Contains(aBox) && rect.Contains(bBox) && !aBox.IntersectsWith(bBox),
                $"stress {size} {a} {b} | {aBox} {bBox}");
            foreach (var delta in new[] { -10000, -113, 38, 400, 10000 })
            {
                layout = HudPainter.Compose(extreme, options with
                {
                    FineTune = true, VoiceX = delta, VoiceY = -delta, ChatX = delta, ChatY = -delta
                }, "Demo", true, size);
                aBox = layout.Voice!.Bounds;
                bBox = layout.Chat!.Bounds;
                Check(rect.Contains(aBox) && rect.Contains(bBox) && !aBox.IntersectsWith(bBox),
                    $"offset stress {size} {a} {b} {delta} | {aBox} {bBox}");
            }
        }
        if (windows) RunWindows(display);
        app.Shutdown();
    }

    private static void SetupUi(string assemblyPath)
    {
        var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        var assembly = Assembly.LoadFrom(assemblyPath);
        var window = (Window)Activator.CreateInstance(assembly.GetType("Teamspeak6Overlay.Setup.SetupWindow", true)!)!;
        var content = (FrameworkElement)window.Content;
        content.Measure(new(534, 353));
        content.Arrange(new Rect(0, 0, 534, 353));
        Check(window.FindName("InstallButton") is Button { IsEnabled: true }, "installer UI");
        var list = (ComboBox)window.FindName("LanguageList");
        Check(list.SelectedIndex >= 0, "installer always selects a language");
        SaveImage(content, "setup");
        for (int i = 1; i < list.Items.Count; ++i)
        {
            list.SelectedIndex = i;
            content.UpdateLayout();
            Check(list.SelectedIndex == i, "installer language selection");
            Inspect(content, "Setup " + i);
            SaveImage(content, "setup-" + L.Languages[i - 1].Code);
        }
        window.Close();
        app.Shutdown();
    }

    [DllImport("user32.dll")]
    private static extern bool GetWindowRect(nint hwnd, out Bounds rect);

    [DllImport("user32.dll")]
    private static extern nint WindowFromPoint(System.Drawing.Point point);

    [StructLayout(LayoutKind.Sequential)]
    private struct Bounds { public int Left, Top, Right, Bottom; }

    private static void RunWindows(Display display)
    {
        var initial = Desktop.GetForegroundWindow();
        var win = new FloatingWindow("test");
        foreach (var device in Forms.Screen.AllScreens)
        {
            var screen = Desktop.Target(device.DeviceName);
            var frame = HudPainter.Compose(display, new(), "测试", false, screen.Available);
            win.Place(frame.Voice, screen);
            Dispatcher.CurrentDispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);
            nint handle = new WindowInteropHelper(win).Handle;
            var style = Desktop.Style(handle, Desktop.ExStyle);
            const int mask = Desktop.Through | Desktop.NoActivate | Desktop.Tool | Desktop.Layered | 8;
            Check((style & mask) == mask, "topmost, no activate, click-through");
            Check(Desktop.GetForegroundWindow() != handle, "no keyboard focus");
            var expected = screen.Pixels(frame.Voice!.Bounds);
            Check(GetWindowRect(handle, out var rect), "read native bounds");
            Check(WindowFromPoint(new(rect.Left + 42, rect.Top + 17)) != handle, "actual mouse hit test passes through");
            Console.WriteLine($"Monitor {device.DeviceName} DPI {screen.Dpi:P0}, expected {expected}, actual {rect.Left},{rect.Top} {rect.Right-rect.Left}x{rect.Bottom-rect.Top}");
            Check(Math.Abs(rect.Left - expected.Left) <= 1 && Math.Abs(rect.Top - expected.Top) <= 1 &&
                  Math.Abs(rect.Right - expected.Right) <= 1 && Math.Abs(rect.Bottom - expected.Bottom) <= 1,
                  "native size and placement");
        }
        win.Place(null, default);
        Check(!win.IsVisible, "empty surface hidden");
        win.Close();
        Console.WriteLine("Foreground unchanged: " + (initial == Desktop.GetForegroundWindow()));
    }
}
