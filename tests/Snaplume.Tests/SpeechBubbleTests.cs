using System.Text.Json;
using Avalonia;
using Avalonia.Headless.XUnit;
using Avalonia.Media;
using Snaplume.Editor;
using Snaplume.Imaging;
using Xunit;
using static Snaplume.Tests.TestImages;

namespace Snaplume.Tests;

[Collection(ApplicationState.Name)]
public class SpeechBubbleTests
{
    private static TextAnnotation Bubble() => new()
    {
        Position = new Point(100, 40), Text = "Click here", FontSize = 20, HasBackground = true, Tail = new Point(90, 160), Color = Colors.Black,
    };

    [AvaloniaFact]
    public void A_text_without_a_tail_is_written_as_before_and_a_bubble_comes_back()
    {
        var plain = new TextAnnotation { Position = new Point(1, 1), Text = "a" };
        Assert.DoesNotContain("\"Tail\"", JsonSerializer.Serialize<Annotation>(plain, AnnotationJson.Options));
        var json = JsonSerializer.Serialize<Annotation>(Bubble(), AnnotationJson.Options);
        var read = Assert.IsType<TextAnnotation>(JsonSerializer.Deserialize<Annotation>(json, AnnotationJson.Options));
        Assert.Equal(new Point(90, 160), read.Tail);
        Assert.True(read.HasBackground);
    }

    [AvaloniaFact]
    public void The_style_adds_or_removes_the_tail()
    {
        var text = new TextAnnotation { Position = new Point(10, 10), Text = "Hello", FontSize = 20 };
        (DrawingStyle.Default with { Bubble = true }).ApplyTo(text, new Rect(0, 0, 400, 300));
        Assert.True(text.HasBackground);
        var tail = Assert.NotNull(text.Tail);
        Assert.True(tail.Y > text.GetBounds().Bottom);
        var style = DrawingStyle.From(text)!;
        Assert.True(style.Bubble);
        Assert.False(style.Fill);
        // Another color keeps the tail where it is; without the bubble it goes.
        (style with { Color = Colors.Blue }).ApplyTo(text);
        Assert.Equal(tail, text.Tail);
        (style with { Bubble = false }).ApplyTo(text);
        Assert.Null(text.Tail);
        Assert.False(text.HasBackground);
    }

    [AvaloniaFact]
    public void The_tail_is_drawn_hit_dragged_and_follows_the_text()
    {
        var bubble = Bubble();
        Assert.Equal([new Point(90, 160)], bubble.GetHandles());
        Assert.True(bubble.HitTest(new Point(91, 150), 2));
        Assert.True(bubble.GetRenderBounds().Contains(new Point(90, 160)));
        bubble.MoveHandle(0, new Point(300, 60));
        Assert.Equal(new Point(300, 60), bubble.Tail);
        bubble.Translate(new Vector(5, 5));
        Assert.Equal(new Point(305, 65), bubble.Tail);

        // Drawn: white near the tip, inside the tail.
        using var folder = new TempFolder();
        var path = folder.File("capture.png");
        ImageIO.Save(Solid(400, 220, Colors.Navy), path);
        var document = EditorDocument.Load(path);
        document.Annotations.Add(Bubble());
        var flat = document.Flatten();
        var c = At(flat, 107, 100);
        Assert.True(c.R > 200 && c.G > 200 && c.B > 200, c.ToString());
    }

    [AvaloniaFact]
    public void A_new_bubble_keeps_its_tail_below_text_of_several_lines()
    {
        var text = new TextAnnotation { Position = new Point(20, 20), Text = "", FontSize = 24 };
        (DrawingStyle.Default with { Bubble = true }).ApplyTo(text, new Rect(0, 0, 800, 600));
        // Typed afterwards: four lines, far past the tail placed under an empty line.
        text.Text = "one\ntwo\nthree\nfour";
        Assert.True(text.GetBounds().Contains(text.Tail!.Value));
        text.FitTail(wasDefault: true, new Rect(0, 0, 800, 600));
        Assert.True(text.Tail!.Value.Y > text.GetBounds().Bottom);
    }

    [AvaloniaFact]
    public void A_tail_covered_by_the_box_is_still_drawn_below_it()
    {
        var bubble = Bubble();
        bubble.Tail = bubble.GetBounds().Center;
        var handle = Assert.Single(bubble.GetHandles());
        Assert.True(handle.Y > bubble.GetBounds().Bottom);
        Assert.True(bubble.GetRenderBounds().Contains(handle));
        // A tail moved by hand, outside the box, stays where it was put.
        bubble.Tail = new Point(400, 300);
        bubble.FitTail(wasDefault: false);
        Assert.Equal(new Point(400, 300), bubble.Tail);
    }
}
