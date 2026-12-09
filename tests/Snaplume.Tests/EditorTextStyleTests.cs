using System.Text.Json;
using Avalonia;
using Avalonia.Headless.XUnit;
using Avalonia.Media;
using Snaplume.Editor;
using Snaplume.Imaging;
using static Snaplume.Tests.TestImages;

namespace Snaplume.Tests;

/// <summary>Font, bold, italic, alignment and outline of texts.</summary>
[Collection(ApplicationState.Name)]
public class EditorTextStyleTests
{
    [Fact]
    public void A_text_in_the_default_style_is_written_as_before()
    {
        var written = JsonSerializer.Serialize(new List<Annotation> { new TextAnnotation { Text = "Hi" } }, AnnotationJson.Options);
        foreach (var name in new[] { "FontName", "Bold", "Italic", "Align", "OutlineColor" })
            Assert.DoesNotContain($"\"{name}\"", written);
    }

    [Fact]
    public void Text_style_is_written_and_read_back()
    {
        var text = new TextAnnotation
        {
            Text = "Hi", FontName = "DejaVu Serif", Bold = true, Italic = true, Align = TextAlign.Center, OutlineColor = Colors.Transparent,
        };
        var written = JsonSerializer.Serialize(new List<Annotation> { text }, AnnotationJson.Options);
        var read = Assert.IsType<TextAnnotation>(JsonSerializer.Deserialize<List<Annotation>>(written, AnnotationJson.Options)![0]);
        Assert.Equal(("DejaVu Serif", true, true, TextAlign.Center), (read.FontName, read.Bold, read.Italic, read.Align));
        Assert.Equal(0, read.OutlineColor!.Value.A);
        Assert.True(read.IsValid());

        // The style follows the text to the next ones (and to the presets).
        var style = DrawingStyle.From(read)!;
        var next = new TextAnnotation();
        style.ApplyTo(next);
        Assert.Equal((read.FontName, read.Bold, read.Italic, read.Align, read.OutlineColor), (next.FontName, next.Bold, next.Italic, next.Align, next.OutlineColor));
    }

    [Theory]
    [InlineData("avares://Snaplume/Assets#Inter")]
    [InlineData("file:///tmp/font.ttf")]
    [InlineData("Arial, Comic Sans MS")]
    [InlineData("C:\\Windows\\Fonts\\arial.ttf")]
    [InlineData("Bad\nname")]
    public void A_font_name_cannot_point_to_a_file(string name)
    {
        Assert.False(TextAnnotation.IsValidFontName(name));
        Assert.False(new TextAnnotation { Text = "x", FontName = name }.IsValid());
        // Drawn in the default font all the same.
        Assert.Same(TextAnnotation.Font, TextAnnotation.FamilyOf(name));
    }

    [AvaloniaFact]
    public void A_missing_font_falls_back_to_the_default_one()
    {
        var missing = new TextAnnotation { Text = "Hello world", FontName = "No Such Font 4242" };
        var plain = new TextAnnotation { Text = "Hello world" };
        Assert.True(missing.IsValid());
        Assert.Equal(plain.GetBounds().Size, missing.GetBounds().Size);
    }

    [AvaloniaFact]
    public void Bold_and_italic_change_the_face_of_the_text()
    {
        // Measured as the font itself lays it out: some fonts have no semi-bold (DejaVu Sans), so their bold is not wider.
        const string sample = "Bold text is wider";
        static double Width(FontWeight weight, FontStyle style) => new FormattedText(sample, System.Globalization.CultureInfo.CurrentUICulture,
            FlowDirection.LeftToRight, new Typeface(TextAnnotation.FamilyOf("Inter"), style, weight), 40, Brushes.Black).WidthIncludingTrailingWhitespace;

        foreach (var (bold, italic) in new[] { (false, false), (true, false), (false, true), (true, true) })
        {
            var text = new TextAnnotation { Text = sample, FontSize = 40, FontName = "Inter", Bold = bold, Italic = italic };
            double expected = Width(bold ? FontWeight.Bold : FontWeight.SemiBold, italic ? FontStyle.Italic : FontStyle.Normal);
            Assert.Equal(expected + 2 * TextAnnotation.Pad, text.GetBounds().Width, 3);
        }
    }

    [AvaloniaFact]
    public void Lines_are_aligned_within_the_text()
    {
        double FirstLineCenter(TextAlign align)
        {
            using var folder = new TempFolder();
            var path = folder.File("capture.png");
            ImageIO.Save(Solid(400, 160, Colors.White), path);
            var document = EditorDocument.Load(path);
            var text = new TextAnnotation
            {
                Text = "i\nwide second line", Position = new Point(10, 10), Color = Colors.Black, OutlineColor = Colors.Transparent, Align = align,
            };
            document.Annotations.Add(text);
            var flat = document.Flatten();
            var bounds = text.GetBounds();
            // Dark pixels of the first line only.
            int top = (int)bounds.Y + 2, bottom = (int)(bounds.Y + bounds.Height / 2) - 4;
            var xs = new List<int>();
            for (int y = top; y < bottom; y++)
            for (int x = 0; x < 400; x++)
                if (At(flat, x, y).R < 100) xs.Add(x);
            Assert.NotEmpty(xs);
            return ((xs.Average() - bounds.X) / bounds.Width);
        }

        Assert.InRange(FirstLineCenter(TextAlign.Start), 0, 0.2);
        Assert.InRange(FirstLineCenter(TextAlign.Center), 0.4, 0.6);
        Assert.InRange(FirstLineCenter(TextAlign.End), 0.8, 1);
    }

    [AvaloniaFact]
    public void The_outline_can_be_chosen_or_removed()
    {
        int Count(Color? outline, Color wanted)
        {
            using var folder = new TempFolder();
            var path = folder.File("capture.png");
            ImageIO.Save(Solid(200, 80, Color.FromRgb(128, 128, 128)), path);
            var document = EditorDocument.Load(path);
            document.Annotations.Add(new TextAnnotation { Text = "Outline", Position = new Point(5, 5), FontSize = 40, Color = Colors.Red, OutlineColor = outline });
            var flat = document.Flatten();
            int n = 0;
            for (int y = 0; y < 80; y++)
            for (int x = 0; x < 200; x++)
                if (Near(At(flat, x, y), wanted, 10)) n++;
            return n;
        }

        // Red is dark enough for the automatic white halo.
        Assert.True(Count(null, Colors.White) > 50);
        Assert.True(Count(Colors.Blue, Colors.Blue) > 50);
        Assert.Equal(0, Count(Colors.Transparent, Colors.White));
        Assert.Equal(0, Count(Colors.Transparent, Colors.Black));
    }

    [AvaloniaFact]
    public void A_text_preset_keeps_its_font_and_outline()
    {
        using var folder = new TempFolder();
        var previous = ToolPresets.FilePath;
        try
        {
            ToolPresets.FilePath = folder.File("presets.json");
            ToolPresets.Reload();
            var style = DrawingStyle.Default with { FontName = "DejaVu Serif", Bold = true, Italic = true, Align = TextAlign.End, Outline = Colors.Blue };
            Assert.True(ToolPresets.Add(new ToolPreset(EditorTool.Text, style)));
            ToolPresets.Reload();
            Assert.Contains(ToolPresets.For(EditorTool.Text), p => p.Style == style);

            // A preset naming a font file is dropped, the others kept.
            File.WriteAllText(ToolPresets.FilePath, """
                [ { "Tool": "Text", "Color": "#FF000000", "Thickness": 2, "FontSize": 24, "FontName": "file:///x.ttf" },
                  { "Tool": "Text", "Color": "#FF000000", "Thickness": 2, "FontSize": 30 } ]
                """);
            ToolPresets.Reload();
            Assert.Equal(30, Assert.Single(ToolPresets.For(EditorTool.Text)).Style.FontSize);
        }
        finally
        {
            ToolPresets.FilePath = previous;
            ToolPresets.Reload();
        }
    }
}
