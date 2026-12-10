using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace Snaplume.Core;

/// <summary>
/// Name of the saved captures, from a template such as "Capture_{date}_{time}" (<see cref="AppSettings.FileNameTemplate"/>).
/// Tokens: {date} (2026-12-09), {time} (14-05-32), {year}, {month}, {day}, {counter} (001, 002... after the files already
/// in the folder), {workspace}, {window} (title of the active window), {app} (its program), {width} and {height} (of the
/// capture). Unknown tokens stay as typed; the result is a valid file name on every system.
/// </summary>
/// <param name="Window">Title of the window active when the capture started; empty when unknown (Wayland).</param>
/// <param name="App">Name of its program; empty when unknown.</param>
public sealed record NameContext(string Window = "", string App = "", int Width = 0, int Height = 0);

public static class FileNameTemplate
{
    public const string Default = "Capture_{date}_{time}";
    /// <summary>Tokens offered in the settings, in this order.</summary>
    public static readonly string[] Tokens =
        ["{date}", "{time}", "{year}", "{month}", "{day}", "{counter}", "{workspace}", "{window}", "{app}", "{width}", "{height}"];
    /// <summary>Longest window title or program name put in a name.</summary>
    public const int MaxTokenLength = 60;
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
    public static string Format(string? template, DateTime now, string workspace = "", string? folder = null, NameContext? context = null)
    {
        if (string.IsNullOrWhiteSpace(template)) template = Default;
        context ??= new NameContext();
        string Replace(Match m, string counter) => m.Groups[1].Value.ToLowerInvariant() switch
        {
            "window" => Text(context.Window),
            "app" => Text(context.App),
            "width" => context.Width > 0 ? context.Width.ToString(CultureInfo.InvariantCulture) : Empty,
            "height" => context.Height > 0 ? context.Height.ToString(CultureInfo.InvariantCulture) : Empty,
            "date" => now.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            "time" => now.ToString("HH-mm-ss", CultureInfo.InvariantCulture),
            "year" => now.ToString("yyyy", CultureInfo.InvariantCulture),
            "month" => now.ToString("MM", CultureInfo.InvariantCulture),
            "day" => now.ToString("dd", CultureInfo.InvariantCulture),
            "workspace" => workspace,
            "counter" => counter,
            _ => m.Value,
        };

        if (!HasCounter(template)) return Finish(DropEmpty(TokenPattern.Replace(template, m => Replace(m, ""))));
        // The name with a marker in place of the counter tells where the number sits in the existing files; it is
        // shortened around the marker, so a long name never loses its number.
        const string marker = "\u0001";
        var shape = Finish(DropEmpty(TokenPattern.Replace(template, m => Replace(m, marker))), keep: marker[0]);
        int next = NextCounter(shape, marker, folder);
        return shape.Replace(marker, next.ToString("000", CultureInfo.InvariantCulture), StringComparison.Ordinal);
    }

    /// <summary>
    /// A name typed by the user (rename, import) made safe: no leading dot (the file would be hidden, and left out of the
    /// gallery), no trailing dot or space, at most <see cref="MaxLength"/> characters, never cut inside a character.
    /// </summary>
    public static string Clip(string name) => Finish(name);

    /// <summary>True when the name needs the active window (read at the start of a capture only then).</summary>
    public static bool UsesWindow(string? template) => template != null && TokenPattern.Matches(template)
        .Any(m => m.Groups[1].Value.ToLowerInvariant() is "window" or "app");

    /// <summary>Stands for a token with nothing to say: it goes, with one separator next to it.</summary>
    private const string Empty = "\u0002";
    private static readonly Regex EmptyToken = new(@"([ _\-.])?\u0002+([ _\-.])?", RegexOptions.CultureInvariant);
    private static readonly Regex Separators = new(@"^[ _\-.]+|[ _\-.]+$", RegexOptions.CultureInvariant);

    private static string DropEmpty(string name)
    {
        if (!name.Contains(Empty, StringComparison.Ordinal)) return name;
        name = EmptyToken.Replace(name, m => m.Groups[1].Success && m.Groups[2].Success ? m.Groups[1].Value : "");
        return Separators.Replace(name, "");
    }

    /// <summary>A window title or program name: one line, at most <see cref="MaxTokenLength"/> characters.</summary>
    private static string Text(string value)
    {
        var line = string.Join(' ', value.Split((char[])['\r', '\n', '\t'], StringSplitOptions.RemoveEmptyEntries)).Trim();
        return line.Length == 0 ? Empty : Shorten(line, MaxTokenLength).Trim();
    }

    public static bool HasCounter(string template) =>
        TokenPattern.Matches(template).Any(m => m.Groups[1].Value.Equals("counter", StringComparison.OrdinalIgnoreCase));

    private static string Finish(string name, char keep = '\0')
    {
        var builder = new StringBuilder(name.Length);
        foreach (var c in name) builder.Append(c == keep ? c : FileOps.SanitizeFileName(c.ToString()));
        // A leading dot hides the file (and the gallery leaves it out); trailing dots and spaces are dropped by Windows.
        var result = Tidy(builder.ToString());
        if (result.Length > MaxLength)
        {
            int at = keep == '\0' ? -1 : result.IndexOf(keep);
            if (at < 0)
            {
                result = Tidy(Shorten(result, MaxLength));
            }
            else
            {
                // The marker becomes a number of 3 digits or more: keep it, and shorten what is before it first.
                int budget = MaxLength - 2;
                string before = result[..at], after = result[(at + 1)..];
                after = Shorten(after, Math.Max(0, budget - 1 - Math.Min(before.Length, budget / 2)));
                before = Shorten(before, Math.Max(0, budget - 1 - after.Length));
                result = Tidy(before + keep + after);
            }
        }
        return result.Length == 0 ? FallbackName : result;
    }

    private static string Tidy(string name)
    {
        static bool Loose(char c) => c == '.' || char.IsWhiteSpace(c);
        int start = 0, end = name.Length;
        while (start < end && Loose(name[start])) start++;
        while (end > start && Loose(name[end - 1])) end--;
        return name[start..end];
    }

    /// <summary>The first whole characters (emoji and accents included) that fit in <paramref name="length"/> UTF-16 units.</summary>
    private static string Shorten(string text, int length)
    {
        if (text.Length <= length) return text;
        int end = 0;
        var elements = StringInfo.GetTextElementEnumerator(text);
        while (elements.MoveNext())
        {
            int next = elements.ElementIndex + ((string)elements.Current).Length;
            if (next > length) break;
            end = next;
        }
        return text[..end];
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
