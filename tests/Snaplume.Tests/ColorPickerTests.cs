using Avalonia;
using Avalonia.Headless.XUnit;
using Avalonia.Media;
using Snaplume.Capturing;
using Snaplume.Core;
using Snaplume.Editor;
using Snaplume.Imaging;
using Snaplume.Platform;
using static Snaplume.Tests.TestImages;
using PixelRect = Snaplume.Capturing.PixelRect;

namespace Snaplume.Tests;

/// <summary>Color notations, recent colors and the screen color picker (point selection).</summary>
public class ColorPickerTests
{
    [Theory]
    [InlineData("#29B6F6", ColorFormat.Hex, "#29B6F6")]
    [InlineData("#29B6F6", ColorFormat.Rgb, "rgb(41, 182, 246)")]
    [InlineData("#29B6F6", ColorFormat.Hsl, "hsl(199, 92%, 56%)")]
    [InlineData("#FF0000", ColorFormat.Hsl, "hsl(0, 100%, 50%)")]
    [InlineData("#00FF00", ColorFormat.Hsl, "hsl(120, 100%, 50%)")]
    [InlineData("#FF00FF", ColorFormat.Hsl, "hsl(300, 100%, 50%)")]
    [InlineData("#808080", ColorFormat.Hsl, "hsl(0, 0%, 50%)")]
    [InlineData("#FFFFFF", ColorFormat.Hsl, "hsl(0, 0%, 100%)")]
    [InlineData("#000000", ColorFormat.Rgb, "rgb(0, 0, 0)")]
    public void Colors_are_written_in_css_notations(string hex, ColorFormat format, string expected)
    {
        Assert.Equal(expected, ColorFormats.Format(HexColor.Parse(hex), format));
        // The alpha is left out, the language does not matter.
        Assert.Equal(expected, ColorFormats.Format(HexColor.Parse("#80" + hex[1..]), format));
    }

    [Fact]
    public void Format_names_are_read_without_case()
    {
        Assert.Equal(ColorFormat.Rgb, ColorFormats.FromId("RGB"));
        Assert.Equal(ColorFormat.Hsl, ColorFormats.FromId("hsl"));
        Assert.Equal(ColorFormat.Hex, ColorFormats.FromId("cmyk"));
        Assert.Equal(ColorFormat.Hex, ColorFormats.FromId("7"));
        Assert.Equal(ColorFormat.Hex, ColorFormats.FromId(null));
        Assert.Equal("hsl", ColorFormats.Id(ColorFormat.Hsl));
    }

    [Fact]
    public void Recent_colors_keep_the_last_ten_without_repeats()
    {
        List<string>? list = null;
        for (int i = 0; i < 12; i++) list = RecentColors.Add(list, Color.FromRgb((byte)i, 0, 0));
        Assert.Equal(RecentColors.Max, list!.Count);
        Assert.Equal("#0B0000", list[0]);
        Assert.Equal("#020000", list[^1]);

        // A color chosen again moves to the front; the alpha is dropped.
        list = RecentColors.Add(list, Color.FromArgb(0x40, 5, 0, 0));
        Assert.Equal("#050000", list[0]);
        Assert.Equal(RecentColors.Max, list.Count);
        Assert.Single(list, c => c == "#050000");

        // What is not a color is left out when read.
        Assert.Equal(new[] { Colors.Red, Colors.Blue }, RecentColors.Read(new[] { "#FF0000", "red", "", "#FFFF0000", "#0000FF", null! }));
    }

    [Fact]
    public void Settings_repair_the_color_settings()
    {
        var settings = new AppSettings { RecentColors = null!, ColorPickerFormat = "cmyk", HotkeyColorPicker = null! };
        settings.Sanitize();
        Assert.Empty(settings.RecentColors);
        Assert.Equal("hex", settings.ColorPickerFormat);
        Assert.Equal("", settings.HotkeyColorPicker);

        settings = new AppSettings { RecentColors = new() { "#ff0000", "bad", "#FF0000" }, ColorPickerFormat = "RGB" };
        settings.Sanitize();
        Assert.Equal(new[] { "#FF0000" }, settings.RecentColors);
        Assert.Equal("rgb", settings.ColorPickerFormat);
        // No key by default.
        Assert.Equal("", new AppSettings().HotkeyColorPicker);
    }

    [Fact]
    public void Point_selection_picks_one_pixel()
    {
        var monitors = new[] { new PixelRect(0, 0, 1920, 1080) };
        var windows = new OneWindow(new PixelRect(100, 100, 400, 300));
        var model = new SelectionModel(1920, 1080, monitors, windows, pointOnly: true);
        PixelRect? done = null;
        model.Completed += r => done = r;
        model.MoveTo(120, 115);
        // No window highlighted, no area dragged: only the pixel.
        Assert.Null(model.Hover);
        Assert.False(model.Wheel(+1));
        Assert.False(model.Key(SelectionKey.F));
        Assert.False(model.Key(SelectionKey.A));
        model.Press();
        model.MoveTo(140, 130);
        Assert.False(model.IsDragging);
        Assert.Null(model.Focus);
        model.Release();
        Assert.Equal(new PixelRect(140, 130, 1, 1), done);

        // Enter picks the pixel under the crosshair (moved with the arrows).
        var keyboard = new SelectionModel(1920, 1080, monitors, EmptyWindowSnapshot.Instance, pointOnly: true);
        keyboard.Completed += r => done = r;
        keyboard.MoveTo(1919, 1079);
        keyboard.Key(SelectionKey.Right);
        Assert.True(keyboard.Key(SelectionKey.Enter));
        Assert.Equal(new PixelRect(1919, 1079, 1, 1), done);
    }

    [Fact]
    public void Command_line_picks_a_color()
    {
        Assert.True(CommandLine.Parse(["--capture", "color", "--exit"]).Color);
        Assert.True(CommandLine.Parse(["--capture", "COLOUR"]).Color);
        Assert.False(CommandLine.Parse(["--capture", "qr"]).Color);
        Assert.Contains("color", CommandLine.HelpText("1.0"));
    }

    private sealed class OneWindow(PixelRect window) : IWindowSnapshot
    {
        public IReadOnlyList<PixelRect> FindAt(int x, int y) => window.Contains(x, y) ? [window] : [];
    }
}

/// <summary>The eyedropper of the editor reads the color seen on the image.</summary>
[Collection(ApplicationState.Name)]
public class EditorEyedropperTests
{
    [AvaloniaFact]
    public void The_color_seen_includes_the_annotations()
    {
        using var folder = new TempFolder();
        var path = folder.File("capture.png");
        ImageIO.Save(Solid(40, 30, Colors.White), path);
        var document = EditorDocument.Load(path);
        document.Annotations.Add(new RectangleAnnotation { Start = new Point(0, 0), End = new Point(20, 30), Filled = true, Color = Colors.Navy });
        Assert.Equal(Colors.Navy, document.ColorAt(10, 15));
        Assert.Equal(Colors.White, document.ColorAt(30, 15));
        Assert.Null(document.ColorAt(40, 15));
        Assert.Null(document.ColorAt(-1, 0));
    }
}
