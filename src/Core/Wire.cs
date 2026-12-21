using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Teamspeak6Overlay.Core;

public static partial class Wire
{
    public const string Identifier = "local.ts.channelhud";

    public static byte[] Authenticate(string key) => JsonSerializer.SerializeToUtf8Bytes(new
    {
        type = "auth",
        payload = new
        {
            identifier = Identifier,
            version = "2.0.0",
            name = "Teamspeak6Overlay",
            description = L.T("AppDescription"),
            content = new { apiKey = key }
        }
    });

    public static JsonElement Field(this JsonElement json, string key) =>
        json.ValueKind == JsonValueKind.Object && json.TryGetProperty(key, out var v) ? v : default;

    public static string Str(this JsonElement json, string key) =>
        json.Field(key) is { ValueKind: JsonValueKind.String } v ? v.GetString()! : "";

    public static ulong? Id(this JsonElement json, string key)
    {
        var v = json.Field(key);
        if (v.ValueKind == JsonValueKind.Number && v.TryGetUInt64(out ulong id)) return id;
        return v.ValueKind == JsonValueKind.String &&
            ulong.TryParse(v.GetString(), NumberStyles.None, CultureInfo.InvariantCulture, out id) ? id : null;
    }

    public static bool? AsFlag(this JsonElement v) => v.ValueKind switch
    {
        JsonValueKind.True => true,
        JsonValueKind.False => false,
        JsonValueKind.Number when v.TryGetInt32(out int n) => n != 0,
        JsonValueKind.String when bool.TryParse(v.GetString(), out bool b) => b,
        JsonValueKind.String when int.TryParse(v.GetString(), out int i) => i != 0,
        _ => null
    };

    // TeamSpeak's numeric state 2 means speech detected with the microphone disabled.
    public static bool? Talking(this JsonElement v) => v.ValueKind switch
    {
        JsonValueKind.Number when v.TryGetInt32(out int n) => n == 1,
        JsonValueKind.String when int.TryParse(v.GetString(), out int n) => n == 1,
        _ => v.AsFlag()
    };

    public static IEnumerable<JsonElement> Values(this JsonElement v)
    {
        if (v.ValueKind == JsonValueKind.Array)
            foreach (var item in v.EnumerateArray()) yield return item;
        else if (v.ValueKind == JsonValueKind.Object)
            foreach (var item in v.EnumerateObject()) yield return item.Value;
    }

    // Keep user-provided text as plain, bounded, single-line content. Never open rich links.
    public static string Label(string? value, int max = 64)
    {
        if (string.IsNullOrWhiteSpace(value)) return "";
        var result = new StringBuilder(Math.Min(value.Length, max));
        bool space = false;
        foreach (var ch in value.EnumerateRunes())
        {
            if (Rune.IsControl(ch) || Rune.IsWhiteSpace(ch))
            {
                space = result.Length > 0;
                continue;
            }
            if (ch.Value is >= 0x202a and <= 0x202e or >= 0x2066 and <= 0x2069 or 0x200e or 0x200f) continue;
            if (result.Length + ch.Utf16SequenceLength + (space ? 1 : 0) > max)
            {
                result.Append('…');
                break;
            }
            if (space) result.Append(' ');
            result.Append(ch);
            space = false;
        }
        return result.ToString();
    }

    [GeneratedRegex(@"\[/?(?:url|img|b|i|u|s|color|size|font|client|channel|list|quote|code)(?:=[^\]\r\n]{0,512})?\]",
        RegexOptions.CultureInvariant | RegexOptions.IgnoreCase | RegexOptions.NonBacktracking)]
    private static partial Regex Tags();

    public static string PlainMessage(string content)
    {
        if (content.Length > 16384) content = content[..16384] + "…";
        return Label(Tags().Replace(content, ""), 2048);
    }
}
