using System.Text.Json.Serialization;
using Avalonia;
using Avalonia.Media;
using Avalonia.Media.Immutable;
using Avalonia.Media.Imaging;
using SkiaSharp;
using Snaplume.Imaging;

namespace Snaplume.Editor;

/// <summary>Sides of the image cut with a torn-paper edge.</summary>
[Flags]
public enum TornEdges
{
    None = 0,
    Top = 1,
    Bottom = 2,
    Left = 4,
    Right = 8,
    All = Top | Bottom | Left | Right,
}

/// <summary>Shape of the backdrop around the image (<see cref="ImageEffects.FrameRatio"/>): the image is centered in it.</summary>
public enum FrameRatio
{
    Free,
    /// <summary>16:9.</summary>
    Wide,
    /// <summary>4:3.</summary>
    Standard,
    /// <summary>1:1.</summary>
    Square,
}

/// <summary>
/// Effects applied to the whole image (drop shadow, border, rounded corners, torn edges), saved with the
/// annotations and rendered around them. Immutable: a change is a new value, kept by the undo history.
/// The shadow adds margins around the image in the flattened output only; annotation coordinates stay
/// relative to the image. The margins and the cut-off parts take <see cref="Background"/>, transparent unless chosen.
/// </summary>
public sealed record ImageEffects
{
    public const double MaxShadowBlur = 200;
    public const double MaxShadowOffset = 200;
    public const double MaxBorderWidth = 200;
    public const double MaxCornerRadius = 2000;
    public const double MinTornSize = 2;
    public const double MaxTornSize = 200;
    public const double MaxFrame = 2000;

    public static readonly ImageEffects None = new();

    public bool Shadow { get; init; }
    /// <summary>Blur radius of the shadow, in pixels.</summary>
    public double ShadowBlur { get; init; } = 18;
    public double ShadowOpacity { get; init; } = 0.4;
    public double ShadowOffsetX { get; init; } = 5;
    public double ShadowOffsetY { get; init; } = 5;

    public bool Border { get; init; }
    public Color BorderColor { get; init; } = Color.FromRgb(0x37, 0x41, 0x51);
    public double BorderWidth { get; init; } = 3;

    /// <summary>0 for square corners.</summary>
    public double CornerRadius { get; init; }

    public TornEdges TornEdges { get; init; }
    /// <summary>Depth of the teeth of the torn edges, in pixels.</summary>
    public double TornSize { get; init; } = 12;
    /// <summary>Draws the teeth: the same seed always gives the same edge.</summary>
    public int TornSeed { get; init; } = 1;

    /// <summary>
    /// Color of the margins and of the parts cut off; transparent by default, so that rounded corners and torn edges
    /// stay see-through in PNG (JPEG and BMP put them on white). Files of older versions store their color.
    /// </summary>
    public Color Background { get; init; } = Colors.Transparent;

    /// <summary>
    /// Margin of the backdrop around the image, in pixels (0 for none): a showcase on <see cref="Background"/>, or on a
    /// gradient to <see cref="FrameEnd"/>. Added in 1.5, like the three below: older versions skip them.
    /// </summary>
    public double Frame { get; init; }

    /// <summary>End color of a gradient backdrop (from <see cref="Background"/>); null for a solid one.</summary>
    public Color? FrameEnd { get; init; }

    /// <summary>Direction of the gradient, in degrees (0: left to right, 90: top to bottom; by default from the top left corner).</summary>
    public double FrameAngle { get; init; } = 45;

    /// <summary>Shape of the backdrop: free (the margin all around), or 16:9, 4:3, square with the image centered.</summary>
    public FrameRatio FrameRatio { get; init; }

    /// <summary>A backdrop is drawn around the image: margins of the same width on each side, the image centered.</summary>
    [JsonIgnore]
    public bool HasBackdrop => Frame > 0 || FrameRatio != FrameRatio.Free;

    [JsonIgnore]
    public bool IsEmpty => !Shadow && !Border && CornerRadius <= 0 && TornEdges == TornEdges.None && !HasBackdrop;

    /// <summary>False when values read from a sidecar file cannot be used.</summary>
    public bool IsValid() =>
        InRange(ShadowBlur, 0, MaxShadowBlur) && InRange(ShadowOpacity, 0, 1)
        && InRange(ShadowOffsetX, -MaxShadowOffset, MaxShadowOffset) && InRange(ShadowOffsetY, -MaxShadowOffset, MaxShadowOffset)
        && InRange(BorderWidth, 0.5, MaxBorderWidth) && InRange(CornerRadius, 0, MaxCornerRadius)
        && ((int)TornEdges & ~(int)TornEdges.All) == 0 && InRange(TornSize, MinTornSize, MaxTornSize)
        && InRange(Frame, 0, MaxFrame) && double.IsFinite(FrameAngle) && Enum.IsDefined(FrameRatio);

    private static bool InRange(double value, double min, double max) => double.IsFinite(value) && value >= min && value <= max;

    /// <summary>The effects of the image resized by <paramref name="factor"/>: sizes follow, within their limits.</summary>
    public ImageEffects Scaled(double factor)
    {
        if (!double.IsFinite(factor) || factor <= 0) return this;
        return this with
        {
            ShadowBlur = Math.Clamp(ShadowBlur * factor, 0, MaxShadowBlur),
            ShadowOffsetX = Math.Clamp(ShadowOffsetX * factor, -MaxShadowOffset, MaxShadowOffset),
            ShadowOffsetY = Math.Clamp(ShadowOffsetY * factor, -MaxShadowOffset, MaxShadowOffset),
            BorderWidth = Math.Clamp(BorderWidth * factor, 0.5, MaxBorderWidth),
            CornerRadius = Math.Clamp(CornerRadius * factor, 0, MaxCornerRadius),
            TornSize = Math.Clamp(TornSize * factor, MinTornSize, MaxTornSize),
            Frame = Math.Clamp(Frame * factor, 0, MaxFrame),
        };
    }

    /// <summary>
    /// Margins the effects add around an image of this size, in whole pixels: those of the shadow, then with a backdrop
    /// the same on opposite sides (the image centered), plus the frame, widened to the ratio of the backdrop.
    /// </summary>
    public Int32Thickness GetPadding(int width, int height)
    {
        var shadow = ShadowPadding();
        if (!HasBackdrop) return shadow;
        int frame = (int)Math.Ceiling(Math.Clamp(Frame, 0, MaxFrame));
        int sides = Math.Max(shadow.Left, shadow.Right) + frame;
        int ends = Math.Max(shadow.Top, shadow.Bottom) + frame;
        long outWidth = width + 2L * sides, outHeight = height + 2L * ends;
        long extraX = 0, extraY = 0;
        if (Ratio(FrameRatio) is { } ratio && outWidth > 0 && outHeight > 0)
        {
            // The short side grows until the output has the ratio.
            if (outWidth < outHeight * ratio) extraX = (long)Math.Ceiling(outHeight * ratio) - outWidth;
            else extraY = (long)Math.Ceiling(outWidth / ratio) - outHeight;
        }
        // Clamped: a huge result is refused later by the size check, never overflows.
        int Half(long extra, bool first) => (int)Math.Min(int.MaxValue / 4, first ? extra / 2 : extra - extra / 2);
        return new Int32Thickness(sides + Half(extraX, true), ends + Half(extraY, true), sides + Half(extraX, false), ends + Half(extraY, false));
    }

    /// <summary>Width divided by height of a backdrop shape; null for a free one.</summary>
    public static double? Ratio(FrameRatio ratio) => ratio switch
    {
        FrameRatio.Wide => 16.0 / 9,
        FrameRatio.Standard => 4.0 / 3,
        FrameRatio.Square => 1,
        _ => null,
    };

    /// <summary>Margins the shadow adds around an image, in whole pixels.</summary>
    private Int32Thickness ShadowPadding()
    {
        if (!Shadow) return default;
        // A little beyond the blur radius: the tail of the blur stays inside the image.
        double extent = ShadowBlur * 1.3;
        return new Int32Thickness(
            (int)Math.Ceiling(Math.Max(0, extent - ShadowOffsetX)),
            (int)Math.Ceiling(Math.Max(0, extent - ShadowOffsetY)),
            (int)Math.Ceiling(Math.Max(0, extent + ShadowOffsetX)),
            (int)Math.Ceiling(Math.Max(0, extent + ShadowOffsetY)));
    }
}

public readonly record struct Int32Thickness(int Left, int Top, int Right, int Bottom)
{
    public Thickness ToThickness() => new(Left, Top, Right, Bottom);
}

/// <summary>Outline of the image: for clipping on screen (Avalonia) and for the shadow mask (Skia).</summary>
internal sealed record ImageOutline(Geometry Geometry, SKPath Path) : IDisposable
{
    public void Dispose() => Path.Dispose();
}

/// <summary>
/// Everything needed to draw the effects of an image of a given size, computed once
/// (see <see cref="EffectsRenderer.For"/>). Coordinates are those of the image: the margins are negative.
/// </summary>
/// <remarks>
/// A layout of <see cref="EffectsRenderer.For"/> shares its outline and shadow with the caches, where another
/// editor may be drawing them: disposing it does nothing (see <see cref="ShadowMask"/>). A layout of
/// <see cref="EffectsRenderer.Sample"/> owns them, and disposing it frees them once it is no longer drawn.
/// </remarks>
public sealed class EffectsLayout : IDisposable
{
    private static readonly RenderOptions SmoothScaling = new() { BitmapInterpolationMode = BitmapInterpolationMode.MediumQuality };

    private readonly IImmutableBrush _background;
    private readonly ShadowMask? _shadow;
    private readonly IPen? _borderPen;
    private readonly Rect _borderRect;
    /// <summary>The outline and the shadow, when built for this layout alone (not shared).</summary>
    private readonly ImageOutline? _ownedOutline;
    private readonly bool _owned;
    private bool _disposed;

    /// <param name="shared">False to build the outline and the shadow apart from the caches (see <see cref="EffectsRenderer.Sample"/>).</param>
    internal EffectsLayout(ImageEffects effects, int width, int height, bool shared = true)
    {
        Effects = effects;
        Width = width;
        Height = height;
        Padding = effects.GetPadding(width, height);
        var outline = EffectsRenderer.Outline(effects, width, height, shared);
        OutlineGeometry = outline?.Geometry;
        _owned = !shared;
        if (_owned) _ownedOutline = outline;

        _background = effects.HasBackdrop && effects.FrameEnd is { } end
            ? Gradient(effects.Background, end, effects.FrameAngle, new Rect(-Padding.Left, -Padding.Top,
                width + Padding.Left + Padding.Right, height + Padding.Top + Padding.Bottom))
            : new ImmutableSolidColorBrush(effects.Background);

        if (effects.Shadow && effects.ShadowOpacity > 0)
            _shadow = EffectsRenderer.Shadow(effects, outline, width, height, shared);

        if (effects.Border)
        {
            double border = Math.Min(effects.BorderWidth, Math.Min(width, height) / 2.0);
            var brush = new ImmutableSolidColorBrush(effects.BorderColor);
            // Around an outline the pen is centered on it and clipped to it: twice as wide.
            _borderPen = new ImmutablePen(brush, outline == null ? border : border * 2, null, PenLineCap.Flat,
                outline == null ? PenLineJoin.Miter : PenLineJoin.Round);
            _borderRect = new Rect(border / 2, border / 2, Math.Max(0, width - border), Math.Max(0, height - border));
        }
    }

    /// <summary>A linear gradient across <paramref name="area"/>, from corner to corner along <paramref name="angle"/> (degrees).</summary>
    private static IImmutableBrush Gradient(Color from, Color to, double angle, Rect area)
    {
        double radians = angle * Math.PI / 180;
        var direction = new Vector(Math.Cos(radians), Math.Sin(radians));
        // Half the extent of the area along the direction: the gradient goes exactly from one corner to the opposite one.
        double half = (Math.Abs(direction.X) * area.Width + Math.Abs(direction.Y) * area.Height) / 2;
        var center = area.Center;
        return new ImmutableLinearGradientBrush(
            new[] { new ImmutableGradientStop(0, from), new ImmutableGradientStop(1, to) },
            startPoint: new RelativePoint(center - direction * half, RelativeUnit.Absolute),
            endPoint: new RelativePoint(center + direction * half, RelativeUnit.Absolute));
    }

    public ImageEffects Effects { get; }
    public int Width { get; }
    public int Height { get; }
    public Int32Thickness Padding { get; }
    public int OutputWidth => Width + Padding.Left + Padding.Right;
    public int OutputHeight => Height + Padding.Top + Padding.Bottom;

    /// <summary>Outline of the image (rounded corners, torn edges); null for a plain rectangle.</summary>
    public Geometry? OutlineGeometry { get; }

    /// <summary>Area of the output, margins included, in image coordinates.</summary>
    public Rect OutputArea => new(-Padding.Left, -Padding.Top, OutputWidth, OutputHeight);

    /// <summary>What is under the image: the background color and the shadow.</summary>
    public void DrawBackdrop(DrawingContext dc)
    {
        dc.DrawRectangle(_background, null, OutputArea);
        if (_shadow == null) return;
        // The opacity is applied here: changing it reuses the same blurred mask.
        var area = Rects.Offset(_shadow.Area, new Vector(Effects.ShadowOffsetX, Effects.ShadowOffsetY));
        using (dc.PushOpacity(Effects.ShadowOpacity))
        using (dc.PushRenderOptions(SmoothScaling))
            dc.DrawImage(_shadow.Bitmap, area);
    }

    /// <summary>Clips what follows (the image and its annotations) to <see cref="OutlineGeometry"/> until disposed.</summary>
    public IDisposable PushOutline(DrawingContext dc) =>
        OutlineGeometry != null ? dc.PushGeometryClip(OutlineGeometry) : NoState.Instance;

    /// <summary>Border inside the outline of the image, drawn over the annotations.</summary>
    public void DrawBorder(DrawingContext dc)
    {
        if (_borderPen == null) return;
        if (OutlineGeometry == null)
        {
            dc.DrawRectangle(null, _borderPen, _borderRect);
            return;
        }
        using (dc.PushGeometryClip(OutlineGeometry))
            dc.DrawGeometry(null, _borderPen, OutlineGeometry);
    }

    /// <summary>Draws the whole output: backdrop, then <paramref name="drawImage"/> clipped to the outline, then the border.</summary>
    public void Render(DrawingContext dc, Action<DrawingContext> drawImage)
    {
        using (dc.PushTransform(Matrix.CreateTranslation(Padding.Left, Padding.Top)))
        {
            DrawBackdrop(dc);
            using (PushOutline(dc))
            using (dc.PushClip(new Rect(0, 0, Width, Height)))
                drawImage(dc);
            DrawBorder(dc);
        }
    }

    /// <summary>Frees the outline and the shadow of a sample layout (nothing for a shared one, see the remarks).</summary>
    public void Dispose()
    {
        if (!_owned || _disposed) return;
        _disposed = true;
        _shadow?.Dispose();
        _ownedOutline?.Dispose();
    }

    private sealed class NoState : IDisposable
    {
        public static readonly NoState Instance = new();

        public void Dispose()
        {
        }
    }
}

/// <summary>Blurred outline of the image, fully opaque, and where to draw it (before the offset of the shadow).</summary>
/// <remarks>
/// A mask of the caches is never disposed when it leaves them: a layout still on screen (another editor, the
/// preview) may draw it on the next frame. Its pixels are counted as memory pressure instead, so that the
/// collector, which does not see the native bitmap, frees a dropped mask soon; the pressure is given back when the
/// mask is disposed (the mask of a sample layout) or finalized.
/// </remarks>
internal sealed class ShadowMask : IDisposable
{
    private long _pressure;

    /// <param name="bytes">Size of the pixels of <paramref name="bitmap"/>.</param>
    public ShadowMask(Bitmap bitmap, Rect area, long bytes)
    {
        Bitmap = bitmap;
        Area = area;
        _pressure = Math.Max(1, bytes);
        GC.AddMemoryPressure(_pressure);
    }

    ~ShadowMask() => ReleasePressure();

    public Bitmap Bitmap { get; }
    public Rect Area { get; }

    public void Dispose()
    {
        Bitmap.Dispose();
        ReleasePressure();
        GC.SuppressFinalize(this);
    }

    private void ReleasePressure()
    {
        long pressure = Interlocked.Exchange(ref _pressure, 0);
        if (pressure > 0) GC.RemoveMemoryPressure(pressure);
    }
}

public static class EffectsRenderer
{
    /// <summary>
    /// Largest blurred mask, in pixels: a bigger image gets a mask of reduced resolution, drawn enlarged
    /// (a shadow has no detail to lose).
    /// </summary>
    private const double MaxMaskPixels = 2e6;
    /// <summary>At most about this many teeth along the longest side: more would only slow the drawing down.</summary>
    private const double MaxTeeth = 1500;

    // Kept until the effects or the size change. A few of each, so that two editors, or the preview and the
    // saved image, do not rebuild them in turn. Only the drawing parts are keyed: changing the opacity or the
    // offset of the shadow, or the border, reuses the outline and the blurred mask.
    private static readonly SmallCache<(ImageEffects Effects, int Width, int Height), EffectsLayout> Layouts = new(4);
    private static readonly SmallCache<OutlineKey, ImageOutline?> Outlines = new(4);
    private static readonly SmallCache<(OutlineKey Outline, double Blur), ShadowMask> Shadows = new(4);

    /// <summary>What the outline of the image depends on.</summary>
    private readonly record struct OutlineKey(int Width, int Height, double Radius, TornEdges Edges, double Tooth, int Seed);

    /// <summary>Layout of the effects for an image of this size, or null when there is no effect.</summary>
    /// <exception cref="InvalidDataException">The output, margins included, would be too big (see <see cref="ImageIO.CheckSize"/>).</exception>
    public static EffectsLayout? For(ImageEffects effects, int width, int height)
    {
        if (effects.IsEmpty || width < 1 || height < 1) return null;
        // Checked before anything is allocated.
        var padding = effects.GetPadding(width, height);
        ImageIO.CheckSize(width + padding.Left + padding.Right, height + padding.Top + padding.Bottom);
        return Layouts.GetOrAdd((effects, width, height), () => new EffectsLayout(effects, width, height));
    }

    /// <summary>
    /// Layout for a small sample of the effects (the gallery of border presets), built apart from the caches:
    /// drawing the samples of many effects does not push those of the edited image out of them. Null when there is no effect.
    /// </summary>
    /// <exception cref="InvalidDataException">The output, margins included, would be too big.</exception>
    public static EffectsLayout? Sample(ImageEffects effects, int width, int height)
    {
        if (effects.IsEmpty || width < 1 || height < 1) return null;
        var padding = effects.GetPadding(width, height);
        ImageIO.CheckSize(width + padding.Left + padding.Right, height + padding.Top + padding.Bottom);
        return new EffectsLayout(effects, width, height, shared: false);
    }

    private static OutlineKey KeyOf(ImageEffects effects, int width, int height)
    {
        double radius = Math.Min(effects.CornerRadius, Math.Min(width, height) / 2.0);
        double tooth = Math.Min(Math.Max(effects.TornSize, Math.Max(width, height) / MaxTeeth), Math.Min(width, height) / 4.0);
        var edges = tooth >= 1 ? effects.TornEdges & TornEdges.All : TornEdges.None;
        return edges == TornEdges.None
            ? new OutlineKey(width, height, Math.Max(0, radius), TornEdges.None, 0, 0)
            : new OutlineKey(width, height, Math.Max(0, radius), edges, tooth, effects.TornSeed);
    }

    /// <summary>Outline with the rounded corners and the torn edges, or null for a plain rectangle.</summary>
    internal static ImageOutline? Outline(ImageEffects effects, int width, int height, bool shared = true)
    {
        var key = KeyOf(effects, width, height);
        return shared ? Outlines.GetOrAdd(key, () => BuildOutline(key)) : BuildOutline(key);
    }

    private static ImageOutline? BuildOutline(OutlineKey key)
    {
        var bounds = new Rect(0, 0, key.Width, key.Height);
        var skBounds = new SKRect(0, 0, key.Width, key.Height);
        if (key.Edges == TornEdges.None)
        {
            if (key.Radius <= 0) return null;
            var rounded = new SKPath();
            rounded.AddRoundRect(skBounds, (float)key.Radius, (float)key.Radius);
            return new ImageOutline(new RectangleGeometry(bounds, key.Radius, key.Radius), rounded);
        }

        var torn = PathOf(TornPolygon(key));
        if (key.Radius <= 0) return new ImageOutline(ToGeometry(torn), torn);
        // One intersection, flattened once by Skia: clipping with a single path is faster than with a combined geometry.
        using var corners = new SKPath();
        corners.AddRoundRect(skBounds, (float)key.Radius, (float)key.Radius);
        var both = torn.Op(corners, SKPathOp.Intersect);
        if (both == null) return new ImageOutline(ToGeometry(torn), torn);
        if (!ReferenceEquals(both, torn)) torn.Dispose();
        return new ImageOutline(ToGeometry(both), both);
    }

    private static SKPath PathOf(List<Point> polygon)
    {
        var path = new SKPath { FillType = SKPathFillType.Winding };
        path.MoveTo((float)polygon[0].X, (float)polygon[0].Y);
        for (int i = 1; i < polygon.Count; i++) path.LineTo((float)polygon[i].X, (float)polygon[i].Y);
        path.Close();
        return path;
    }

    /// <summary>The Skia outline as an Avalonia geometry, curves kept (conics become quadratic curves).</summary>
    internal static Geometry ToGeometry(SKPath path)
    {
        var geometry = new StreamGeometry();
        using var ctx = geometry.Open();
        ctx.SetFillRule(path.FillType is SKPathFillType.EvenOdd or SKPathFillType.InverseEvenOdd ? FillRule.EvenOdd : FillRule.NonZero);
        using var iterator = path.CreateRawIterator();
        var points = new SKPoint[4];
        bool open = false;
        static Point P(SKPoint p) => new(p.X, p.Y);
        SKPathVerb verb;
        while ((verb = iterator.Next(points)) != SKPathVerb.Done)
        {
            switch (verb)
            {
                case SKPathVerb.Move:
                    if (open) ctx.EndFigure(true);
                    ctx.BeginFigure(P(points[0]), true);
                    open = true;
                    break;
                case SKPathVerb.Line:
                    ctx.LineTo(P(points[1]));
                    break;
                case SKPathVerb.Quad:
                    ctx.QuadraticBezierTo(P(points[1]), P(points[2]));
                    break;
                case SKPathVerb.Conic:
                    var quads = SKPath.ConvertConicToQuads(points[0], points[1], points[2], iterator.ConicWeight(), 2);
                    for (int i = 1; i + 1 < quads.Length; i += 2) ctx.QuadraticBezierTo(P(quads[i]), P(quads[i + 1]));
                    break;
                case SKPathVerb.Cubic:
                    ctx.CubicBezierTo(P(points[1]), P(points[2]), P(points[3]));
                    break;
                case SKPathVerb.Close:
                    if (open) ctx.EndFigure(true);
                    open = false;
                    break;
            }
        }
        if (open) ctx.EndFigure(true);
        return geometry;
    }

    /// <summary>
    /// The image outline as one polygon, clockwise from the top-left: each side is a straight line or a jagged
    /// line, and consecutive sides are joined where they cross near their common corner.
    /// </summary>
    private static List<Point> TornPolygon(OutlineKey key)
    {
        int width = key.Width, height = key.Height;
        var order = new[] { TornEdges.Top, TornEdges.Right, TornEdges.Bottom, TornEdges.Left };
        var sides = new List<Point>[4];
        for (int s = 0; s < 4; s++)
        {
            var edge = order[s];
            var line = key.Edges.HasFlag(edge) ? TornSide(edge, width, height, key.Tooth, key.Seed) : StraightSide(edge, width, height);
            // Bottom and left run backwards when going clockwise.
            if (edge is TornEdges.Bottom or TornEdges.Left) line.Reverse();
            sides[s] = line;
        }
        var corners = new[] { new Point(width, 0), new Point(width, height), new Point(0, height), new Point(0, 0) };
        double zone = key.Tooth + 2;

        // Corner s joins side s (ending) and side s + 1 (starting).
        var joins = new (int EndIndex, int StartIndex, Point At)[4];
        for (int s = 0; s < 4; s++)
            joins[s] = Join(sides[s], sides[(s + 1) % 4], corners[s], zone);

        var points = new List<Point>();
        for (int s = 0; s < 4; s++)
        {
            var (_, startIndex, startAt) = joins[(s + 3) % 4];
            var (endIndex, _, _) = joins[s];
            points.Add(startAt);
            for (int i = startIndex + 1; i <= endIndex && i < sides[s].Count; i++) points.Add(sides[s][i]);
        }
        return points;
    }

    /// <summary>
    /// Where side <paramref name="a"/> (ending near <paramref name="corner"/>) crosses side <paramref name="b"/>
    /// (starting there): the first crossing along <paramref name="a"/>, looking only at the segments near the corner.
    /// Returns the last point of <paramref name="a"/> kept, the last point of <paramref name="b"/> skipped, and the crossing.
    /// </summary>
    private static (int EndIndex, int StartIndex, Point At) Join(List<Point> a, List<Point> b, Point corner, double zone)
    {
        bool Near(Point p) => Math.Abs(p.X - corner.X) <= zone && Math.Abs(p.Y - corner.Y) <= zone;

        int aFirst = a.Count - 2;
        while (aFirst > 0 && (Near(a[aFirst]) || Near(a[aFirst + 1]))) aFirst--;
        int bLast = 0;
        while (bLast < b.Count - 2 && (Near(b[bLast]) || Near(b[bLast + 1]))) bLast++;

        for (int i = Math.Max(0, aFirst); i < a.Count - 1; i++)
        {
            double bestT = double.MaxValue;
            int bestJ = -1;
            for (int j = 0; j <= bLast && j < b.Count - 1; j++)
            {
                if (Cross(a[i], a[i + 1], b[j], b[j + 1]) is double t && t < bestT)
                {
                    bestT = t;
                    bestJ = j;
                }
            }
            if (bestJ >= 0) return (i, bestJ, a[i] + (Vector)(a[i + 1] - a[i]) * bestT);
        }
        // Not expected (the sides always cross near the corner): joined by a straight line.
        return (a.Count - 1, -1, a[^1]);
    }

    /// <summary>Position along p1-p2 (0 to 1) where it crosses q1-q2, or null.</summary>
    private static double? Cross(Point p1, Point p2, Point q1, Point q2)
    {
        Vector r = p2 - p1;
        Vector s = q2 - q1;
        double denominator = Vector.Cross(r, s);
        if (Math.Abs(denominator) < 1e-12) return null;
        Vector qp = q1 - p1;
        double t = Vector.Cross(qp, s) / denominator;
        double u = Vector.Cross(qp, r) / denominator;
        return t >= 0 && t <= 1 && u >= 0 && u <= 1 ? t : null;
    }

    /// <summary>A side without teeth, slightly longer than the image so that it crosses its neighbors.</summary>
    private static List<Point> StraightSide(TornEdges edge, int width, int height)
    {
        double length = edge is TornEdges.Top or TornEdges.Bottom ? width : height;
        return new List<Point> { SidePoint(edge, -1, 0, width, height), SidePoint(edge, length + 1, 0, width, height) };
    }

    /// <summary>
    /// Jagged line running along one side, from one end to the other. Points come from a hash of the seed,
    /// the side and their index, so the edge never changes between renders.
    /// </summary>
    private static List<Point> TornSide(TornEdges edge, int width, int height, double tooth, int seed)
    {
        double length = edge is TornEdges.Top or TornEdges.Bottom ? width : height;
        var points = new List<Point>();
        double along = -1;
        for (int i = 0; ; i++)
        {
            // Alternating shallow and deep notches, irregularly spaced, like torn paper.
            double depth = tooth * (i % 2 == 0 ? 0.05 + 0.3 * Noise(seed, (int)edge, 2 * i) : 0.55 + 0.45 * Noise(seed, (int)edge, 2 * i));
            points.Add(SidePoint(edge, Math.Min(along, length + 1), depth, width, height));
            if (along >= length + 1) break;
            along += tooth * (0.45 + 0.6 * Noise(seed, (int)edge, 2 * i + 1));
        }
        return points;
    }

    /// <summary>Point at <paramref name="along"/> on the side, <paramref name="depth"/> pixels inside the image.</summary>
    private static Point SidePoint(TornEdges edge, double along, double depth, int width, int height) => edge switch
    {
        TornEdges.Top => new Point(along, depth),
        TornEdges.Bottom => new Point(along, height - depth),
        TornEdges.Left => new Point(depth, along),
        _ => new Point(width - depth, along),
    };

    /// <summary>Stable pseudo-random number in [0, 1) (SplitMix64), the same on every machine and version.</summary>
    internal static double Noise(int seed, int stream, int index)
    {
        ulong z = unchecked((ulong)(uint)seed * 0x9E3779B97F4A7C15UL ^ (ulong)(uint)stream * 0xBF58476D1CE4E5B9UL ^ (ulong)(uint)index * 0x94D049BB133111EBUL);
        z = unchecked((z ^ (z >> 30)) * 0xBF58476D1CE4E5B9UL);
        z = unchecked((z ^ (z >> 27)) * 0x94D049BB133111EBUL);
        z ^= z >> 31;
        return (z >> 11) * (1.0 / (1UL << 53));
    }

    /// <summary>The blurred mask of the shadow, shared by the layouts that differ only by opacity, offset or border.</summary>
    internal static ShadowMask Shadow(ImageEffects effects, ImageOutline? outline, int width, int height, bool shared = true)
    {
        if (!shared) return BuildShadow(effects.ShadowBlur, outline?.Path, width, height);
        var key = (KeyOf(effects, width, height), effects.ShadowBlur);
        return Shadows.GetOrAdd(key, () => BuildShadow(effects.ShadowBlur, outline?.Path, width, height));
    }

    /// <summary>
    /// The outline of the image filled and blurred (three box blurs, close to a gaussian), at a resolution
    /// reduced for big blurs and big images, then drawn enlarged under the image. A plain rectangle is
    /// blurred as two lines (the blur of a rectangle is the product of the blurs of its sides).
    /// </summary>
    private static ShadowMask BuildShadow(double blur, SKPath? outline, int width, int height)
    {
        int extent = (int)Math.Ceiling(blur * 1.3);
        double area = (width + 2.0 * extent) * (height + 2.0 * extent);
        int factor = Math.Clamp((int)Math.Ceiling(Math.Max(blur / 6, Math.Sqrt(area / MaxMaskPixels))), 1, 64);
        int pad = extent + 2 * factor;
        int maskWidth = Math.Max(1, (int)Math.Ceiling((width + 2.0 * pad) / factor));
        int maskHeight = Math.Max(1, (int)Math.Ceiling((height + 2.0 * pad) / factor));
        int radius = (int)Math.Round(blur / 2 / factor);
        var mask = new PixelBuffer(maskWidth, maskHeight);
        var pixels = mask.Pixels;
        int stride = mask.Stride;

        if (outline == null)
        {
            var columns = Coverage(maskWidth, pad, width, factor);
            var rows = Coverage(maskHeight, pad, height, factor);
            if (radius > 0)
            {
                BoxBlur(columns, radius);
                BoxBlur(rows, radius);
            }
            // Black shadow: only the alpha is set.
            for (int y = 0; y < maskHeight; y++)
            {
                double row = rows[y] * 255;
                if (row <= 0) continue;
                int line = y * stride + 3;
                for (int x = 0; x < maskWidth; x++) pixels[line + x * 4] = (byte)Math.Round(columns[x] * row);
            }
        }
        else
        {
            var alpha = new byte[maskWidth * maskHeight];
            using (var bitmap = new SKBitmap(new SKImageInfo(maskWidth, maskHeight, SKColorType.Alpha8, SKAlphaType.Premul)))
            {
                using (var canvas = new SKCanvas(bitmap))
                using (var paint = new SKPaint { IsAntialias = true, Color = SKColors.Black, Style = SKPaintStyle.Fill })
                {
                    canvas.Clear(SKColors.Transparent);
                    canvas.Scale(1f / factor);
                    canvas.Translate(pad, pad);
                    canvas.DrawPath(outline, paint);
                }
                var rowBytes = bitmap.RowBytes;
                var source = bitmap.GetPixelSpan();
                for (int y = 0; y < maskHeight; y++)
                    source.Slice(y * rowBytes, maskWidth).CopyTo(alpha.AsSpan(y * maskWidth, maskWidth));
            }
            if (radius > 0) BoxBlur(alpha, maskWidth, maskHeight, radius);
            for (int i = 0; i < alpha.Length; i++) pixels[i * 4 + 3] = alpha[i];
        }

        var image = AvaloniaImages.ToBitmap(mask);
        return new ShadowMask(image, new Rect(-pad, -pad, maskWidth * factor, maskHeight * factor), mask.Pixels.LongLength);
    }

    /// <summary>Share of each mask cell covered by the image (from <paramref name="start"/>, <paramref name="length"/> long).</summary>
    private static double[] Coverage(int cells, int start, int length, int factor)
    {
        var values = new double[cells];
        for (int i = 0; i < cells; i++)
        {
            double from = Math.Max(i * factor, start), to = Math.Min((i + 1) * factor, start + length);
            values[i] = Math.Max(0, to - from) / factor;
        }
        return values;
    }

    /// <summary>The three box blurs on one line; outside counts as empty.</summary>
    private static void BoxBlur(double[] values, int radius)
    {
        var temp = new double[values.Length];
        int window = 2 * radius + 1;
        for (int pass = 0; pass < 3; pass++)
        {
            double sum = 0;
            for (int k = 0; k <= Math.Min(radius, values.Length - 1); k++) sum += values[k];
            for (int k = 0; k < values.Length; k++)
            {
                temp[k] = sum / window;
                int add = k + radius + 1, remove = k - radius;
                if (add < values.Length) sum += values[add];
                if (remove >= 0) sum -= values[remove];
            }
            Array.Copy(temp, values, values.Length);
        }
    }

    private static void BoxBlur(byte[] values, int width, int height, int radius)
    {
        var temp = new byte[values.Length];
        for (int pass = 0; pass < 3; pass++)
        {
            BlurLines(values, temp, width, height, radius, horizontal: true);
            BlurLines(temp, values, width, height, radius, horizontal: false);
        }
    }

    /// <summary>Running-sum blur along rows or columns; outside the bitmap counts as empty.</summary>
    private static void BlurLines(byte[] source, byte[] target, int width, int height, int radius, bool horizontal)
    {
        int lines = horizontal ? height : width;
        int length = horizontal ? width : height;
        long step = horizontal ? 1 : width;
        int window = 2 * radius + 1;
        for (int line = 0; line < lines; line++)
        {
            long start = horizontal ? (long)line * width : line;
            int sum = 0;
            for (int k = 0; k <= Math.Min(radius, length - 1); k++) sum += source[start + k * step];
            for (int k = 0; k < length; k++)
            {
                target[start + k * step] = (byte)((sum + window / 2) / window);
                int add = k + radius + 1, remove = k - radius;
                if (add < length) sum += source[start + add * step];
                if (remove >= 0) sum -= source[start + remove * step];
            }
        }
    }

    /// <summary>
    /// The few last values used, most recent first. A value leaving the cache is not disposed: it may still be
    /// drawn (see <see cref="ShadowMask"/>).
    /// </summary>
    private sealed class SmallCache<TKey, TValue>(int capacity) where TKey : notnull
    {
        private readonly List<KeyValuePair<TKey, TValue>> _items = new();

        public TValue GetOrAdd(TKey key, Func<TValue> create)
        {
            lock (_items)
            {
                if (TakeFirst(key) is { } found) return found.Value;
            }
            // Built outside the lock; on failure (out of memory) nothing is kept.
            var value = create();
            lock (_items)
            {
                // Built meanwhile by another thread: that one is kept, this one was never handed out.
                if (TakeFirst(key) is { } other)
                {
                    (value as IDisposable)?.Dispose();
                    return other.Value;
                }
                _items.Insert(0, new KeyValuePair<TKey, TValue>(key, value));
                if (_items.Count > capacity) _items.RemoveAt(_items.Count - 1);
            }
            return value;
        }

        /// <summary>The entry of <paramref name="key"/> moved to the front, or null (under the lock).</summary>
        private KeyValuePair<TKey, TValue>? TakeFirst(TKey key)
        {
            int index = _items.FindIndex(item => EqualityComparer<TKey>.Default.Equals(item.Key, key));
            if (index < 0) return null;
            var found = _items[index];
            _items.RemoveAt(index);
            _items.Insert(0, found);
            return found;
        }
    }
}
