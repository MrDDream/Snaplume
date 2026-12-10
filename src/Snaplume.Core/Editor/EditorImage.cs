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

    /// <summary>At most this much pixelated or blurred image is kept (see <see cref="Redacted"/>), the least recently used going first.</summary>
    internal const long RedactedCacheBytes = 128L * 1024 * 1024;
    internal const int RedactedCacheEntries = 64;
    /// <summary>
    /// A piece used this recently is being drawn (the same frame, or the one before): never dropped below
    /// <see cref="RedactedHardBytes"/>, or a document with more blurred areas than <see cref="RedactedCacheEntries"/>
    /// would compute every piece again on every frame.
    /// </summary>
    internal const long RecentUseMs = 500;
    internal const long RedactedHardBytes = 768L * 1024 * 1024;

    /// <summary>
    /// The pieces of image pixelated or blurred, per strength (a negative one is a blur) and region of the image. A
    /// region is the area asked for, widened by what a blur reads around it and rounded out to a coarse grid: moving
    /// or resizing an area a little reuses the same piece.
    /// </summary>
    private readonly Dictionary<RedactKey, (PixelBuffer Pixels, WriteableBitmap? Bitmap)> _redacted = new();
    /// <summary>Keys of <see cref="_redacted"/>, the most recently used last.</summary>
    private readonly List<RedactKey> _redactedOrder = new();
    private long _redactedBytes;
    private readonly Dictionary<RedactKey, long> _redactedUse = new();

    private readonly record struct RedactKey(int Strength, PixelRect Region);

    /// <summary>Side of the grid the regions are rounded out to, in pixels (a multiple of the block size when pixelating).</summary>
    private const int Tile = 64;

    /// <param name="pixels">Taken over: the caller must not change it afterwards.</param>
    public EditorImage(PixelBuffer pixels) => Pixels = pixels;

    public PixelBuffer Pixels { get; }
    public int Width => Pixels.Width;
    public int Height => Pixels.Height;
    public Rect Bounds => new(0, 0, Width, Height);

    /// <summary>The image for drawing, 96 DPI: one unit is one pixel.</summary>
    public Bitmap Bitmap => _bitmap ??= AvaloniaImages.ToBitmap(Pixels);

    /// <summary>
    /// The image pixelated around <paramref name="area"/>, on a grid anchored at the image's corner, and the region of
    /// the image it covers (to be drawn there, clipped to the area): moving or resizing a pixelated area never makes
    /// the blocks shimmer, and pixelating an already pixelated area gives the same pixels.
    /// </summary>
    public (Bitmap Bitmap, PixelRect Region) PixelatedBitmap(int block, PixelRect area) => RedactedBitmap(Math.Max(1, block), area);

    /// <summary>The image blurred (strength <paramref name="sigma"/>) around <paramref name="area"/>, like <see cref="PixelatedBitmap"/>.</summary>
    public (Bitmap Bitmap, PixelRect Region) BlurredBitmap(int sigma, PixelRect area) => RedactedBitmap(-Math.Max(1, sigma), area);

    /// <summary>Pixels of <see cref="PixelatedBitmap"/> (burnt into the base image kept on disk).</summary>
    public (PixelBuffer Pixels, PixelRect Region) PixelatedPixels(int block, PixelRect area) => RedactedPixels(Math.Max(1, block), area);

    /// <summary>Pixels of <see cref="BlurredBitmap"/> (burnt into the base image kept on disk).</summary>
    public (PixelBuffer Pixels, PixelRect Region) BlurredPixels(int sigma, PixelRect area) => RedactedPixels(-Math.Max(1, sigma), area);

    private (Bitmap, PixelRect) RedactedBitmap(int strength, PixelRect area)
    {
        lock (_redacted)
        {
            var (key, entry) = Redacted(strength, area);
            if (entry.Bitmap == null)
            {
                entry = (entry.Pixels, AvaloniaImages.ToBitmap(entry.Pixels));
                _redacted[key] = entry;
            }
            return (entry.Bitmap, key.Region);
        }
    }

    private (PixelBuffer, PixelRect) RedactedPixels(int strength, PixelRect area)
    {
        lock (_redacted)
        {
            var (key, entry) = Redacted(strength, area);
            return (entry.Pixels, key.Region);
        }
    }

    /// <summary>
    /// The region of the image computed for an area: widened by the reach of a blur (its pixels depend on those
    /// around), rounded out to <see cref="Tile"/> (to a multiple of the block when pixelating, so the grid stays the
    /// image's), within the image.
    /// </summary>
    internal static PixelRect RegionFor(int strength, PixelRect area, int width, int height)
    {
        int margin = strength < 0 ? 3 * -strength + 2 : 0;
        int tile = strength > 0 ? strength * Math.Max(1, (Tile + strength - 1) / strength) : Tile;
        int x0 = Math.Max(0, (area.X - margin) / tile * tile);
        int y0 = Math.Max(0, (area.Y - margin) / tile * tile);
        int x1 = Math.Min(width, (int)Math.Min(int.MaxValue, ((long)area.X + area.Width + margin + tile - 1) / tile * tile));
        int y1 = Math.Min(height, (int)Math.Min(int.MaxValue, ((long)area.Y + area.Height + margin + tile - 1) / tile * tile));
        return new PixelRect(x0, y0, Math.Max(1, x1 - x0), Math.Max(1, y1 - y0));
    }

    /// <summary>
    /// The piece of image of a strength around an area, made when missing; past <see cref="RedactedCacheBytes"/> or
    /// <see cref="RedactedCacheEntries"/>, the least recently used ones are dropped.
    /// </summary>
    private (RedactKey Key, (PixelBuffer Pixels, WriteableBitmap? Bitmap) Entry) Redacted(int strength, PixelRect area)
    {
        var region = RegionFor(strength, area, Width, Height);
        var key = new RedactKey(strength, region);
        _redactedOrder.Remove(key);
        _redactedOrder.Add(key);
        long now = Environment.TickCount64;
        _redactedUse[key] = now;
        if (!_redacted.TryGetValue(key, out var entry))
        {
            var piece = Pixels.Crop(region.X, region.Y, region.Width, region.Height);
            entry = (strength < 0 ? Blur(piece, -strength) : Pixelate(piece, strength), null);
            _redacted[key] = entry;
            _redactedBytes += entry.Pixels.Pixels.Length;
            while ((_redactedBytes > RedactedCacheBytes || _redactedOrder.Count > RedactedCacheEntries) && _redactedOrder[0] != key)
            {
                var oldest = _redactedOrder[0];
                // The oldest is still being drawn, hence all the others too: kept, unless memory runs out.
                if (now - _redactedUse.GetValueOrDefault(oldest) < RecentUseMs && _redactedBytes <= RedactedHardBytes) break;
                _redactedUse.Remove(oldest);
                _redactedOrder.RemoveAt(0);
                // A bitmap already drawn keeps its own reference until the next frame (see ReleaseBitmaps).
                if (_redacted.Remove(oldest, out var evicted))
                {
                    _redactedBytes -= evicted.Pixels.Pixels.Length;
                    evicted.Bitmap?.Dispose();
                }
            }
        }
        return (key, entry);
    }

    /// <summary>
    /// Frees what was made for drawing (made again if needed): an image only kept by the undo history then holds
    /// its pixels once, not twice. Bitmaps still shown keep their own reference until the next frame.
    /// </summary>
    public void ReleaseBitmaps()
    {
        lock (_redacted)
        {
            _bitmap?.Dispose();
            _bitmap = null;
            foreach (var (_, bitmap) in _redacted.Values) bitmap?.Dispose();
            _redacted.Clear();
            _redactedOrder.Clear();
            _redactedUse.Clear();
            _redactedBytes = 0;
        }
    }

    /// <summary>The pieces kept, the most recently used last: strength and region (for the tests).</summary>
    internal IReadOnlyList<(int Strength, PixelRect Region)> RedactedPieces
    {
        get
        {
            lock (_redacted) return _redactedOrder.Select(k => (k.Strength, k.Region)).ToList();
        }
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
