using Avalonia;
using Snaplume.Editor;

namespace Snaplume.Tests;

/// <summary>Sticking to edges and centers, lining up and spacing out: the pure computations behind the editor's guides.</summary>
public class SnappingTests
{
    private static readonly Rect Other = new(100, 100, 50, 40);

    [Fact]
    public void An_edge_close_enough_sticks_to_the_edge_of_another()
    {
        // The left edge would land at 103: it goes to 100, the other one's left edge, with a vertical guide.
        var (offset, guides) = Snapping.Snap(new Rect(0, 300, 10, 10), new Vector(103, 0), [Other], tolerance: 6);
        Assert.Equal(new Vector(100, 0), offset);
        var guide = Assert.Single(guides);
        Assert.True(guide.Vertical);
        Assert.Equal(100, guide.Position);
        Assert.Equal((100, 310), (guide.From, guide.To));
    }

    [Fact]
    public void Centers_stick_to_centers_and_each_axis_on_its_own()
    {
        // Center X 123 near 125, center Y 118 near 120 (closer than any edge).
        var (offset, guides) = Snapping.Snap(new Rect(0, 0, 10, 10), new Vector(118, 113), [Other], tolerance: 6);
        Assert.Equal(new Vector(120, 115), offset);
        Assert.Contains(guides, g => g.Vertical && g.Position == 125);
        Assert.Contains(guides, g => !g.Vertical && g.Position == 120);
    }

    [Fact]
    public void Nothing_sticks_beyond_the_tolerance_or_without_candidates()
    {
        var (offset, guides) = Snapping.Snap(new Rect(0, 300, 10, 10), new Vector(80, 0), [Other], tolerance: 6);
        Assert.Equal(new Vector(80, 0), offset);
        Assert.Empty(guides);
        var (alone, none) = Snapping.Snap(new Rect(0, 0, 20, 20), new Vector(5, 5), [], tolerance: 6);
        Assert.Equal(new Vector(5, 5), alone);
        Assert.Empty(none);
    }

    [Fact]
    public void A_dragged_corner_sticks_to_the_nearest_line()
    {
        var (p, guides) = Snapping.SnapPoint(new Point(147, 30), [Other], tolerance: 6);
        Assert.Equal(new Point(150, 30), p);
        Assert.Single(guides);
        Assert.Equal(new Point(300, 300), Snapping.SnapPoint(new Point(300, 300), [Other], 6).Point);
    }

    [Fact]
    public void A_group_is_lined_up_on_its_outermost_edge_or_its_middle()
    {
        Rect[] rects = [new(10, 0, 20, 10), new(40, 50, 40, 30), new(0, 20, 10, 10)];
        Assert.Equal([new Vector(-10, 0), new Vector(-40, 0), default], Snapping.Align(rects, AlignKind.Left));
        Assert.Equal([new Vector(50, 0), default, new Vector(70, 0)], Snapping.Align(rects, AlignKind.Right));
        Assert.Equal([default, new Vector(0, -50), new Vector(0, -20)], Snapping.Align(rects, AlignKind.Top));
        // The group goes from 0 to 80: centered at 40.
        Assert.Equal([new Vector(20, 0), new Vector(-20, 0), new Vector(35, 0)], Snapping.Align(rects, AlignKind.Center));
        Assert.Empty(Snapping.Align([], AlignKind.Bottom));
    }

    [Fact]
    public void A_group_is_spaced_out_evenly_between_its_outermost()
    {
        // From 0 to 100, 3 boxes of 10: gaps of 35, whatever the order in the list.
        Rect[] rects = [new(90, 0, 10, 10), new(0, 5, 10, 10), new(20, 0, 10, 10)];
        var offsets = Snapping.Distribute(rects, horizontally: true);
        Assert.Equal([default, default, new Vector(25, 0)], offsets);
        Assert.Equal([default, default], Snapping.Distribute([new(0, 0, 1, 1), new(5, 5, 1, 1)], horizontally: false));
    }
}
