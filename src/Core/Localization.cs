using System.Globalization;
using System.IO;
using System.Text.Json;

namespace Teamspeak6Overlay.Core;

internal static class L
{
    internal static readonly (string Code, string Name)[] Languages =
    [
        ("zh-CN", "简体中文"), ("zh-TW", "繁體中文"), ("en-US", "English"),
        ("de-DE", "Deutsch"), ("es-ES", "Español"), ("fr-FR", "Français"),
        ("pt-BR", "Português (BR)"), ("ru-RU", "Русский"), ("ko-KR", "한국어")
    ];
    private static readonly string SystemLocale = CultureInfo.InstalledUICulture.Name;
    private static readonly Dictionary<string, Dictionary<string, string>> Texts =
        Languages.ToDictionary(entry => entry.Code, entry => Load(entry.Code));
    private static volatile string current = Resolve("");
    internal static IReadOnlyDictionary<string, string> Items => Texts[current];
    internal static string Current => current;

    private static Dictionary<string, string> Load(string code)
    {
        using var file = typeof(L).Assembly.GetManifestResourceStream($"Lang.{code}.json")
            ?? throw new InvalidDataException(code);
        return JsonSerializer.Deserialize<Dictionary<string, string>>(file)!;
    }

    public static string Valid(string? code) =>
        Languages.FirstOrDefault(x => string.Equals(code, x.Code, StringComparison.OrdinalIgnoreCase)).Code ?? "";

    public static string Resolve(string? code)
    {
        var locale = Valid(code);
        if (locale.Length > 0) return locale;
        string system = CultureInfo.CurrentUICulture.Name is { Length: > 0 } ui ? ui : SystemLocale;
        return FromCulture(system);
    }

    internal static string FromCulture(string system)
    {
        if (system.StartsWith("zh", StringComparison.OrdinalIgnoreCase))
            return system.Contains("Hant", StringComparison.OrdinalIgnoreCase) ||
                system is "zh-TW" or "zh-HK" or "zh-MO" ? "zh-TW" : "zh-CN";
        return Languages.FirstOrDefault(x => x.Code.Split('-')[0].Equals(system.Split('-')[0],
            StringComparison.OrdinalIgnoreCase)).Code ?? "en-US";
    }

    public static void Select(string? code) => current = Resolve(code);
    public static string T(string key, params object[] args)
    {
        string locale = current;
        var format = Texts[locale].GetValueOrDefault(key) ?? Texts["en-US"][key];
        return args.Length == 0 ? format : string.Format(CultureInfo.GetCultureInfo(locale), format, args);
    }
}
