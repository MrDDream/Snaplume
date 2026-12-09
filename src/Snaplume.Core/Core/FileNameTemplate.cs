using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace Snaplume.Core;

/// <summary>
/// Name of the saved captures, from a template such as "Capture_{date}_{time}" (<see cref="AppSettings.FileNameTemplate"/>).
/// Tokens: {date} (2026-12-09), {time} (14-05-32), {year}, {month}, {day}, {counter} (001, 002... after the files already
/// in the folder) and {workspace}. Unknown tokens stay as typed; the result is a valid file name on every system.
/// </summary>
public static class FileNameTemplate
{
    public const string Default = "Capture_{date}_{time}";
    /// <summary>Tokens offered in the settings, in this order.</summary>
    public static readonly string[] Tokens = ["{date}", "{time}", "{year}", "{month}", "{day}", "{counter}", "{workspace}"];
    /// <summary>Longest base name kept (without the extension): leaves room for the folder within the Windows path limit.</summary>
    public const int MaxLength = 120;
    private const string FallbackName = "Capture";

    private static readonly Regex TokenPattern = new(@"\{([a-z]+)\}", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    /// <summary>The template of the settings written before templates existed: their prefix followed by the date and time.</summary>
    public static string FromLegacyPrefix(string prefix) => prefix + "{date}_{time}";

    /// <summary>
    /// The base name (without extension) for a capture taken at <paramref name="now"/> in <paramref name="workspace"/>.
    /// {counter} continues the numbering of the files of <paramref name="folder"/> (any extension); without a folder it is 001.
    /// </summary>
    public static string Format(string? template, DateTime now, string workspace = "", string? folder = null)
    {
        if (string.IsNullOrWhiteSpace(template)) template = Default;
        string Replace(Match m, string counter) => m.Groups[1].Value.ToLowerInvariant() switch
        {
            "date" => now.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            "time" => now.ToString("HH-mm-ss", CultureInfo.InvariantCulture),
            "year" => now.ToString("yyyy", CultureInfo.InvariantCulture),
            "month" => now.ToString("MM", CultureInfo.InvariantCulture),
            "day" => now.ToString("dd", CultureInfo.InvariantCulture),
            "workspace" => workspace,
            "counter" => counter,
            _ => m.Value,
        };

        string Build(string counter) => Finish(TokenPattern.Replace(template, m => Replace(m, counter)));

        if (!HasCounter(template)) return Build("");
        // The name with a marker in place of the counter tells where the number sits in the existing files.
        const string marker = "\u0001";
        var shape = TokenPattern.Replace(template, m => Replace(m, marker));
        int next = NextCounter(Finish(shape, keep: marker[0]), marker, folder);
        return Build(next.ToString("000", CultureInfo.InvariantCulture));
    }

    public static bool HasCounter(string template) =>
        TokenPattern.Matches(template).Any(m => m.Groups[1].Value.Equals("counter", StringComparison.OrdinalIgnoreCase));

    private static string Finish(string name, char keep = '\0')
    {
        var builder = new StringBuilder(name.Length);
        foreach (var c in name) builder.Append(c == keep ? c : FileOps.SanitizeFileName(c.ToString()));
        // Trailing dots and spaces are dropped by Windows.
        var result = builder.ToString().Trim().TrimEnd('.');
        if (result.Length > MaxLength) result = result[..MaxLength].TrimEnd().TrimEnd('.');
        return result.Length == 0 ? FallbackName : result;
    }

    private static int NextCounter(string shape, string marker, string? folder)
    {
        if (folder is null || !Directory.Exists(folder)) return 1;
        int markerAt = shape.IndexOf(marker, StringComparison.Ordinal);
        if (markerAt < 0) return 1;
        var pattern = new Regex(
            "^" + Regex.Escape(shape[..markerAt]) + @"(\d+)" + Regex.Escape(shape[(markerAt + 1)..]).Replace(Regex.Escape(marker), @"\d+") + @"(_\d+)?\.[^.]+$",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        int max = 0;
        try
        {
            foreach (var file in Directory.EnumerateFiles(folder))
            {
                var match = pattern.Match(Path.GetFileName(file));
                if (match.Success && int.TryParse(match.Groups[1].Value, NumberStyles.None, CultureInfo.InvariantCulture, out var n))
                    max = Math.Max(max, n);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            ErrorLog.Write("Numérotation des captures", ex);
        }
        return max + 1;
    }
}
