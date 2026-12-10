using System.Globalization;
using System.Text.RegularExpressions;
using Snaplume.Core;

namespace Snaplume.Capturing;

/// <summary>
/// The ratios the user adds (<see cref="AppSettings.CustomRatios"/>, such as "9:16, 3:2, 21:9") to those of the selection
/// (R) and of the Crop tool. Pure functions.
/// </summary>
public static class CustomRatios
{
    public const int MaxCount = 8;
    public const int MaxTerm = 100;

    private static readonly Regex Term = new(@"^\s*(\d{1,3})\s*[:/]\s*(\d{1,3})\s*$", RegexOptions.CultureInvariant);
    private static readonly object Gate = new();
    private static readonly Dictionary<((string, int, int)[] BuiltIn, string Text), (string Name, int Width, int Height)[]> Cache = new();

    /// <summary>
    /// The valid ratios of a list separated by commas or semicolons ("9:16" or "9/16", each term from 1 to
    /// <see cref="MaxTerm"/>), in order, without the same ratio twice (3:2 and 6:4 are one), at most <see cref="MaxCount"/>.
    /// </summary>
    public static List<(int Width, int Height)> Parse(string? text)
    {
        var result = new List<(int Width, int Height)>();
        if (string.IsNullOrWhiteSpace(text)) return result;
        foreach (var part in text.Split([',', ';'], StringSplitOptions.RemoveEmptyEntries))
        {
            var match = Term.Match(part);
            if (!match.Success) continue;
            int w = int.Parse(match.Groups[1].Value, CultureInfo.InvariantCulture), h = int.Parse(match.Groups[2].Value, CultureInfo.InvariantCulture);
            if (w is < 1 or > MaxTerm || h is < 1 or > MaxTerm) continue;
            if (result.Any(r => r.Width * h == r.Height * w)) continue;
            result.Add((w, h));
            if (result.Count == MaxCount) break;
        }
        return result;
    }

    /// <summary>The list as written back in the settings: "9:16, 3:2".</summary>
    public static string Format(IEnumerable<(int Width, int Height)> ratios) =>
        string.Join(", ", ratios.Select(r => Name(r.Width, r.Height)));

    public static string Name(int width, int height) =>
        width.ToString(CultureInfo.InvariantCulture) + ":" + height.ToString(CultureInfo.InvariantCulture);

    /// <summary><paramref name="builtIn"/> followed by the custom ratios it does not have yet (the same list for the same text).</summary>
    public static (string Name, int Width, int Height)[] With((string Name, int Width, int Height)[] builtIn, string? text)
    {
        text ??= "";
        lock (Gate)
        {
            if (Cache.TryGetValue((builtIn, text), out var known)) return known;
            var list = builtIn.ToList();
            foreach (var (w, h) in Parse(text))
            {
                if (!list.Any(r => r.Width > 0 && r.Width * h == r.Height * w)) list.Add((Name(w, h), w, h));
            }
            var result = list.ToArray();
            // A few texts at most in a session (each edit of the settings): no need to forget them.
            if (Cache.Count > 64) Cache.Clear();
            Cache[(builtIn, text)] = result;
            return result;
        }
    }
}
