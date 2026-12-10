using System.Reflection;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Threading;
using Snaplume.Editor;
using Snaplume.Imaging;
using static Snaplume.Tests.TestImages;

namespace Snaplume.Tests;

/// <summary>Brightness, contrast, black and white and negative: the tables, an area, the undo step and the area picked with the mouse.</summary>
[Collection(ApplicationState.Name)]
public class ImageAdjustmentTests
{
    [Fact]
    public void Table_is_the_identity_without_adjustment_and_follows_the_settings()
    {
        Assert.True(ImageAdjustment.None.IsNone);
        Assert.Equal(Enumerable.Range(0, 256).Select(v => (byte)v), ImageAdjustment.None.Table());

        var brighter = new ImageAdjustment { Brightness = 50 }.Table();
        Assert.All(Enumerable.Range(0, 255), v => Assert.True(brighter[v] >= v));
        Assert.Equal(255, brighter[255]);
        var darker = new ImageAdjustment { Brightness = -100 }.Table();
        Assert.Equal(0, darker[100]);

        // More contrast: darks darker, lights lighter; none at all: a flat gray.
        var contrast = new ImageAdjustment { Contrast = 50 }.Table();
        Assert.True(contrast[60] < 60 && contrast[200] > 200);
        Assert.All(new ImageAdjustment { Contrast = -100 }.Table(), v => Assert.InRange(v, 127, 128));

        // Always rising, then reversed by the negative.
        for (int v = 1; v < 256; v++) Assert.True(contrast[v] >= contrast[v - 1]);
        Assert.Equal(255, new ImageAdjustment { Invert = true }.Table()[0]);
    }

    [Fact]
    public void Negative_twice_gives_the_image_back_and_an_area_leaves_the_rest()
    {
        var image = Noise(60, 40);
        var invert = new ImageAdjustment { Invert = true };
        var once = invert.Apply(image);
        Assert.NotEqual(image.Pixels, once.Pixels);
        Assert.Equal(image.Pixels, invert.Apply(once).Pixels);
        // The source is never changed, and the alpha is kept.
        Assert.Equal(255 - image.Pixels[0], once.Pixels[0]);
        Assert.Equal(image.Pixels[3], once.Pixels[3]);

        var area = new PixelRect(10, 5, 20, 10);
        var partly = invert.Apply(image, area);
        for (int y = 0; y < image.Height; y++)
        for (int x = 0; x < image.Width; x++)
        {
            bool inside = x >= area.X && x < area.Right && y >= area.Y && y < area.Bottom;
            var expected = inside ? At(once, x, y) : At(image, x, y);
            Assert.Equal(expected, At(partly, x, y));
        }
        // An area beyond the image is clamped to it.
        Assert.Equal(once.Pixels, invert.Apply(image, new PixelRect(-10, -10, 500, 500)).Pixels);
        Assert.Equal(image.Pixels, invert.Apply(image, new PixelRect(100, 100, 10, 10)).Pixels);
    }

    [Fact]
    public void Black_and_white_uses_the_luminance()
    {
        var image = Solid(4, 4, Color.FromRgb(200, 40, 10));
        var gray = At(new ImageAdjustment { Grayscale = true }.Apply(image), 1, 1);
        Assert.Equal(gray.R, gray.G);
        Assert.Equal(gray.G, gray.B);
        Assert.InRange(gray.R, 82, 84);
    }

    [AvaloniaFact]
    public async Task Adjusting_is_one_undo_step_and_keeps_the_annotations()
    {
        using var folder = new TempFolder();
        var path = folder.File("capture.png");
        ImageIO.Save(Solid(50, 50, Colors.White), path);
        var document = EditorDocument.Load(path);
        document.Annotations.Add(new RectangleAnnotation { Start = new(5, 5), End = new(20, 20), Color = Colors.Red });

        Assert.False(await document.AdjustAsync(ImageAdjustment.None));
        Assert.False(document.CanUndo);
        Assert.True(await document.AdjustAsync(new ImageAdjustment { Invert = true }, new PixelRect(25, 25, 25, 25)));
        Assert.True(Near(At(document.BaseImage.Pixels, 40, 40), Colors.Black));
        Assert.True(Near(At(document.BaseImage.Pixels, 10, 40), Colors.White));
        Assert.Single(document.Annotations);

        document.Undo();
        Assert.True(Near(At(document.BaseImage.Pixels, 40, 40), Colors.White));
    }

    [AvaloniaFact]
    public void An_area_is_picked_by_dragging_and_escape_cancels()
    {
        using var folder = new TempFolder();
        var path = folder.File("capture.png");
        ImageIO.Save(Solid(400, 260, Colors.White), path);
        var window = new EditorWindow(path) { Width = 1240, Height = 820 };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        var canvas = window.FindControl<AnnotationCanvas>("AnnotCanvas")!;
        Point On(double x, double y) => canvas.TranslatePoint(new Point(x, y), window)!.Value;
        try
        {
            var pick = canvas.PickAreaAsync();
            Assert.True(canvas.IsPicking);
            // A click alone is no area: the pick goes on.
            window.MouseDown(On(30, 30), MouseButton.Left);
            window.MouseUp(On(30, 30), MouseButton.Left);
            Assert.False(pick.IsCompleted);

            window.MouseDown(On(40, 50), MouseButton.Left);
            window.MouseMove(On(100, 90));
            // Beyond the image: kept within it.
            window.MouseMove(On(600, 120));
            window.MouseUp(On(600, 120), MouseButton.Left);
            Assert.True(pick.IsCompleted);
            Assert.Equal(new PixelRect(40, 50, 360, 70), pick.Result);
            Assert.False(canvas.IsPicking);
            // Nothing was drawn.
            Assert.Empty(canvas.Document!.Annotations);

            pick = canvas.PickAreaAsync();
            window.KeyPress(Key.Escape, RawInputModifiers.None, PhysicalKey.Escape, null);
            Assert.True(pick.IsCompleted);
            Assert.Null(pick.Result);
        }
        finally
        {
            typeof(EditorWindow).GetField("_closeConfirmed", BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(window, true);
            window.Close();
        }
    }

    [AvaloniaFact]
    public void Dialog_previews_and_gives_the_adjustment_chosen()
    {
        using var folder = new TempFolder();
        var path = folder.File("capture.png");
        ImageIO.Save(Noise(900, 600), path);
        var document = EditorDocument.Load(path);
        var dialog = new AdjustDialog(document, new PixelRect(100, 100, 300, 200));
        dialog.Show();
        Dispatcher.UIThread.RunJobs();
        try
        {
            var preview = dialog.FindControl<Image>("PreviewImage")!;
            var first = Assert.IsAssignableFrom<Avalonia.Media.Imaging.Bitmap>(preview.Source);
            // Reduced for the preview.
            Assert.Equal(520, first.PixelSize.Width);

            dialog.Show(new ImageAdjustment { Brightness = 30, Grayscale = true });
            Assert.NotSame(first, preview.Source);
            Assert.Equal(new ImageAdjustment { Brightness = 30, Grayscale = true }, dialog.Current);
            Assert.True(dialog.FindControl<Button>("ResetButton")!.IsEnabled);
            Assert.True(dialog.FindControl<TextBlock>("AreaText")!.IsVisible);
        }
        finally
        {
            dialog.Close();
        }
    }
}
