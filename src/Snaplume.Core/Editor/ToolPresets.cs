using System.Text.Json;
using System.Text.Json.Serialization;
using Avalonia;
using Avalonia.Media;
using Avalonia.Media.Immutable;
using SkiaSharp;
using Snaplume.Core;
using Snaplume.Imaging;

namespace Snaplume.Editor;

/// <summary>Saved drawing style of a tool, offered when its button is clicked in the tool rail.</summary>
public sealed record ToolPreset(EditorTool Tool, DrawingStyle Style)
{
    public const double PreviewWidth = 140;
    public const double PreviewHeight = 56;

    [JsonIgnore]
    public string Description => Tool switch
    {
        EditorTool.Text => Loc.T(Style.Bubble ? "Preset.Desc.Bubble" : Style.Fill ? "Preset.Desc.TextOnWhite" : "Preset.Desc.Text", Style.FontSize),
        EditorTool.Magnifier => Loc.T(Style.Lens == MagnifierShape.Circle ? "Preset.Desc.MagnifierCircle" : "Preset.Desc.MagnifierRect", Style.Zoom),
        EditorTool.Step => Loc.T("Preset.Desc.Step", Style.Thickness),
        EditorTool.Highlight => Loc.T("Preset.Desc.Highlight"),
        EditorTool.Arrow when Style.Heads == ArrowHeads.Both => Loc.T("Preset.Desc.DoubleArrow", Style.Thickness),
        EditorTool.Arrow when Style.Heads == ArrowHeads.None => Loc.T("Preset.Desc.NoHead", Style.Thickness),
        EditorTool.Rectangle or EditorTool.Ellipse when Style.Fill => Loc.T("Preset.Desc.Filled"),
        _ => Loc.T("Preset.Desc.Thickness", Style.Thickness),
    };

    /// <summary>
    /// Draws the preset on a small sample (<see cref="PreviewWidth"/> × <see cref="PreviewHeight"/>), at the size it
    /// will have on the image. Drawn by a control rather than kept as a picture: it stays sharp at any scale.
    /// </summary>
    public void RenderPreview(DrawingContext dc)
    {
        var area = new Rect(0, 0, PreviewWidth, PreviewHeight);
        using (dc.PushClip(area))
        {
            if (Tool == EditorTool.Highlight)
            {
                // Fake lines of text under the highlighter.
                dc.DrawRectangle(SampleInk, null, new Rect(18, 20, 104, 6), 3, 3);
                dc.DrawRectangle(SampleInk, null, new Rect(18, 32, 72, 6), 3, 3);
            }
            // The magnifier enlarges a small fake screen.
            var background = Tool == EditorTool.Magnifier ? SampleScreen.Value : Placeholder.Value;
            if (Tool == EditorTool.Magnifier) dc.DrawImage(background.Bitmap, area);
            // Bullets are big: shown at 75 % so the pin and the tail fit.
            var scale = Tool == EditorTool.Step
                ? Matrix.CreateTranslation(-PreviewWidth / 2, -PreviewHeight / 2) * Matrix.CreateScale(0.75, 0.75)
                  * Matrix.CreateTranslation(PreviewWidth / 2, PreviewHeight / 2)
                : Matrix.Identity;
            using (dc.PushTransform(scale))
            using (dc.PushOpacity(Annotation.UsesOpacity(Tool) ? Style.Opacity : 1))
                CreateSample().Render(dc, background);
        }
    }

    private Annotation CreateSample()
    {
        Annotation sample = Tool switch
        {
            EditorTool.Arrow => new ArrowAnnotation { Start = new(14, 28), End = new(126, 28) },
            EditorTool.Line => new LineAnnotation { Start = new(14, 28), End = new(126, 28) },
            EditorTool.Rectangle => new RectangleAnnotation { Start = new(30, 12), End = new(110, 44) },
            EditorTool.Ellipse => new EllipseAnnotation { Start = new(30, 10), End = new(110, 46) },
            EditorTool.Highlight => new HighlightAnnotation { Start = new(12, 14), End = new(128, 44) },
            EditorTool.Step => new StepAnnotation
            {
                Number = 1,
                Center = Style.Shape switch { StepShape.Leader => new(96, 28), StepShape.Tail => new(86, 28), StepShape.Pin => new(70, 20), _ => new(70, 28) },
                Target = Style.Shape switch { StepShape.Leader => new Point(26, 28), StepShape.Tail => new Point(20, 28), _ => null },
            },
            EditorTool.Text => new TextAnnotation { Text = Loc.T("Preset.SampleText") },
            EditorTool.Magnifier => new MagnifierAnnotation(),
            _ => new FreehandAnnotation { Points = Wave() },
        };
        Style.ApplyTo(sample);
        if (sample is MagnifierAnnotation magnifier)
        {
            // Whatever the zoom, the lens has the same size in the preview.
            double side = 40 / magnifier.Zoom;
            magnifier.Start = new Point(30 - side / 2, 28 - side / 2);
            magnifier.End = new Point(30 + side / 2, 28 + side / 2);
            magnifier.LensCenter = new Point(98, 28);
        }
        if (sample is TextAnnotation text)
        {
            text.FontSize = Math.Min(text.FontSize, Style.Bubble ? 18 : 28);
            var size = text.GetBounds().Size;
            // A bubble leaves room for its tail, below on the left.
            double y = Style.Bubble ? 4 : PreviewHeight / 2 - size.Height / 2;
            text.Position = new(PreviewWidth / 2 - size.Width / 2 + (Style.Bubble ? 10 : 0), y);
            if (Style.Bubble) text.Tail = new Point(text.Position.X - 6, PreviewHeight - 3);
        }
        return sample;
    }

    private static List<Point> Wave() =>
        Enumerable.Range(0, 41).Select(i => new Point(16 + i * 2.7, 28 + 11 * Math.Sin(i / 40.0 * 2 * Math.PI))).ToList();

    private static readonly IImmutableBrush SampleInk = new ImmutableSolidColorBrush(Color.FromRgb(0x9C, 0xA3, 0xAF));

    private static readonly Lazy<EditorImage> Placeholder = new(() => new EditorImage(new PixelBuffer(1, 1)));

    /// <summary>Lines of text and a button, light whatever the theme, under the magnifier previews.</summary>
    private static readonly Lazy<EditorImage> SampleScreen = new(() =>
    {
        var image = SkiaPixels.Render((int)PreviewWidth, (int)PreviewHeight, canvas =>
        {
            using var paint = new SKPaint { IsAntialias = true };
            void Box(uint color, float x, float y, float w, float h, float radius = 0)
            {
                paint.Color = new SKColor(color);
                canvas.DrawRoundRect(new SKRect(x, y, x + w, y + h), radius, radius, paint);
            }
            Box(0xFFF8F9FB, 0, 0, (float)PreviewWidth, (float)PreviewHeight, 4);
            Box(0xFF6B7280, 14, 14, 30, 3);
            Box(0xFF6B7280, 14, 21, 22, 3);
            Box(0xFF1E88E5, 16, 29, 26, 9, 2);
            Box(0xFFFFFFFF, 20, 32.5f, 18, 2);
            Box(0xFF6B7280, 14, 42, 34, 3);
        });
        return new EditorImage(image);
    });
}

/// <summary>Presets of every tool, stored in presets.json next to the settings.</summary>
public static class ToolPresets
{
    private static readonly EditorTool[] SupportedTools =
    {
        EditorTool.Arrow, EditorTool.Line, EditorTool.Rectangle, EditorTool.Ellipse, EditorTool.Pen,
        EditorTool.Text, EditorTool.Step, EditorTool.Highlight, EditorTool.Magnifier,
    };

    /// <summary>One entry of presets.json, in the flat format of the first versions (still read by them).</summary>
    private sealed class StoredPreset
    {
        public EditorTool Tool { get; set; }
        public Color Color { get; set; } = DrawingStyle.Default.Color;
        public double Thickness { get; set; } = DrawingStyle.Default.Thickness;
        public bool Filled { get; set; }
        public double FontSize { get; set; } = DrawingStyle.Default.FontSize;
        public ArrowHeads Heads { get; set; }
        public StepShape Shape { get; set; }
        public bool Letters { get; set; }
        public double Zoom { get; set; } = DrawingStyle.Default.Zoom;
        public MagnifierShape Lens { get; set; }
        public double Opacity { get; set; } = 1;
        public RedactMode Redact { get; set; }
        public string FontName { get; set; } = "";
        public bool Bold { get; set; }
        public bool Italic { get; set; }
        public TextAlign Align { get; set; }
        public Color? Outline { get; set; }
        public bool Bubble { get; set; }
    }

    private static List<ToolPreset>? _all;

    /// <summary>presets.json in the settings folder; tests point it elsewhere.</summary>
    internal static string FilePath { get; set; } = Path.Combine(AppSettings.SettingsFolder, "presets.json");

    private static List<ToolPreset> All => _all ??= Load();

    public static bool Supports(EditorTool tool) => SupportedTools.Contains(tool);

    public static IReadOnlyList<ToolPreset> For(EditorTool tool) => All.Where(p => p.Tool == tool).ToList();

    /// <summary>Adds the preset unless an identical one exists. Returns false if it was already there.</summary>
    public static bool Add(ToolPreset preset)
    {
        if (All.Contains(preset)) return false;
        All.Add(preset);
        Save();
        return true;
    }

    public static void Remove(ToolPreset preset)
    {
        All.Remove(preset);
        Save();
    }

    public static void Reset(EditorTool tool)
    {
        All.RemoveAll(p => p.Tool == tool);
        All.AddRange(Defaults().Where(p => p.Tool == tool));
        Save();
    }

    /// <summary>Forgets the presets read, so that the next use reads the file again (tests).</summary>
    internal static void Reload() => _all = null;

    private static List<ToolPreset> Load()
    {
        if (!File.Exists(FilePath)) return Defaults();
        try
        {
            var stored = JsonSerializer.Deserialize<List<StoredPreset?>>(File.ReadAllText(FilePath), AnnotationJson.Options)
                         ?? throw new JsonException("Liste de préréglages attendue");
            // Entries that cannot be used are dropped, the others kept.
            var presets = stored.Select(ToPreset).OfType<ToolPreset>().ToList();
            // Tools added after the file was written (the magnifier) get their default styles once.
            foreach (var tool in NewTools.Where(t => presets.All(p => p.Tool != t)))
                presets.AddRange(Defaults().Where(p => p.Tool == tool));
            return presets;
        }
        catch (Exception ex)
        {
            ErrorLog.Write("Lecture des préréglages", ex);
            // Kept aside rather than overwritten by the next save.
            try { File.Move(FilePath, FilePath + ".bak", overwrite: true); }
            catch (Exception moveEx) { ErrorLog.Write("Sauvegarde des préréglages illisibles", moveEx); }
            return Defaults();
        }
    }

    /// <summary>
    /// Tools that older versions did not save presets for. A file without any preset for one of them gets its
    /// default presets, so that they appear after an update (also if the user removed them all: Reset does the same).
    /// </summary>
    private static readonly EditorTool[] NewTools = { EditorTool.Magnifier };

    private static ToolPreset? ToPreset(StoredPreset? s)
    {
        if (s == null || !Enum.IsDefined(s.Tool) || !SupportedTools.Contains(s.Tool)
            || !Enum.IsDefined(s.Heads) || !Enum.IsDefined(s.Shape) || !Enum.IsDefined(s.Lens)
            || !(s.Thickness >= 1 && s.Thickness <= 100) || !(s.FontSize >= 6 && s.FontSize <= 400)
            || !(s.Zoom >= MagnifierAnnotation.MinZoom && s.Zoom <= MagnifierAnnotation.MaxZoom)
            || !(s.Opacity >= Annotation.MinOpacity && s.Opacity <= 1) || !Enum.IsDefined(s.Redact)
            || !TextAnnotation.IsValidFontName(s.FontName) || !Enum.IsDefined(s.Align))
            return null;
        return new ToolPreset(s.Tool, new DrawingStyle(s.Color, s.Thickness, s.Filled, s.FontSize, s.Heads, s.Shape, s.Letters, s.Zoom, s.Lens,
            s.Opacity, s.Redact, s.FontName, s.Bold, s.Italic, s.Align, s.Outline, s.Bubble));
    }

    private static StoredPreset ToStored(ToolPreset p) => new()
    {
        Tool = p.Tool,
        Color = p.Style.Color,
        Thickness = p.Style.Thickness,
        Filled = p.Style.Fill,
        FontSize = p.Style.FontSize,
        Heads = p.Style.Heads,
        Shape = p.Style.Shape,
        Letters = p.Style.Letters,
        Zoom = p.Style.Zoom,
        Lens = p.Style.Lens,
        Opacity = p.Style.Opacity,
        Redact = p.Style.Redact,
        FontName = p.Style.FontName,
        Bold = p.Style.Bold,
        Italic = p.Style.Italic,
        Align = p.Style.Align,
        Outline = p.Style.Outline,
        Bubble = p.Style.Bubble,
    };

    private static void Save()
    {
        var temp = FilePath + ".tmp";
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
            File.WriteAllText(temp, JsonSerializer.Serialize(All.Select(ToStored).ToList(), AnnotationJson.Options));
            File.Move(temp, FilePath, overwrite: true);
        }
        catch (Exception ex)
        {
            ErrorLog.Write("Enregistrement des préréglages", ex);
            SidecarFiles.DeleteQuietly(temp);
        }
    }

    private static Color Hex(string hex) => HexColor.Parse(hex);

    private static ToolPreset P(EditorTool tool, Color color, double thickness, bool filled = false, double fontSize = 24,
        ArrowHeads heads = ArrowHeads.End, StepShape shape = StepShape.Circle, bool letters = false,
        double zoom = 2, MagnifierShape lens = MagnifierShape.Circle, bool bubble = false) =>
        new(tool, new DrawingStyle(color, thickness, filled, fontSize, heads, shape, letters, zoom, lens, Bubble: bubble));

    private static List<ToolPreset> Defaults()
    {
        Color red = Hex("#E53935"), pink = Hex("#E91E63"), orange = Hex("#FB8C00"), yellow = Hex("#FDD835"),
              green = Hex("#43A047"), blue = Hex("#1E88E5"), black = Hex("#212121"), white = Colors.White,
              lime = Hex("#8BC34A"), cyan = Hex("#03A9F4"), gray = Hex("#9E9E9E");
        return new()
        {
            P(EditorTool.Arrow, red, 4),
            P(EditorTool.Arrow, pink, 4),
            P(EditorTool.Arrow, lime, 4),
            P(EditorTool.Arrow, cyan, 4),
            P(EditorTool.Arrow, red, 2),
            P(EditorTool.Arrow, red, 3, heads: ArrowHeads.Both),
            P(EditorTool.Arrow, gray, 3, heads: ArrowHeads.None),
            P(EditorTool.Arrow, red, 8),

            P(EditorTool.Line, red, 4),
            P(EditorTool.Line, blue, 3),
            P(EditorTool.Line, black, 2),
            P(EditorTool.Line, yellow, 8),

            P(EditorTool.Rectangle, red, 3),
            P(EditorTool.Rectangle, blue, 3),
            P(EditorTool.Rectangle, green, 3),
            P(EditorTool.Rectangle, black, 2),
            P(EditorTool.Rectangle, yellow, 3, filled: true),
            P(EditorTool.Rectangle, white, 3, filled: true),

            P(EditorTool.Ellipse, red, 3),
            P(EditorTool.Ellipse, blue, 3),
            P(EditorTool.Ellipse, green, 3),
            P(EditorTool.Ellipse, orange, 6),

            P(EditorTool.Pen, red, 4),
            P(EditorTool.Pen, blue, 4),
            P(EditorTool.Pen, black, 2),
            P(EditorTool.Pen, yellow, 12),

            P(EditorTool.Text, red, 4, fontSize: 24),
            P(EditorTool.Text, black, 4, fontSize: 20),
            P(EditorTool.Text, white, 4, fontSize: 24),
            P(EditorTool.Text, red, 4, filled: true, fontSize: 20),
            P(EditorTool.Text, blue, 4, filled: true, fontSize: 32),
            P(EditorTool.Text, black, 3, fontSize: 20, bubble: true),

            P(EditorTool.Step, red, 3, shape: StepShape.Leader),
            P(EditorTool.Step, pink, 3, shape: StepShape.Leader),
            P(EditorTool.Step, lime, 3, shape: StepShape.Tail),
            P(EditorTool.Step, Hex("#0288D1"), 3, shape: StepShape.Pin, letters: true),
            P(EditorTool.Step, orange, 3, shape: StepShape.Dark),
            P(EditorTool.Step, red, 4),

            P(EditorTool.Highlight, yellow, 4),
            P(EditorTool.Highlight, Hex("#66BB6A"), 4),
            P(EditorTool.Highlight, Hex("#F06292"), 4),
            P(EditorTool.Highlight, Hex("#4FC3F7"), 4),

            // Magnifiers: the fill setting is their connector line.
            P(EditorTool.Magnifier, red, 3, filled: true, zoom: 2),
            P(EditorTool.Magnifier, blue, 3, filled: true, zoom: 3, lens: MagnifierShape.RoundedRect),
            P(EditorTool.Magnifier, black, 2, zoom: 2.5),
        };
    }
}
