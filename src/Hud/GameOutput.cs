using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text.Json;
using System.Windows.Media.Imaging;

namespace Teamspeak6Overlay;

/// <summary>All WPF rendering happens on the dispatcher, never on a socket thread.</summary>
internal sealed class GameOutput : IDisposable
{
    private readonly RtssChannel rtss = new();
    private BrowserFeed? browser;
    private RtssFrame? frame;
    private OutputMode mode;
    private string statusKey = "DesktopReady";
    private (int, int) size;
    private bool paired;
    private static string TokenFile => Path.Combine(Files.Home, "display.key");
    public string Status => L.T(statusKey);
    public string? Link => browser?.Link;
    public (int Width, int Height) BrowserSize => browser?.Size ?? (420, 460);
    public bool NeedsTick => mode != OutputMode.Desktop || rtss.PendingClear;
    public event Action? StatusChanged;

    private void StatusIs(string key)
    {
        if (key == statusKey) return;
        statusKey = key;
        StatusChanged?.Invoke();
    }

    private static string ReadOrCreate(bool rotate)
    {
        if (!rotate && File.Exists(TokenFile) && new FileInfo(TokenFile).Length <= 4096)
        {
            try
            {
                var stored = ProtectedData.Unprotect(File.ReadAllBytes(TokenFile), null, DataProtectionScope.CurrentUser);
                if (stored.Length == 24) return Convert.ToHexString(stored);
            }
            catch (CryptographicException) { }
        }
        var token = RandomNumberGenerator.GetBytes(24);
        Files.AtomicWrite(TokenFile, ProtectedData.Protect(token, null, DataProtectionScope.CurrentUser));
        return Convert.ToHexString(token);
    }

    public void StartBrowser(bool rotate)
    {
        if (mode != OutputMode.Browser) return;
        browser?.Dispose();
        browser = null;
        size = default;
        paired = false;
        try
        {
            browser = new BrowserFeed(ReadOrCreate(rotate));
            StatusIs("BrowserListening");
        }
        catch (SocketException) { StatusIs("BrowserBusy"); }
        catch (Exception e) when (e is CryptographicException or IOException or UnauthorizedAccessException)
        { StatusIs("BrowserKeyError"); }
    }

    private void SetMode(OutputMode next)
    {
        if (next == mode) return;
        if (mode == OutputMode.Browser)
        {
            browser?.Dispose();
            browser = null;
            try { File.Delete(TokenFile); }
            catch (Exception e) when (e is UnauthorizedAccessException or IOException) { }
        }
        if (mode == OutputMode.Rtss)
        {
            rtss.Clear();
            frame?.Dispose();
            frame = null;
        }
        mode = next;
        if (next == OutputMode.Browser) StartBrowser(false);
        else if (next == OutputMode.Desktop) StatusIs("DesktopReady");
    }

    // Return true only when the in-game host has taken over from the desktop.
    public bool Present(Display? display, Options p, string channel, bool history, Surface target, bool changed)
    {
        RtssFiles.Retry();
        SetMode(p.Output);
        if (mode != OutputMode.Rtss && rtss.PendingClear) rtss.Clear();
        if (mode == OutputMode.Rtss)
        {
            RtssFrame? nextFrame = null;
            var state = rtss.Publish(Desktop.ProcessId(target.Foreground), host =>
            {
                if (display == null) return "";
                if (host.Width == 0)
                {
                    var viewport = Desktop.ClientSize(target);
                    host = host with { Width = viewport.Width, Height = viewport.Height };
                }
                var scene = new RtssScene(p, channel, history, host, L.Current);
                nextFrame = frame != null && frame.Matches(display, scene) ? frame : new RtssFrame(display, scene);
                return nextFrame.Tags;
            });
            if (state != RtssState.Published && nextFrame != frame) nextFrame?.Dispose();
            if (state == RtssState.Busy) return rtss.PendingClear;
            if (state != RtssState.Published) nextFrame = null;
            // Keep the previous file valid until its slot has been replaced.
            if (frame != nextFrame) frame?.Dispose();
            frame = nextFrame;
            StatusIs(frame is { IsImage: false } ? "RTSSText" : "RTSS" + state);
            return state == RtssState.Published;
        }
        if (mode != OutputMode.Browser || browser == null) return false;
        var next = browser.Size;
        bool now = browser.Paired;
        if (changed || size != next || now != paired)
        {
            bool resized = size != next;
            paired = now;
            size = next;
            StatusIs(now ? "BrowserPaired" : "BrowserListening");
            if (resized && now) StatusChanged?.Invoke();
            if (!now || display == null) browser.Clear();
            else
            {
                var layout = HudPainter.Compose(display, p, channel, history, new Size(next.Width, next.Height));
                browser.Publish(Encode(layout));
            }
        }
        return paired;
    }

    internal static byte[] Encode(Layout layout)
    {
        static object? Render(Layer? layer)
        {
            if (layer == null) return null;
            var r = layer.Bounds;
            var visual = new DrawingVisual();
            using (var dc = visual.RenderOpen()) HudPainter.Draw(dc, layer, true);
            var bmp = new RenderTargetBitmap((int)Math.Ceiling(r.Width), (int)Math.Ceiling(r.Height), 96, 96, PixelFormats.Pbgra32);
            bmp.Render(visual);
            var encoder = new PngBitmapEncoder();
            encoder.Frames.Add(BitmapFrame.Create(bmp));
            using var stream = new MemoryStream();
            encoder.Save(stream);
            return new { x = r.X, y = r.Y, png = stream.ToArray() };
        }
        return JsonSerializer.SerializeToUtf8Bytes(new { voice = Render(layout.Voice), chat = Render(layout.Chat) });
    }

    public void Dispose()
    {
        rtss.Clear();
        frame?.Dispose();
        frame = null;
        RtssFiles.Retry();
        browser?.Dispose();
    }
}
