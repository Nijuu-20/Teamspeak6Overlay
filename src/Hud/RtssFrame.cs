using System.Globalization;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Media.Imaging;

namespace Teamspeak6Overlay;

internal sealed record RtssScene(Options Preferences, string Channel, bool History, RtssTarget Target, string Language);

// Native RTSS fonts are code-page dependent and may have no CJK glyphs. Share
// one transparent atlas for both layers. Only locally generated tags go into
// the slot. The visible text is drawn by exactly the same WPF code as Desktop.
internal sealed class RtssFrame : IDisposable
{
    private static readonly string DirectoryName = Path.Combine(Files.Home, "rtss");
    private readonly Display display;
    private readonly RtssScene scene;
    private string? file;
    public string Tags { get; }
    public bool IsImage => file != null;
    internal string? ImagePath => file;

    public bool Matches(Display d, RtssScene next) =>
        next == scene && d.Members.AsSpan().SequenceEqual(display.Members) &&
        d.Moves.AsSpan().SequenceEqual(display.Moves) && d.Messages.AsSpan().SequenceEqual(display.Messages);

    public RtssFrame(Display d, RtssScene next)
    {
        display = d;
        scene = next;
        var t = scene.Target;
        if (t.Images)
        {
            try
            {
                string? tags = CreateAtlas();
                if (tags != null) { Tags = tags; return; }
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException
                or NotSupportedException or COMException or InvalidOperationException)
            {
                Dispose();
            }
        }
        Tags = RtssText.Format(d, next.Preferences, next.Channel, next.History, t.Width, t.Height, t.Zoom, t.OriginX, t.OriginY);
    }

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
    private static extern uint GetShortPathName(string path, StringBuilder result, int length);

    internal static bool ValidPath(string path)
    {
        var enc = RtssChannel.CodePage;
        return Path.IsPathFullyQualified(path) && !path.StartsWith(@"\\", StringComparison.Ordinal) &&
            !path.Any(c => c is '<' or '>' or '"' or '%' || char.IsControl(c)) &&
            enc.GetByteCount(path) < 250 && enc.GetString(enc.GetBytes(path)) == path;
    }

    private string? CreateAtlas()
    {
        var t = scene.Target;
        int z = t.Zoom;
        // RTSS 7.3.7 applies texture alpha again when compositing. Compensate
        // for this on dim rows to keep idle nicknames readable at low opacity.
        var prefs = scene.Preferences with
        {
            IdlePercent = (int)Math.Round(Math.Sqrt(scene.Preferences.IdlePercent / 100d) * 100)
        };
        var layout = HudPainter.Compose(display, prefs, scene.Channel, scene.History, new Size(t.Width, t.Height));
        var commands = new StringBuilder();
        var visual = new DrawingVisual();
        int atlasWidth = 0, atlasHeight = 0;
        using (var dc = visual.RenderOpen())
        {
            foreach (var layer in new[] { layout.Voice, layout.Chat })
            {
                if (layer == null) continue;
                Rect b = layer.Bounds;
                // The host multiplies tag coordinates by zoom. Add transparent
                // padding within each sprite so a one-pixel nudge is preserved.
                int x = (int)b.X, y = (int)b.Y, padX = x % z, padY = y % z;
                int w = ((int)Math.Ceiling(b.Width) + padX + z - 1) / z * z;
                int h = ((int)Math.Ceiling(b.Height) + padY + z - 1) / z * z;
                int left = Math.Max(0, x / z - t.OriginX), top = Math.Max(0, y / z - t.OriginY);
                if (atlasHeight != 0) { atlasHeight += 2; commands.Append('\n'); }
                dc.PushTransform(new TranslateTransform(padX, atlasHeight + padY));
                HudPainter.Draw(dc, layer, true);
                dc.Pop();
                commands.Append(CultureInfo.InvariantCulture,
                    $"<P={left},{top}><C=FFFFFFFF><I={w / z},{h / z},0,{atlasHeight},{w},{h}><C>");
                atlasWidth = Math.Max(atlasWidth, w);
                atlasHeight += h;
            }
        }
        if (atlasWidth == 0 || atlasHeight == 0) return "";
        if (atlasWidth > 8192 || atlasHeight > 8192 || (long)atlasWidth * atlasHeight > 8388608) return null;

        Directory.CreateDirectory(DirectoryName);
        if ((File.GetAttributes(DirectoryName) & FileAttributes.ReparsePoint) != 0) return null;
        string path = Path.Combine(DirectoryName, $"frame-{Guid.NewGuid():N}.png");
        string sharedPath = path;
        if (!ValidPath(path))
        {
            // Only map the existing directory. The file itself must be created
            // exclusively under our own directory, never through a supplied tag.
            var shortDir = new StringBuilder(260);
            uint n = GetShortPathName(DirectoryName, shortDir, shortDir.Capacity);
            if (n == 0 || n >= shortDir.Capacity) return null;
            sharedPath = Path.Combine(shortDir.ToString(), Path.GetFileName(path));
            if (!ValidPath(sharedPath)) return null;
        }
        var bmp = new RenderTargetBitmap(atlasWidth, atlasHeight, 96, 96, PixelFormats.Pbgra32);
        bmp.Render(visual);
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(bmp));
        // The RTSS image loader must be able to reopen a closed file. A
        // delete-on-close handle would prevent its read-only open on Windows.
        using (var output = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None))
        {
            file = path;
            File.SetAttributes(path, FileAttributes.Temporary | FileAttributes.NotContentIndexed);
            encoder.Save(output);
        }
        return $"<LI=\"{sharedPath}\">{commands}";
    }

    public void Dispose()
    {
        if (file != null) RtssFiles.Delete(file);
        file = null;
    }
}
