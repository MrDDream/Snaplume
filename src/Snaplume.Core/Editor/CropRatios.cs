using Avalonia;
using Snaplume.Core;

namespace Snaplume.Editor;

/// <summary>The ratios offered by the Crop tool, named as in settings.json, and the area dragged with one of them.</summary>
public static class CropRatios
{
    /// <summary>"original" is the ratio of the image being edited; free first, the user's last (<see cref="AppSettings.CustomRatios"/>).</summary>
    public static (string Name, int Width, int Height)[] All => AllWith(AppServices.Settings.CustomRatios);

    public static (string Name, int Width, int Height)[] AllWith(string? customRatios) => Capturing.CustomRatios.With(BuiltIn, customRatios);

    private static readonly (string Name, int Width, int Height)[] BuiltIn =
    [
        ("free", 0, 0),
        ("original", 0, 0),
        ("16:9", 16, 9),
        ("4:3", 4, 3),
        ("1:1", 1, 1),
        ("9:16", 9, 16),
    ];

    /// <summary>Index in <see cref="All"/> of a name of settings.json; free for an unknown one.</summary>
    public static int Index(string? name) => Index(name, All);

    public static int Index(string? name, (string Name, int Width, int Height)[] ratios) =>
        Math.Max(0, Array.FindIndex(ratios, r => r.Name == name?.Trim()));

    /// <summary>
    /// Width / height of a ratio for an image of this size: null for free, unless <paramref name="keepImageRatio"/>
    /// (Shift held), which then keeps the ratio of the image.
    /// </summary>
    public static double? Aspect(string? name, double imageWidth, double imageHeight, bool keepImageRatio = false)
    {
        var all = All;
        var ratio = all[Index(name, all)];
        if (ratio.Width > 0) return (double)ratio.Width / ratio.Height;
        if (ratio.Name == "original" || keepImageRatio)
            return imageWidth > 0 && imageHeight > 0 ? imageWidth / imageHeight : null;
        return null;
    }

    /// <summary>
    /// The area dragged from <paramref name="start"/> to <paramref name="end"/> with the ratio <paramref name="aspect"/>
    /// (width / height): the side that falls short is lengthened in the direction of the drag, then both are shortened
    /// when the area would leave <paramref name="bounds"/>.
    /// </summary>
    public static Rect Constrain(Point start, Point end, double aspect, Rect bounds)
    {
        double dx = end.X - start.X, dy = end.Y - start.Y;
        double w = Math.Abs(dx), h = Math.Abs(dy);
        if (w == 0 && h == 0) return new Rect(start, start);
        if (h == 0 || w / h > aspect) h = w / aspect;
        else w = h * aspect;
        double roomX = Math.Max(0, dx >= 0 ? bounds.Right - start.X : start.X - bounds.X);
        double roomY = Math.Max(0, dy >= 0 ? bounds.Bottom - start.Y : start.Y - bounds.Y);
        if (w > roomX)
        {
            w = roomX;
            h = w / aspect;
        }
        if (h > roomY)
        {
            h = roomY;
            w = h * aspect;
        }
        return new Rect(dx >= 0 ? start.X : start.X - w, dy >= 0 ? start.Y : start.Y - h, w, h);
    }
}
