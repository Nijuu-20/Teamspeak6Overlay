namespace Teamspeak6Overlay;

internal static class StartupLink
{
    private static string Watcher => Path.Combine(AppContext.BaseDirectory, "Teamspeak6Overlay.Watcher.exe");
    public static bool Enabled => File.Exists(Shortcuts.Startup);

    public static void Set(bool enabled)
    {
        if (enabled && !File.Exists(Watcher)) throw new FileNotFoundException();
        Shortcuts.Apply(AppContext.BaseDirectory, enabled, null);
        if (!enabled)
        {
            Shortcuts.Signal(TeamSpeakProcess.StopWatcher);
            return;
        }
        using var watcher = Process.Start(new ProcessStartInfo(Watcher) { UseShellExecute = false, WorkingDirectory = AppContext.BaseDirectory });
    }

    public static bool OpenTeamSpeak()
    {
        if (TeamSpeakProcess.InstalledClient is not string exe) return false;
        try
        {
            using var client = Process.Start(new ProcessStartInfo(exe) { WorkingDirectory = Path.GetDirectoryName(exe)!, UseShellExecute = true });
            return client != null;
        }
        catch (System.ComponentModel.Win32Exception) { return false; }
    }
}
