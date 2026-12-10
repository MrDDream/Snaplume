using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Threading;
using Snaplume.Core;
using Snaplume.Editor;
using Snaplume.Imaging;
using static Snaplume.Tests.TestImages;

namespace Snaplume.Tests;

/// <summary>"Trim edges" (<see cref="AutoTrim"/>) and the ratios of the Crop tool (<see cref="CropRatios"/>).</summary>
[Collection(ApplicationState.Name)]
public class TrimAndCropRatioTests
{
    /// <summary>A white image with a dark block at (x, y, w, h).</summary>
    private static PixelBuffer WithBlock(int width, int height, int x, int y, int w, int h)
    {
        var image = Solid(width, height, Colors.White);
        for (int row = y; row < y + h; row++)
        for (int column = x; column < x + w; column++)
        {
            int i = row * image.Stride + column * 4;
            image.Pixels[i] = 0x40;
            image.Pixels[i + 1] = 0x20;
            image.Pixels[i + 2] = 0x10;
            image.Pixels[i + 3] = 0xFF;
        }
        return image;
    }

    [Fact]
    public void The_margins_of_one_color_are_found()
    {
        Assert.Equal((30, 20, 50, 40), AutoTrim.Bounds(WithBlock(200, 100, 30, 20, 50, 40)));
        // A block touching the right and bottom edges keeps them.
        Assert.Equal((150, 60, 50, 40), AutoTrim.Bounds(WithBlock(200, 100, 150, 60, 50, 40)));
    }

    [Fact]
    public void Margins_close_to_the_corner_color_count_as_margin()
    {
        var image = WithBlock(120, 80, 40, 30, 20, 10);
        // Compression noise in the margin: a few levels off.
        image.Pixels[(5 * image.Width + 100) * 4] = 0xF6;
        image.Pixels[(70 * image.Width + 10) * 4 + 1] = 0xF8;
        Assert.Equal((40, 30, 20, 10), AutoTrim.Bounds(image));
        // With no tolerance, the noise is content.
        Assert.Equal((10, 5, 91, 66), AutoTrim.Bounds(image, tolerance: 0));
    }

    [Fact]
    public void Nothing_is_trimmed_from_a_plain_image_or_one_without_margins()
    {
        Assert.Null(AutoTrim.Bounds(Solid(64, 48, Colors.White)));
        Assert.Null(AutoTrim.Bounds(WithBlock(64, 48, 0, 0, 64, 48)));
        // The corner pixel differs from the rest: no plain margin around.
        // Only the corner pixel is dark: it gives the margin color, and the white around it touches every edge.
        Assert.Null(AutoTrim.Bounds(WithBlock(64, 48, 0, 0, 1, 1)));
    }

    [Fact]
    public void A_ratio_lengthens_the_short_side_and_stays_inside_the_image()
    {
        var bounds = new Rect(0, 0, 400, 300);
        var wide = CropRatios.Constrain(new Point(10, 10), new Point(170, 20), 16.0 / 9, bounds);
        Assert.Equal(new Rect(10, 10, 160, 90), wide);
        // Dragged up and left, the area grows from the start point the other way.
        var square = CropRatios.Constrain(new Point(200, 200), new Point(150, 120), 1, bounds);
        Assert.Equal(new Rect(120, 120, 80, 80), square);
        // Past the bottom edge: both sides shrink so that the ratio is kept.
        var tall = CropRatios.Constrain(new Point(100, 200), new Point(150, 400), 9.0 / 16, bounds);
        Assert.Equal(new Rect(100, 200, 56.25, 100), tall);
        Assert.Equal(9.0 / 16, tall.Width / tall.Height, 6);
    }

    [Fact]
    public void The_ratio_of_the_image_is_used_for_original_and_with_shift()
    {
        Assert.Null(CropRatios.Aspect("free", 800, 600));
        Assert.Equal(800.0 / 600, CropRatios.Aspect("free", 800, 600, keepImageRatio: true));
        Assert.Equal(800.0 / 600, CropRatios.Aspect("original", 800, 600));
        Assert.Equal(9.0 / 16, CropRatios.Aspect("9:16", 800, 600, keepImageRatio: true));
        var settings = new AppSettings { CropRatio = "3:2" };
        settings.Sanitize();
        Assert.Equal("free", settings.CropRatio);
    }

    private static (EditorWindow Window, AnnotationCanvas Canvas, TempFolder Folder) Open(PixelBuffer image)
    {
        var folder = new TempFolder();
        var path = folder.File("capture.png");
        ImageIO.Save(image, path);
        var window = new EditorWindow(path) { Width = 1240, Height = 820 };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        return (window, window.FindControl<AnnotationCanvas>("AnnotCanvas")!, folder);
    }

    [AvaloniaFact]
    public async Task Ctrl_shift_x_trims_the_edges_in_one_undo_step()
    {
        var (window, canvas, folder) = Open(WithBlock(400, 260, 100, 60, 150, 90));
        using (folder)
        {
            var document = canvas.Document!;
            document.Annotations.Add(new RectangleAnnotation { Start = new(110, 70), End = new(200, 120) });
            window.KeyPress(Key.X, RawInputModifiers.Control | RawInputModifiers.Shift, PhysicalKey.X, "x");
            for (int i = 0; i < 100 && document.BaseImage.Width == 400; i++)
            {
                await Task.Delay(20);
                Dispatcher.UIThread.RunJobs();
            }
            Assert.Equal((150, 90), (document.BaseImage.Width, document.BaseImage.Height));
            var rectangle = Assert.IsType<RectangleAnnotation>(Assert.Single(document.Annotations));
            Assert.Equal(new Point(10, 10), rectangle.Start);

            window.KeyPress(Key.Z, RawInputModifiers.Control, PhysicalKey.Z, "z");
            Assert.Equal((400, 260), (document.BaseImage.Width, document.BaseImage.Height));
            window.Close();
        }
    }

    [AvaloniaFact]
    public void A_crop_drawn_with_a_ratio_keeps_it()
    {
        var (window, canvas, folder) = Open(Solid(400, 260, Colors.SteelBlue));
        using (folder)
        {
            canvas.Tool = EditorTool.Crop;
            canvas.CropRatio = "1:1";
            Point On(double x, double y) => canvas.TranslatePoint(new Point(x, y), window)!.Value;
            window.MouseDown(On(20, 30), MouseButton.Left);
            window.MouseMove(On(100, 60));
            window.MouseMove(On(180, 70));
            window.MouseUp(On(180, 70), MouseButton.Left);
            var image = canvas.Document!.BaseImage;
            Assert.Equal(image.Width, image.Height);
            Assert.InRange(image.Width, 158, 162);
            window.Close();
        }
    }
}
