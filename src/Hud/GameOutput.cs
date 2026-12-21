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
    private string rtssText = "";
    private System.Drawing.Size gameSize;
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
            rtssText = "";
        }
        mode = next;
        if (next == OutputMode.Browser) StartBrowser(false);
        else if (next == OutputMode.Desktop) StatusIs("DesktopReady");
    }

    // Return true only when the in-game host has taken over from the desktop.
    public bool Present(Display? display, Options p, string channel, bool history, Surface target, bool changed)
    {
        SetMode(p.Output);
        if (mode != OutputMode.Rtss && rtss.PendingClear) rtss.Clear();
        if (mode == OutputMode.Rtss)
        {
            var viewport = Desktop.ClientSize(target);
            if (display == null) rtssText = "";
            else if (changed || viewport != gameSize) rtssText = RtssText.Format(display, p, channel, history, viewport.Width, viewport.Height);
            gameSize = viewport;
            var state = rtss.Publish(rtssText, Desktop.ProcessId(target.Foreground));
            if (state == RtssState.Busy) return rtss.PendingClear;
            StatusIs("RTSS" + state);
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
        browser?.Dispose();
    }
}
