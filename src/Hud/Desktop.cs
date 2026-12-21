using System.Runtime.InteropServices;
using System.Text;
using RectPx = System.Drawing.Rectangle;
using PointPx = System.Drawing.Point;

namespace Teamspeak6Overlay;

internal static class Desktop
{
    internal const int ExStyle = -20;
    internal const int Through = 0x00000020, Tool = 0x80, NoActivate = 0x08000000, Layered = 0x00080000;
    internal const uint NoFocus = 0x0010, NoOwnerOrder = 0x0200, NoMove = 0x2, NoSize = 0x1;

    [DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW")]
    internal static extern nint Style(nint hwnd, int index);
    [DllImport("user32.dll", EntryPoint = "SetWindowLongPtrW")]
    internal static extern nint Style(nint hwnd, int index, nint value);
    [DllImport("user32.dll")]
    internal static extern bool SetWindowPos(nint hwnd, nint after, int x, int y, int w, int h, uint flags);
    [DllImport("user32.dll")]
    internal static extern nint GetForegroundWindow();
    [DllImport("user32.dll")]
    private static extern uint GetWindowThreadProcessId(nint window, out uint process);
    public static uint ProcessId(nint window)
    {
        _ = GetWindowThreadProcessId(window, out var id);
        return id;
    }
    [DllImport("user32.dll")]
    private static extern nint GetShellWindow();
    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int GetClassName(nint hwnd, StringBuilder name, int capacity);
    [DllImport("user32.dll")]
    private static extern nint MonitorFromPoint(PointPx pt, int flags);
    [DllImport("shcore.dll")]
    private static extern int GetDpiForMonitor(nint monitor, int type, out uint x, out uint y);
    [DllImport("user32.dll")]
    private static extern bool GetClientRect(nint hwnd, out WinRect rect);
    [DllImport("user32.dll")]
    private static extern bool ClientToScreen(nint hwnd, ref PointPx point);
    [DllImport("user32.dll")]
    internal static extern bool RegisterHotKey(nint hwnd, int id, uint modifiers, uint vk);
    [DllImport("user32.dll")]
    internal static extern bool UnregisterHotKey(nint hwnd, int id);

    [StructLayout(LayoutKind.Sequential)]
    private struct WinRect { public int Left, Top, Right, Bottom; }

    private static bool Fullscreen(nint hwnd, RectPx bounds)
    {
        if (hwnd == 0 || hwnd == GetShellWindow() || !GetClientRect(hwnd, out var size)) return false;
        var pt = new PointPx(0, 0);
        if (!ClientToScreen(hwnd, ref pt) || pt.X > bounds.Left + 2 || pt.Y > bounds.Top + 2 ||
            pt.X + size.Right < bounds.Right - 2 || pt.Y + size.Bottom < bounds.Bottom - 2) return false;
        StringBuilder name = new(128);
        GetClassName(hwnd, name, name.Capacity);
        return name.ToString() is not ("Progman" or "WorkerW" or "Shell_TrayWnd");
    }

    public static Surface Target(string name, bool wholeScreen = false)
    {
        var foreground = GetForegroundWindow();
        var screen = name == Options.FollowForeground && foreground != 0
            ? Forms.Screen.FromHandle(foreground)
            : Forms.Screen.AllScreens.FirstOrDefault(s => s.DeviceName == name) ?? Forms.Screen.PrimaryScreen!;
        var bounds = screen.Bounds;
        var monitor = MonitorFromPoint(new(bounds.X + 1, bounds.Y + 1), 2);
        bool full = Fullscreen(foreground, bounds);
        var factor = GetDpiForMonitor(monitor, 0, out uint dpi, out _) == 0 ? Math.Max(dpi / 96d, 1d) : 1d;
        return new(full || wholeScreen ? bounds : screen.WorkingArea, factor, full, foreground);
    }

    public static System.Drawing.Size ClientSize(Surface screen) =>
        GetClientRect(screen.Foreground, out var r) && r.Right >= 120 && r.Bottom >= 90
            ? new(r.Right, r.Bottom) : screen.Area.Size;
}

internal readonly record struct Surface(RectPx Area, double Dpi, bool Fullscreen, nint Foreground)
{
    public Size Available => new(Area.Width / Dpi, Area.Height / Dpi);
    public RectPx Pixels(Rect r) => new(Area.Left + (int)Math.Round(r.Left * Dpi), Area.Top + (int)Math.Round(r.Top * Dpi),
        (int)Math.Ceiling(r.Width * Dpi), (int)Math.Ceiling(r.Height * Dpi));
}

internal enum Shortcut { Preview, Visibility, Mode, History, Settings }

internal sealed class Hotkeys : IDisposable
{
    private readonly HwndSource source;
    private readonly List<Shortcut> registered = [];
    public event Action<Shortcut>? Pressed;

    public Hotkeys()
    {
        source = new HwndSource(new HwndSourceParameters("Teamspeak6Overlay hotkeys")
        {
            ParentWindow = new nint(-3), WindowStyle = 0, Width = 0, Height = 0
        });
        source.AddHook(Handle);
    }

    public string Configure(bool enabled)
    {
        foreach (var id in registered) Desktop.UnregisterHotKey(source.Handle, (int)id + 1);
        registered.Clear();
        if (!enabled) return "";
        var conflicts = new List<string>();
        foreach (var id in Enum.GetValues<Shortcut>())
        {
            if (Desktop.RegisterHotKey(source.Handle, (int)id + 1, 0x4006, 0x76 + (uint)id))
                registered.Add(id);
            else conflicts.Add($"F{7 + (int)id}");
        }
        return string.Join(", ", conflicts);
    }

    private nint Handle(nint handle, int msg, nint wp, nint lp, ref bool handled)
    {
        if (msg == 0x0312 && (int)wp is >= 1 and <= 5)
        {
            handled = true;
            Pressed?.Invoke((Shortcut)((int)wp - 1));
        }
        return 0;
    }

    public void Dispose()
    {
        Configure(false);
        source.Dispose();
    }
}
