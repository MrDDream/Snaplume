using Avalonia.Headless.XUnit;
using Avalonia.Media;
using Snaplume.Imaging;
using Snaplume.Ui;
using static Snaplume.Tests.TestImages;

namespace Snaplume.Tests;

/// <summary>High contrast colors where two roles share a color, and the dates of a capture saved again.</summary>
[Collection(ApplicationState.Name)]
public class ContrastAndDatesTests
{
    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public void Accent_and_link_colors_are_both_set_in_high_contrast(bool dark)
    {
        var colors = ThemeManager.HighContrastColors(dark);
        var accent = dark ? Color.Parse("#FFFF00") : Color.Parse("#00009F");
        foreach (var key in new[] { "AccentBrush", "ToggleSwitchFillOn", "AccentButtonBackground", "GalleryBadgeBrush" })
            Assert.Equal(accent, Assert.IsType<SolidColorBrush>(colors[key]).Color);
        Assert.True(colors.ContainsKey("LinkBrush"));
        Assert.Equal(dark ? Colors.Black : Colors.White, Assert.IsType<SolidColorBrush>(colors["OnAccentBrush"]).Color);
    }

    [AvaloniaFact]
    public void A_capture_saved_again_has_a_recent_last_write_time()
    {
        using var folder = new TempFolder();
        var path = folder.File("shot.png");
        ImageIO.Save(Solid(10, 10, Colors.White), path);
        var old = DateTime.UtcNow.AddDays(-40);
        File.SetLastWriteTimeUtc(path, old);
        ImageIO.Save(Solid(10, 10, Colors.Black), path);
        Assert.True(File.GetLastWriteTimeUtc(path) > DateTime.UtcNow.AddMinutes(-5));
    }
}
