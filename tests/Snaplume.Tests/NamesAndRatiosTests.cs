using Snaplume.Capturing;
using Snaplume.Core;
using Snaplume.Editor;

namespace Snaplume.Tests;

/// <summary>The window, program and size in the names of the captures; the ratios added by the user.</summary>
[Collection(ApplicationState.Name)]
public class NamesAndRatiosTests
{
    private static readonly DateTime Moment = new(2026, 12, 9, 14, 5, 32);

    [Fact]
    public void Window_program_and_size_go_in_the_name()
    {
        var context = new NameContext("Report: Q4/2026 - Writer", "soffice.bin", 1920, 1080);
        Assert.Equal("soffice.bin_Report_ Q4_2026 - Writer_1920x1080",
            FileNameTemplate.Format("{app}_{window}_{width}x{height}", Moment, context: context));
        Assert.True(FileNameTemplate.UsesWindow("Capture_{Window}"));
        Assert.True(FileNameTemplate.UsesWindow("{app}"));
        Assert.False(FileNameTemplate.UsesWindow("Capture_{date}"));
    }

    [Fact]
    public void A_long_title_is_cut_and_kept_on_one_line()
    {
        var title = new string('a', 70) + "\nsecond line";
        var name = FileNameTemplate.Format("{window}", Moment, context: new NameContext(title));
        Assert.Equal(FileNameTemplate.MaxTokenLength, name.Length);
        Assert.DoesNotContain('\n', name);
        Assert.Equal("Title second", FileNameTemplate.Format("{window}", Moment, context: new NameContext("Title\r\n\tsecond")));
    }

    [Fact]
    public void An_unknown_window_leaves_no_stray_separator()
    {
        // Wayland: no title nor program.
        Assert.Equal("Capture_2026-12-09", FileNameTemplate.Format("Capture_{window}_{date}", Moment));
        Assert.Equal("2026-12-09", FileNameTemplate.Format("{app}-{date}", Moment));
        Assert.Equal("Capture", FileNameTemplate.Format("Capture_{window}", Moment));
        Assert.Equal("Capture", FileNameTemplate.Format("{window}", Moment));
        Assert.Equal("Shot_001", FileNameTemplate.Format("Shot_{app}_{counter}", Moment));
        // Without a size either.
        Assert.Equal("Capture_14-05-32", FileNameTemplate.Format("Capture_{width}_{time}", Moment));
    }

    [Fact]
    public void Custom_ratios_are_read_checked_and_written_back()
    {
        Assert.Equal([(9, 16), (3, 2), (21, 9)], CustomRatios.Parse("9:16, 3/2 ;21 : 9"));
        // Out of range, not a ratio, the same one twice (6:4 is 3:2).
        Assert.Equal([(3, 2)], CustomRatios.Parse("0:5, 101:2, abc, 3:2, 6:4, 16x9"));
        Assert.Equal(CustomRatios.MaxCount, CustomRatios.Parse(string.Join(",", Enumerable.Range(1, 12).Select(i => $"{i}:{i + 20}"))).Count);
        Assert.Empty(CustomRatios.Parse(null));
        Assert.Equal("9:16, 3:2", CustomRatios.Format([(9, 16), (3, 2)]));
    }

    [Fact]
    public void Custom_ratios_follow_the_built_in_ones_for_R_and_the_crop()
    {
        var previous = AppServices.Settings;
        try
        {
            AppServices.Settings = new AppSettings { CustomRatios = "3:2, 32:18, 9:16" };
            // 32:18 is 16:9, already there.
            Assert.Equal(["free", "16:9", "4:3", "1:1", "3:2", "9:16"], SelectionShape.Ratios.Select(r => r.Name));
            Assert.Equal(["free", "original", "16:9", "4:3", "1:1", "9:16", "3:2"], CropRatios.All.Select(r => r.Name));
            Assert.Equal(1.5, CropRatios.Aspect("3:2", 100, 100));

            // The R key walks through them.
            var model = new SelectionModel(1920, 1080, [new PixelRect(0, 0, 1920, 1080)], Snaplume.Platform.EmptyWindowSnapshot.Instance);
            var names = new List<string>();
            for (int i = 0; i < SelectionShape.Ratios.Length; i++)
            {
                Assert.True(model.Key(SelectionKey.R));
                names.Add(SelectionShape.Ratios[model.RatioIndex].Name);
            }
            Assert.Equal(["16:9", "4:3", "1:1", "3:2", "9:16", "free"], names);

            // A custom ratio chosen last time stays chosen; a removed one goes back to free.
            var settings = new AppSettings { CustomRatios = " 3:2 ,bad", SelectionRatio = "3:2", CropRatio = "3:2" };
            settings.Sanitize();
            Assert.Equal(("3:2", "3:2", "3:2"), (settings.CustomRatios, settings.SelectionRatio, settings.CropRatio));
            var without = new AppSettings { SelectionRatio = "3:2", CropRatio = "3:2" };
            without.Sanitize();
            Assert.Equal(("free", "free"), (without.SelectionRatio, without.CropRatio));
        }
        finally
        {
            AppServices.Settings = previous;
        }
    }
}
