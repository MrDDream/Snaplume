using Avalonia;

namespace Snaplume.Editor;

/// <summary>A guide line shown while something sticks to it: vertical at X (or horizontal at Y), from one end to the other.</summary>
public readonly record struct SnapGuide(bool Vertical, double Position, double From, double To);

/// <summary>How a group of annotations is lined up.</summary>
public enum AlignKind { Left, Center, Right, Top, Middle, Bottom }

/// <summary>
/// Sticking to the edges and centers of the other annotations and of the image while something is moved, resized
/// or drawn; lining up and spacing out a group. Pure: rectangles in, offsets and guide lines out.
/// </summary>
public static class Snapping
{
    /// <summary>Two lines this close are the same one (half a pixel, so the guides do not flicker).</summary>
    private const double Same = 0.5;

    /// <summary>
    /// The offset that brings <paramref name="moving"/> (moved by <paramref name="wanted"/>) against the nearest edge
    /// or center of a candidate within <paramref name="tolerance"/>, each axis on its own, and the guides to draw.
    /// </summary>
    public static (Vector Offset, IReadOnlyList<SnapGuide> Guides) Snap(Rect moving, Vector wanted, IReadOnlyList<Rect> candidates, double tolerance)
    {
        var moved = Rects.Offset(moving, wanted);
        double dx = Nearest(Lines(moved, vertical: true), candidates, vertical: true, tolerance);
        double dy = Nearest(Lines(moved, vertical: false), candidates, vertical: false, tolerance);
        var offset = new Vector(wanted.X + dx, wanted.Y + dy);
        return (offset, Guides(Rects.Offset(moving, offset), candidates));
    }

    /// <summary>A point (a corner or end being dragged) brought on the nearest line within the tolerance, and its guides.</summary>
    public static (Point Point, IReadOnlyList<SnapGuide> Guides) SnapPoint(Point p, IReadOnlyList<Rect> candidates, double tolerance)
    {
        double dx = Nearest([p.X], candidates, vertical: true, tolerance);
        double dy = Nearest([p.Y], candidates, vertical: false, tolerance);
        var snapped = new Point(p.X + dx, p.Y + dy);
        return (snapped, Guides(new Rect(snapped, snapped), candidates));
    }

    /// <summary>The guides of a rectangle already in place: every line it shares with a candidate, across both.</summary>
    public static IReadOnlyList<SnapGuide> Guides(Rect r, IReadOnlyList<Rect> candidates)
    {
        var guides = new List<SnapGuide>();
        foreach (bool vertical in (bool[])[true, false])
        {
            foreach (double line in Lines(r, vertical).Distinct())
            {
                double from = vertical ? r.Top : r.Left, to = vertical ? r.Bottom : r.Right;
                bool found = false;
                foreach (var c in candidates)
                {
                    if (!Lines(c, vertical).Any(l => Math.Abs(l - line) <= Same)) continue;
                    found = true;
                    from = Math.Min(from, vertical ? c.Top : c.Left);
                    to = Math.Max(to, vertical ? c.Bottom : c.Right);
                }
                if (found) guides.Add(new SnapGuide(vertical, line, from, to));
            }
        }
        return guides;
    }

    /// <summary>The offset of each rectangle that lines it up with the others (on the outermost edge, or the middle of the group).</summary>
    public static Vector[] Align(IReadOnlyList<Rect> rects, AlignKind kind)
    {
        if (rects.Count == 0) return [];
        var all = rects.Aggregate(Rects.Union);
        return rects.Select(r => kind switch
        {
            AlignKind.Left => new Vector(all.Left - r.Left, 0),
            AlignKind.Center => new Vector(all.Center.X - r.Center.X, 0),
            AlignKind.Right => new Vector(all.Right - r.Right, 0),
            AlignKind.Top => new Vector(0, all.Top - r.Top),
            AlignKind.Middle => new Vector(0, all.Center.Y - r.Center.Y),
            _ => new Vector(0, all.Bottom - r.Bottom),
        }).ToArray();
    }

    /// <summary>
    /// The offset of each rectangle that leaves the same gap between them, the first and the last (by position)
    /// staying where they are. Fewer than three: nothing moves.
    /// </summary>
    public static Vector[] Distribute(IReadOnlyList<Rect> rects, bool horizontally)
    {
        var offsets = new Vector[rects.Count];
        if (rects.Count < 3) return offsets;
        double Start(Rect r) => horizontally ? r.Left : r.Top;
        double Size(Rect r) => horizontally ? r.Width : r.Height;
        var order = Enumerable.Range(0, rects.Count).OrderBy(i => Start(rects[i])).ThenBy(i => i).ToArray();
        double first = Start(rects[order[0]]);
        double end = order.Max(i => Start(rects[i]) + Size(rects[i]));
        double gap = (end - first - order.Sum(i => Size(rects[i]))) / (rects.Count - 1);
        double at = first;
        foreach (int i in order)
        {
            double move = at - Start(rects[i]);
            offsets[i] = horizontally ? new Vector(move, 0) : new Vector(0, move);
            at += Size(rects[i]) + gap;
        }
        return offsets;
    }

    private static double[] Lines(Rect r, bool vertical) =>
        vertical ? [r.Left, r.Center.X, r.Right] : [r.Top, r.Center.Y, r.Bottom];

    /// <summary>The smallest move (0 if none) that puts one of <paramref name="lines"/> on a line of a candidate.</summary>
    private static double Nearest(double[] lines, IReadOnlyList<Rect> candidates, bool vertical, double tolerance)
    {
        double best = 0, bestDistance = double.MaxValue;
        foreach (var c in candidates)
        {
            foreach (double target in Lines(c, vertical))
            {
                foreach (double line in lines)
                {
                    double move = target - line, distance = Math.Abs(move);
                    if (distance <= tolerance && distance < bestDistance)
                    {
                        best = move;
                        bestDistance = distance;
                    }
                }
            }
        }
        return best;
    }
}
