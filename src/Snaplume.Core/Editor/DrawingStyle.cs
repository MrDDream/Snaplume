using Avalonia;
using Avalonia.Media;
using Snaplume.Imaging;

namespace Snaplume.Editor;

/// <summary>
/// Style settings of the drawing tools. Each annotation kind only uses some of them:
/// <see cref="Fill"/> is the fill of rectangles and ellipses or the white background of texts,
/// <see cref="Heads"/> is for arrows, <see cref="Shape"/> and <see cref="Letters"/> for numbered bullets,
/// <see cref="Zoom"/> and <see cref="Lens"/> for magnifiers (whose connector line is <see cref="Fill"/>),
/// <see cref="Redact"/> for hidden areas, <see cref="Opacity"/> for the kinds that can fade (<see cref="Annotation.UsesOpacity"/>),
/// <see cref="FontName"/>, <see cref="Bold"/>, <see cref="Italic"/>, <see cref="Align"/> and <see cref="Outline"/> for texts.
/// </summary>
public sealed record DrawingStyle(Color Color, double Thickness, bool Fill, double FontSize, ArrowHeads Heads, StepShape Shape, bool Letters,
    double Zoom = 2, MagnifierShape Lens = MagnifierShape.Circle, double Opacity = 1, RedactMode Redact = RedactMode.Pixelate,
    string FontName = "", bool Bold = false, bool Italic = false, TextAlign Align = TextAlign.Start, Color? Outline = null,
    bool Bubble = false)
{
    public static readonly DrawingStyle Default = new(Colors.Red, 4, false, 24, ArrowHeads.End, StepShape.Circle, false);

    /// <summary>Gives the annotation the settings of this style that apply to its kind.</summary>
    /// <param name="area">Image bounds: a bullet target created by a new shape stays inside.</param>
    public void ApplyTo(Annotation annotation, Rect? area = null)
    {
        annotation.Color = Color;
        annotation.Thickness = Thickness;
        annotation.Opacity = Annotation.UsesOpacity(annotation.Kind) ? Opacity : 1;
        switch (annotation)
        {
            case PixelateAnnotation pixelate:
                pixelate.Mode = Redact;
                break;
            case ArrowAnnotation arrow:
                arrow.Heads = Heads;
                break;
            case RectangleAnnotation rectangle:
                rectangle.Filled = Fill;
                break;
            case EllipseAnnotation ellipse:
                ellipse.Filled = Fill;
                break;
            case TextAnnotation text:
                // A speech bubble is a white box with a tail: a new one points below its start, an existing tail stays.
                text.HasBackground = Fill || Bubble;
                if (!Bubble) text.Tail = null;
                else text.Tail ??= text.DefaultTail(area);
                text.FontSize = FontSize;
                text.FontName = FontName;
                text.Bold = Bold;
                text.Italic = Italic;
                text.Align = Align;
                text.OutlineColor = Outline;
                break;
            case StepAnnotation step:
                step.Shape = Shape;
                step.Letters = Letters;
                step.EnsureTarget(area);
                break;
            case MagnifierAnnotation magnifier:
                magnifier.Zoom = Zoom;
                magnifier.LensShape = Lens;
                magnifier.Connector = Fill;
                magnifier.MakeSquare();
                break;
        }
    }

    /// <summary>
    /// Style of an annotation; the settings its kind does not use come from <paramref name="fallback"/>.
    /// Null for stamps, which have no style.
    /// </summary>
    public static DrawingStyle? From(Annotation annotation, DrawingStyle? fallback = null)
    {
        if (annotation is StampAnnotation) return null;
        var style = (fallback ?? Default) with { Color = annotation.Color, Thickness = annotation.Thickness };
        if (Annotation.UsesOpacity(annotation.Kind)) style = style with { Opacity = annotation.Opacity };
        return annotation switch
        {
            PixelateAnnotation pixelate => style with { Redact = pixelate.Mode },
            ArrowAnnotation arrow => style with { Heads = arrow.Heads },
            RectangleAnnotation rectangle => style with { Fill = rectangle.Filled },
            EllipseAnnotation ellipse => style with { Fill = ellipse.Filled },
            TextAnnotation text => style with
            {
                Fill = text.HasBackground && text.Tail == null, FontSize = text.FontSize, FontName = text.FontName, Bold = text.Bold,
                Italic = text.Italic, Align = text.Align, Outline = text.OutlineColor, Bubble = text.Tail != null,
            },
            StepAnnotation step => style with { Shape = step.Shape, Letters = step.Letters },
            MagnifierAnnotation magnifier => style with { Zoom = magnifier.Zoom, Lens = magnifier.LensShape, Fill = magnifier.Connector },
            _ => style,
        };
    }

    /// <summary>
    /// The style copied from an annotation of kind <paramref name="from"/> pasted on one of kind <paramref name="to"/> whose
    /// own style is <paramref name="own"/>: only what both kinds use changes. Color and thickness go between the drawn
    /// kinds; a hidden area or a spotlight only takes the style of another of its kind.
    /// </summary>
    public static DrawingStyle Transfer(DrawingStyle own, EditorTool to, DrawingStyle copied, EditorTool from)
    {
        static string Family(EditorTool tool) => tool is EditorTool.Rectangle or EditorTool.Ellipse ? "box" : tool.ToString();
        static bool Special(EditorTool tool) => tool is EditorTool.Pixelate or EditorTool.Spotlight;
        if (Family(to) == Family(from)) return own.Merge(to, copied);
        if (Special(to) || Special(from)) return own;
        var style = own with { Color = copied.Color, Thickness = copied.Thickness };
        if (Annotation.UsesOpacity(to) && Annotation.UsesOpacity(from)) style = style with { Opacity = copied.Opacity };
        return style;
    }

    /// <summary>This style with the settings that matter to <paramref name="tool"/> taken from <paramref name="source"/>.</summary>
    public DrawingStyle Merge(EditorTool tool, DrawingStyle source)
    {
        var style = this with { Color = source.Color, Thickness = source.Thickness };
        if (Annotation.UsesOpacity(tool)) style = style with { Opacity = source.Opacity };
        return tool switch
        {
            EditorTool.Pixelate => style with { Redact = source.Redact },
            EditorTool.Arrow => style with { Heads = source.Heads },
            EditorTool.Rectangle or EditorTool.Ellipse => style with { Fill = source.Fill },
            EditorTool.Text => style with
            {
                Fill = source.Fill, FontSize = source.FontSize, FontName = source.FontName, Bold = source.Bold, Italic = source.Italic,
                Align = source.Align, Outline = source.Outline, Bubble = source.Bubble,
            },
            EditorTool.Step => style with { Shape = source.Shape, Letters = source.Letters },
            EditorTool.Magnifier => style with { Zoom = source.Zoom, Lens = source.Lens, Fill = source.Fill },
            _ => style,
        };
    }
}
