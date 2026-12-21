using System.ComponentModel;

namespace Teamspeak6Overlay;

internal static class RtssLauncher
{
    internal static bool Enabled(Options prefs) => prefs.Output == OutputMode.Rtss && prefs.LaunchRtss;

    // Never search PATH or read an executable path from settings. Only try
    // the standard machine-wide installation, on an explicit opt-in.
    internal static void StartIfRequested(Options prefs, Options? previous = null)
    {
        if (!Enabled(prefs) || (previous != null && Enabled(previous))) return;
        try
        {
            string programs = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86);
            if (!Path.IsPathFullyQualified(programs)) return;
            string folder = Path.Combine(programs, "RivaTuner Statistics Server");
            string path = Path.Combine(folder, "RTSS.exe");
            if (!File.Exists(path) || (File.GetAttributes(folder) & FileAttributes.ReparsePoint) != 0 ||
                (File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0 ||
                FileVersionInfo.GetVersionInfo(path).ProductName != "RTSS") return;

            using var self = Process.GetCurrentProcess();
            var instances = Process.GetProcessesByName("RTSS");
            try { if (instances.Any(p => p.SessionId == self.SessionId)) return; }
            finally { foreach (var p in instances) p.Dispose(); }
            using var started = Process.Start(new ProcessStartInfo(path)
            {
                WorkingDirectory = folder,
                UseShellExecute = false,
                CreateNoWindow = true,
                WindowStyle = ProcessWindowStyle.Hidden
            });
        }
        catch (Exception e) when (e is Win32Exception or InvalidOperationException or IOException
            or UnauthorizedAccessException or NotSupportedException)
        {
            // GameOutput reports the missing host. Leave desktop output working.
        }
    }
}
