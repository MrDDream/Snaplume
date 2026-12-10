using System.Text.Json;
using Avalonia;
using Avalonia.Headless.XUnit;
using Avalonia.Media;
using Snaplume.Editor;
using Snaplume.Imaging;
using static Snaplume.Tests.TestImages;

namespace Snaplume.Tests;

/// <summary>Hidden areas (pixelated, blurred, solid box) and the opacity of annotations.</summary>
[Collection(ApplicationState.Name)]
public class EditorRedactionTests
{
    private static EditorDocument Load(TempFolder folder, PixelBuffer image)
    {
        var path = folder.File("capture.png");
        ImageIO.Save(image, path);
        return EditorDocument.Load(path);
    }

    [Fact]
    public void Files_without_the_new_settings_are_written_as_before()
    {
        var annotations = new List<Annotation>
        {
            new PixelateAnnotation { Start = new Point(0, 0), End = new Point(10, 10) },
            new ArrowAnnotation { Start = new Point(0, 0), End = new Point(10, 10) },
        };
        var written = JsonSerializer.Serialize(annotations, AnnotationJson.Options);
        Assert.DoesNotContain("\"Opacity\"", written);
        Assert.DoesNotContain("\"Mode\"", written);
        Assert.DoesNotContain("\"BlurSigma\"", written);
        Assert.DoesNotContain("\"SolidColor\"", written);
        Assert.Contains("\"BlockSize\"", written);
    }

    [Fact]
    public void Mode_and_opacity_are_written_and_read_back()
    {
        var annotations = new List<Annotation>
        {
            new PixelateAnnotation { Start = new Point(0, 0), End = new Point(10, 10), Mode = RedactMode.Blur },
            new PixelateAnnotation { Start = new Point(0, 0), End = new Point(10, 10), Mode = RedactMode.Solid, Color = Colors.Navy },
            new ArrowAnnotation { Start = new Point(0, 0), End = new Point(10, 10), Opacity = 0.5 },
        };
        var written = JsonSerializer.Serialize(annotations, AnnotationJson.Options);
        Assert.Contains("\"Mode\": \"Blur\"", written);
        Assert.Contains("\"Opacity\": 0.5", written);
        var read = JsonSerializer.Deserialize<List<Annotation>>(written, AnnotationJson.Options)!;
        Assert.Equal(RedactMode.Blur, Assert.IsType<PixelateAnnotation>(read[0]).Mode);
        Assert.Equal(RedactMode.Solid, Assert.IsType<PixelateAnnotation>(read[1]).Mode);
        Assert.Equal(0.5, read[2].Opacity);
        // Out of range values are brought back in range; an unknown mode drops the area (it is never shown unhidden).
        const string oddJson = """
            [{ "type": "line", "Start": [0, 0], "End": [9, 9], "Color": "#FF000000", "Thickness": 2, "Opacity": 7 },
             { "type": "pixelate", "Start": [0, 0], "End": [9, 9], "Color": "#FF000000", "Thickness": 4, "Mode": 9 }]
            """;
        var odd = JsonSerializer.Deserialize<List<Annotation>>(oddJson, AnnotationJson.Options)!;
        Assert.Equal(1, odd[0].Opacity);
        Assert.False(odd[1].IsValid());
    }

    [Fact]
    public void Style_carries_the_mode_and_the_opacity()
    {
        var style = DrawingStyle.Default with { Opacity = 0.7, Redact = RedactMode.Solid };
        var area = new PixelateAnnotation();
        var arrow = new ArrowAnnotation();
        var stamp = new StampAnnotation();
        style.ApplyTo(area);
        style.ApplyTo(arrow);
        style.ApplyTo(stamp);
        Assert.Equal((RedactMode.Solid, 1.0), (area.Mode, area.Opacity));
        Assert.Equal(0.7, arrow.Opacity);
        Assert.Equal(1, stamp.Opacity);
        Assert.Equal(RedactMode.Solid, DrawingStyle.From(area)!.Redact);
        Assert.Equal(0.7, DrawingStyle.From(arrow)!.Opacity);
    }

    [AvaloniaFact]
    public void Every_mode_is_burnt_into_the_base_kept_on_disk()
    {
        using var folder = new TempFolder();
        var document = Load(folder, Noise(80, 40));
        var original = document.BaseImage.Pixels;
        var area = new PixelateAnnotation { Start = new Point(0, 0), End = new Point(40, 40), Thickness = 4 };
        foreach (var mode in Enum.GetValues<RedactMode>())
        {
            area.Mode = mode;
            area.Color = Colors.Navy;
            var burnt = new EditorDocumentProbe(document, area).RedactedBase();
            // Inside: changed (solid: exactly the color); outside: untouched.
            Assert.NotEqual(At(original, 10, 10), At(burnt, 10, 10));
            if (mode == RedactMode.Solid) Assert.Equal(Colors.Navy, At(burnt, 10, 10));
            Assert.Equal(At(original, 60, 20), At(burnt, 60, 20));
            // What is drawn on screen is what is burnt in.
            var flat = new EditorDocumentProbe(document, area).Flatten();
            Assert.True(Near(At(flat, 20, 20), At(burnt, 20, 20), 3), mode.ToString());
        }
    }

    [AvaloniaFact]
    public void A_blur_leaves_no_sharp_edge_inside_the_area()
    {
        // Black and white stripes 2 pixels wide: blurred, the area becomes an even gray.
        var stripes = new PixelBuffer(60, 60);
        for (int y = 0; y < 60; y++)
        for (int x = 0; x < 60; x++)
        {
            byte v = (byte)((x / 2) % 2 == 0 ? 0 : 255);
            int i = (y * 60 + x) * 4;
            stripes.Pixels[i] = stripes.Pixels[i + 1] = stripes.Pixels[i + 2] = v;
            stripes.Pixels[i + 3] = 255;
        }
        var blurred = EditorImage.Blur(stripes, 8);
        for (int x = 20; x < 40; x++)
            Assert.InRange(At(blurred, x, 30).R, 100, 155);
    }

    [AvaloniaFact]
    public void Opacity_shows_through_in_the_saved_image()
    {
        using var folder = new TempFolder();
        var document = Load(folder, Solid(40, 40, Colors.White));
        var box = new RectangleAnnotation { Start = new Point(5, 5), End = new Point(35, 35), Filled = true, Color = Colors.Black, Opacity = 0.5 };
        var flat = new EditorDocumentProbe(document, box).Flatten();
        Assert.InRange(At(flat, 20, 20).R, 110, 145);
    }

    [AvaloniaFact]
    public void A_faded_text_keeps_its_whole_outline()
    {
        using var folder = new TempFolder();
        var document = Load(folder, Solid(900, 400, Colors.White));
        PixelRect Inked(double opacity)
        {
            var text = new TextAnnotation
            {
                Position = new Point(80, 60), Text = "Wjf", FontSize = 200, Italic = true, Color = Colors.Black,
                OutlineColor = Colors.Red, Opacity = opacity,
            };
            var flat = new EditorDocumentProbe(document, text).Flatten();
            int left = int.MaxValue, top = int.MaxValue, right = -1, bottom = -1;
            for (int y = 0; y < flat.Height; y++)
            for (int x = 0; x < flat.Width; x++)
            {
                var c = At(flat, x, y);
                if (c.R > 245 && c.G > 245 && c.B > 245) continue;
                left = Math.Min(left, x); top = Math.Min(top, y); right = Math.Max(right, x); bottom = Math.Max(bottom, y);
            }
            return new PixelRect(left, top, right - left + 1, bottom - top + 1);
        }
        // The halo and the italic letters go past the text box: faded, nothing of them is cut off.
        var full = Inked(1);
        var faded = Inked(0.5);
        Assert.InRange(faded.X, full.X - 1, full.X + 1);
        Assert.InRange(faded.Y, full.Y - 1, full.Y + 1);
        Assert.InRange(faded.Right, full.Right - 1, full.Right + 1);
        Assert.InRange(faded.Bottom, full.Bottom - 1, full.Bottom + 1);
    }

    /// <summary>The document with one annotation added (without the undo history).</summary>
    private sealed class EditorDocumentProbe(EditorDocument document, Annotation annotation)
    {
        public PixelBuffer RedactedBase()
        {
            document.Annotations.Clear();
            document.Annotations.Add(annotation);
            return document.RedactedBase();
        }

        public PixelBuffer Flatten()
        {
            document.Annotations.Clear();
            document.Annotations.Add(annotation);
            return document.Flatten();
        }
    }
}
