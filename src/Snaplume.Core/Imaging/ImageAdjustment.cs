using Avalonia;

namespace Snaplume.Imaging;

/// <summary>
/// A change of the colors of the pixels: brightness and contrast (-100 to 100, 0 for none), black and white,
/// negative. Applied through a table of 256 values per channel, the alpha untouched.
/// </summary>
public sealed record ImageAdjustment
{
    public const double Min = -100, Max = 100;

    public static readonly ImageAdjustment None = new();

    public double Brightness { get; init; }
    public double Contrast { get; init; }
    /// <summary>Shades of gray, from the luminance of the pixel (before brightness and contrast).</summary>
    public bool Grayscale { get; init; }
    /// <summary>The negative, after the rest.</summary>
    public bool Invert { get; init; }

    public bool IsNone => Math.Abs(Brightness) < 0.5 && Math.Abs(Contrast) < 0.5 && !Grayscale && !Invert;

    /// <summary>Output of each value 0-255 of a channel.</summary>
    public byte[] Table()
    {
        double brightness = Math.Clamp(Brightness, Min, Max) * 1.28;
        double contrast = Math.Clamp(Contrast, Min, Max) / 100;
        // From flat gray (-100) to three times the contrast (100).
        double factor = contrast >= 0 ? 1 + 2 * contrast : 1 + contrast;
        var table = new byte[256];
        for (int v = 0; v < 256; v++)
        {
            double value = (v - 127.5) * factor + 127.5 + brightness;
            int result = (int)Math.Round(Math.Clamp(value, 0, 255));
            table[v] = (byte)(Invert ? 255 - result : result);
        }
        return table;
    }

    /// <summary>
    /// A copy of <paramref name="source"/> with the pixels of <paramref name="area"/> (the whole image when null)
    /// adjusted. The area is clamped to the image.
    /// </summary>
    public PixelBuffer Apply(PixelBuffer source, PixelRect? area = null)
    {
        var result = new PixelBuffer(source.Width, source.Height, (byte[])source.Pixels.Clone());
        var bounds = new PixelRect(0, 0, source.Width, source.Height);
        var r = area is { } a ? a.Intersect(bounds) : bounds;
        if (r.Width <= 0 || r.Height <= 0 || IsNone) return result;
        var table = Table();
        var pixels = result.Pixels;
        int stride = result.Stride;
        // Rows apart: a big image is adjusted on all the cores.
        Parallel.For(r.Y, r.Bottom, y =>
        {
            int start = y * stride + r.X * 4, end = start + r.Width * 4;
            for (int i = start; i < end; i += 4)
            {
                if (Grayscale)
                {
                    // BGRA; Rec. 601 luminance.
                    byte gray = (byte)Math.Round(0.114 * pixels[i] + 0.587 * pixels[i + 1] + 0.299 * pixels[i + 2]);
                    pixels[i] = pixels[i + 1] = pixels[i + 2] = table[gray];
                }
                else
                {
                    pixels[i] = table[pixels[i]];
                    pixels[i + 1] = table[pixels[i + 1]];
                    pixels[i + 2] = table[pixels[i + 2]];
                }
            }
        });
        return result;
    }
}
