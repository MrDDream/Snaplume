using Avalonia;
using Avalonia.Headless.XUnit;
using Snaplume.Editor;
using Snaplume.Imaging;
using static Snaplume.Tests.TestImages;

namespace Snaplume.Tests;

/// <summary>
/// Pixelating and blurring only around the area (<see cref="EditorImage"/>), and the thumbnails kept on disk
/// (<see cref="ThumbnailStore"/>).
/// </summary>
[Collection(ApplicationState.Name)]
public class PerformanceTests
{
    /// <summary>The pixel of a piece at (x, y) of the image.</summary>
    private static ReadOnlySpan<byte> At(PixelBuffer piece, PixelRect region, int x, int y) =>
        piece.Pixels.AsSpan(((y - region.Y) * piece.Width + x - region.X) * 4, 4);

    [AvaloniaFact]
    public void Many_areas_drawn_again_are_not_computed_again()
    {
        var image = new EditorImage(Noise(1300, 1300));
        // 100 areas, far from each other: more pieces than the cache keeps by default.
        var areas = Enumerable.Range(0, 100).Select(i => new PixelRect(i % 10 * 130, i / 10 * 130, 40, 20)).ToList();
        var first = areas.Select(a => image.PixelatedPixels(6, a).Pixels).ToList();
        Assert.True(first.Count > EditorImage.RedactedCacheEntries);
        // The next frame: the very same pieces, none made again.
        var second = areas.Select(a => image.PixelatedPixels(6, a).Pixels).ToList();
        for (int i = 0; i < areas.Count; i++) Assert.Same(first[i], second[i]);
    }

    [AvaloniaFact]
    public void A_pixelated_area_is_the_same_as_the_whole_image_pixelated()
    {
        var source = Noise(300, 200);
        var whole = EditorImage.Pixelate(source, 7);
        var image = new EditorImage(source);
        var area = new PixelRect(123, 45, 150, 155);
        var (piece, region) = image.PixelatedPixels(7, area);
        Assert.True(region.Width < source.Width || region.Height < source.Height);
        for (int y = area.Y; y < area.Bottom; y++)
        for (int x = area.X; x < area.Right; x++)
            Assert.True(At(piece, region, x, y).SequenceEqual(whole.Pixels.AsSpan((y * source.Width + x) * 4, 4)), $"({x}, {y})");
    }

    [AvaloniaFact]
    public void A_blurred_area_matches_the_whole_image_blurred()
    {
        var source = Noise(400, 300);
        var whole = EditorImage.Blur(source, 6);
        var image = new EditorImage(source);
        var area = new PixelRect(150, 100, 90, 70);
        var (piece, region) = image.BlurredPixels(6, area);
        // Only around the area, with room for what the blur reads.
        Assert.True(region.Width * region.Height < source.Width * source.Height / 2);
        int worst = 0;
        for (int y = area.Y; y < area.Bottom; y++)
        for (int x = area.X; x < area.Right; x++)
        {
            var a = At(piece, region, x, y);
            var b = whole.Pixels.AsSpan((y * source.Width + x) * 4, 4);
            for (int c = 0; c < 4; c++) worst = Math.Max(worst, Math.Abs(a[c] - b[c]));
        }
        Assert.InRange(worst, 0, 2);
    }

    [Fact]
    public void Regions_stay_inside_the_image_and_on_the_block_grid()
    {
        var region = EditorImage.RegionFor(10, new PixelRect(95, 5, 20, 20), 120, 90);
        Assert.Equal(0, region.X % 10);
        Assert.Equal(new PixelRect(70, 0, 50, 70), region);
        var blurred = EditorImage.RegionFor(-5, new PixelRect(0, 0, 10, 10), 1000, 1000);
        Assert.Equal(new PixelRect(0, 0, 64, 64), blurred);
    }

    [Fact]
    public void Thumbnails_on_disk_change_with_the_file_and_are_trimmed_oldest_first()
    {
        using var folder = new TempFolder();
        var saved = ThumbnailStore.Folder;
        try
        {
            var date = new DateTime(2026, 12, 1, 0, 0, 0, DateTimeKind.Utc);
            var name = ThumbnailStore.NameOf("/captures/a.png", date, 100, 200, 130);
            Assert.Equal(name, ThumbnailStore.NameOf("/captures/a.png", date, 100, 200, 130));
            Assert.NotEqual(name, ThumbnailStore.NameOf("/captures/a.png", date.AddSeconds(1), 100, 200, 130));
            Assert.NotEqual(name, ThumbnailStore.NameOf("/captures/a.png", date, 101, 200, 130));
            Assert.NotEqual(name, ThumbnailStore.NameOf("/captures/a.png", date, 100, 280, 182));

            ThumbnailStore.Folder = null;
            ThumbnailStore.Write(name, [1, 2, 3], "1 × 1");
            Assert.Null(ThumbnailStore.Read(name));

            ThumbnailStore.Folder = folder.Path;
            var png = ImageIO.EncodePng(Solid(4, 3, Avalonia.Media.Colors.Teal));
            ThumbnailStore.Write(name, png, "1920 × 1080");
            var read = ThumbnailStore.Read(name);
            Assert.NotNull(read);
            Assert.Equal(png, read.Value.Png);
            Assert.Equal("1920 × 1080", read.Value.Description);

            // Three thumbnails of 1000 bytes and some; the one used least recently goes first.
            var names = new[] { "a", "b", "c" }.Select(n => ThumbnailStore.NameOf(n, date, 1, 1, 1)).ToArray();
            for (int i = 0; i < names.Length; i++)
            {
                ThumbnailStore.Write(names[i], new byte[1000], "");
                File.SetLastWriteTimeUtc(Path.Combine(folder.Path, names[i]), date.AddMinutes(i));
            }
            File.Delete(Path.Combine(folder.Path, name));
            ThumbnailStore.Trim(2100);
            Assert.False(File.Exists(Path.Combine(folder.Path, names[0])));
            Assert.True(File.Exists(Path.Combine(folder.Path, names[1])));
            Assert.True(File.Exists(Path.Combine(folder.Path, names[2])));
        }
        finally
        {
            ThumbnailStore.Folder = saved;
        }
    }
}
