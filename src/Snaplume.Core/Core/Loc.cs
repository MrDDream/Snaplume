using System.Globalization;
using System.Text.Json;

namespace Snaplume.Core;

/// <summary>
/// Interface strings. Each language is an embedded Languages/&lt;code&gt;.json file of "key": "text";
/// a key missing from a translation falls back to English, then French (the reference language).
/// The language is chosen at startup; changing it takes effect on the next launch.
/// </summary>
public static class Loc
{
    /// <summary>Languages of the interface, with the culture used for dates and numbers.</summary>
    public static readonly IReadOnlyList<(string Code, string Name, string Culture)> Languages = new[]
    {
        ("fr", "Français", "fr-FR"),
        ("en", "English", "en-US"),
        ("de", "Deutsch", "de-DE"),
        ("es", "Español", "es-ES"),
        ("it", "Italiano", "it-IT"),
        // Arabic with the Gregorian calendar (ar-SA would show Hijri dates).
        ("ar", "العربية", "ar-AE"),
    };

    private static Dictionary<string, string> _strings = new();
    private static Dictionary<string, string> _english = new();
    private static Dictionary<string, string> _french = new();

    /// <summary>Code of the active language ("fr", "en"...).</summary>
    public static string Code { get; private set; } = "fr";

    public static CultureInfo Culture { get; private set; } = CultureInfo.GetCultureInfo("fr-FR");

    public static bool IsRightToLeft => Code == "ar";

    /// <param name="code">Language code, or empty for the Windows language (English if not translated).</param>
    public static void Initialize(string? code)
    {
        code = Resolve(code);
        Code = code;
        Culture = CultureInfo.GetCultureInfo(Languages.First(l => l.Code == code).Culture);
        _french = Read("fr");
        _english = Read("en");
        _strings = code switch
        {
            "fr" => _french,
            "en" => _english,
            _ => Read(code),
        };
    }

    /// <summary>
    /// The language a setting stands for: the code itself when Snaplume speaks it, else (empty or unknown) the system
    /// language. "" and "en" are the same language on an English system.
    /// </summary>
    public static string Resolve(string? code) =>
        string.IsNullOrEmpty(code) || Languages.All(l => l.Code != code) ? SystemLanguage : code;

    /// <summary>
    /// A text in another language than the active one, without switching to it (falls back to English, then French):
    /// e.g. the question asking to restart in the newly chosen language.
    /// </summary>
    public static string TextIn(string code, string key)
    {
        code = Resolve(code);
        var strings = code == Code ? _strings : Read(code);
        return strings.TryGetValue(key, out var text) ? text : T(key);
    }

    /// <summary>Windows display language if Snaplume speaks it, else English.</summary>
    private static string SystemLanguage
    {
        get
        {
            var system = CultureInfo.InstalledUICulture.TwoLetterISOLanguageName;
            var current = CultureInfo.CurrentUICulture.TwoLetterISOLanguageName;
            return Languages.Any(l => l.Code == current) ? current
                : Languages.Any(l => l.Code == system) ? system
                : "en";
        }
    }

    /// <summary>
    /// Words of the system: a text may have a "&lt;key&gt;.Linux" variant ("Trash" rather than "Recycle Bin"), used under
    /// Linux when the active language has one; a language that says the same everywhere has none.
    /// </summary>
    public static bool UseLinuxTerms { get; set; } = OperatingSystem.IsLinux();

    /// <summary>The ending of the variants of <see cref="UseLinuxTerms"/>.</summary>
    public const string LinuxSuffix = ".Linux";

    public static string T(string key)
    {
        if (UseLinuxTerms && (_strings.TryGetValue(key + LinuxSuffix, out var variant)
                              || (!_strings.ContainsKey(key) && _english.TryGetValue(key + LinuxSuffix, out variant))))
            return variant;
        return _strings.TryGetValue(key, out var text) || _english.TryGetValue(key, out text) || _french.TryGetValue(key, out text)
            ? text
            : key;
    }

    /// <summary>Text with {0}, {1}... placeholders filled in. A malformed translation is shown as is.</summary>
    public static string T(string key, params object?[] args)
    {
        var text = T(key);
        try
        {
            return string.Format(Culture, text, args);
        }
        catch (FormatException)
        {
            return text;
        }
    }

    /// <summary>
    /// Count with the singular or plural text. French puts 0 in the singular. A language with more forms (Arabic: two,
    /// 3 to 10, 11 to 99) may give them as "&lt;manyKey&gt;#&lt;category&gt;" (see <see cref="PluralCategory"/>);
    /// without one, <paramref name="manyKey"/> is used.
    /// </summary>
    /// <param name="extra">Values of {1}, {2}... ({0} is the count).</param>
    public static string Plural(long count, string oneKey, string manyKey, params object?[] extra)
    {
        var category = PluralCategory(Code, count);
        var key = category == "one" ? oneKey : manyKey;
        // Only from the active language: another language's form would not match its words.
        if (category is not ("one" or "other") && _strings.ContainsKey(manyKey + "#" + category)) key = manyKey + "#" + category;
        return T(key, [count, .. extra]);
    }

    /// <summary>
    /// CLDR plural category of a count, for the languages of Snaplume: "one" and "other", plus in Arabic "zero", "two",
    /// "few" (3 to 10, modulo 100) and "many" (11 to 99, modulo 100).
    /// </summary>
    public static string PluralCategory(string code, long count)
    {
        var n = Math.Abs(count);
        if (code == "ar")
        {
            return n switch
            {
                0 => "zero",
                1 => "one",
                2 => "two",
                _ when n % 100 is >= 3 and <= 10 => "few",
                _ when n % 100 is >= 11 and <= 99 => "many",
                _ => "other",
            };
        }
        return n == 1 || (n == 0 && code == "fr") ? "one" : "other";
    }

    /// <summary>The plural categories a language may give beyond "one" and "other" (as "&lt;key&gt;#&lt;category&gt;").</summary>
    public static IReadOnlySet<string> ExtraPluralCategories(string code) =>
        code == "ar" ? ArabicCategories : NoCategories;

    private static readonly HashSet<string> ArabicCategories = new() { "zero", "two", "few", "many" };
    private static readonly HashSet<string> NoCategories = new();

    private static Dictionary<string, string> Read(string code)
    {
        try
        {
            using var stream = typeof(Loc).Assembly.GetManifestResourceStream($"Snaplume.Languages.{code}.json");
            if (stream != null)
                return JsonSerializer.Deserialize<Dictionary<string, string>>(stream) ?? new();
        }
        catch (Exception ex)
        {
            ErrorLog.Write($"Lecture de la langue {code}", ex);
        }
        return new();
    }
}

