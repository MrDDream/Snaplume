using System.Globalization;
using Avalonia.Media;

namespace Snaplume.Editor;

/// <summary>How a color picked on the screen is copied: the notations of CSS, which every tool reads.</summary>
public enum ColorFormat
{
    /// <summary>#RRGGBB</summary>
    Hex,
    /// <summary>rgb(R, G, B)</summary>
    Rgb,
    /// <summary>hsl(H, S%, L%)</summary>
    Hsl,
}

public static class ColorFormats
{
    /// <summary>Name in settings.json ("hex", "rgb", "hsl").</summary>
    public static string Id(ColorFormat format) => format.ToString().ToLowerInvariant();

    /// <summary>The format of a name in settings.json; hexadecimal for an unknown one.</summary>
    public static ColorFormat FromId(string? id) =>
        Enum.TryParse<ColorFormat>(id, ignoreCase: true, out var format) && Enum.IsDefined(format) ? format : ColorFormat.Hex;

    /// <summary>The color (opaque: the alpha is left out) in the format, the same in every language.</summary>
    public static string Format(Color color, ColorFormat format) => format switch
    {
        ColorFormat.Rgb => FormattableString.Invariant($"rgb({color.R}, {color.G}, {color.B})"),
        ColorFormat.Hsl => Hsl(color),
        _ => FormattableString.Invariant($"#{color.R:X2}{color.G:X2}{color.B:X2}"),
    };

    private static string Hsl(Color color)
    {
        double r = color.R / 255.0, g = color.G / 255.0, b = color.B / 255.0;
        double max = Math.Max(r, Math.Max(g, b)), min = Math.Min(r, Math.Min(g, b));
        double l = (max + min) / 2, d = max - min;
        double h = 0, s = 0;
        if (d > 0)
        {
            s = d / (1 - Math.Abs(2 * l - 1));
            h = max == r ? 60 * (((g - b) / d) % 6) : max == g ? 60 * ((b - r) / d + 2) : 60 * ((r - g) / d + 4);
            if (h < 0) h += 360;
        }
        int hue = (int)Math.Round(h) % 360;
        return string.Create(CultureInfo.InvariantCulture, $"hsl({hue}, {Math.Round(s * 100)}%, {Math.Round(l * 100)}%)");
    }
}

/// <summary>The colors chosen last (color dialog, screen color picker), the most recent first.</summary>
public static class RecentColors
{
    public const int Max = 10;

    /// <summary>The colors of the list stored in the settings ("#RRGGBB"); the entries that are not colors are left out.</summary>
    public static IReadOnlyList<Color> Read(IEnumerable<string>? stored)
    {
        var colors = new List<Color>();
        foreach (var text in stored ?? [])
        {
            if (!HexColor.TryParse(text, out var color)) continue;
            color = Color.FromRgb(color.R, color.G, color.B);
            if (!colors.Contains(color)) colors.Add(color);
            if (colors.Count == Max) break;
        }
        return colors;
    }

    /// <summary>The list with <paramref name="color"/> first (moved there if it was already in), at most <see cref="Max"/>.</summary>
    public static List<string> Add(IEnumerable<string>? stored, Color color)
    {
        var opaque = Color.FromRgb(color.R, color.G, color.B);
        return Read(stored).Where(c => c != opaque).Prepend(opaque).Take(Max)
            .Select(c => ColorFormats.Format(c, ColorFormat.Hex)).ToList();
    }
}
