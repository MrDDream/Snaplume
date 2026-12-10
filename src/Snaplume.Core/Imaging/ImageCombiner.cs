using Avalonia;
using Avalonia.Media;
using SkiaSharp;
using Snaplume.Core;
using Snaplume.Editor;

namespace Snaplume.Imaging;

public enum CombineDirection
{
    /// <summary>Side by side, left to right.</summary>
    Horizontal,
    /// <summary>One under the other, top to bottom.</summary>
    Vertical,
}

/// <summary>Where images smaller than the biggest are put across the direction (top or left first).</summary>
public enum CombineAlign
{
    Start,
    Center,
    End,
}

/// <summary>How <see cref="ImageCombiner"/> lays out the images.</summary>
public sealed record CombineLayout
{
    public const int MaxSpacing = 500;

    public CombineDirection Direction { get; init; } = CombineDirection.Horizontal;
    /// <summary>Space between two images, in pixels.</summary>
    public int Spacing { get; init; } = 20;
    public CombineAlign Align { get; init; } = CombineAlign.Center;
    /// <summary>Color of the spaces and around smaller images.</summary>
    public Color Background { get; init; } = Colors.White;
}

/// <summary>Several captures put together into one image, side by side or one under the other, at their own size.</summary>
public static class ImageCombiner
{
    /// <summary>
    /// Size of the result and the place of each image (in the order given). Long arithmetic: a result too big is
    /// refused by <see cref="ImageIO.CheckSize"/>, it never overflows.
    /// </summary>
    public static (long Width, long Height, PixelRect[] Places) Arrange(IReadOnlyList<(int Width, int Height)> sizes, CombineLayout layout)
    {
        if (sizes.Count == 0) throw new ArgumentException("No image", nameof(sizes));
        int spacing = Math.Clamp(layout.Spacing, 0, CombineLayout.MaxSpacing);
        bool horizontal = layout.Direction == CombineDirection.Horizontal;
        long along = sizes.Sum(s => (long)(horizontal ? s.Width : s.Height)) + (long)spacing * (sizes.Count - 1);
        long across = sizes.Max(s => horizontal ? s.Height : s.Width);
        var places = new PixelRect[sizes.Count];
        long position = 0;
        for (int i = 0; i < sizes.Count; i++)
        {
            var (w, h) = sizes[i];
            int size = horizontal ? h : w;
            long offset = layout.Align switch
            {
                CombineAlign.Start => 0,
                CombineAlign.End => across - size,
                _ => (across - size) / 2,
            };
            places[i] = horizontal
                ? new PixelRect((int)Math.Min(int.MaxValue, position), (int)offset, w, h)
                : new PixelRect((int)offset, (int)Math.Min(int.MaxValue, position), w, h);
            position += (horizontal ? w : h) + spacing;
        }
        return horizontal ? (along, across, places) : (across, along, places);
    }

    /// <summary>
    /// Whether images of these sizes can be combined at all, read before loading them: the smaller of the two layouts
    /// (without spacing) must fit <see cref="ImageIO.MaxPixels"/>, and so must the images together (all held in memory).
    /// </summary>
    public static bool CanCombine(IReadOnlyList<(int Width, int Height)> sizes)
    {
        if (sizes.Count == 0) return false;
        if (sizes.Sum(s => (long)s.Width * s.Height) > ImageIO.MaxPixels) return false;
        long Area(CombineDirection direction)
        {
            var (width, height, _) = Arrange(sizes, new CombineLayout { Direction = direction, Spacing = 0 });
            return width > int.MaxValue || height > int.MaxValue ? long.MaxValue : width * height;
        }
        return Math.Min(Area(CombineDirection.Horizontal), Area(CombineDirection.Vertical)) <= ImageIO.MaxPixels;
    }

    /// <summary>The images put together.</summary>
    /// <exception cref="InvalidDataException">The result would be too big (see <see cref="ImageIO.CheckSize"/>).</exception>
    public static PixelBuffer Combine(IReadOnlyList<PixelBuffer> images, CombineLayout layout)
    {
        var (width, height, places) = Arrange(images.Select(i => (i.Width, i.Height)).ToList(), layout);
        if (width > int.MaxValue || height > int.MaxValue)
            throw new InvalidDataException(Loc.T("App.ImageTooLarge", width, height));
        ImageIO.CheckSize((int)width, (int)height);
        var c = layout.Background;
        return SkiaPixels.Render((int)width, (int)height, canvas =>
        {
            canvas.Clear(new SKColor(c.R, c.G, c.B, c.A));
            using var paint = new SKPaint();
            for (int i = 0; i < images.Count; i++)
            {
                using var image = SkiaPixels.ToImage(images[i]);
                canvas.DrawImage(image, places[i].X, places[i].Y, paint);
            }
        });
    }
}
