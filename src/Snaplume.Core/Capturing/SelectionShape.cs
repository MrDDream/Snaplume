using System.Globalization;
using Snaplume.Core;

namespace Snaplume.Capturing;

/// <summary>
/// Constraints of the area selection: a ratio kept while dragging (R) or a fixed size that follows the mouse (S).
/// Pure functions, in pixels of the desktop image.
/// </summary>
public static class SelectionShape
{
    /// <summary>The ratios R walks through, free first, then the user's (<see cref="AppSettings.CustomRatios"/>); named as in settings.json.</summary>
    public static (string Name, int Width, int Height)[] Ratios => RatiosWith(AppServices.Settings.CustomRatios);

    /// <summary>The ratios R walks through with these custom ratios.</summary>
    public static (string Name, int Width, int Height)[] RatiosWith(string? customRatios) => CustomRatios.With(BuiltIn, customRatios);

    private static readonly (string Name, int Width, int Height)[] BuiltIn =
    [
        ("free", 0, 0),
        ("16:9", 16, 9),
        ("4:3", 4, 3),
        ("1:1", 1, 1),
    ];

    /// <summary>Largest side of a fixed size (larger than any desktop).</summary>
    public const int MaxSide = 32_000;

    /// <summary>Index in <see cref="Ratios"/> of a name of settings.json; free for an unknown one.</summary>
    public static int RatioIndex(string? name) => RatioIndex(name, Ratios);

    public static int RatioIndex(string? name, (string Name, int Width, int Height)[] ratios) =>
        Math.Max(0, Array.FindIndex(ratios, r => r.Name == name?.Trim()));

    /// <summary>
    /// "800x600", "800 x 600", "800×600" or "800*600" (and "800X600"); null when it is not two sizes of at least 2 pixels.
    /// </summary>
    public static (int Width, int Height)? ParseSize(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return null;
        var parts = text.Split(['x', 'X', '×', '*'], StringSplitOptions.TrimEntries);
        if (parts.Length != 2) return null;
        if (!int.TryParse(parts[0], NumberStyles.None, CultureInfo.InvariantCulture, out int w)
            || !int.TryParse(parts[1], NumberStyles.None, CultureInfo.InvariantCulture, out int h)) return null;
        return w is >= 2 and <= MaxSide && h is >= 2 and <= MaxSide ? (w, h) : null;
    }

    public static string FormatSize((int Width, int Height) size) => FormattableString.Invariant($"{size.Width}x{size.Height}");

    /// <summary>
    /// The area dragged from (<paramref name="sx"/>, <paramref name="sy"/>) to (<paramref name="x"/>, <paramref name="y"/>),
    /// both included, made of ratio <paramref name="rw"/>:<paramref name="rh"/>: the side that falls short is lengthened
    /// in the direction of the drag, then both are shortened when the area would leave <paramref name="bounds"/>.
    /// </summary>
    public static PixelRect Constrain(int sx, int sy, int x, int y, int rw, int rh, PixelRect bounds)
    {
        int dx = x - sx, dy = y - sy;
        double ratio = (double)rw / rh;
        double w = Math.Abs(dx) + 1, h = Math.Abs(dy) + 1;
        if (w / h > ratio) h = w / ratio;
        else w = h * ratio;
        // Room from the start point to the edge, in the direction of the drag.
        double roomX = dx >= 0 ? bounds.Right - sx : sx - bounds.X + 1;
        double roomY = dy >= 0 ? bounds.Bottom - sy : sy - bounds.Y + 1;
        if (w > roomX)
        {
            w = roomX;
            h = w / ratio;
        }
        if (h > roomY)
        {
            h = roomY;
            w = h * ratio;
        }
        int width = Math.Max(1, (int)Math.Round(w)), height = Math.Max(1, (int)Math.Round(h));
        return new PixelRect(dx >= 0 ? sx : sx - width + 1, dy >= 0 ? sy : sy - height + 1, width, height);
    }

    /// <summary>
    /// An area of a fixed size centered on (<paramref name="x"/>, <paramref name="y"/>), moved inside
    /// <paramref name="monitor"/> (or, larger than it, inside <paramref name="bounds"/>: the whole desktop).
    /// </summary>
    public static PixelRect Fixed(int x, int y, (int Width, int Height) size, PixelRect monitor, PixelRect bounds)
    {
        int w = Math.Min(size.Width, bounds.Width), h = Math.Min(size.Height, bounds.Height);
        var inside = w <= monitor.Width && h <= monitor.Height ? monitor : bounds;
        int left = Math.Clamp(x - w / 2, inside.X, inside.Right - w);
        int top = Math.Clamp(y - h / 2, inside.Y, inside.Bottom - h);
        return new PixelRect(left, top, w, h);
    }
}
