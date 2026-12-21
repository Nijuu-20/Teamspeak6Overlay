using System.ComponentModel;
using System.Diagnostics;
using Teamspeak6Overlay.Core;

namespace Teamspeak6Overlay.Watcher;

internal static class Program
{
    private static void Main()
    {
        using var singleton = new Mutex(true, TeamSpeakProcess.WatcherLock, out bool first);
        if (!first) return;
        using var quit = new EventWaitHandle(false, EventResetMode.ManualReset, TeamSpeakProcess.StopWatcher);
        string hud = Path.Combine(AppContext.BaseDirectory, "Teamspeak6Overlay.exe");
        if (!File.Exists(hud)) return;

        // Launch once per client session, so the user can quit the overlay until the next launch.
        while (!quit.WaitOne(0))
        {
            try
            {
                if (TeamSpeakProcess.Find() is int pid)
                {
                    using var client = Process.GetProcessById(pid);
                    using var overlay = Process.Start(new ProcessStartInfo(hud, "--follow")
                    {
                        UseShellExecute = false,
                        WorkingDirectory = AppContext.BaseDirectory
                    });
                    while (!client.HasExited)
                        if (quit.WaitOne(1500)) return;
                }
            }
            catch (Exception e) when (e is Win32Exception or IOException or ArgumentException or InvalidOperationException) { }
            if (quit.WaitOne(2500)) return;
        }
    }
}
