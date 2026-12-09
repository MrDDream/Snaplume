using SkiaSharp;
using Snaplume.Core;
using Snaplume.Imaging;
using Xunit;

namespace Snaplume.Tests;

/// <summary>Images that come from elsewhere: photos with an EXIF orientation, still GIF files, odd names.</summary>
public class ImportedImagesTests : IDisposable
{
    private readonly string _folder = Path.Combine(Path.GetTempPath(), "snaplume-imported-" + Guid.NewGuid().ToString("N"));

    public ImportedImagesTests() => Directory.CreateDirectory(_folder);

    public void Dispose() => Directory.Delete(_folder, recursive: true);

    /// <summary>A 16 × 8 JPEG, left half red and right half blue, stored with EXIF orientation 6 (to be turned clockwise).</summary>
    private static byte[] SidewaysJpeg()
    {
        var image = new PixelBuffer(16, 8);
        for (int y = 0; y < 8; y++)
        for (int x = 0; x < 16; x++)
        {
            int i = (y * 16 + x) * 4;
            image.Pixels[i] = (byte)(x < 8 ? 0 : 255);     // blue
            image.Pixels[i + 2] = (byte)(x < 8 ? 255 : 0); // red
            image.Pixels[i + 3] = 255;
        }
        var path = Path.GetTempFileName() + ".jpg";
        try
        {
            ImageIO.Save(image, path, jpegQuality: 100);
            var jpeg = File.ReadAllBytes(path);
            // APP1 "Exif": big-endian TIFF header, one IFD entry Orientation (0x0112), SHORT, value 6.
            byte[] tiff = [(byte)'M', (byte)'M', 0, 42, 0, 0, 0, 8, 0, 1, 0x01, 0x12, 0, 3, 0, 0, 0, 1, 0, 6, 0, 0, 0, 0, 0, 0];
            byte[] exif = [.. "Exif\0\0"u8, .. tiff];
            int length = exif.Length + 2;
            byte[] segment = [0xFF, 0xE1, (byte)(length >> 8), (byte)length, .. exif];
            return [jpeg[0], jpeg[1], .. segment, .. jpeg[2..]];
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public void A_photo_stored_sideways_is_turned_upright()
    {
        var path = Path.Combine(_folder, "photo.jpg");
        File.WriteAllBytes(path, SidewaysJpeg());

        Assert.Equal((8, 16), ImageIO.ReadSize(path));
        var image = ImageIO.Load(path);
        Assert.Equal(8, image.Width);
        Assert.Equal(16, image.Height);
        // Turned clockwise: the left (red) half is now on top.
        int top = (2 * 8 + 4) * 4, bottom = (13 * 8 + 4) * 4;
        Assert.True(image.Pixels[top + 2] > 200 && image.Pixels[top] < 60);
        Assert.True(image.Pixels[bottom] > 200 && image.Pixels[bottom + 2] < 60);
    }

    [Theory]
    [InlineData(SKEncodedOrigin.TopLeft, 3, 2, 1)]
    [InlineData(SKEncodedOrigin.TopRight, 3, 2, 3)]
    [InlineData(SKEncodedOrigin.BottomRight, 3, 2, 6)]
    [InlineData(SKEncodedOrigin.BottomLeft, 3, 2, 4)]
    [InlineData(SKEncodedOrigin.LeftTop, 2, 3, 1)]
    [InlineData(SKEncodedOrigin.RightTop, 2, 3, 4)]
    [InlineData(SKEncodedOrigin.RightBottom, 2, 3, 6)]
    [InlineData(SKEncodedOrigin.LeftBottom, 2, 3, 3)]
    public void Every_orientation_puts_the_first_pixel_where_it_belongs(SKEncodedOrigin origin, int width, int height, int topLeft)
    {
        // Pixels numbered 1 to 6 in reading order: 1 2 3 / 4 5 6.
        var image = new PixelBuffer(3, 2);
        for (int i = 0; i < 6; i++) image.Pixels[i * 4] = (byte)(i + 1);
        var upright = ImageIO.Orient(image, origin);
        Assert.Equal(width, upright.Width);
        Assert.Equal(height, upright.Height);
        Assert.Equal(topLeft, upright.Pixels[0]);
        Assert.Equal(ImageIO.SwapsSides(origin), width == 2);
    }

    [Fact]
    public void A_still_gif_is_saved_as_a_gif()
    {
        var image = new PixelBuffer(10, 6);
        for (int i = 0; i < image.Pixels.Length; i += 4)
        {
            image.Pixels[i + 1] = 200;
            image.Pixels[i + 3] = 255;
        }
        var path = Path.Combine(_folder, "still.gif");
        ImageIO.Save(image, path);
        Assert.Equal("GIF89a"u8.ToArray(), File.ReadAllBytes(path)[..6]);
        var back = ImageIO.Load(path);
        Assert.Equal((10, 6), (back.Width, back.Height));
        Assert.InRange(back.Pixels[1], 190, 210);
        Assert.Empty(Directory.GetFiles(_folder, "*.tmp", SearchOption.AllDirectories));
    }

    [Theory]
    [InlineData(".draft", "draft")]
    [InlineData("..  .hidden name.", "hidden name")]
    [InlineData("normal", "normal")]
    [InlineData(" . ", "Capture")]
    public void Names_never_start_with_a_dot(string typed, string expected)
    {
        Assert.Equal(expected, FileNameTemplate.Clip(typed));
        Assert.Equal(expected == "Capture" ? "Capture" : expected, FileNameTemplate.Format(typed, DateTime.Now));
    }

    [Fact]
    public void A_long_name_is_cut_between_whole_characters()
    {
        // 119 letters then an emoji of two UTF-16 units: the emoji does not fit and is left out whole.
        var name = FileNameTemplate.Clip(new string('a', 119) + "😀😀");
        Assert.Equal(new string('a', 119), name);
        Assert.True(FileNameTemplate.Clip(new string('a', 300)).Length <= FileNameTemplate.MaxLength);
    }

    [Fact]
    public void A_long_template_keeps_its_counter()
    {
        var template = new string('w', 200) + "_{counter}_" + new string('z', 50);
        var name = FileNameTemplate.Format(template, DateTime.Now, folder: _folder);
        Assert.Contains("001_zzz", name);
        Assert.True(name.Length <= FileNameTemplate.MaxLength + 1, name.Length.ToString());

        File.WriteAllText(Path.Combine(_folder, name + ".png"), "");
        Assert.Contains("002_zzz", FileNameTemplate.Format(template, DateTime.Now, folder: _folder));
        Assert.Equal("001", FileNameTemplate.Format("{counter}", DateTime.Now));
    }
}
