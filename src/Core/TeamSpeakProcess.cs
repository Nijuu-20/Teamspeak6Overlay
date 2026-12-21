using System.ComponentModel;
using System.Diagnostics;
using System.IO;

namespace Teamspeak6Overlay.Core;

internal static class TeamSpeakProcess
{
    private static readonly int Session = Process.GetCurrentProcess().SessionId;
    public const string StopWatcher = @"Local\Teamspeak6Overlay.StopWatcher";
    public const string WatcherLock = @"Local\Teamspeak6Overlay.Watcher";
    public const string StopHud = @"Local\Teamspeak6Overlay.Stop";
    public const string ShowPreview = @"Local\Teamspeak6Overlay.Preview";
    public const string ShowSettings = @"Local\Teamspeak6Overlay.Open";
    public const string HudLock = @"Local\Teamspeak6Overlay.App";

    private static readonly string[] ClientPaths =
    [
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "TeamSpeak", "TeamSpeak.exe"),
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86), "TeamSpeak", "TeamSpeak.exe"),
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs", "TeamSpeak", "TeamSpeak.exe"),
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "TeamSpeak", "TeamSpeak.exe")
    ];

    public static string? InstalledClient => ClientPaths.FirstOrDefault(File.Exists);

    private static bool IsClient(Process p)
    {
        try
        {
            return p.SessionId == Session && p.ProcessName.Equals("TeamSpeak", StringComparison.OrdinalIgnoreCase) &&
                   p.MainModule?.FileName is { } path && ClientPaths.Contains(path, StringComparer.OrdinalIgnoreCase);
        }
        catch (Exception e) when (e is Win32Exception or InvalidOperationException or NotSupportedException)
        {
            return false;
        }
    }

    public static bool IsClientId(int pid)
    {
        try
        {
            using var process = Process.GetProcessById(pid);
            return IsClient(process);
        }
        catch (ArgumentException) { return false; }
    }

    // The oldest process is the main client, the rest normally belong to CEF.
    public static int? Find()
    {
        int? pid = null;
        var first = DateTime.MaxValue;
        foreach (var p in Process.GetProcessesByName("TeamSpeak"))
        {
            using (p)
            {
                try
                {
                    if (IsClient(p) && p.StartTime < first)
                    {
                        pid = p.Id;
                        first = p.StartTime;
                    }
                }
                catch (Exception e) when (e is InvalidOperationException or Win32Exception) { }
            }
        }
        return pid;
    }
}
