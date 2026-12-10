using System.Text.Json;
using Avalonia;
using Avalonia.Headless.XUnit;
using Avalonia.Media;
using Snaplume.Core;
using Snaplume.Editor;
using Snaplume.Imaging;
using Snaplume.Platform;
using static Snaplume.Tests.TestImages;

namespace Snaplume.Tests;

/// <summary>The watermark (settings, place, drawing, never twice) and the copy of a capture taken "clipboard only".</summary>
[Collection(ApplicationState.Name)]
public class WatermarkTests
{
    private static readonly Watermark Text = new() { Text = "© Snaplume", Size = 10, Opacity = 1, Color = Colors.Red };

    [Fact]
    public void Mark_is_placed_in_the_corner_chosen_at_the_margin_and_inside_the_image()
    {
        var size = new Size(40, 10);
        var mark = new Watermark { Text = "x", Margin = 5 };
        // 5 % of the shorter side (200): 10 px.
        Assert.Equal(new Rect(350, 180, 40, 10), mark.Place(size, 400, 200));
        Assert.Equal(new Rect(10, 10, 40, 10), (mark with { Position = WatermarkPosition.TopLeft }).Place(size, 400, 200));
        Assert.Equal(new Rect(350, 10, 40, 10), (mark with { Position = WatermarkPosition.TopRight }).Place(size, 400, 200));
        Assert.Equal(new Rect(10, 180, 40, 10), (mark with { Position = WatermarkPosition.BottomLeft }).Place(size, 400, 200));
        Assert.Equal(new Rect(180, 95, 40, 10), (mark with { Position = WatermarkPosition.Center }).Place(size, 400, 200));
        // Bigger than the room left: against the edge, never outside.
        Assert.Equal(new Rect(0, 0, 40, 10), (mark with { Margin = 20 }).Place(size, 30, 8));
    }

    [Fact]
    public void Settings_give_a_watermark_only_when_there_is_something_to_draw()
    {
        var settings = new AppSettings();
        Assert.Null(settings.CurrentWatermark());
        settings.WatermarkEnabled = true;
        // Nothing to draw yet.
        Assert.Null(settings.CurrentWatermark());
        settings.WatermarkText = "  ACME  ";
        settings.WatermarkPosition = "top-left";
        settings.WatermarkOpacity = 40;
        var watermark = settings.CurrentWatermark()!;
        Assert.Equal("ACME", watermark.Text);
        Assert.Equal(WatermarkPosition.TopLeft, watermark.Position);
        Assert.Equal(0.4, watermark.Opacity, 3);
        Assert.False(watermark.IsImage);

        // A settings file edited by hand is brought back within the limits.
        var odd = AppSettings.Imported("""
            {"WatermarkEnabled":true,"WatermarkText":"x","WatermarkPosition":"middle","WatermarkSize":500,"WatermarkOpacity":0,
             "WatermarkMargin":-3,"WatermarkColor":"nope","WatermarkImage":"relative.png"}
            """, new AppSettings());
        Assert.Equal("bottom-right", odd.WatermarkPosition);
        Assert.Equal(30, odd.WatermarkSize);
        Assert.Equal(10, odd.WatermarkOpacity);
        Assert.Equal(0, odd.WatermarkMargin);
        Assert.Equal("#FFFFFFFF", odd.WatermarkColor);
        Assert.Equal("", odd.WatermarkImage);
        Assert.True(odd.CurrentWatermark()!.IsValid());
        Assert.False(new AppSettings().ClipboardOnly);
    }

    [AvaloniaFact]
    public void Text_is_drawn_in_its_corner_only()
    {
        var image = Solid(400, 200, Colors.White);
        var marked = WatermarkRenderer.Apply(image, Text);
        // The source is untouched.
        Assert.True(Near(At(image, 395, 195), Colors.White));
        Assert.True(CountDifferent(marked, new PixelRect(200, 150, 200, 50), Colors.White) > 50);
        Assert.Equal(0, CountDifferent(marked, new PixelRect(0, 0, 200, 140), Colors.White));
        // Nothing to draw: the image as it is.
        Assert.Same(image, WatermarkRenderer.Apply(image, Text with { Text = " " }));
        Assert.Same(image, WatermarkRenderer.Apply(image, new Watermark { ImagePath = "/no/such/logo.png" }));
    }

    [AvaloniaFact]
    public void Picture_is_drawn_at_its_height()
    {
        using var folder = new TempFolder();
        var logo = folder.File("logo.png");
        ImageIO.Save(Solid(40, 20, Colors.Blue), logo);
        var marked = WatermarkRenderer.Apply(Solid(400, 200, Colors.White),
            new Watermark { ImagePath = logo, Size = 10, Margin = 0, Opacity = 1, Position = WatermarkPosition.TopLeft });
        // 10 % of 200: 20 px high, 40 wide.
        Assert.True(Near(At(marked, 2, 2), Colors.Blue));
        Assert.True(Near(At(marked, 37, 17), Colors.Blue));
        Assert.True(Near(At(marked, 45, 25), Colors.White));
    }

    [AvaloniaFact]
    public void A_capture_keeps_its_base_without_the_mark_and_is_never_marked_twice()
    {
        using var folder = new TempFolder();
        var path = folder.File("capture.png");
        var image = Solid(400, 200, Colors.White);
        var output = WatermarkRenderer.Apply(image, Text with { Opacity = 0.5 });
        EditorDocument.SaveCapture(path, image, output, Text with { Opacity = 0.5 }, 90, ImageIO.WebPLossless);
        var saved = ImageIO.Load(path);
        Assert.Equal(output.Pixels, saved.Pixels);

        // In the editor: the base without the mark, which is drawn again on the way out.
        var document = EditorDocument.Load(path);
        Assert.NotNull(document.Watermark);
        Assert.Equal(image.Pixels, document.BaseImage.Pixels.Pixels);
        Assert.Equal(output.Pixels, document.Flatten().Pixels);
        // The text read by OCR is the capture's: without the mark.
        Assert.Equal(image.Pixels, document.Flatten(watermark: false).Pixels);
        document.Annotations.Add(new RectangleAnnotation { Start = new(10, 10), End = new(60, 60), Color = Colors.Green });
        document.Save();
        document.Annotations.Clear();
        document.Save();
        // Saved twice, opened again: the half-transparent mark is as light as the first time.
        Assert.Equal(output.Pixels, ImageIO.Load(path).Pixels);
        Assert.Equal(output.Pixels, EditorDocument.Load(path).Flatten().Pixels);

        // The file opened without its annotation file: what it shows, no mark added.
        var (basePath, jsonPath) = SidecarFiles.PathsOf(path);
        File.Delete(jsonPath);
        var plain = EditorDocument.Load(path);
        Assert.Null(plain.Watermark);
        Assert.Equal(output.Pixels, plain.Flatten().Pixels);
    }

    [AvaloniaFact]
    public void Without_a_watermark_nothing_changes_in_the_files()
    {
        using var folder = new TempFolder();
        var path = folder.File("capture.png");
        var image = Solid(100, 80, Colors.White);
        EditorDocument.SaveCapture(path, image, image, null, 90, ImageIO.WebPLossless);
        var (_, jsonPath) = SidecarFiles.PathsOf(path);
        Assert.False(File.Exists(jsonPath));

        var document = EditorDocument.Load(path);
        document.Annotations.Add(new RectangleAnnotation { Start = new(10, 10), End = new(60, 60) });
        document.Save();
        var json = File.ReadAllText(jsonPath);
        Assert.DoesNotContain("Watermark", json);
        Assert.Equal(1, JsonDocument.Parse(json).RootElement.GetProperty("Version").GetInt32());
    }

    private sealed class FakeClipboard(Func<bool> set) : IImageClipboard
    {
        public int Copies;
        public Task<bool> SetImageAsync(PixelBuffer image, byte[] png)
        {
            Copies++;
            return Task.FromResult(set());
        }

        public Task<PixelBuffer?> GetImageAsync() => Task.FromResult<PixelBuffer?>(null);
        public Task<bool> SetTextAsync(string text) => Task.FromResult(true);
        public Task<bool> SetFilesAsync(IReadOnlyList<string> paths) => Task.FromResult(true);
    }

    [Fact]
    public async Task Clipboard_only_copies_or_says_the_capture_must_be_saved()
    {
        var image = Solid(20, 10, Colors.White);
        var working = new FakeClipboard(() => true);
        Assert.True(await CaptureService.CopyOnlyAsync(working, image));
        Assert.Equal(1, working.Copies);
        // Locked by another application, or failing: saved instead, never lost.
        Assert.False(await CaptureService.CopyOnlyAsync(new FakeClipboard(() => false), image));
        Assert.False(await CaptureService.CopyOnlyAsync(new FakeClipboard(() => throw new IOException("busy")), image));
    }

    [Fact]
    public void Only_a_full_local_image_path_is_loaded_as_a_watermark()
    {
        Assert.False(Watermark.IsSafeImagePath(@"\\host\share\logo.png"));
        Assert.False(Watermark.IsSafeImagePath("//host/share/logo.png"));
        Assert.False(Watermark.IsSafeImagePath(@"\\?\C:\logo.png"));
        Assert.False(Watermark.IsSafeImagePath("logo.png"));
        Assert.False(Watermark.IsSafeImagePath("file:///tmp/logo.png"));
        Assert.False(Watermark.IsSafeImagePath(OperatingSystem.IsWindows() ? @"C:\logo.exe" : "/tmp/logo.exe"));
        Assert.True(Watermark.IsSafeImagePath(OperatingSystem.IsWindows() ? @"C:\logos\logo.png" : "/home/me/logo.png"));
        // A sidecar pointing elsewhere: no watermark at all.
        Assert.False(new Watermark { ImagePath = @"\\host\share\logo.png" }.IsValid());
        var settings = new AppSettings { WatermarkImage = "//host/share/logo.png" };
        settings.Sanitize();
        Assert.Equal("", settings.WatermarkImage);
    }

    [AvaloniaFact]
    public void An_arabic_watermark_with_digits_is_written_right_to_left()
    {
        var image = Solid(400, 120, Colors.Black);
        var arabic = WatermarkRenderer.Apply(image, Text with { Text = "حقوق 2026", Position = WatermarkPosition.Center, Size = 20 });
        Assert.NotEqual(image.Pixels, arabic.Pixels);
        Assert.Equal(Avalonia.Media.FlowDirection.RightToLeft, Snaplume.Editor.TextAnnotation.DirectionOf("حقوق 2026"));
    }
}
