using System.Text.Json;
using Avalonia;
using Avalonia.Headless.XUnit;
using Avalonia.Media;
using Snaplume.Editor;
using Snaplume.Imaging;
using static Snaplume.Tests.TestImages;

namespace Snaplume.Tests;

/// <summary>Copy and paste of a style between annotations, and the personal stamps made from the user's images.</summary>
[Collection(ApplicationState.Name)]
public class StyleAndStampTests
{
    [Fact]
    public void A_style_goes_only_where_it_makes_sense()
    {
        var arrow = DrawingStyle.Default with { Color = Colors.Blue, Thickness = 8, Opacity = 0.5, Heads = ArrowHeads.Both };
        var box = DrawingStyle.Default with { Color = Colors.Red, Thickness = 2, Fill = true };

        // Arrow to rectangle: color, thickness and opacity; the rectangle stays filled.
        var pasted = DrawingStyle.Transfer(box, EditorTool.Rectangle, arrow, EditorTool.Arrow);
        Assert.Equal((Colors.Blue, 8.0, true), (pasted.Color, pasted.Thickness, pasted.Fill));
        Assert.Equal(DrawingStyle.Default.Heads, pasted.Heads);

        // Rectangle to ellipse: the same family, the fill goes too.
        var round = DrawingStyle.Transfer(DrawingStyle.Default, EditorTool.Ellipse, box, EditorTool.Rectangle);
        Assert.True(round.Fill);

        // Text to text: the font and its outline.
        var title = DrawingStyle.Default with { FontSize = 40, FontName = "Serif", Bold = true, Outline = Colors.White };
        var text = DrawingStyle.Transfer(DrawingStyle.Default, EditorTool.Text, title, EditorTool.Text);
        Assert.Equal((40.0, "Serif", true, (Color?)Colors.White), (text.FontSize, text.FontName, text.Bold, text.Outline));

        // A hidden area only takes the style of another hidden area.
        var blur = DrawingStyle.Default with { Redact = RedactMode.Blur, Thickness = 12 };
        Assert.Same(blur, DrawingStyle.Transfer(blur, EditorTool.Pixelate, arrow, EditorTool.Arrow));
        Assert.Equal(RedactMode.Solid, DrawingStyle.Transfer(blur, EditorTool.Pixelate, blur with { Redact = RedactMode.Solid }, EditorTool.Pixelate).Redact);
    }

    [AvaloniaFact]
    public void An_imported_image_becomes_a_stamp_kept_in_its_folder()
    {
        using var folder = new TempFolder();
        string stamps = Path.Combine(folder.Path, "stamps");
        var previous = UserStamps.Folder;
        try
        {
            UserStamps.Folder = stamps;
            var source = folder.File("logo.png");
            ImageIO.Save(Solid(1000, 600, Colors.Orange), source);

            var stamp = Assert.IsType<StampDefinition>(UserStamps.Import(source));
            Assert.StartsWith(UserStamps.IdPrefix, stamp.Id);
            Assert.Equal(UserStamps.Category, stamp.Category);
            // Placed 128 wide, the ratio kept; the file at most 512 px.
            Assert.Equal((128, 76.8), (stamp.Width, Math.Round(stamp.Height, 1)));
            var file = Assert.Single(Directory.GetFiles(stamps));
            Assert.Equal((512, 307), ImageIO.ReadSize(file));

            // The same image again is the same stamp; found through the library too.
            Assert.Same(stamp, UserStamps.Import(source));
            Assert.Same(stamp, StampLibrary.Find(stamp.Id));

            // Read again from the folder (another session).
            UserStamps.Folder = stamps;
            Assert.Equal(stamp.Id, Assert.Single(UserStamps.All).Id);
            Assert.NotNull(UserStamps.DataOf(stamp.Id));

            Assert.True(UserStamps.Remove(stamp.Id));
            Assert.Empty(Directory.GetFiles(stamps));
            Assert.Empty(UserStamps.All);
            Assert.Null(StampLibrary.Find(stamp.Id));

            // Not an image: nothing is made.
            File.WriteAllText(folder.File("notes.png"), "not an image");
            Assert.Null(UserStamps.Import(folder.File("notes.png")));
        }
        finally
        {
            UserStamps.Folder = previous;
        }
    }

    [AvaloniaFact]
    public void A_detailed_photo_is_made_light_enough_to_travel_with_the_document()
    {
        using var folder = new TempFolder();
        var previous = UserStamps.Folder;
        try
        {
            UserStamps.Folder = null;
            var source = folder.File("photo.png");
            ImageIO.Save(Noise(900, 900), source);
            var stamp = Assert.IsType<StampDefinition>(UserStamps.Import(source));
            var data = UserStamps.DataOf(stamp.Id)!;
            Assert.True(data.Length <= UserStamps.MaxDataLength);
            Assert.True(Convert.FromBase64String(data).Length <= UserStamps.MaxBytes);
        }
        finally
        {
            UserStamps.Folder = previous;
        }
    }

    [AvaloniaFact]
    public void A_placed_personal_stamp_carries_its_image_and_older_files_read_the_same()
    {
        using var folder = new TempFolder();
        var previous = UserStamps.Folder;
        try
        {
            UserStamps.Folder = null;
            var source = folder.File("logo.png");
            ImageIO.Save(Solid(64, 64, Colors.Green), source);
            var definition = UserStamps.Import(source)!;
            var stamp = new StampAnnotation { StampId = definition.Id, ImageData = UserStamps.DataOf(definition.Id), Start = new(10, 10), End = new(74, 74) };

            var json = JsonSerializer.Serialize<Annotation>(stamp, AnnotationJson.Options);
            var read = Assert.IsType<StampAnnotation>(JsonSerializer.Deserialize<Annotation>(json, AnnotationJson.Options));
            Assert.Equal(stamp.ImageData, read.ImageData);
            Assert.True(read.IsValid());

            // Gone from this computer's list: the document still draws it from what it carries.
            UserStamps.Remove(definition.Id);
            Assert.Null(StampLibrary.Find(read.StampId));
            Assert.NotNull(UserStamps.FromData(read.StampId, read.ImageData));
            Assert.Null(UserStamps.FromData(read.StampId, "%%% not base64"));

            // A built-in stamp writes nothing more than before, and a 1.4 file reads without the image.
            var builtIn = new StampAnnotation { StampId = "ok-circle", Start = new(0, 0), End = new(64, 64) };
            var builtInJson = JsonSerializer.Serialize<Annotation>(builtIn, AnnotationJson.Options);
            Assert.DoesNotContain("ImageData", builtInJson);
            var old = Assert.IsType<StampAnnotation>(JsonSerializer.Deserialize<Annotation>(builtInJson, AnnotationJson.Options));
            Assert.Null(old.ImageData);
            Assert.Equal("ok-circle", old.StampId);

            // Far too large: not a valid annotation.
            Assert.False(new StampAnnotation { StampId = definition.Id, ImageData = new string('A', UserStamps.MaxDataLength + 4), End = new(10, 10) }.IsValid());
        }
        finally
        {
            UserStamps.Folder = previous;
        }
    }
}
