using System.Runtime.InteropServices;
using System.IO;

namespace Teamspeak6Overlay.Core;

internal static class Shortcuts
{
    public static string Startup => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Startup),
        "Teamspeak6Overlay - Follow TeamSpeak.lnk");
    public static string Menu => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Programs),
        "Teamspeak6Overlay.lnk");
    internal static string OldStartup => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Startup),
        "Channel HUD - Follow TeamSpeak.lnk");
    internal static string OldMenu => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Programs),
        "Channel HUD.lnk");

    public static void DetachLegacy(string folder)
    {
        var exe = Path.Combine(folder, "ChannelHUD.exe");
        dynamic shell = Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell", true)!)!;
        try
        {
            Link(shell, OldStartup, Path.Combine(folder, "ChannelHUD.Watcher.exe"), exe, false);
            Link(shell, OldMenu, exe, exe, false);
        }
        finally { Marshal.FinalReleaseComObject(shell); }
    }

    public static void Apply(string folder, bool? start, bool? menu)
    {
        var exe = Path.Combine(folder, "Teamspeak6Overlay.exe");
        var watcher = Path.Combine(folder, "Teamspeak6Overlay.Watcher.exe");
        dynamic shell = Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell", true)!)!;
        try
        {
            if (start.HasValue) Link(shell, Startup, watcher, exe, start.Value);
            if (menu.HasValue) Link(shell, Menu, exe, exe, menu.Value);
        }
        finally { Marshal.FinalReleaseComObject(shell); }
    }

    private static void Link(dynamic shell, string path, string target, string icon, bool create)
    {
        if (!create && !File.Exists(path)) return;
        dynamic shortcut = shell.CreateShortcut(path);
        try
        {
            if (File.Exists(path) && !string.Equals((string)shortcut.TargetPath, target, StringComparison.OrdinalIgnoreCase))
            {
                if (!create) return;
                throw new IOException(L.T("OtherShortcut"));
            }
            if (!create) { File.Delete(path); return; }
            shortcut.TargetPath = target;
            shortcut.Arguments = "";
            shortcut.WorkingDirectory = Path.GetDirectoryName(target);
            shortcut.Description = path == Startup ? L.T("Follow") : "Teamspeak6Overlay · " + L.T("Settings");
            shortcut.IconLocation = icon + ",0";
            shortcut.Save();
        }
        finally { Marshal.FinalReleaseComObject(shortcut); }
    }

    public static bool Signal(string name)
    {
        if (!EventWaitHandle.TryOpenExisting(name, out var ev)) return false;
        using (ev) return ev.Set();
    }
}
