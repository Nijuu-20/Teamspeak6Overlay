using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Windows;
using Teamspeak6Overlay.Core;

namespace Teamspeak6Overlay.Setup;

internal static class Program
{
    private static readonly string Root = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Teamspeak6Overlay");
    internal static readonly string AppFolder = Path.Combine(Root, "app");
    internal static readonly string Hud = Path.Combine(AppFolder, "Teamspeak6Overlay.exe");
    private static readonly string Helper = Path.Combine(AppFolder, "Teamspeak6Overlay.Watcher.exe");
    private static readonly string Legacy = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "ChannelHUD");
    private static readonly string LegacyApp = Path.Combine(Legacy, "app");
    private static readonly string Settings = Path.Combine(Root, "settings.json");
    internal static bool IsLegacy => !File.Exists(Hud) && File.Exists(Path.Combine(LegacyApp, "ChannelHUD.exe")) &&
        File.Exists(Path.Combine(LegacyApp, "ChannelHUD.Core.dll"));
    internal static bool Installed => File.Exists(Hud) || IsLegacy;
    internal static bool DefaultFollow => !Installed || File.Exists(IsLegacy ? Shortcuts.OldStartup : Shortcuts.Startup);

    internal static string Language()
    {
        try
        {
            if (File.Exists(Settings) && new FileInfo(Settings).Length <= 16384)
                return L.Valid(JsonNode.Parse(File.ReadAllBytes(Settings))?["Language"]?.GetValue<string>());
        }
        catch (Exception e) when (e is JsonException or InvalidOperationException or UnauthorizedAccessException or IOException) { }
        return "";
    }
    private static readonly string[] Files =
    [
        "Teamspeak6Overlay.Core.dll", "Teamspeak6Overlay.dll", "Teamspeak6Overlay.runtimeconfig.json", "Teamspeak6Overlay.deps.json", "Teamspeak6Overlay.exe",
        "Teamspeak6Overlay.Watcher.dll", "Teamspeak6Overlay.Watcher.deps.json", "Teamspeak6Overlay.Watcher.runtimeconfig.json", "Teamspeak6Overlay.Watcher.exe"
    ];

    [STAThread]
    public static int Main(string[] args)
    {
        using var guard = new Mutex(true, @"Local\Teamspeak6Overlay.Setup", out bool first);
        if (!first) return 4;
        try
        {
            L.Select(Language());
            if (args.Contains("--verify"))
            {
                foreach (var file in Payload())
                    if (!File.ReadAllBytes(Path.Combine(AppFolder, file.Key)).AsSpan().SequenceEqual(file.Value)) return 3;
                return 0;
            }
            if (args.Contains("--install"))
            {
                Install(!args.Contains("--no-start"), !args.Contains("--manual") && (DefaultFollow || args.Contains("--follow")));
                return 0;
            }
            if (args.Contains("--uninstall"))
            {
                Remove(args.Contains("--remove-data"));
                return 0;
            }
            return new Application().Run(new SetupWindow());
        }
        catch (Exception e)
        {
            if (args.Length == 0) MessageBox.Show(e.Message, "Teamspeak6Overlay", MessageBoxButton.OK, MessageBoxImage.Error);
            return 1;
        }
    }

    private static Dictionary<string, byte[]> Payload()
    {
        var data = new Dictionary<string, byte[]>();
        foreach (var name in Files)
        {
            using var input = Assembly.GetExecutingAssembly().GetManifestResourceStream(name)
                ?? throw new InvalidDataException(L.T("MissingPayload"));
            using var ms = new MemoryStream();
            input.CopyTo(ms);
            if (ms.Length == 0) throw new InvalidDataException(L.T("MissingPayload"));
            data[name] = ms.ToArray();
        }
        return data;
    }

    private static void ValidateFolder()
    {
        string[] data = ["remote.key", "display.key", "settings.json"];
        var paths = new[] { Root, AppFolder }.Concat(Files.Select(name => Path.Combine(AppFolder, name)))
            .Concat(data.Select(name => Path.Combine(Root, name)));
        if (IsLegacy) paths = paths.Concat([Legacy, LegacyApp]).Concat(data.Select(name => Path.Combine(Legacy, name)));
        foreach (var path in paths)
        {
            if ((Directory.Exists(path) || File.Exists(path)) && File.GetAttributes(path).HasFlag(FileAttributes.ReparsePoint))
                throw new IOException(L.T("LinkError"));
        }
    }

    private static void Stop(string path, string signal)
    {
        using var current = Process.GetCurrentProcess();
        foreach (var process in Process.GetProcessesByName(Path.GetFileNameWithoutExtension(path)))
        {
            using (process)
            {
                try
                {
                    if (process.SessionId != current.SessionId ||
                        !string.Equals(process.MainModule?.FileName, path, StringComparison.OrdinalIgnoreCase)) continue;
                    Shortcuts.Signal(signal);
                    if (!process.WaitForExit(6000)) throw new IOException(L.T("CloseApp"));
                }
                catch (InvalidOperationException) when (process.HasExited) { }
            }
        }
    }

    private static void StopInstalled()
    {
        Stop(Helper, TeamSpeakProcess.StopWatcher);
        Stop(Hud, TeamSpeakProcess.StopHud);
    }

    internal static void Install(bool launch, bool follow, string? language = null)
    {
        var content = Payload();
        ValidateFolder();
        Directory.CreateDirectory(AppFolder);
        var backups = new Dictionary<string, byte[]?>();
        bool migrate = IsLegacy;
        var moved = new List<(string Source, string Destination)>();
        void Backup(string path)
        {
            if (!backups.ContainsKey(path)) backups[path] = File.Exists(path) ? File.ReadAllBytes(path) : null;
        }
        var staging = Path.Combine(Root, "update-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(staging);
        try
        {
            foreach (var file in content)
                File.WriteAllBytes(Path.Combine(staging, file.Key), file.Value);
            StopInstalled();
            if (migrate)
            {
                Stop(Path.Combine(LegacyApp, "ChannelHUD.Watcher.exe"), @"Local\ChannelHUD.StopWatcher");
                Stop(Path.Combine(LegacyApp, "ChannelHUD.exe"), @"Local\ChannelHUD.Stop");
            }
            try
            {
                if (migrate)
                {
                    foreach (var name in new[] { "remote.key", "settings.json" })
                    {
                        string from = Path.Combine(Legacy, name), to = Path.Combine(Root, name);
                        if (!File.Exists(from) || File.Exists(to)) continue;
                        File.Move(from, to);
                        moved.Add((from, to));
                    }
                    Backup(Shortcuts.OldStartup);
                    Backup(Shortcuts.OldMenu);
                }
                Backup(Shortcuts.Startup);
                Backup(Shortcuts.Menu);
                if (language != null)
                {
                    Backup(Settings);
                    var json = File.Exists(Settings) ? JsonNode.Parse(File.ReadAllBytes(Settings))!.AsObject() : new JsonObject();
                    json["Language"] = L.Valid(language);
                    File.WriteAllBytes(Settings, JsonSerializer.SerializeToUtf8Bytes(json, new JsonSerializerOptions { WriteIndented = true }));
                }
                foreach (var name in Files)
                {
                    string path = Path.Combine(AppFolder, name);
                    Backup(path);
                    File.Move(Path.Combine(staging, name), path, true);
                }
                Shortcuts.Apply(AppFolder, follow, true);
                if (migrate) Shortcuts.DetachLegacy(LegacyApp);
            }
            catch
            {
                foreach (var (path, backup) in backups)
                {
                    if (backup != null)
                    {
                        if (!File.Exists(path) || !File.ReadAllBytes(path).AsSpan().SequenceEqual(backup))
                            File.WriteAllBytes(path, backup);
                    }
                    else File.Delete(path);
                }
                foreach (var (from, to) in moved) File.Move(to, from);
                throw;
            }
        }
        finally
        {
            foreach (var file in Files) File.Delete(Path.Combine(staging, file));
            if (!Directory.EnumerateFileSystemEntries(staging).Any()) Directory.Delete(staging, false);
        }
        if (launch) Start(follow ? Helper : Hud);
    }

    internal static void Start(string target)
    {
        using var process = Process.Start(new ProcessStartInfo(target) { UseShellExecute = false, WorkingDirectory = AppFolder });
    }

    internal static void Remove(bool removeData)
    {
        ValidateFolder();
        StopInstalled();
        RtssFiles.CleanUp(Root);
        Shortcuts.Apply(AppFolder, false, false);
        if (Directory.Exists(AppFolder))
        {
            foreach (string name in Files) File.Delete(Path.Combine(AppFolder, name));
            if (!Directory.EnumerateFileSystemEntries(AppFolder).Any()) Directory.Delete(AppFolder, false);
        }
        if (removeData && Directory.Exists(Root))
        {
            foreach (string name in new[] { "remote.key", "display.key", "settings.json", "last-error.txt" }) File.Delete(Path.Combine(Root, name));
            if (!Directory.EnumerateFileSystemEntries(Root).Any()) Directory.Delete(Root, false);
        }
    }
}
