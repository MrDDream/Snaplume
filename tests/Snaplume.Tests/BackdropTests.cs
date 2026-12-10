using System.Text.Json;
using Avalonia.Headless.XUnit;
using Avalonia.Media;
using Snaplume.Editor;
using Snaplume.Imaging;
using static Snaplume.Tests.TestImages;

namespace Snaplume.Tests;

/// <summary>The backdrop of the image effects: margin, shape, gradient, size check and file compatibility.</summary>
public class BackdropTests
{
    [Fact]
    public void Margin_is_the_same_on_each_side_and_widened_to_the_shape()
    {
        var frame = ImageEffects.None with { Frame = 40 };
        Assert.Equal(new Int32Thickness(40, 40, 40, 40), frame.GetPadding(200, 100));
        // 280 x 180 widened to 16:9 (320 x 180), the image centered.
        Assert.Equal(new Int32Thickness(60, 40, 60, 40), (frame with { FrameRatio = FrameRatio.Wide }).GetPadding(200, 100));
        // ... and to a square (280 x 280).
        Assert.Equal(new Int32Thickness(40, 90, 40, 90), (frame with { FrameRatio = FrameRatio.Square }).GetPadding(200, 100));
        // A shape alone: the image fills the short side.
        var standard = (ImageEffects.None with { FrameRatio = FrameRatio.Standard }).GetPadding(100, 100);
        Assert.Equal((0, 0), (standard.Top, standard.Bottom));
        Assert.Equal(134, 100 + standard.Left + standard.Right);
        Assert.True(Math.Abs(standard.Left - standard.Right) <= 1);

        // The shadow is offset, but with a backdrop the image stays centered.
        var shadow = ImageEffects.None with { Shadow = true, ShadowOffsetX = 10, ShadowOffsetY = 10 };
        var alone = shadow.GetPadding(200, 100);
        Assert.NotEqual(alone.Left, alone.Right);
        var framed = (shadow with { Frame = 20 }).GetPadding(200, 100);
        Assert.Equal(framed.Left, framed.Right);
        Assert.Equal(framed.Top, framed.Bottom);
        Assert.Equal(Math.Max(alone.Left, alone.Right) + 20, framed.Left);
    }

    [Fact]
    public void A_backdrop_too_big_to_save_is_refused()
    {
        var wide = ImageEffects.None with { FrameRatio = FrameRatio.Wide };
        // A very long capture made 16:9 is about 2.8 billion pixels.
        Assert.False(EditorDocument.FitsWith(1000, 40000, wide));
        Assert.Throws<InvalidDataException>(() => EffectsRenderer.For(wide, 1000, 40000));
        Assert.True(EditorDocument.FitsWith(1000, 40000, wide with { FrameRatio = FrameRatio.Free, Frame = 100 }));
        Assert.True(EditorDocument.FitsWith(1920, 1080, wide with { Frame = ImageEffects.MaxFrame }));
    }

    [AvaloniaFact]
    public void Gradient_goes_from_the_background_to_the_end_color_along_the_angle()
    {
        using var folder = new TempFolder();
        var path = folder.File("capture.png");
        ImageIO.Save(Solid(100, 100, Colors.White), path);
        var document = EditorDocument.Load(path);
        document.SetEffects(ImageEffects.None with { Frame = 50, Background = Colors.Red, FrameEnd = Colors.Blue, FrameAngle = 0 });

        var image = document.Flatten();
        Assert.Equal((200, 200), (image.Width, image.Height));
        Assert.True(Near(At(image, 1, 100), Colors.Red, 12));
        Assert.True(Near(At(image, 198, 100), Colors.Blue, 12));
        Assert.True(Near(At(image, 100, 100), Colors.White));
        // Halfway, a mix of both.
        var middle = At(image, 100, 20);
        Assert.InRange(middle.R, 90, 165);
        Assert.InRange(middle.B, 90, 165);

        // At 90°, from top to bottom.
        document.SetEffects(document.Effects with { FrameAngle = 90 });
        image = document.Flatten();
        Assert.True(Near(At(image, 100, 1), Colors.Red, 12));
        Assert.True(Near(At(image, 100, 198), Colors.Blue, 12));

        // Without an end color, a solid backdrop.
        document.SetEffects(document.Effects with { FrameEnd = null });
        image = document.Flatten();
        Assert.True(Near(At(image, 198, 198), Colors.Red));
    }

    [Fact]
    public void Effects_without_backdrop_are_written_as_before_and_a_backdrop_is_read_back()
    {
        var plain = ImageEffects.None with { Shadow = true, CornerRadius = 8 };
        var json = JsonSerializer.Serialize(plain, AnnotationJson.Options);
        Assert.DoesNotContain("Frame", json);
        Assert.Equal(plain, JsonSerializer.Deserialize<ImageEffects>(json, AnnotationJson.Options));

        var showcase = plain with { Frame = 48, FrameEnd = Colors.Purple, FrameAngle = 120, FrameRatio = FrameRatio.Square };
        json = JsonSerializer.Serialize(showcase, AnnotationJson.Options);
        Assert.Contains("FrameEnd", json);
        Assert.Equal(showcase, JsonSerializer.Deserialize<ImageEffects>(json, AnnotationJson.Options));
        // A file of an older version has none of them: no backdrop.
        var old = JsonSerializer.Deserialize<ImageEffects>("""{"Shadow":true}""", AnnotationJson.Options)!;
        Assert.False(old.HasBackdrop);

        Assert.True(showcase.IsValid());
        Assert.False((showcase with { Frame = -1 }).IsValid());
        Assert.False((showcase with { FrameRatio = (FrameRatio)9 }).IsValid());
        Assert.Equal(24, showcase.Scaled(0.5).Frame);
    }
}
