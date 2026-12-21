namespace Teamspeak6Overlay;

/// <summary>Small layered surfaces, no hooks in other processes and no keyboard or mouse focus.</summary>
internal sealed class FloatingWindow : Window
{
    private readonly SurfaceView view = new();
    private nint handle;
    private HwndSource? source;

    private sealed class SurfaceView : FrameworkElement
    {
        public Layer? Layer;
        protected override void OnRender(DrawingContext dc) => HudPainter.Draw(dc, Layer, true);
    }

    public FloatingWindow(string label)
    {
        Title = "Teamspeak6Overlay " + label;
        WindowStyle = WindowStyle.None;
        ResizeMode = ResizeMode.NoResize;
        AllowsTransparency = true;
        ShowActivated = false;
        ShowInTaskbar = false;
        Focusable = false;
        IsHitTestVisible = false;
        Topmost = true;
        WindowStartupLocation = WindowStartupLocation.Manual;
        Background = Brushes.Transparent;
        Content = view;
        Width = Height = 1;
        TextOptions.SetTextRenderingMode(this, TextRenderingMode.Grayscale);
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        handle = new WindowInteropHelper(this).Handle;
        var flags = Desktop.Style(handle, Desktop.ExStyle);
        Desktop.Style(handle, Desktop.ExStyle, flags | Desktop.NoActivate | Desktop.Tool | Desktop.Through | Desktop.Layered);
        source = HwndSource.FromHwnd(handle);
        source?.AddHook(WindowMessage);
    }

    private static nint WindowMessage(nint hwnd, int msg, nint wp, nint lp, ref bool handled)
    {
        if (msg == 0x0084) { handled = true; return -1; } // HTTRANSPARENT
        if (msg == 0x0021) { handled = true; return 3; }  // MA_NOACTIVATE
        return 0;
    }

    public void Place(Layer? layer, Surface screen)
    {
        if (layer == null)
        {
            if (IsVisible) Hide();
            view.Layer = null;
            return;
        }
        var pixels = screen.Pixels(layer.Bounds);
        view.Layer = layer;
        view.InvalidateVisual();
        if (handle == 0) new WindowInteropHelper(this).EnsureHandle();
        // Move first, so WPF receives WM_DPICHANGED before measuring the destination surface.
        Desktop.SetWindowPos(handle, -1, pixels.X, pixels.Y, pixels.Width, pixels.Height,
            Desktop.NoFocus | Desktop.NoOwnerOrder);
        if (!IsVisible) Show();
        Width = pixels.Width / screen.Dpi;
        Height = pixels.Height / screen.Dpi;
        Desktop.SetWindowPos(handle, -1, pixels.X, pixels.Y, pixels.Width, pixels.Height,
            Desktop.NoFocus | Desktop.NoOwnerOrder);
    }
}

internal sealed class Overlay : IDisposable
{
    private readonly FloatingWindow voice = new("· Voice");
    private readonly FloatingWindow chat = new("· Chat");
    private readonly DispatcherTimer timer = new(DispatcherPriority.Background) { Interval = TimeSpan.FromMilliseconds(450) };
    private Options options = new();
    private Snapshot snapshot = Snapshot.Empty;
    private Snapshot? sample;
    private DateTimeOffset sampleUntil, historyUntil;
    private Surface lastScreen;
    private int oldMoves, oldMessages;
    private bool historyActive, wasRemote, wasActive;
    internal readonly GameOutput Output = new();

    public bool History => historyUntil > DateTimeOffset.UtcNow;

    public Overlay()
    {
        timer.Tick += (_, _) => Refresh(false);
    }

    public void Update(Options prefs, Snapshot state)
    {
        if (state.Current?.ConnectionId != snapshot.Current?.ConnectionId || state.Current?.ChannelId != snapshot.Current?.ChannelId ||
            !prefs.Visible || !prefs.ShowChat) historyUntil = default;
        if (prefs.Language != options.Language && sample != null) sample = Demo.Create(DateTimeOffset.UtcNow);
        options = prefs;
        snapshot = state;
        Refresh(true);
    }

    public void ToggleHistory()
    {
        sample = null;
        historyUntil = History ? default : DateTimeOffset.UtcNow.AddSeconds(25);
        Refresh(true);
    }

    public void Preview()
    {
        var now = DateTimeOffset.UtcNow;
        sample = Demo.Create(now);
        sampleUntil = now.AddSeconds(8);
        Refresh(true);
    }

    public void CancelPreview()
    {
        sample = null;
        Refresh(true);
    }

    private void Refresh(bool force)
    {
        var now = DateTimeOffset.UtcNow;
        if (sample != null && now >= sampleUntil) { sample = null; force = true; }
        var state = sample ?? snapshot;
        var prefs = sample == null ? options : options with { Visible = true, FullscreenOnly = false };
        bool history = sample == null && History;
        bool active = prefs.Visible && state.Current != null;
        var display = active ? Display.Select(state, prefs, now, history) : null;
        if (display != null && display.Members.Length + display.Moves.Length + display.Messages.Length == 0 && !history)
            display = null;
        var screen = display != null || prefs.Output != OutputMode.Desktop ? Desktop.Target(prefs.Monitor) : default;
        if (prefs.FullscreenOnly && !screen.Fullscreen) display = null;
        bool changed = force || screen != lastScreen || historyActive != history ||
            wasActive != (display != null) || oldMoves != (display?.Moves.Length ?? 0) ||
            oldMessages != (display?.Messages.Length ?? 0);
        bool remote = Output.Present(display, prefs, state.Current?.Channel ?? "", history, screen, changed);
        if (sample != null || history || Output.NeedsTick || active &&
            (prefs.FullscreenOnly || display != null))
        {
            if (!timer.IsEnabled) timer.Start();
        }
        else timer.Stop();
        if (!changed && wasRemote == remote) return;
        lastScreen = screen;
        historyActive = history;
        wasRemote = remote;
        wasActive = display != null;
        oldMoves = display?.Moves.Length ?? 0;
        oldMessages = display?.Messages.Length ?? 0;
        Layout layout = display == null || remote ? new(null, null) :
            HudPainter.Compose(display, prefs, state.Current!.Channel, history, screen.Available);
        voice.Place(layout.Voice, screen);
        chat.Place(layout.Chat, screen);
    }

    public void Dispose()
    {
        timer.Stop();
        Output.Dispose();
        voice.Close();
        chat.Close();
    }
}

internal static class Demo
{
    public static Snapshot Create(DateTimeOffset now)
    {
        var room = new Room(1, 1, "Teamspeak6Overlay", L.T("DemoChannel"), 4);
        return new(room, [room],
            [new(10, L.T("DemoSelf"), false, IsSelf: true), new(11, "NOVA", true), new(12, L.T("DemoFriend"), false, true), new(13, "Mika", false)],
            [new("Mika", true, now)],
            [new(L.T("DemoFriend"), L.T("DemoMessage"), now)]);
    }
}
