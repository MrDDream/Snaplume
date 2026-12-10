using System.Globalization;
using Avalonia;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Media.Immutable;
using Snaplume.Core;

namespace Snaplume.Imaging;

/// <summary>Where the watermark is put on the image.</summary>
public enum WatermarkPosition
{
    BottomRight,
    BottomLeft,
    TopRight,
    TopLeft,
    Center,
}

/// <summary>
/// A text or a picture (a logo) drawn on the captures that leave Snaplume: saved, copied, exported, printed. Its size
/// and margin follow the shorter side of the image, so that it looks the same on a small capture and a big one.
/// Kept in the sidecar of a capture, whose base image stays without it: saving again never adds it twice.
/// </summary>
public sealed record Watermark
{
    public const double MinSize = 1, MaxSize = 30, MaxMargin = 20;

    public string Text { get; init; } = "";
    /// <summary>A picture drawn instead of the text, when set (PNG with transparency for a logo).</summary>
    public string? ImagePath { get; init; }
    public WatermarkPosition Position { get; init; } = WatermarkPosition.BottomRight;
    /// <summary>Height of the text or of the picture, in percent of the shorter side of the image.</summary>
    public double Size { get; init; } = 4;
    /// <summary>From the edges of the image, in percent of its shorter side.</summary>
    public double Margin { get; init; } = 2;
    public double Opacity { get; init; } = 0.6;
    /// <summary>Color of the text (a dark outline keeps it readable on any background).</summary>
    public Color Color { get; init; } = Colors.White;

    public bool IsImage => !string.IsNullOrWhiteSpace(ImagePath);

    public bool IsValid() =>
        Enum.IsDefined(Position) && double.IsFinite(Size) && Size is >= MinSize and <= MaxSize
        && double.IsFinite(Margin) && Margin is >= 0 and <= MaxMargin
        && double.IsFinite(Opacity) && Opacity is > 0 and <= 1
        && (IsImage || !string.IsNullOrWhiteSpace(Text)) && (Text?.Length ?? 0) <= 200
        && (!IsImage || IsSafeImagePath(ImagePath));

    /// <summary>Largest picture file read for a watermark.</summary>
    public const long MaxImageBytes = 50L * 1024 * 1024;

    /// <summary>
    /// A picture a watermark may load: a full local path to an image file. Never a network path ("\\server\share",
    /// "//server"), which a capture folder received from someone else could use to make Snaplume contact a server.
    /// </summary>
    public static bool IsSafeImagePath(string? path)
    {
        if (string.IsNullOrWhiteSpace(path) || path.Length > 1024 || path.Any(char.IsControl)) return false;
        if (path.StartsWith(@"\\", StringComparison.Ordinal) || path.StartsWith("//", StringComparison.Ordinal)
            || path.StartsWith(@"\??\", StringComparison.Ordinal) || path.Contains("://", StringComparison.Ordinal))
            return false;
        try
        {
            return Path.IsPathFullyQualified(path) && ImageIO.IsImage(path);
        }
        catch (ArgumentException)
        {
            return false;
        }
    }

    public static string PositionId(WatermarkPosition position) => position switch
    {
        WatermarkPosition.BottomLeft => "bottom-left",
        WatermarkPosition.TopRight => "top-right",
        WatermarkPosition.TopLeft => "top-left",
        WatermarkPosition.Center => "center",
        _ => "bottom-right",
    };

    public static WatermarkPosition PositionFromId(string? id) =>
        Enum.GetValues<WatermarkPosition>().FirstOrDefault(p => string.Equals(PositionId(p), id?.Trim(), StringComparison.OrdinalIgnoreCase));

    /// <summary>
    /// Place of a mark of this size on an image of this size: in the corner (or the center) chosen, at the margin from
    /// the edges, and never outside the image.
    /// </summary>
    public Rect Place(Size mark, int width, int height)
    {
        double margin = Margin / 100 * Math.Min(width, height);
        double x = Position switch
        {
            WatermarkPosition.BottomLeft or WatermarkPosition.TopLeft => margin,
            WatermarkPosition.Center => (width - mark.Width) / 2,
            _ => width - margin - mark.Width,
        };
        double y = Position switch
        {
            WatermarkPosition.TopLeft or WatermarkPosition.TopRight => margin,
            WatermarkPosition.Center => (height - mark.Height) / 2,
            _ => height - margin - mark.Height,
        };
        return new Rect(Math.Max(0, Math.Min(x, width - mark.Width)), Math.Max(0, Math.Min(y, height - mark.Height)), mark.Width, mark.Height);
    }
}

/// <summary>Draws a <see cref="Watermark"/> on an image (Avalonia: the text is shaped as on screen, Arabic included).</summary>
public static class WatermarkRenderer
{
    /// <summary>The last picture used as a watermark, read again only when its file changed.</summary>
    private static (string Path, DateTime Written, PixelBuffer Image)? _picture;
    private static readonly object PictureLock = new();

    /// <summary>
    /// A copy of <paramref name="image"/> with the watermark drawn on it; <paramref name="image"/> itself when the
    /// watermark cannot be drawn (its picture is missing or unreadable: written in the log).
    /// </summary>
    public static PixelBuffer Apply(PixelBuffer image, Watermark watermark)
    {
        if (!watermark.IsValid()) return image;
        PixelBuffer? picture = null;
        if (watermark.IsImage)
        {
            picture = Picture(watermark.ImagePath!);
            if (picture == null) return image;
        }
        int width = image.Width, height = image.Height;
        double side = Math.Max(1, Math.Min(width, height) * watermark.Size / 100);
        using var source = AvaloniaImages.ToBitmap(image);
        using var target = new RenderTargetBitmap(new PixelSize(width, height), AvaloniaImages.Dpi);
        using (var dc = target.CreateDrawingContext())
        {
            dc.DrawImage(source, new Rect(0, 0, width, height));
            using (dc.PushOpacity(Math.Clamp(watermark.Opacity, 0, 1)))
            {
                if (picture != null)
                {
                    using var mark = AvaloniaImages.ToBitmap(picture);
                    double scale = side / picture.Height;
                    var size = new Size(picture.Width * scale, side);
                    // A wide logo stays within the image.
                    if (size.Width > width) size = new Size(width, width / (double)picture.Width * picture.Height);
                    dc.DrawImage(mark, watermark.Place(size, width, height));
                }
                else
                {
                    DrawText(dc, watermark, side, width, height);
                }
            }
        }
        return AvaloniaImages.ToPixelBuffer(target);
    }

    private static void DrawText(DrawingContext dc, Watermark watermark, double height, int width, int imageHeight)
    {
        // The font size that gives this height to a line of text.
        var typeface = new Typeface(FontFamily.Default, FontStyle.Normal, FontWeight.SemiBold);
        double fontSize = Math.Max(4, height / 1.25);
        var brush = new ImmutableSolidColorBrush(watermark.Color);
        // As in the text annotations: an Arabic text with digits or Latin words keeps its order.
        var direction = Editor.TextAnnotation.DirectionOf(watermark.Text);
        var text = new FormattedText(watermark.Text.Trim(), CultureInfo.CurrentUICulture, direction, typeface, fontSize, brush);
        // A long text is made smaller to fit.
        if (text.Width > width * 0.9)
        {
            fontSize = Math.Max(4, fontSize * width * 0.9 / text.Width);
            text = new FormattedText(watermark.Text.Trim(), CultureInfo.CurrentUICulture, direction, typeface, fontSize, brush);
        }
        var place = watermark.Place(new Size(text.WidthIncludingTrailingWhitespace, text.Height), width, imageHeight);
        var geometry = text.BuildGeometry(place.TopLeft);
        if (geometry == null) return;
        // Light text gets a dark outline, dark text a light one.
        bool light = watermark.Color.R * 0.299 + watermark.Color.G * 0.587 + watermark.Color.B * 0.114 > 140;
        var outline = new ImmutablePen(
            new ImmutableSolidColorBrush(light ? Color.FromArgb(150, 0, 0, 0) : Color.FromArgb(150, 255, 255, 255)),
            Math.Max(1, fontSize / 12), lineJoin: PenLineJoin.Round);
        dc.DrawGeometry(null, outline, geometry);
        dc.DrawGeometry(brush, null, geometry);
    }

    private static PixelBuffer? Picture(string path)
    {
        try
        {
            var written = File.GetLastWriteTimeUtc(path);
            lock (PictureLock)
            {
                if (_picture is { } cached && cached.Path == path && cached.Written == written) return cached.Image;
            }
            if (!Watermark.IsSafeImagePath(path) || (File.Exists(path) && new FileInfo(path).Length > Watermark.MaxImageBytes))
            {
                ErrorLog.Write("Image du filigrane", $"{path} : refusée (chemin réseau, relatif ou fichier trop grand)");
                return null;
            }
            if (!File.Exists(path)) throw new FileNotFoundException(path);
            var image = ImageIO.Load(path);
            lock (PictureLock) _picture = (path, written, image);
            return image;
        }
        catch (Exception ex)
        {
            ErrorLog.Write("Image du filigrane", ex);
            return null;
        }
    }
}
