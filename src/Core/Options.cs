using System.Text.Json;
using System.Text.Json.Serialization;

namespace Teamspeak6Overlay.Core;

public enum VoiceMode { Speakers, Everyone }
public enum Corner { TopLeft, TopRight, BottomLeft, BottomRight }
public enum OutputMode { Desktop, Rtss, Browser }

public sealed record Options
{
    public VoiceMode Mode { get; init; } = VoiceMode.Speakers;
    public bool Visible { get; init; } = true;
    public bool ShowChat { get; init; } = true;
    public bool ShowMoves { get; init; } = true;
    public bool FullscreenOnly { get; init; }
    public OutputMode Output { get; init; }
    public string Language { get; init; } = "";
    public bool LaunchRtss { get; init; }
    public bool FineTune { get; init; }
    public int VoiceX { get; init; }
    public int VoiceY { get; init; }
    public int ChatX { get; init; }
    public int ChatY { get; init; }
    public const int OffsetLimit = 16384;
    public bool Hotkeys { get; init; } = true;
    public int IdlePercent { get; init; } = 37;
    public int Scale { get; init; } = 100;
    public int Margin { get; init; } = 28;
    public int ChatSeconds { get; init; } = 14;
    public Corner VoiceCorner { get; init; } = Corner.TopLeft;
    public Corner TextCorner { get; init; } = Corner.BottomLeft;
    public string Monitor { get; init; } = "";
    public int Port { get; init; } = 5899;
    public const string FollowForeground = "@foreground";

    public Options Normalize() => this with
    {
        Mode = Enum.IsDefined(Mode) ? Mode : VoiceMode.Speakers,
        Output = Enum.IsDefined(Output) ? Output : OutputMode.Desktop,
        Language = L.Valid(Language),
        VoiceX = Math.Clamp(VoiceX, -OffsetLimit, OffsetLimit),
        VoiceY = Math.Clamp(VoiceY, -OffsetLimit, OffsetLimit),
        ChatX = Math.Clamp(ChatX, -OffsetLimit, OffsetLimit),
        ChatY = Math.Clamp(ChatY, -OffsetLimit, OffsetLimit),
        VoiceCorner = Enum.IsDefined(VoiceCorner) ? VoiceCorner : Corner.TopLeft,
        TextCorner = Enum.IsDefined(TextCorner) ? TextCorner : Corner.BottomLeft,
        IdlePercent = Math.Clamp(IdlePercent, 15, 80),
        Scale = Math.Clamp(Scale, 70, 165),
        Margin = Math.Clamp(Margin, 0, 160),
        ChatSeconds = Math.Clamp(ChatSeconds, 4, 60),
        Monitor = Monitor ?? "",
        Port = Port is > 0 and <= 65535 ? Port : 5899
    };

    private static readonly JsonSerializerOptions Format = new()
    {
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter() }
    };

    public static Options Load(string path)
    {
        try
        {
            if (File.Exists(path) && new FileInfo(path).Length <= 16384)
                return (JsonSerializer.Deserialize<Options>(File.ReadAllBytes(path), Format) ?? new()).Normalize();
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException) { }
        return new();
    }

    public void Save(string path) => Files.AtomicWrite(path, JsonSerializer.SerializeToUtf8Bytes(Normalize(), Format));
}

public static class Files
{
    public static string Home => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Teamspeak6Overlay");
    public static string Settings => Path.Combine(Home, "settings.json");
    public static string Key => Path.Combine(Home, "remote.key");

    public static void AtomicWrite(string path, byte[] content)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
        string temp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            File.WriteAllBytes(temp, content);
            File.Move(temp, path, true);
        }
        finally { if (File.Exists(temp)) File.Delete(temp); }
    }
}
