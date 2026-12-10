using System.Globalization;
using System.Text;
using System.Text.Json.Serialization;
using Avalonia;
using Avalonia.Media;
using Avalonia.Media.Immutable;
using Snaplume.Imaging;

namespace Snaplume.Editor;

public enum EditorTool
{
    // New tools go at the end: older presets.json files may store tools as numbers.
    Select, Arrow, Line, Rectangle, Ellipse, Text, Highlight, Pixelate, Spotlight, Step, Stamp, Pen, Crop, Magnifier,
}

/// <summary>Fonts of the texts drawn on images: the interface font of the system, with fallbacks for Linux.</summary>
public static class EditorFonts
{
    /// <summary>"Segoe UI" on Windows (as in older versions), else the first free font found.</summary>
    public static readonly FontFamily Family = new(string.Join(", ", TextOutline.FontFamilies));
}

/// <summary>
/// Vector annotation drawn over the base image. Coordinates are image pixels.
/// Annotations stay editable: they are saved next to the capture (see <see cref="EditorDocument"/>).
/// The public properties are the sidecar file format: renaming or adding one changes the files.
/// </summary>
[JsonPolymorphic(TypeDiscriminatorPropertyName = "type")]
[JsonDerivedType(typeof(ArrowAnnotation), "arrow")]
[JsonDerivedType(typeof(LineAnnotation), "line")]
[JsonDerivedType(typeof(RectangleAnnotation), "rectangle")]
[JsonDerivedType(typeof(EllipseAnnotation), "ellipse")]
[JsonDerivedType(typeof(HighlightAnnotation), "highlight")]
[JsonDerivedType(typeof(PixelateAnnotation), "pixelate")]
[JsonDerivedType(typeof(SpotlightAnnotation), "spotlight")]
[JsonDerivedType(typeof(TextAnnotation), "text")]
[JsonDerivedType(typeof(StepAnnotation), "step")]
[JsonDerivedType(typeof(FreehandAnnotation), "freehand")]
[JsonDerivedType(typeof(StampAnnotation), "stamp")]
[JsonDerivedType(typeof(MagnifierAnnotation), "magnifier")]
public abstract class Annotation
{
    /// <summary>Coordinates beyond this are rejected when reading a sidecar file.</summary>
    protected const double MaxCoordinate = 1e6;
    public const double MinThickness = 1;
    public const double MaxThickness = 500;
    /// <summary>
    /// Thinnest line accepted from a sidecar file, below <see cref="MinThickness"/>: older files may hold such values
    /// (they are drawn as they are, not refused).
    /// </summary>
    public const double MinValidThickness = 0.5;

    // Immutable brush and pen reused while the color and thickness do not change.
    private ImmutableSolidColorBrush? _brush;
    private ImmutablePen? _pen;

    public Color Color { get; set; } = Colors.Red;
    public double Thickness { get; set; } = 4;

    public const double MinOpacity = 0.1;
    private double _opacity = 1;

    /// <summary>
    /// 1 = opaque, down to <see cref="MinOpacity"/>; written to the sidecar file only when below 1 (older versions draw
    /// the annotation opaque). Not used by the areas that hide or shade (<see cref="UsesOpacity"/>).
    /// </summary>
    public double Opacity
    {
        get => _opacity;
        set => _opacity = double.IsFinite(value) ? Math.Clamp(value, MinOpacity, 1) : 1;
    }

    /// <summary>False for the kinds whose look must not fade: hidden areas, the spotlight shade, magnifiers, stamps.</summary>
    public static bool UsesOpacity(EditorTool kind) =>
        kind is not (EditorTool.Pixelate or EditorTool.Spotlight or EditorTool.Magnifier or EditorTool.Stamp or EditorTool.Select or EditorTool.Crop);

    /// <summary>Tool that draws this kind of annotation (not stored, see <see cref="AnnotationJson"/>).</summary>
    public abstract EditorTool Kind { get; }

    public abstract void Render(DrawingContext dc, EditorImage baseImage);

    public abstract Rect GetBounds();

    /// <summary>
    /// Everything the annotation may paint (a halo, an italic letter or a tail can go past <see cref="GetBounds"/>):
    /// the area faded as one layer when its <see cref="Opacity"/> is below 1.
    /// </summary>
    public virtual Rect GetRenderBounds() => Rects.Grow(GetBounds(), Thickness * 2 + 8);

    public virtual bool HitTest(Point p, double tolerance) => Rects.Grow(GetBounds(), tolerance).Contains(p);

    public abstract void Translate(Vector offset);

    /// <summary>
    /// Follows a quarter turn or a mirror of the image: <paramref name="map"/> gives the new place of a point. Shapes
    /// are mapped point by point; texts and stamps keep their size and stay upright, around their mapped center.
    /// </summary>
    public abstract void Transform(Func<Point, Point> map);

    /// <summary>Follows an image resize: positions scale per axis, sizes by the mean factor.</summary>
    public virtual void Scale(double sx, double sy) =>
        Thickness = Math.Clamp(Thickness * (sx + sy) / 2, MinThickness, MaxThickness);

    protected static Point Scaled(Point p, double sx, double sy) => new(p.X * sx, p.Y * sy);

    /// <summary>
    /// False when the values read from a sidecar file cannot be used (missing, not finite, absurd sizes,
    /// unknown enum values): such an annotation is dropped instead of breaking the editor.
    /// </summary>
    public virtual bool IsValid() =>
        double.IsFinite(Thickness) && Thickness >= MinValidThickness && Thickness <= MaxThickness;

    protected static bool IsValidPoint(Point p) =>
        double.IsFinite(p.X) && double.IsFinite(p.Y) && Math.Abs(p.X) <= MaxCoordinate && Math.Abs(p.Y) <= MaxCoordinate;

    /// <summary>Resize handles; empty when the annotation can only be moved.</summary>
    public virtual IReadOnlyList<Point> GetHandles() => Array.Empty<Point>();

    /// <summary>
    /// Called when the user starts dragging the annotation itself at <paramref name="p"/>, before the
    /// <see cref="Translate"/> calls; <see cref="EndHandleDrag"/> ends it. An annotation made of separate
    /// parts may then move only the part under the mouse.
    /// </summary>
    public virtual void BeginMove(Point p)
    {
    }

    /// <summary>Called when the user starts dragging a handle, before the <see cref="MoveHandle"/> calls.</summary>
    public virtual void BeginHandleDrag(int index)
    {
    }

    public virtual void EndHandleDrag()
    {
    }

    public virtual void MoveHandle(int index, Point position)
    {
    }

    public virtual Annotation Clone() => (Annotation)MemberwiseClone();

    protected IImmutableSolidColorBrush MakeBrush(byte? alpha = null)
    {
        var color = alpha is byte a ? Color.FromArgb(a, Color.R, Color.G, Color.B) : Color;
        if (_brush is null || _brush.Color != color) _brush = new ImmutableSolidColorBrush(color);
        return _brush;
    }

    protected IPen MakePen(double? thickness = null)
    {
        double t = thickness ?? Thickness;
        if (_pen == null || _pen.Thickness != t || ((ISolidColorBrush)_pen.Brush!).Color != Color)
            _pen = new ImmutablePen((IImmutableBrush)MakeBrush(), t, null, PenLineCap.Round, PenLineJoin.Round);
        return _pen;
    }

    protected static bool IsLight(Color c) => 0.299 * c.R + 0.587 * c.G + 0.114 * c.B > 160;

    protected static Rect Inflate(Rect r, double amount) => Rects.Grow(r, amount);

    protected static double DistanceToSegment(Point p, Point a, Point b)
    {
        Vector ab = b - a;
        double lengthSquared = ab.SquaredLength;
        if (lengthSquared < 1e-9) return ((Vector)(p - a)).Length;
        double t = Math.Clamp(Vector.Dot(p - a, ab) / lengthSquared, 0, 1);
        return ((Vector)(p - (a + t * ab))).Length;
    }
}

/// <summary>Annotation defined by two points (line, arrow) or a box between them.</summary>
public abstract class TwoPointAnnotation : Annotation
{
    public Point Start { get; set; }
    public Point End { get; set; }

    public Rect GetRect() => Rects.Between(Start, End);

    public override Rect GetBounds() => GetRect();

    public override bool IsValid() => base.IsValid() && IsValidPoint(Start) && IsValidPoint(End);

    public override void Translate(Vector offset)
    {
        Start += offset;
        End += offset;
    }

    public override void Scale(double sx, double sy)
    {
        Start = Scaled(Start, sx, sy);
        End = Scaled(End, sx, sy);
        base.Scale(sx, sy);
    }

    public override void Transform(Func<Point, Point> map)
    {
        Start = map(Start);
        End = map(End);
    }
}

public class LineAnnotation : TwoPointAnnotation
{
    /// <summary>Segments of a curve for hit testing.</summary>
    private const int CurveSteps = 24;

    /// <summary>
    /// Control point of a curved line or arrow (quadratic Bézier); null for a straight one. Older versions skip it and
    /// draw the line straight.
    /// </summary>
    public Point? Control { get; set; }

    public override EditorTool Kind => EditorTool.Line;

    public override void Render(DrawingContext dc, EditorImage baseImage)
    {
        if (Control is { } control) dc.DrawGeometry(null, MakePen(), Curve(Start, control, End));
        else dc.DrawLine(MakePen(), Start, End);
    }

    /// <summary>A quadratic Bézier curve from <paramref name="from"/> to <paramref name="to"/>.</summary>
    protected static StreamGeometry Curve(Point from, Point control, Point to)
    {
        var geometry = new StreamGeometry();
        using (var ctx = geometry.Open())
        {
            ctx.BeginFigure(from, false);
            ctx.QuadraticBezierTo(control, to);
            ctx.EndFigure(false);
        }
        return geometry;
    }

    /// <summary>The point of the curve at <paramref name="t"/> (0 at the start, 1 at the end).</summary>
    public Point PointAt(double t)
    {
        if (Control is not { } c) return Start + (End - Start) * t;
        double u = 1 - t;
        return new Point(u * u * Start.X + 2 * u * t * c.X + t * t * End.X, u * u * Start.Y + 2 * u * t * c.Y + t * t * End.Y);
    }

    /// <summary>The length of the line as drawn: along the curve for a curved one.</summary>
    public double PathLength
    {
        get
        {
            if (Control == null) return ((Vector)(End - Start)).Length;
            double length = 0;
            var previous = Start;
            for (int i = 1; i <= CurveSteps; i++)
            {
                var point = PointAt(i / (double)CurveSteps);
                length += ((Vector)(point - previous)).Length;
                previous = point;
            }
            return length;
        }
    }

    /// <summary>The handle in the middle of the line, on the curve: dragging it bends the line.</summary>
    public Point Middle => PointAt(0.5);

    /// <summary>The two ends and the control point: the curve stays inside the shape they make.</summary>
    protected Rect ShapeRect()
    {
        if (Control is not { } c) return GetRect();
        // Rect.Union skips an empty rectangle: a lone point must be added by hand.
        double left = Math.Min(Math.Min(Start.X, End.X), c.X), top = Math.Min(Math.Min(Start.Y, End.Y), c.Y);
        double right = Math.Max(Math.Max(Start.X, End.X), c.X), bottom = Math.Max(Math.Max(Start.Y, End.Y), c.Y);
        return new Rect(left, top, right - left, bottom - top);
    }

    public override Rect GetBounds() => Inflate(ShapeRect(), Thickness / 2);

    public override bool HitTest(Point p, double tolerance)
    {
        if (Control == null) return DistanceToSegment(p, Start, End) <= Thickness / 2 + tolerance;
        var previous = Start;
        for (int i = 1; i <= CurveSteps; i++)
        {
            var next = PointAt(i / (double)CurveSteps);
            if (DistanceToSegment(p, previous, next) <= Thickness / 2 + tolerance) return true;
            previous = next;
        }
        return false;
    }

    public override bool IsValid() => base.IsValid() && (Control is not { } c || IsValidPoint(c));

    public override IReadOnlyList<Point> GetHandles() => new[] { Start, End, Middle };

    public override void MoveHandle(int index, Point position)
    {
        switch (index)
        {
            case 0:
                Start = position;
                break;
            case 1:
                End = position;
                break;
            default:
                // The middle of the curve follows the mouse: B(0.5) = (Start + 2 Control + End) / 4.
                var chordMiddle = Start + (End - Start) / 2;
                Control = new Point(2 * position.X - chordMiddle.X, 2 * position.Y - chordMiddle.Y);
                break;
        }
    }

    public override void Translate(Vector offset)
    {
        base.Translate(offset);
        if (Control is { } c) Control = c + offset;
    }

    public override void Scale(double sx, double sy)
    {
        if (Control is { } c) Control = Scaled(c, sx, sy);
        base.Scale(sx, sy);
    }

    public override void Transform(Func<Point, Point> map)
    {
        base.Transform(map);
        if (Control is { } c) Control = map(c);
    }
}

public enum ArrowHeads { End, Both, None }

public sealed class ArrowAnnotation : LineAnnotation
{
    private IPen? _headPen;
    private IBrush? _headPenBrush;

    public ArrowHeads Heads { get; set; }

    public override EditorTool Kind => EditorTool.Arrow;

    public override bool IsValid() => base.IsValid() && Enum.IsDefined(Heads);

    public override void Render(DrawingContext dc, EditorImage baseImage)
    {
        if (Heads == ArrowHeads.None)
        {
            base.Render(dc, baseImage);
            return;
        }
        // Along the curve: a U-shaped arrow whose ends come close keeps its heads.
        double length = PathLength;
        if (length < 1) return;
        Vector chord = End - Start;
        chord = chord.Length >= 0.5 ? chord / chord.Length : Direction(End - (Control ?? Start), new Vector(1, 0));
        // A curve ends along its tangents (from the control point to each end), a straight arrow along its line.
        var atEnd = Direction(End - (Control ?? Start), chord);
        var atStart = Direction((Control ?? End) - Start, chord);

        bool both = Heads == ArrowHeads.Both;
        double headLength = Math.Min(HeadLength, both ? length / 2 : length);
        // Shaft stops inside the heads so its round caps do not stick out of the tips.
        double inset = headLength - Math.Min(headLength * 0.5, Thickness);
        var from = both ? Start + atStart * inset : Start;
        var to = End - atEnd * inset;
        if (Control is { } control) dc.DrawGeometry(null, MakePen(), Curve(from, control, to));
        else dc.DrawLine(MakePen(), from, to);
        DrawHead(dc, End, atEnd, headLength);
        if (both) DrawHead(dc, Start, -atStart, headLength);
    }

    /// <summary>The unit vector of <paramref name="v"/>, or <paramref name="fallback"/> when it is too short (a control point on an end).</summary>
    private static Vector Direction(Vector v, Vector fallback) => v.Length < 0.5 ? fallback : v / v.Length;

    private void DrawHead(DrawingContext dc, Point tip, Vector direction, double headLength)
    {
        var normal = new Vector(-direction.Y, direction.X);
        var headBase = tip - direction * headLength;
        double headHalfWidth = headLength * 0.6;
        var head = new StreamGeometry();
        using (var ctx = head.Open())
        {
            ctx.BeginFigure(tip, true);
            ctx.LineTo(headBase + normal * headHalfWidth);
            ctx.LineTo(headBase - normal * headHalfWidth);
            ctx.EndFigure(true);
        }
        var brush = MakeBrush();
        // Thin outline with round joins softens the tips.
        if (_headPen == null || !ReferenceEquals(_headPenBrush, brush))
        {
            _headPen = new ImmutablePen((IImmutableBrush)brush, 1, null, PenLineCap.Flat, PenLineJoin.Round);
            _headPenBrush = brush;
        }
        dc.DrawGeometry(brush, _headPen, head);
    }

    public override Rect GetBounds() => Inflate(ShapeRect(), HeadLength * 0.6);

    private double HeadLength => Math.Max(16, Thickness * 5);
}

/// <summary>Box shape with 4 corner handles.</summary>
public abstract class BoxAnnotation : TwoPointAnnotation
{
    /// <summary>Corner that stays in place while a handle is dragged, even past it.</summary>
    private Point? _anchor;

    public override IReadOnlyList<Point> GetHandles()
    {
        var r = GetRect();
        return new[] { r.TopLeft, r.TopRight, r.BottomRight, r.BottomLeft };
    }

    public override void BeginHandleDrag(int index) => _anchor = GetHandles()[(index + 2) % 4];

    public override void EndHandleDrag() => _anchor = null;

    public override Annotation Clone()
    {
        var copy = (BoxAnnotation)base.Clone();
        copy._anchor = null;
        return copy;
    }

    /// <summary>Opposite corner of the dragged handle.</summary>
    protected Point Anchor(int index) => _anchor ?? GetHandles()[(index + 2) % 4];

    public override void MoveHandle(int index, Point position)
    {
        Start = Anchor(index);
        End = position;
    }
}

public sealed class RectangleAnnotation : BoxAnnotation
{
    public bool Filled { get; set; }

    public override EditorTool Kind => EditorTool.Rectangle;

    public override void Render(DrawingContext dc, EditorImage baseImage)
    {
        var r = GetRect();
        if (Filled)
        {
            dc.DrawRectangle(MakeBrush(), null, r);
        }
        else
        {
            if (r.Width > Thickness && r.Height > Thickness) r = Rects.Grow(r, -Thickness / 2);
            dc.DrawRectangle(null, MakePen(), r);
        }
    }

    public override bool HitTest(Point p, double tolerance)
    {
        var r = GetRect();
        if (!Inflate(r, tolerance).Contains(p)) return false;
        if (Filled) return true;
        var inner = Rects.Inflate(r, -(Thickness + tolerance));
        return inner is not Rect i || !i.Contains(p);
    }
}

public sealed class EllipseAnnotation : BoxAnnotation
{
    public bool Filled { get; set; }

    public override EditorTool Kind => EditorTool.Ellipse;

    public override void Render(DrawingContext dc, EditorImage baseImage)
    {
        var r = GetRect();
        double rx = r.Width / 2, ry = r.Height / 2;
        if (Filled) dc.DrawEllipse(MakeBrush(), null, r.Center, rx, ry);
        else dc.DrawEllipse(null, MakePen(), r.Center, Math.Max(0, rx - Thickness / 2), Math.Max(0, ry - Thickness / 2));
    }

    public override bool HitTest(Point p, double tolerance)
    {
        var r = GetRect();
        // The slack below is relative to the smaller radius: a flat ellipse would otherwise catch far clicks.
        if (!Inflate(r, Thickness + tolerance).Contains(p)) return false;
        double rx = Math.Max(r.Width / 2, 1), ry = Math.Max(r.Height / 2, 1);
        var c = r.Center;
        double d = Math.Sqrt(Math.Pow((p.X - c.X) / rx, 2) + Math.Pow((p.Y - c.Y) / ry, 2));
        double slack = (Thickness + tolerance) / Math.Min(rx, ry);
        return Filled ? d <= 1 + slack : Math.Abs(d - 1) <= slack;
    }
}

/// <summary>Translucent marker over an area.</summary>
public sealed class HighlightAnnotation : BoxAnnotation
{
    public override EditorTool Kind => EditorTool.Highlight;

    public override void Render(DrawingContext dc, EditorImage baseImage) =>
        dc.DrawRectangle(MakeBrush(0x66), null, GetRect());
}

/// <summary>How a hidden area hides what is below it.</summary>
public enum RedactMode
{
    /// <summary>Blocks of the mean color (the only mode of older versions).</summary>
    Pixelate,
    /// <summary>A strong blur, too strong to read text back.</summary>
    Blur,
    /// <summary>A box of the annotation's color.</summary>
    Solid,
}

/// <summary>
/// Hides confidential information: pixelates the base image, blurs it, or covers it. Whatever the mode, the area is burnt
/// into the base image kept on the disk (<see cref="EditorDocument.RedactedBase"/>), so an older version that only knows
/// pixelation still hides it.
/// </summary>
public sealed class PixelateAnnotation : BoxAnnotation
{
    /// <summary>Big enough blocks: small ones leave text guessable. (Also written to the sidecar file, as by older versions.)</summary>
    public int BlockSize => Math.Max(8, (int)Math.Round(Thickness * 2.5));

    /// <summary>Strength of the blur (standard deviation in pixels): as strong as the blocks are big, never less than 8.</summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public int BlurSigma => BlockSize;

    /// <summary>Written to the sidecar file only when it is not <see cref="RedactMode.Pixelate"/>.</summary>
    public RedactMode Mode { get; set; }

    /// <summary>The color of a solid box: always opaque.</summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public Color SolidColor => Color.FromArgb(255, Color.R, Color.G, Color.B);

    public override bool IsValid() => base.IsValid() && Enum.IsDefined(Mode);

    public override EditorTool Kind => EditorTool.Pixelate;

    /// <summary>Area covered, in whole pixels of the image.</summary>
    public PixelRect GetPixelArea(EditorImage baseImage) => GetPixelArea(baseImage.Width, baseImage.Height);

    public PixelRect GetPixelArea(int width, int height)
    {
        var r = GetRect();
        int x0 = Math.Clamp((int)Math.Floor(r.X), 0, width);
        int y0 = Math.Clamp((int)Math.Floor(r.Y), 0, height);
        int x1 = Math.Clamp((int)Math.Ceiling(r.Right), 0, width);
        int y1 = Math.Clamp((int)Math.Ceiling(r.Bottom), 0, height);
        return new PixelRect(x0, y0, Math.Max(0, x1 - x0), Math.Max(0, y1 - y0));
    }

    public override void Render(DrawingContext dc, EditorImage baseImage)
    {
        var area = GetPixelArea(baseImage);
        if (area.Width < 1 || area.Height < 1) return;
        var rect = new Rect(area.X, area.Y, area.Width, area.Height);
        if (Mode == RedactMode.Solid)
        {
            dc.DrawRectangle(new ImmutableSolidColorBrush(SolidColor), null, rect);
            return;
        }
        var (bitmap, region) = Mode == RedactMode.Blur ? baseImage.BlurredBitmap(BlurSigma, area) : baseImage.PixelatedBitmap(BlockSize, area);
        using (dc.PushClip(rect))
            dc.DrawImage(bitmap, new Rect(region.X, region.Y, region.Width, region.Height));
    }
}

/// <summary>Darkens everything except the area, to draw attention to it.</summary>
public sealed class SpotlightAnnotation : BoxAnnotation
{
    private static readonly IImmutableSolidColorBrush Shade = new ImmutableSolidColorBrush(Color.FromArgb(0x99, 0, 0, 0));

    public override EditorTool Kind => EditorTool.Spotlight;

    /// <summary>
    /// Alone; with others, <see cref="AnnotationRenderer"/> draws them together with <see cref="DrawShade"/>
    /// so that overlapping shades do not darken twice.
    /// </summary>
    public override void Render(DrawingContext dc, EditorImage baseImage) =>
        DrawShade(dc, baseImage.Bounds, new[] { this });

    /// <summary>One shade over the image minus the union of the spotlight areas.</summary>
    public static void DrawShade(DrawingContext dc, Rect image, IEnumerable<SpotlightAnnotation> spotlights)
    {
        var holes = new GeometryGroup { FillRule = FillRule.NonZero };
        foreach (var spotlight in spotlights) holes.Children.Add(new RectangleGeometry(spotlight.GetRect(), 6, 6));
        var shade = new CombinedGeometry(GeometryCombineMode.Exclude, new RectangleGeometry(image), holes);
        dc.DrawGeometry(Shade, null, shade);
    }
}

public sealed class TextAnnotation : Annotation
{
    /// <summary>Longest font name accepted (from the system list, or a sidecar file).</summary>
    public const int MaxFontNameLength = 128;
    public const double Pad = 6;
    public const double MinFontSize = 6;
    public const double MaxFontSize = 2000;
    /// <summary>
    /// Smallest font size accepted from a sidecar file, below <see cref="MinFontSize"/>: older files may hold such values
    /// (they are drawn as they are, not refused).
    /// </summary>
    public const double MinValidFontSize = 1;
    public static FontFamily Font => EditorFonts.Family;

    // Layout cache, rebuilt when the text, its size, its color or its font change.
    private FormattedText? _format;
    private string? _formatText;
    private double _formatSize;
    private Color _formatColor;
    private (string Name, bool Bold, bool Italic, TextAlign Align) _formatFont;
    private Geometry? _geometry;
    private IPen? _halo;
    private Color? _haloFor;

    public Point Position { get; set; }
    public string Text { get; set; } = "";
    public double FontSize { get; set; } = 24;
    /// <summary>White box with a colored border behind the text.</summary>
    public bool HasBackground { get; set; }

    // Added after 1.3, written only when set (see AnnotationJson): older versions draw the text in the default style.

    /// <summary>A font of the system; empty for the default one. A font missing on this computer falls back to the default.</summary>
    public string FontName { get; set; } = "";
    /// <summary>Bold instead of semi-bold.</summary>
    public bool Bold { get; set; }
    public bool Italic { get; set; }
    /// <summary>Alignment of the lines of a text of several lines, following its direction (start is the right for Arabic).</summary>
    public TextAlign Align { get; set; }
    /// <summary>
    /// Color of the outline around the letters (without background): null for the automatic one (black or white, whichever
    /// stands out), a transparent color for none.
    /// </summary>
    public Color? OutlineColor { get; set; }

    /// <summary>
    /// Tip of the tail of a speech bubble (with <see cref="HasBackground"/>); null for none. Older versions skip it and
    /// show the text in its white box.
    /// </summary>
    public Point? Tail { get; set; }

    public override EditorTool Kind => EditorTool.Text;

    public override bool IsValid() =>
        base.IsValid() && Text != null && Text.Length <= 100_000 && IsValidPoint(Position)
        && double.IsFinite(FontSize) && FontSize >= MinValidFontSize && FontSize <= MaxFontSize
        && IsValidFontName(FontName) && Enum.IsDefined(Align) && (Tail is not { } tail || IsValidPoint(tail));

    private bool HasTail => HasBackground && Tail != null;

    /// <summary>Where the tail of a new bubble points: below its start, inside <paramref name="area"/> (the image) if given.</summary>
    public Point DefaultTail(Rect? area = null)
    {
        var box = GetBounds();
        var tail = new Point(box.X + Math.Min(box.Width * 0.25, FontSize * 1.5), box.Bottom + FontSize * 1.5 + 8);
        if (area is { } image && !image.Contains(tail)) tail = new Point(tail.X, box.Y - FontSize * 1.5 - 8);
        return area is { } bounds
            ? new Point(Math.Clamp(tail.X, bounds.Left, bounds.Right), Math.Clamp(tail.Y, bounds.Top, bounds.Bottom))
            : tail;
    }

    /// <summary>
    /// Where the tail points as drawn: <see cref="Tail"/>, or below the box when the box has grown over it (more lines,
    /// a larger font), so that a bubble never loses its tail.
    /// </summary>
    private Point? DrawnTip()
    {
        if (!HasTail || Tail is not { } tip) return null;
        var box = GetBounds();
        return box.Contains(tip) ? new Point(Math.Clamp(tip.X, box.Left, box.Right), box.Bottom + Math.Max(10, FontSize * 0.75)) : tip;
    }

    /// <summary>The tail as placed after typing: a tail still where it was put by default, or now covered, goes below the text.</summary>
    /// <param name="wasDefault">The tail had not been moved yet (a new bubble).</param>
    public void FitTail(bool wasDefault, Rect? area = null)
    {
        if (Tail is not { } tip || !HasBackground) return;
        if (wasDefault || GetBounds().Contains(tip)) Tail = DefaultTail(area);
    }

    /// <summary>The triangle of the tail: its base on the side of the box facing the tip, away from the rounded corners.</summary>
    private (Point A, Point B, Point Tip)? TailTriangle()
    {
        if (DrawnTip() is not { } tip) return null;
        var box = GetBounds();
        var center = box.Center;
        var d = tip - center;
        const double corner = 6, inside = 2;
        // The side the tip is facing: compared in proportion to the box, so a wide box still gets side tails.
        bool horizontal = Math.Abs(d.X) * box.Height > Math.Abs(d.Y) * box.Width;
        double side = horizontal ? box.Height : box.Width;
        double half = Math.Min(Math.Max(FontSize * 0.5, 6), Math.Max(2, (side - 2 * corner) / 2));
        if (horizontal)
        {
            double x = d.X > 0 ? box.Right - inside : box.Left + inside;
            double y = Math.Clamp(tip.Y, box.Top + corner + half, Math.Max(box.Top + corner + half, box.Bottom - corner - half));
            return (new Point(x, y - half), new Point(x, y + half), tip);
        }
        else
        {
            double y = d.Y > 0 ? box.Bottom - inside : box.Top + inside;
            double x = Math.Clamp(tip.X, box.Left + corner + half, Math.Max(box.Left + corner + half, box.Right - corner - half));
            return (new Point(x - half, y), new Point(x + half, y), tip);
        }
    }

    public override IReadOnlyList<Point> GetHandles() => DrawnTip() is { } tip ? new[] { tip } : Array.Empty<Point>();

    public override void MoveHandle(int index, Point position)
    {
        if (index == 0 && Tail != null) Tail = position;
    }

    public override bool HitTest(Point p, double tolerance)
    {
        if (base.HitTest(p, tolerance)) return true;
        if (TailTriangle() is not var (a, b, tip)) return false;
        var middle = a + (b - a) / 2;
        return DistanceToSegment(p, middle, tip) <= ((Vector)(b - a)).Length / 2 + tolerance;
    }

    /// <summary>
    /// A plain family name: no path or address (a font name such as "avares://…#Name" or "file:…" would load a font file),
    /// no control character.
    /// </summary>
    public static bool IsValidFontName(string? name) =>
        name != null && name.Length <= MaxFontNameLength && !name.Any(c => char.IsControl(c) || c is '#' or '/' or '\\' or ':' or ',');

    private static readonly Dictionary<string, FontFamily> Families = new(StringComparer.Ordinal);

    /// <summary>The family of a font name, the default fonts behind it for the letters it lacks (or when it is missing).</summary>
    public static FontFamily FamilyOf(string name)
    {
        if (name.Length == 0 || !IsValidFontName(name)) return Font;
        lock (Families)
        {
            if (!Families.TryGetValue(name, out var family))
            {
                if (Families.Count > 64) Families.Clear();
                family = new FontFamily(name + ", " + string.Join(", ", TextOutline.FontFamilies));
                Families[name] = family;
            }
            return family;
        }
    }

    private FormattedText Format()
    {
        var font = (FontName, Bold, Italic, Align);
        if (_format == null || _formatText != Text || _formatSize != FontSize || _formatColor != Color || _formatFont != font)
        {
            _format = new FormattedText(Text.Length == 0 ? " " : Text, CultureInfo.CurrentUICulture, DirectionOf(Text),
                new Typeface(FamilyOf(FontName), Italic ? FontStyle.Italic : FontStyle.Normal, Bold ? FontWeight.Bold : FontWeight.SemiBold),
                FontSize, MakeBrush());
            if (Align != TextAlign.Start || _format.FlowDirection == FlowDirection.RightToLeft)
            {
                // Lines are aligned within the widest one (without a width, there would be nothing to align with, and the
                // lines of a right-to-left text would start on the left).
                _format.MaxTextWidth = Math.Ceiling(_format.WidthIncludingTrailingWhitespace) + 1;
                _format.TextAlignment = Align switch { TextAlign.Center => TextAlignment.Center, TextAlign.End => TextAlignment.End, _ => TextAlignment.Start };
            }
            _formatText = Text;
            _formatSize = FontSize;
            _formatColor = Color;
            _formatFont = font;
            _geometry = null;
            _halo = null;
        }
        return _format;
    }

    /// <summary>
    /// Direction of a text, from its first letter with a strong direction (Arabic, Hebrew... read right to left),
    /// whatever the language of the interface. Left to right without any letter.
    /// </summary>
    public static FlowDirection DirectionOf(string? text)
    {
        if (string.IsNullOrEmpty(text)) return FlowDirection.LeftToRight;
        foreach (var rune in text.EnumerateRunes())
        {
            if (IsRightToLeft(rune.Value)) return FlowDirection.RightToLeft;
            if (Rune.IsLetter(rune)) return FlowDirection.LeftToRight;
        }
        return FlowDirection.LeftToRight;
    }

    /// <summary>Blocks of the right-to-left scripts (Hebrew, Arabic, Syriac, Thaana, N'Ko... and their presentation forms).</summary>
    private static bool IsRightToLeft(int c) =>
        (c >= 0x0590 && c <= 0x08FF) || (c >= 0xFB1D && c <= 0xFDFF) || (c >= 0xFE70 && c <= 0xFEFF)
        || (c >= 0x10800 && c <= 0x10FFF) || (c >= 0x1E800 && c <= 0x1EFFF);

    /// <summary>Where the text is drawn in its box (Avalonia lays out a right-to-left text inside the same box).</summary>
    private static Point TextOrigin => new(Pad, Pad);

    public override Rect GetBounds()
    {
        var text = Format();
        return new Rect(Position.X, Position.Y, text.WidthIncludingTrailingWhitespace + 2 * Pad, text.Height + 2 * Pad);
    }

    /// <summary>The box, the halo (half its width past the letters) and room for italic or wide glyphs that overhang.</summary>
    public override Rect GetRenderBounds()
    {
        var bounds = Rects.Grow(GetBounds(), Math.Max(2, FontSize / 7) / 2 + FontSize * 0.3 + 4);
        if (DrawnTip() is not { } tip) return bounds;
        double pen = Math.Max(1.5, Thickness / 2) + 2;
        return bounds.Union(new Rect(tip.X - pen, tip.Y - pen, 2 * pen, 2 * pen));
    }

    public override void Render(DrawingContext dc, EditorImage baseImage)
    {
        var text = Format();
        if (HasBackground)
        {
            var pen = MakePen(Math.Max(1.5, Thickness / 2));
            if (TailTriangle() is var (a, b, tip))
            {
                // One outline around the box and its tail.
                var tail = new StreamGeometry();
                using (var ctx = tail.Open())
                {
                    ctx.BeginFigure(a, true);
                    ctx.LineTo(tip);
                    ctx.LineTo(b);
                    ctx.EndFigure(true);
                }
                var bubble = new CombinedGeometry(GeometryCombineMode.Union, new RectangleGeometry(GetBounds(), 4, 4), tail);
                dc.DrawGeometry(Brushes.White, pen, bubble);
            }
            else
            {
                dc.DrawRectangle(Brushes.White, pen, GetBounds(), 4, 4);
            }
            dc.DrawText(text, Position + (Vector)TextOrigin);
        }
        else
        {
            // Contrasting halo keeps the text readable on any screenshot (or the outline color chosen, or none).
            _geometry ??= text.BuildGeometry(TextOrigin);
            if (_halo == null || _haloFor != OutlineColor)
            {
                IImmutableBrush? outline = OutlineColor switch
                {
                    null => IsLight(Color) ? Brushes.Black.ToImmutable() : Brushes.White.ToImmutable(),
                    { A: 0 } => null,
                    { } chosen => new ImmutableSolidColorBrush(chosen),
                };
                _halo = outline == null ? null : new ImmutablePen(outline, Math.Max(2, FontSize / 7), null, PenLineCap.Round, PenLineJoin.Round);
                _haloFor = OutlineColor;
            }
            if (_geometry == null) return;
            using (dc.PushTransform(Matrix.CreateTranslation(Position.X, Position.Y)))
            {
                if (_halo != null) dc.DrawGeometry(null, _halo, _geometry);
                dc.DrawGeometry(MakeBrush(), null, _geometry);
            }
        }
    }

    public override void Translate(Vector offset)
    {
        Position += offset;
        if (Tail is { } tip) Tail = tip + offset;
    }

    public override void Transform(Func<Point, Point> map)
    {
        var bounds = GetBounds();
        Position = map(bounds.Center) - new Vector(bounds.Width / 2, bounds.Height / 2);
        if (Tail is { } tip) Tail = map(tip);
    }

    public override void Scale(double sx, double sy)
    {
        Position = Scaled(Position, sx, sy);
        if (Tail is { } tip) Tail = Scaled(tip, sx, sy);
        FontSize = Math.Clamp(FontSize * (sx + sy) / 2, MinFontSize, MaxFontSize);
        base.Scale(sx, sy);
    }
}

/// <summary>Look of a numbered bullet.</summary>
public enum StepShape
{
    Circle,
    /// <summary>Circle linked by a line to a dot on the target.</summary>
    Leader,
    /// <summary>Speech-bubble circle whose tail points at the target.</summary>
    Tail,
    /// <summary>Map pin pointing down.</summary>
    Pin,
    /// <summary>Dark circle with the number in the color.</summary>
    Dark,
}

/// <summary>Numbered bullet: each click adds the next number (or letter).</summary>
public sealed class StepAnnotation : Annotation
{
    public const int MaxNumber = 100_000;

    private static readonly IImmutableSolidColorBrush DarkFill = new ImmutableSolidColorBrush(Color.FromArgb(0xE6, 0x26, 0x26, 0x2B));

    private IPen? _outline;
    private bool _outlineLight;
    private double _outlineWidth;
    private FormattedText? _labelText;
    private (string Label, double Radius, Color Color, StepShape Shape) _labelTextFor;

    public Point Center { get; set; }
    public int Number { get; set; } = 1;
    public StepShape Shape { get; set; }
    /// <summary>A, B, C... instead of 1, 2, 3.</summary>
    public bool Letters { get; set; }
    /// <summary>Point shown by the leader or the tail.</summary>
    public Point? Target { get; set; }

    public override EditorTool Kind => EditorTool.Step;

    private double Radius => 10 + Thickness * 2.5;

    private bool HasTarget => Shape is StepShape.Leader or StepShape.Tail;

    public override bool IsValid() =>
        base.IsValid() && Number >= 1 && Number <= MaxNumber && Enum.IsDefined(Shape)
        && IsValidPoint(Center) && (Target is not Point t || IsValidPoint(t));

    /// <summary>
    /// Gives a target to the shapes that need one, to the left of the bullet,
    /// or to its right when that would leave <paramref name="area"/> (the image).
    /// </summary>
    public void EnsureTarget(Rect? area = null)
    {
        if (!HasTarget || Target != null) return;
        double distance = Radius * 2.6;
        var target = Center + new Vector(-distance, 0);
        if (area is Rect a && a.Width > 0 && a.Height > 0)
        {
            if (target.X < a.Left) target = Center + new Vector(distance, 0);
            target = new Point(Math.Clamp(target.X, a.Left, a.Right), Math.Clamp(target.Y, a.Top, a.Bottom));
        }
        Target = target;
    }

    [JsonIgnore]
    public string Label => Letters ? ToLetters(Number) : Number.ToString(CultureInfo.InvariantCulture);

    private static string ToLetters(int n)
    {
        var s = "";
        for (n = Math.Max(1, n); n > 0; n = (n - 1) / 26) s = (char)('A' + (n - 1) % 26) + s;
        return s;
    }

    public override void Render(DrawingContext dc, EditorImage baseImage)
    {
        double r = Radius;
        bool light = IsLight(Color);
        var contrast = light ? Brushes.Black : Brushes.White;
        double outlineWidth = Math.Max(1.5, r * 0.12);
        if (_outline == null || _outlineLight != light || _outlineWidth != outlineWidth)
        {
            _outline = new ImmutablePen(contrast.ToImmutable(), outlineWidth, null, PenLineCap.Flat, PenLineJoin.Round);
            _outlineLight = light;
            _outlineWidth = outlineWidth;
        }
        var fill = MakeBrush();
        IBrush textBrush = contrast;

        switch (Shape)
        {
            case StepShape.Leader when Target is Point target:
                dc.DrawLine(MakePen(Math.Max(2, r * 0.16)), target, Center);
                dc.DrawEllipse(fill, null, target, r * 0.28, r * 0.28);
                dc.DrawEllipse(fill, _outline, Center, r, r);
                break;
            case StepShape.Tail when Target is Point target:
                dc.DrawGeometry(fill, _outline, Teardrop(Center, target - Center, r, r * 2));
                break;
            case StepShape.Pin:
                dc.DrawGeometry(fill, _outline, Teardrop(Center, new Vector(0, 1), r, r * 2.1));
                break;
            case StepShape.Dark:
                dc.DrawEllipse(DarkFill, null, Center, r, r);
                textBrush = fill;
                break;
            default:
                dc.DrawEllipse(fill, _outline, Center, r, r);
                break;
        }

        var text = LabelText(textBrush);
        dc.DrawText(text, new Point(Center.X - text.Width / 2, Center.Y - text.Height / 2));
    }

    /// <summary>The laid-out label, kept while the label, the size, the color and the shape stay the same.</summary>
    /// <param name="brush">Its brush, which follows the color and the shape.</param>
    private FormattedText LabelText(IBrush brush)
    {
        var label = Label;
        double r = Radius;
        if (_labelText == null || _labelTextFor != (label, r, Color, Shape))
        {
            _labelText = new FormattedText(label, CultureInfo.InvariantCulture, FlowDirection.LeftToRight,
                new Typeface(TextAnnotation.Font, FontStyle.Normal, FontWeight.Bold), r * (label.Length >= 2 ? 0.95 : 1.15), brush);
            _labelTextFor = (label, r, Color, Shape);
        }
        return _labelText;
    }

    /// <summary>The label as last laid out (for the tests: rebuilt only when it changes).</summary>
    internal FormattedText? CachedLabelText => _labelText;

    /// <summary>Circle of radius r prolonged by a point at distance tip from its center.</summary>
    private static Geometry Teardrop(Point center, Vector direction, double r, double tip)
    {
        if (direction.Length < 1e-6) direction = new Vector(0, 1);
        direction = direction.Normalize();
        tip = Math.Max(tip, r * 1.3);
        var apex = center + direction * tip;
        // Tangent points of the lines from the apex to the circle.
        double angle = Math.Acos(r / tip);
        var a = Rotate(direction, angle) * r;
        var b = Rotate(direction, -angle) * r;
        var geometry = new StreamGeometry();
        using (var ctx = geometry.Open())
        {
            ctx.BeginFigure(apex, true);
            ctx.LineTo(center + a);
            ctx.ArcTo(center + b, new Size(r, r), 0, true, SweepDirection.Clockwise);
            ctx.EndFigure(true);
        }
        return geometry;
    }

    private static Vector Rotate(Vector v, double angle) =>
        new(v.X * Math.Cos(angle) - v.Y * Math.Sin(angle), v.X * Math.Sin(angle) + v.Y * Math.Cos(angle));

    public override Rect GetBounds()
    {
        double r = Radius;
        var bounds = new Rect(Center.X - r, Center.Y - r, 2 * r, 2 * r);
        if (Shape == StepShape.Pin) bounds = Rects.Union(bounds, Center + new Vector(0, r * 2.1));
        if (HasTarget && Target is Point target) bounds = Rects.Union(bounds, Shape == StepShape.Tail ? Center + Clamp(target - Center, r * 2) : target);
        return Inflate(bounds, r * 0.3);
    }

    private static Vector Clamp(Vector v, double length)
    {
        if (v.Length < 1e-6) return new Vector(0, length);
        return v.Normalize() * length;
    }

    public override bool HitTest(Point p, double tolerance) =>
        ((Vector)(p - Center)).Length <= Radius + tolerance
        || (Shape == StepShape.Leader && Target is Point t && DistanceToSegment(p, t, Center) <= Radius * 0.3 + tolerance)
        || (Shape is StepShape.Tail or StepShape.Pin && GetBounds().Contains(p) && ((Vector)(p - Center)).Length <= Radius * 2.2 + tolerance);

    /// <summary>The target of a leader or a tail can be dragged.</summary>
    public override IReadOnlyList<Point> GetHandles() =>
        HasTarget && Target is Point t ? new[] { Shape == StepShape.Tail ? Center + Clamp(t - Center, Radius * 2) : t } : Array.Empty<Point>();

    public override void MoveHandle(int index, Point position) => Target = position;

    public override void Translate(Vector offset)
    {
        Center += offset;
        if (Target is Point t) Target = t + offset;
    }

    public override void Transform(Func<Point, Point> map)
    {
        Center = map(Center);
        if (Target is Point t) Target = map(t);
    }

    public override void Scale(double sx, double sy)
    {
        Center = Scaled(Center, sx, sy);
        if (Target is Point t) Target = Scaled(t, sx, sy);
        base.Scale(sx, sy);
    }
}

public sealed class FreehandAnnotation : Annotation
{
    public const int MaxPoints = 200_000;

    private List<Point> _points = new();

    // The line drawn, kept until the points change: a new version (moved, scaled, replaced), or points added to the list.
    private long _version;
    private Geometry? _geometry;
    private (long Version, List<Point> Points, int Count) _geometryFor;

    /// <summary>
    /// The points of the line. Adding to the list is seen by the drawing (<see cref="AddPoint"/> does it); any other
    /// change of the list in place must go through <see cref="Translate"/>, <see cref="Scale"/> or a new list.
    /// </summary>
    public List<Point> Points
    {
        get => _points;
        set
        {
            _points = value;
            _version++;
        }
    }

    public override EditorTool Kind => EditorTool.Pen;

    public override bool IsValid() =>
        base.IsValid() && Points != null && Points.Count <= MaxPoints && Points.TrueForAll(IsValidPoint);

    /// <summary>Adds a point at the end of the line (up to <see cref="MaxPoints"/>).</summary>
    public void AddPoint(Point p)
    {
        if (_points.Count >= MaxPoints) return;
        _points.Add(p);
        _version++;
    }

    public override void Render(DrawingContext dc, EditorImage baseImage)
    {
        if (LineGeometry() is { } geometry) dc.DrawGeometry(null, MakePen(), geometry);
    }

    /// <summary>The line through the points, rebuilt only when they changed; null with fewer than two.</summary>
    internal Geometry? LineGeometry()
    {
        if (_points.Count < 2) return null;
        var key = (_version, _points, _points.Count);
        if (_geometry != null && _geometryFor == key) return _geometry;
        var geometry = new StreamGeometry();
        using (var ctx = geometry.Open())
        {
            ctx.BeginFigure(_points[0], false);
            for (int i = 1; i < _points.Count; i++) ctx.LineTo(_points[i]);
            ctx.EndFigure(false);
        }
        _geometry = geometry;
        _geometryFor = key;
        return geometry;
    }

    public override Rect GetBounds()
    {
        if (Points.Count == 0) return default;
        var r = new Rect(Points[0], Points[0]);
        foreach (var p in Points) r = Rects.Union(r, p);
        return Inflate(r, Thickness / 2);
    }

    public override bool HitTest(Point p, double tolerance)
    {
        for (int i = 1; i < Points.Count; i++)
            if (DistanceToSegment(p, Points[i - 1], Points[i]) <= Thickness / 2 + tolerance) return true;
        return false;
    }

    public override void Translate(Vector offset)
    {
        for (int i = 0; i < Points.Count; i++) Points[i] += offset;
        _version++;
    }

    public override void Transform(Func<Point, Point> map)
    {
        for (int i = 0; i < Points.Count; i++) Points[i] = map(Points[i]);
        _version++;
    }

    public override void Scale(double sx, double sy)
    {
        for (int i = 0; i < Points.Count; i++) Points[i] = Scaled(Points[i], sx, sy);
        _version++;
        base.Scale(sx, sy);
    }

    // No handles today; a change through one would still be drawn.
    public override void MoveHandle(int index, Point position)
    {
        base.MoveHandle(index, position);
        _version++;
    }

    public override Annotation Clone()
    {
        var copy = (FreehandAnnotation)MemberwiseClone();
        copy.Points = new List<Point>(Points);
        return copy;
    }
}

/// <summary>Vector stamp from <see cref="StampLibrary"/>, resizable while keeping its proportions.</summary>
public sealed class StampAnnotation : BoxAnnotation
{
    private static readonly IPen MissingPen = new ImmutablePen(Brushes.Gray.ToImmutable(), 1, new ImmutableDashStyle(new double[] { 2, 2 }, 0));

    public string StampId { get; set; } = "";

    /// <summary>
    /// The image of a personal stamp (<see cref="UserStamps"/>), PNG in base64, so the document shows it anywhere; null
    /// for the built-in stamps. Older versions skip it and draw the dashed frame of an unknown stamp.
    /// </summary>
    public string? ImageData { get; set; }

    public override EditorTool Kind => EditorTool.Stamp;

    public override bool IsValid() => base.IsValid() && StampId != null && StampId.Length <= 200
        && (ImageData == null || ImageData.Length <= UserStamps.MaxDataLength);

    public override void Render(DrawingContext dc, EditorImage baseImage)
    {
        if ((StampLibrary.Find(StampId) ?? UserStamps.FromData(StampId, ImageData)) is { } stamp) stamp.Render(dc, GetRect());
        else dc.DrawRectangle(null, MissingPen, GetRect());
    }

    /// <summary>The stamp stays upright with its proportions: only its center follows.</summary>
    public override void Transform(Func<Point, Point> map)
    {
        var rect = GetRect();
        var center = map(rect.Center);
        var half = new Vector(rect.Width / 2, rect.Height / 2);
        Start = center - half;
        End = center + half;
    }

    public override void MoveHandle(int index, Point position)
    {
        var anchor = Anchor(index);
        var rect = GetRect();
        double ratio = rect.Width > 0 && rect.Height > 0 ? rect.Width / rect.Height : 1;
        Vector v = position - anchor;
        // Keep the aspect ratio: follow the dominant axis.
        double width = Math.Max(Math.Abs(v.X), Math.Abs(v.Y) * ratio);
        width = Math.Max(width, 8);
        Start = anchor;
        End = new Point(anchor.X + (v.X < 0 ? -width : width), anchor.Y + (v.Y < 0 ? -width / ratio : width / ratio));
    }
}
