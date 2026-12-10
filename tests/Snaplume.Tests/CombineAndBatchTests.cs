using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.LogicalTree;
using Avalonia.Media;
using Avalonia.Threading;
using Snaplume.Core;
using Snaplume.Imaging;
using Snaplume.Workspace;
using static Snaplume.Tests.TestImages;

namespace Snaplume.Tests;

/// <summary>Captures combined, images converted as new files, and the temporary files given to other applications.</summary>
[Collection(ApplicationState.Name)]
public class CombineAndBatchTests
{
    [Fact]
    public void Images_are_laid_out_in_order_with_the_spacing_and_alignment()
    {
        var sizes = new[] { (100, 50), (60, 80), (40, 20) };
        var (width, height, places) = ImageCombiner.Arrange(sizes, new CombineLayout { Spacing = 10, Align = CombineAlign.Center });
        Assert.Equal((220L, 80L), (width, height));
        Assert.Equal(new PixelRect(0, 15, 100, 50), places[0]);
        Assert.Equal(new PixelRect(110, 0, 60, 80), places[1]);
        Assert.Equal(new PixelRect(180, 30, 40, 20), places[2]);

        (width, height, places) = ImageCombiner.Arrange(sizes, new CombineLayout { Direction = CombineDirection.Vertical, Spacing = 0, Align = CombineAlign.End });
        Assert.Equal((100L, 150L), (width, height));
        Assert.Equal(new PixelRect(40, 50, 60, 80), places[1]);
        Assert.Equal(new PixelRect(60, 130, 40, 20), places[2]);
        // A huge result is computed without overflowing, and refused.
        var huge = Enumerable.Repeat((60000, 60000), 3).ToList();
        Assert.Equal(180000L, ImageCombiner.Arrange(huge, new CombineLayout { Spacing = 0 }).Width);
    }

    [Fact]
    public void Combined_image_has_each_capture_and_the_background_between()
    {
        var result = ImageCombiner.Combine(new[] { Solid(30, 20, Colors.Red), Solid(30, 40, Colors.Blue) },
            new CombineLayout { Spacing = 10, Align = CombineAlign.Start, Background = Colors.Black });
        Assert.Equal((70, 40), (result.Width, result.Height));
        Assert.Equal(Colors.Red, At(result, 5, 5));
        Assert.Equal(Colors.Black, At(result, 35, 5));
        Assert.Equal(Colors.Blue, At(result, 45, 35));
        Assert.Equal(Colors.Black, At(result, 5, 30));
    }

    [Fact]
    public void Target_size_is_never_bigger_and_the_name_never_an_existing_file()
    {
        var percent = new BatchOptions { Resize = BatchResize.Percent, Value = 50 };
        Assert.Equal((500, 250), BatchConvert.TargetSize(1000, 500, percent));
        var width = new BatchOptions { Resize = BatchResize.MaxWidth, Value = 800 };
        Assert.Equal((800, 400), BatchConvert.TargetSize(1000, 500, width));
        // Already narrower: as it is.
        Assert.Equal((600, 300), BatchConvert.TargetSize(600, 300, width));
        Assert.Equal((1, 1), BatchConvert.TargetSize(3, 1, new BatchOptions { Resize = BatchResize.Percent, Value = 1 }));

        using var folder = new TempFolder();
        var source = folder.File("shot.png");
        ImageIO.Save(Solid(1000, 500, Colors.White), source);
        Assert.Equal(folder.File("shot_500x250.jpg"), BatchConvert.TargetPath(source, 1000, 500, (500, 250), percent with { Format = BatchFormat.Jpeg }));
        // Same name and format as the source: never written over it.
        Assert.Equal(folder.File("shot_2.png"), BatchConvert.TargetPath(source, 1000, 500, (1000, 500), new BatchOptions { Format = BatchFormat.Keep }));
    }

    [AvaloniaFact]
    public void Batch_converts_the_images_as_new_files_and_leaves_the_rest()
    {
        using var folder = new TempFolder();
        var png = folder.File("a.png");
        var jpg = folder.File("b.jpg");
        var video = folder.File("c.mp4");
        ImageIO.Save(Solid(400, 200, Colors.Red), png);
        ImageIO.Save(Solid(100, 100, Colors.Blue), jpg);
        File.WriteAllText(video, "not an image");
        var before = File.ReadAllBytes(png);

        var done = new List<int>();
        var result = BatchConvert.Run(new[] { png, jpg, video }, new BatchOptions { Format = BatchFormat.Jpeg, Resize = BatchResize.MaxWidth, Value = 200 },
            new SyncProgress(done.Add), CancellationToken.None);
        // b.jpg is already a JPEG and narrower: nothing to do. The video is left out.
        Assert.Equal(new[] { folder.File("a_200x100.jpg") }, result.Created);
        Assert.Equal(2, result.Skipped);
        Assert.Equal(0, result.Failed);
        Assert.Equal(new[] { 1, 2, 3 }, done);
        Assert.Equal((200, 100), (ImageIO.Load(result.Created[0]).Width, ImageIO.Load(result.Created[0]).Height));
        Assert.Equal(before, File.ReadAllBytes(png));

        // Again: a new file beside the first one.
        var again = BatchConvert.Run(new[] { png }, new BatchOptions { Format = BatchFormat.Jpeg, Resize = BatchResize.MaxWidth, Value = 200 }, null, CancellationToken.None);
        Assert.Equal(folder.File("a_200x100_2.jpg"), Assert.Single(again.Created));

        // Cancelled before the start: nothing done.
        var cancelled = BatchConvert.Run(new[] { png }, new BatchOptions(), null, new CancellationToken(true));
        Assert.True(cancelled.Cancelled);
        Assert.Empty(cancelled.Created);
    }

    private sealed class SyncProgress(Action<int> report) : IProgress<int>
    {
        public void Report(int value) => report(value);
    }

    [AvaloniaFact]
    public void Temporary_files_keep_the_name_and_old_ones_are_removed()
    {
        using var folder = new TempFolder();
        var previous = TempExports.Root;
        TempExports.Root = folder.Path;
        try
        {
            var first = TempExports.Write(Solid(10, 10, Colors.Red), "Capture 1.png");
            var second = TempExports.Write(Solid(10, 10, Colors.Red), "Capture 1.png");
            Assert.Equal("Capture 1.png", Path.GetFileName(first));
            Assert.NotEqual(Path.GetDirectoryName(first), Path.GetDirectoryName(second));
            Assert.Equal("capture.png", Path.GetFileName(TempExports.Write(Solid(10, 10, Colors.Red), "")));

            Directory.SetLastWriteTimeUtc(Path.GetDirectoryName(first)!, DateTime.UtcNow.AddDays(-2));
            Directory.CreateDirectory(Path.Combine(folder.Path, "other"));
            Assert.Equal(1, TempExports.CleanOld(TimeSpan.FromDays(1)));
            Assert.False(File.Exists(first));
            Assert.True(File.Exists(second));
            Assert.True(Directory.Exists(Path.Combine(folder.Path, "other")));
        }
        finally
        {
            TempExports.Root = previous;
        }
    }

    [Fact]
    public void Images_too_large_to_combine_are_refused_from_their_sizes()
    {
        Assert.True(ImageCombiner.CanCombine([(800, 600), (400, 300)]));
        // 30 images of 10000 x 10000: 3 billion pixels, refused before any is loaded.
        Assert.False(ImageCombiner.CanCombine(Enumerable.Repeat((10000, 10000), 30).ToList()));
        // Two very long strips: too big side by side, but fine one under the other.
        Assert.True(ImageCombiner.CanCombine([(100_000, 10), (100_000, 10)]));
        Assert.False(ImageCombiner.CanCombine([]));
    }

    [AvaloniaFact]
    public void Combine_dialog_previews_and_gives_the_layout()
    {
        var dialog = new CombineDialog(new[] { Solid(800, 600, Colors.Red), Solid(400, 300, Colors.Blue) });
        dialog.Show();
        Dispatcher.UIThread.RunJobs();
        try
        {
            Assert.Equal(CombineDirection.Horizontal, dialog.Current.Direction);
            Assert.Equal(CombineAlign.Center, dialog.Current.Align);
            var texts = dialog.GetLogicalDescendants().OfType<TextBlock>().Select(t => t.Text).ToList();
            Assert.Contains(Loc.T("Combine.Size", 1220, 600), texts);
        }
        finally
        {
            dialog.Close();
        }
    }
}
