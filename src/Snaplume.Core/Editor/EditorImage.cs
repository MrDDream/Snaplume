using Avalonia;
using Avalonia.Media.Imaging;
using Snaplume.Imaging;

namespace Snaplume.Editor;

/// <summary>
/// Base image of a document, never modified once created: a change of the image (crop, resize, inserted image)
/// is a new <see cref="EditorImage"/>, so that the undo history can share them. The pixels are kept for the
/// pixel work (saving, pixelating, inserting) and an Avalonia bitmap is made once, on first use, for drawing.
/// </summary>
public sealed class EditorImage
{
    private WriteableBitmap? _bitmap;
    /// <summary>Block sizes whose pixelated image is kept (see <see cref="PixelatedBitmap"/>); the least recently used goes first.</summary>
    internal const int PixelatedCacheSize = 3;

    /// <summary>The whole image pixelated, per block size (see <see cref="PixelatedBitmap"/>).</summary>
    private readonly Dictionary<int, (PixelBuffer Pixels, WriteableBitmap? Bitmap)> _pixelated = new();
    /// <summary>Block sizes of <see cref="_pixelated"/>, the most recently used last.</summary>
    private readonly List<int> _pixelatedOrder = new();

    /// <param name="pixels">Taken over: the caller must not change it afterwards.</param>
    public EditorImage(PixelBuffer pixels) => Pixels = pixels;

    public PixelBuffer Pixels { get; }
    public int Width => Pixels.Width;
    public int Height => Pixels.Height;
    public Rect Bounds => new(0, 0, Width, Height);

    /// <summary>The image for drawing, 96 DPI: one unit is one pixel.</summary>
    public Bitmap Bitmap => _bitmap ??= AvaloniaImages.ToBitmap(Pixels);

    /// <summary>
    /// The whole image pixelated on a grid anchored at its corner, computed once per block size: moving or
    /// resizing a pixelated area only changes its clip, so the blocks never shimmer, and pixelating an already
    /// pixelated area gives the same pixels.
    /// </summary>
    public Bitmap PixelatedBitmap(int block)
    {
        lock (_pixelated)
        {
            var entry = PixelatedEntry(block);
            if (entry.Bitmap != null) return entry.Bitmap;
            var bitmap = AvaloniaImages.ToBitmap(entry.Pixels);
            _pixelated[block] = (entry.Pixels, bitmap);
            return bitmap;
        }
    }

    /// <summary>
    /// Frees what was made for drawing (made again if needed): an image only kept by the undo history then holds
    /// its pixels once, not twice. Bitmaps still shown keep their own reference until the next frame.
    /// </summary>
    public void ReleaseBitmaps()
    {
        lock (_pixelated)
        {
            _bitmap?.Dispose();
            _bitmap = null;
            foreach (var (_, bitmap) in _pixelated.Values) bitmap?.Dispose();
            _pixelated.Clear();
            _pixelatedOrder.Clear();
        }
    }

    /// <summary>
    /// The whole image blurred (strength <paramref name="sigma"/>), computed once per strength like
    /// <see cref="PixelatedBitmap"/> (and kept in the same cache, under a negative key).
    /// </summary>
    public Bitmap BlurredBitmap(int sigma) => PixelatedBitmap(-Math.Max(1, sigma));

    /// <summary>Pixels of <see cref="BlurredBitmap"/> (burnt into the base image kept on disk).</summary>
    public PixelBuffer BlurredPixels(int sigma) => PixelatedPixels(-Math.Max(1, sigma));

    /// <summary>Pixels of <see cref="PixelatedBitmap"/> (burnt into the base image kept on disk).</summary>
    public PixelBuffer PixelatedPixels(int block)
    {
        lock (_pixelated) return PixelatedEntry(block).Pixels;
    }

    /// <summary>Block sizes kept, the most recently used last (for the tests).</summary>
    internal IReadOnlyList<int> PixelatedBlockSizes
    {
        get
        {
            lock (_pixelated) return _pixelatedOrder.ToList();
        }
    }

    /// <summary>
    /// The pixelated image of a block size, made when missing. Only the last <see cref="PixelatedCacheSize"/> sizes
    /// used are kept (each one is a copy of the whole image): the bitmap of the others is disposed.
    /// </summary>
    private (PixelBuffer Pixels, WriteableBitmap? Bitmap) PixelatedEntry(int block)
    {
        _pixelatedOrder.Remove(block);
        _pixelatedOrder.Add(block);
        if (!_pixelated.TryGetValue(block, out var entry))
        {
            // A negative key is a blur of that strength.
            entry = (block < 0 ? Blur(Pixels, -block) : Pixelate(Pixels, Math.Max(1, block)), null);
            _pixelated[block] = entry;
            while (_pixelatedOrder.Count > PixelatedCacheSize)
            {
                int oldest = _pixelatedOrder[0];
                _pixelatedOrder.RemoveAt(0);
                // A bitmap already drawn keeps its own reference until the next frame (see ReleaseBitmaps).
                if (_pixelated.Remove(oldest, out var evicted)) evicted.Bitmap?.Dispose();
            }
        }
        return entry;
    }

    /// <summary>The image blurred (Gaussian, standard deviation <paramref name="sigma"/> pixels, edges repeated), opaque.</summary>
    internal static PixelBuffer Blur(PixelBuffer source, int sigma)
    {
        var info = new SkiaSharp.SKImageInfo(source.Width, source.Height, SkiaSharp.SKColorType.Bgra8888, SkiaSharp.SKAlphaType.Unpremul);
        var result = new PixelBuffer(source.Width, source.Height);
        unsafe
        {
            fixed (byte* input = source.Pixels)
            fixed (byte* output = result.Pixels)
            {
                using var image = SkiaSharp.SKImage.FromPixels(info, (IntPtr)input, source.Stride);
                // Raster surfaces draw premultiplied: the result is made opaque below anyway.
                using var surface = SkiaSharp.SKSurface.Create(info.WithAlphaType(SkiaSharp.SKAlphaType.Premul), (IntPtr)output, result.Stride)
                                    ?? throw new InvalidOperationException(Core.Loc.T("Errors.ImageFailed"));
                using var filter = SkiaSharp.SKImageFilter.CreateBlur(sigma, sigma, SkiaSharp.SKShaderTileMode.Clamp);
                using var paint = new SkiaSharp.SKPaint { ImageFilter = filter };
                surface.Canvas.DrawImage(image, 0, 0, new SkiaSharp.SKSamplingOptions(SkiaSharp.SKFilterMode.Linear), paint);
                surface.Canvas.Flush();
            }
        }
        // Opaque like the pixelated image: a transparent corner of the capture is not left half-visible.
        for (int i = 3; i < result.Pixels.Length; i += 4) result.Pixels[i] = 255;
        return result;
    }

    /// <summary>Each block of the image replaced by its mean color, opaque.</summary>
    internal static PixelBuffer Pixelate(PixelBuffer source, int block)
    {
        var result = new PixelBuffer(source.Width, source.Height);
        var src = source.Pixels;
        var dst = result.Pixels;
        int stride = source.Stride;
        for (int by = 0; by < source.Height; by += block)
        {
            int bh = Math.Min(block, source.Height - by);
            for (int bx = 0; bx < source.Width; bx += block)
            {
                int bw = Math.Min(block, source.Width - bx);
                long b = 0, g = 0, r = 0;
                for (int y = by; y < by + bh; y++)
                {
                    int i = y * stride + bx * 4;
                    for (int x = 0; x < bw; x++, i += 4)
                    {
                        b += src[i];
                        g += src[i + 1];
                        r += src[i + 2];
                    }
                }
                int n = bw * bh;
                byte bb = (byte)(b / n), gg = (byte)(g / n), rr = (byte)(r / n);
                for (int y = by; y < by + bh; y++)
                {
                    int i = y * stride + bx * 4;
                    for (int x = 0; x < bw; x++, i += 4)
                    {
                        dst[i] = bb;
                        dst[i + 1] = gg;
                        dst[i + 2] = rr;
                        dst[i + 3] = 255;
                    }
                }
            }
        }
        return result;
    }
}

/// <summary>
/// Rectangle helpers with the behaviour the editor was written for: a rectangle between two points in any
/// order, and empty results instead of negative sizes (Avalonia's <see cref="Rect"/> keeps what it is given).
/// </summary>
internal static class Rects
{
    /// <summary>The rectangle between two corners, whatever their order.</summary>
    public static Rect Between(Point a, Point b) =>
        new(Math.Min(a.X, b.X), Math.Min(a.Y, b.Y), Math.Abs(b.X - a.X), Math.Abs(b.Y - a.Y));

    /// <summary>Grown on every side (shrunk when negative); null when nothing is left.</summary>
    public static Rect? Inflate(Rect r, double amount)
    {
        double w = r.Width + 2 * amount, h = r.Height + 2 * amount;
        if (w < 0 || h < 0) return null;
        return new Rect(r.X - amount, r.Y - amount, w, h);
    }

    /// <summary>Grown on every side; an amount larger than half the size gives an empty rectangle at the center.</summary>
    public static Rect Grow(Rect r, double amount) =>
        Inflate(r, amount) ?? new Rect(r.Center, r.Center);

    public static Rect Union(Rect a, Rect b)
    {
        double left = Math.Min(a.Left, b.Left), top = Math.Min(a.Top, b.Top);
        return new Rect(left, top, Math.Max(a.Right, b.Right) - left, Math.Max(a.Bottom, b.Bottom) - top);
    }

    public static Rect Union(Rect a, Point p) => Union(a, new Rect(p, p));

    /// <summary>The common part; null when the rectangles do not touch.</summary>
    public static Rect? Intersect(Rect a, Rect b)
    {
        double left = Math.Max(a.Left, b.Left), top = Math.Max(a.Top, b.Top);
        double right = Math.Min(a.Right, b.Right), bottom = Math.Min(a.Bottom, b.Bottom);
        return right < left || bottom < top ? null : new Rect(left, top, right - left, bottom - top);
    }

    /// <summary>True when the rectangles overlap or touch.</summary>
    public static bool Touch(Rect a, Rect b) => Intersect(a, b) != null;

    public static Rect Offset(Rect r, Vector v) => new(r.X + v.X, r.Y + v.Y, r.Width, r.Height);
}
