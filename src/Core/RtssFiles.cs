using System.IO;

namespace Teamspeak6Overlay.Core;

// Shared by the app and uninstaller. Never remove arbitrary files from a user
// directory, even during a complete uninstall.
internal static class RtssFiles
{
    private static readonly HashSet<string> Pending = new(StringComparer.OrdinalIgnoreCase);

    public static void Delete(string path)
    {
        try { File.Delete(path); Pending.Remove(path); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            if (Pending.Count < 64) Pending.Add(path);
        }
    }

    public static void Retry()
    {
        if (Pending.Count != 0)
            foreach (var path in Pending.ToArray()) Delete(path);
    }

    // Run while the main app is not rendering, including after an abnormal exit.
    public static void CleanUp(string root)
    {
        var folder = Path.Combine(root, "rtss");
        try
        {
            if (!Directory.Exists(folder) || (File.GetAttributes(folder) & FileAttributes.ReparsePoint) != 0) return;
            foreach (var path in Directory.EnumerateFiles(folder, "frame-*.png"))
            {
                var name = Path.GetFileNameWithoutExtension(path);
                if (name.Length == 38 && Guid.TryParseExact(name.AsSpan(6), "N", out _)) Delete(path);
            }
            if (!Directory.EnumerateFileSystemEntries(folder).Any()) Directory.Delete(folder, false);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
    }
}
