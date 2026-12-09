using Avalonia;
using Avalonia.Headless.XUnit;
using Snaplume.Editor;
using Snaplume.Imaging;
using static Snaplume.Tests.TestImages;

namespace Snaplume.Tests;

/// <summary>Quarter turns and mirrors of the image in the editor (see EditorDocument.Rotate and Flip).</summary>
[Collection(ApplicationState.Name)]
public class RotateFlipTests
{
    private static EditorDocument Load(TempFolder folder, PixelBuffer image)
    {
        var path = folder.File("capture.png");
        ImageIO.Save(image, path);
        return EditorDocument.Load(path);
    }

    private static uint Pixel(PixelBuffer image, int x, int y) => BitConverter.ToUInt32(image.Pixels, y * image.Stride + x * 4);

    [Fact]
    public void Pixels_turn_and_mirror()
    {
        var image = Noise(5, 3);
        var right = image.Rotated90(clockwise: true);
        var left = image.Rotated90(clockwise: false);
        Assert.Equal((3, 5), (right.Width, right.Height));
        for (int y = 0; y < 3; y++)
        for (int x = 0; x < 5; x++)
        {
            Assert.Equal(Pixel(image, x, y), Pixel(right, 2 - y, x));
            Assert.Equal(Pixel(image, x, y), Pixel(left, y, 4 - x));
            Assert.Equal(Pixel(image, x, y), Pixel(image.Flipped(horizontal: true), 4 - x, y));
            Assert.Equal(Pixel(image, x, y), Pixel(image.Flipped(horizontal: false), x, 2 - y));
        }
        // Four quarter turns, or two mirrors, give the image back.
        var turned = image;
        for (int i = 0; i < 4; i++) turned = turned.Rotated90(clockwise: true);
        Assert.Equal(image.Pixels, turned.Pixels);
        Assert.Equal(image.Pixels, image.Flipped(true).Flipped(true).Pixels);
        Assert.Equal(image.Pixels, right.Rotated90(clockwise: false).Pixels);
    }

    [AvaloniaFact]
    public void Annotations_follow_and_each_change_is_one_undo_step()
    {
        using var folder = new TempFolder();
        var original = Noise(100, 60);
        var document = Load(folder, original);
        var arrow = new ArrowAnnotation { Start = new(10, 20), End = new(40, 50) };
        var pen = new FreehandAnnotation { Points = new() { new(0, 0), new(100, 60) } };
        var step = new StepAnnotation { Center = new(90, 10), Target = new(80, 20) };
        var text = new TextAnnotation { Position = new(10, 10), Text = "Snaplume" };
        document.Annotations.AddRange(new Annotation[] { arrow, pen, step, text });
        var textSize = text.GetBounds().Size;

        document.Rotate(clockwise: true);
        Assert.Equal((60, 100), (document.BaseImage.Width, document.BaseImage.Height));
        // (x, y) goes to (60 - y, x).
        var a = (ArrowAnnotation)document.Annotations[0];
        Assert.Equal(new Point(40, 10), a.Start);
        Assert.Equal(new Point(10, 40), a.End);
        Assert.Equal(new[] { new Point(60, 0), new Point(0, 100) }, ((FreehandAnnotation)document.Annotations[1]).Points);
        var s = (StepAnnotation)document.Annotations[2];
        Assert.Equal(new Point(50, 90), s.Center);
        Assert.Equal(new Point(40, 80), s.Target);
        // The text stays upright, with the same size, around its turned center.
        var t = (TextAnnotation)document.Annotations[3];
        Assert.Equal(textSize, t.GetBounds().Size);
        Assert.True(new Rect(0, 0, 60, 100).Contains(t.GetBounds().Center));

        document.Flip(horizontal: true);
        Assert.Equal(new Point(20, 10), ((ArrowAnnotation)document.Annotations[0]).Start);

        document.Undo();
        Assert.Equal(new Point(40, 10), ((ArrowAnnotation)document.Annotations[0]).Start);
        document.Undo();
        Assert.Equal((100, 60), (document.BaseImage.Width, document.BaseImage.Height));
        Assert.Equal(original.Pixels, document.BaseImage.Pixels.Pixels);
        Assert.Equal(new Point(10, 20), ((ArrowAnnotation)document.Annotations[0]).Start);
        Assert.False(document.CanUndo);

        // A turn and its opposite give the annotations back.
        document.Rotate(clockwise: true);
        document.Rotate(clockwise: false);
        Assert.Equal(new Point(10, 20), ((ArrowAnnotation)document.Annotations[0]).Start);
        Assert.Equal(new Point(10, 10), ((TextAnnotation)document.Annotations[3]).Position);
    }
}
