using System.Runtime.InteropServices;

namespace Snaplume.Imaging;

/// <summary>
/// "Trim edges": the margins of one plain color around an image (a window on a uniform background, a diagram with
/// white space around it). The color is the one of the top left pixel.
/// </summary>
public static class AutoTrim
{
    /// <summary>How far, per channel (alpha included), a pixel may be from the margin color and still be margin.</summary>
    public const int DefaultTolerance = 12;

    /// <summary>
    /// The smallest area holding every pixel that is not of the margin color, as (x, y, width, height); null when there
    /// is no margin to remove, or when the whole image is of that color.
    /// </summary>
    public static (int X, int Y, int Width, int Height)? Bounds(PixelBuffer image, int tolerance = DefaultTolerance)
    {
        tolerance = Math.Clamp(tolerance, 0, 255);
        int width = image.Width, height = image.Height;
        var pixels = MemoryMarshal.Cast<byte, uint>(image.Pixels.AsSpan(0, image.Stride * height));
        uint margin = pixels[0];
        // First and last column that is not margin, per row (-1: the row is all margin). Rows are read in parallel.
        var first = new int[height];
        var last = new int[height];
        var source = image.Pixels;
        Parallel.For(0, height, y =>
        {
            var row = MemoryMarshal.Cast<byte, uint>(source.AsSpan(y * width * 4, width * 4));
            int left = -1, right = -1;
            for (int x = 0; x < width; x++)
            {
                if (Near(row[x], margin, tolerance)) continue;
                left = x;
                break;
            }
            if (left >= 0)
            {
                for (int x = width - 1; x >= left; x--)
                {
                    if (Near(row[x], margin, tolerance)) continue;
                    right = x;
                    break;
                }
            }
            first[y] = left;
            last[y] = right;
        });

        int top = Array.FindIndex(first, x => x >= 0);
        if (top < 0) return null;
        int bottom = Array.FindLastIndex(first, x => x >= 0);
        int minX = int.MaxValue, maxX = -1;
        for (int y = top; y <= bottom; y++)
        {
            if (first[y] < 0) continue;
            minX = Math.Min(minX, first[y]);
            maxX = Math.Max(maxX, last[y]);
        }
        int w = maxX - minX + 1, h = bottom - top + 1;
        return w == width && h == height ? null : (minX, top, w, h);
    }

    private static bool Near(uint a, uint b, int tolerance)
    {
        if (a == b) return true;
        for (int shift = 0; shift < 32; shift += 8)
        {
            if (Math.Abs((int)((a >> shift) & 0xFF) - (int)((b >> shift) & 0xFF)) > tolerance) return false;
        }
        return true;
    }
}
