using System.Text.Json;
using Avalonia;
using Avalonia.Headless.XUnit;
using Avalonia.Media;
using Snaplume.Imaging;
using Snaplume.Editor;
using Xunit;
using static Snaplume.Tests.TestImages;

namespace Snaplume.Tests;

public class CurvesAndStepsTests
{
    [Fact]
    public void A_straight_arrow_is_written_as_before_and_a_curve_comes_back()
    {
        var straight = new ArrowAnnotation { Start = new Point(0, 0), End = new Point(100, 0) };
        Assert.DoesNotContain("\"Control\"", JsonSerializer.Serialize<Annotation>(straight, AnnotationJson.Options));

        var curved = new ArrowAnnotation { Start = new Point(0, 0), End = new Point(100, 0), Control = new Point(50, 80) };
        var json = JsonSerializer.Serialize<Annotation>(curved, AnnotationJson.Options);
        Assert.Contains("\"Control\"", json);
        var read = Assert.IsType<ArrowAnnotation>(JsonSerializer.Deserialize<Annotation>(json, AnnotationJson.Options));
        Assert.Equal(new Point(50, 80), read.Control);
        Assert.True(read.IsValid());
        // A file of 1.4 (no control point) still reads as a straight line.
        var old = JsonSerializer.Deserialize<Annotation>("""{ "type": "line", "Start": [0, 0], "End": [9, 9], "Color": "#FF000000", "Thickness": 2 }""",
            AnnotationJson.Options);
        Assert.Null(Assert.IsType<LineAnnotation>(old).Control);
    }

    [Fact]
    public void The_middle_handle_bends_the_line_through_the_mouse()
    {
        var line = new LineAnnotation { Start = new Point(0, 0), End = new Point(100, 0), Thickness = 4 };
        Assert.Equal(new Point(50, 0), line.GetHandles()[2]);
        line.MoveHandle(2, new Point(50, 40));
        Assert.Equal(new Point(50, 80), line.Control);
        Assert.Equal(new Point(50, 40), line.Middle);
        // Hit on the curve, not on the straight line it replaced.
        Assert.True(line.HitTest(new Point(50, 40), 2));
        Assert.False(line.HitTest(new Point(50, 0), 2));
        Assert.True(line.GetBounds().Contains(new Point(50, 41)));
    }

    [Fact]
    public void A_curve_follows_moves_turns_and_resizes()
    {
        var arrow = new ArrowAnnotation { Start = new Point(0, 0), End = new Point(100, 0), Control = new Point(50, 80) };
        arrow.Translate(new Vector(10, 5));
        Assert.Equal(new Point(60, 85), arrow.Control);
        // A quarter turn of a 200 × 100 image: (x, y) → (100 − y, x).
        arrow.Transform(p => new Point(100 - p.Y, p.X));
        Assert.Equal(new Point(15, 60), arrow.Control);
        arrow.Scale(2, 0.5);
        Assert.Equal(new Point(30, 30), arrow.Control);
    }

    private static StepAnnotation Step(int number) => new() { Number = number };

    [Fact]
    public void Deleting_a_step_moves_the_later_ones_down()
    {
        var steps = new List<Annotation> { Step(1), Step(2), Step(3), Step(4) };
        var removed = steps[1];
        steps.Remove(removed);
        Assert.True(StepNumbering.CloseGaps(steps, [removed]));
        Assert.Equal([1, 2, 3], steps.Cast<StepAnnotation>().Select(s => s.Number));

        // Another step still has the number: nothing moves.
        steps = [Step(1), Step(2), Step(2), Step(3)];
        removed = steps[2];
        steps.Remove(removed);
        Assert.False(StepNumbering.CloseGaps(steps, [removed]));
        Assert.Equal([1, 2, 3], steps.Cast<StepAnnotation>().Select(s => s.Number));
    }

    [Fact]
    public void Renumbering_follows_the_numbers_then_the_order()
    {
        var a = Step(5);
        var b = Step(2);
        var c = Step(2);
        var arrow = new ArrowAnnotation();
        var annotations = new List<Annotation> { a, arrow, b, c };
        Assert.True(StepNumbering.NeedsRenumber(annotations));
        Assert.True(StepNumbering.Renumber(annotations));
        Assert.Equal((3, 1, 2), (a.Number, b.Number, c.Number));
        Assert.False(StepNumbering.NeedsRenumber(annotations));
        Assert.False(StepNumbering.Renumber(annotations));
        Assert.False(StepNumbering.NeedsRenumber([arrow]));
    }

    [AvaloniaFact]
    public void A_u_shaped_arrow_keeps_full_heads_when_its_ends_meet()
    {
        var u = new ArrowAnnotation { Start = new Point(100, 40), End = new Point(103, 40), Control = new Point(100, 300) };
        Assert.True(u.PathLength > 100);
        using var folder = new TempFolder();
        var path = folder.File("u.png");
        ImageIO.Save(Solid(300, 300, Colors.White), path);
        var document = EditorDocument.Load(path);
        document.Annotations.Add(new ArrowAnnotation
        {
            Start = new Point(100, 40), End = new Point(100, 40), Control = new Point(100, 280), Color = Colors.Red, Thickness = 4,
        });
        var image = document.Flatten();
        // The shaft and a full head are drawn, although both ends are at the same point.
        int red = 0;
        for (int i = 0; i < image.Pixels.Length; i += 4)
            if (image.Pixels[i + 2] > 200 && image.Pixels[i + 1] < 80 && image.Pixels[i] < 80) red++;
        Assert.True(red > 500, $"{red} red pixels");
    }
}
