using System;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Windows.Media.Imaging;
using Teamspeak6Overlay.Core;

namespace Teamspeak6Overlay.Tests;

internal static partial class Program
{
    private static void TestRtssFrames(Display display)
    {
        var prefs = new Options
        {
            Output = OutputMode.Rtss, Mode = VoiceMode.Everyone, FineTune = true,
            VoiceX = 33, VoiceY = 11, ChatX = 29, ChatY = -11
        };
        const string label = "语音 <LI=bad> %TIME%";
        var target = new RtssTarget(2560, 1440, 2, 1, 1, true);
        var scene = new RtssScene(prefs, label, false, target, L.Current);
        Check(!RtssFrame.ValidPath(@"\\remote\abc\app.png") && !RtssFrame.ValidPath("test.png")
            && !RtssFrame.ValidPath(@"C:\tmp\%TIME%\app.png") && !RtssFrame.ValidPath(@"C:\t\bad<q>.png")
            && RtssFrame.ValidPath(@"C:\Temp space\frame.png"), "host tag path validation");

        foreach (int zoom in new[] { 1, 2, 3, 4, 8 })
        {
            var next = scene with { Target = target with { Zoom = zoom } };
            string? path;
            using (var frame = new RtssFrame(display, next))
            {
                path = frame.ImagePath;
                Check(frame.IsImage && path != null && File.Exists(path) && frame.Tags.StartsWith("<LI=\"") &&
                    !frame.Tags.Contains(label) && !frame.Tags.Contains("bad>") && !frame.Tags.Contains("NOVA") &&
                    Regex.Count(frame.Tags, "<I=") == 2, "two sprites, no user markup " + zoom);
                Check(frame.Tags.Contains($"<P={61 / zoom - 1},{39 / zoom - 1}>"), "position on zoom grid " + zoom);
                Check(frame.Matches(display with { Members = display.Members.ToArray() }, next) &&
                    !frame.Matches(display with { Messages = [] }, next) && !frame.Matches(display, next with { History = true }),
                    "reuse identical frames only " + zoom);
                using var file = File.OpenRead(path!);
                var bmp = BitmapFrame.Create(file, BitmapCreateOptions.None, BitmapCacheOption.OnLoad);
                Check(bmp.PixelWidth >= 324 && bmp.PixelWidth % zoom == 0 && bmp.PixelHeight >= 270,
                    "PNG decoded " + zoom);
                Check((File.GetAttributes(path!) & FileAttributes.NotContentIndexed) != 0, "no indexing");
            }
            Check(!File.Exists(path), "remove temporary image " + zoom);
        }

        using var text = new RtssFrame(display, scene with { Target = target with { Images = false } });
        Check(!text.IsImage && text.Tags.Contains("<P=29,18>") && !text.Tags.Contains("<LI=")
            && !text.Tags.Contains("%TIME%"), "zoom-corrected legacy fallback");
        using var empty = new RtssFrame(new([], [], []), scene);
        Check(empty.Tags.Length == 0 && empty.ImagePath == null, "quiet mode makes no texture");

        string root = Path.Combine(Path.GetTempPath(), "Teamspeak6Overlay.Tests." + Guid.NewGuid().ToString("N"));
        string dir = Directory.CreateDirectory(Path.Combine(root, "rtss")).FullName;
        string keep = Path.Combine(dir, "frame-another-app.png");
        string stale = Path.Combine(dir, $"frame-{Guid.NewGuid():N}.png");
        try
        {
            File.WriteAllText(keep, "keep");
            using (File.Create(stale))
            {
                RtssFiles.CleanUp(root);
                Check(File.Exists(stale), "busy file deferred");
            }
            RtssFiles.Retry();
            Check(!File.Exists(stale) && File.Exists(keep), "retry and preserve unrelated files");
        }
        finally
        {
            File.Delete(keep);
            File.Delete(stale);
            Directory.Delete(dir);
            Directory.Delete(root);
        }
    }
}
