using Avalonia.Headless.XUnit;
using Avalonia.Media;
using Snaplume.Core;
using Snaplume.Editor;
using Snaplume.Imaging;
using Snaplume.Workspace;

namespace Snaplume.Tests;

/// <summary>"Clean up old captures" (<see cref="CaptureCleanup"/>) and the choices kept by the Combine and Convert dialogs.</summary>
[Collection(ApplicationState.Name)]
public class CaptureCleanupTests
{
    private static readonly DateTime Now = new(2026, 12, 10, 12, 0, 0, DateTimeKind.Utc);

    private static string Write(TempFolder folder, string name, int daysOld)
    {
        var path = folder.File(name);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllBytes(path, [1, 2, 3]);
        File.SetLastWriteTimeUtc(path, Now - TimeSpan.FromDays(daysOld));
        return path;
    }

    [Fact]
    public void Only_old_captures_that_are_not_favorites_are_candidates()
    {
        using var folder = new TempFolder();
        var old = Write(folder, "old.png", 40);
        var oldVideo = Write(folder, "old.mp4", 400);
        Write(folder, "recent.png", 3);
        var favorite = Write(folder, "favorite.png", 40);
        SidecarFiles.SetFavorite(favorite, true);
        Write(folder, "notes.txt", 400);
        Write(folder, Path.Combine("Project", "nested.png"), 400);

        Assert.Equal([oldVideo, old], CaptureCleanup.Candidates(folder.Path, Now, 30).Order(StringComparer.Ordinal));
        Assert.Equal([oldVideo], CaptureCleanup.Candidates(folder.Path, Now, 365));
        Assert.Empty(CaptureCleanup.Candidates(folder.Path, Now, 0));
        Assert.Empty(CaptureCleanup.Candidates(Path.Combine(folder.Path, "missing"), Now, 7));
    }

    [Fact]
    public void Old_captures_and_their_annotations_go_to_the_trash_and_open_ones_stay()
    {
        using var folder = new TempFolder();
        var old = Write(folder, "old.png", 40);
        var open = Write(folder, "open.png", 40);
        var (basePath, jsonPath) = SidecarFiles.PathsOf(old);
        Directory.CreateDirectory(Path.GetDirectoryName(jsonPath)!);
        File.WriteAllText(jsonPath, "{}");
        File.WriteAllBytes(basePath, [1]);
        var trashed = new List<string>();
        bool Trash(IReadOnlyList<string> paths)
        {
            foreach (var path in paths) File.Delete(path);
            trashed.AddRange(paths);
            return true;
        }

        int moved = CaptureCleanup.Run([folder.Path], Now, 30, Trash, skip: path => path == open);
        Assert.Equal(1, moved);
        Assert.Equal([old, basePath, jsonPath], trashed);
        Assert.True(File.Exists(open));
    }

    [Fact]
    public void Nothing_is_deleted_when_the_trash_refuses()
    {
        using var folder = new TempFolder();
        var old = Write(folder, "old.png", 40);
        int moved = CaptureCleanup.Run([folder.Path], Now, 7, _ => false);
        Assert.Equal(0, moved);
        Assert.True(File.Exists(old));
    }

    [Fact]
    public void Unknown_choices_are_reset()
    {
        var settings = new AppSettings
        {
            CleanupDays = 12, CombineDirection = "diagonal", CombineAlign = "", CombineSpacing = 900, CombineBackground = null!,
            BatchFormat = "gif", BatchResize = "double", BatchPercent = 0, BatchMaxWidth = 1,
        };
        settings.Sanitize();
        Assert.Equal(0, settings.CleanupDays);
        Assert.Equal(("horizontal", "center", 100, "white"), (settings.CombineDirection, settings.CombineAlign, settings.CombineSpacing, settings.CombineBackground));
        Assert.Equal(("png", "none", 1, 16), (settings.BatchFormat, settings.BatchResize, settings.BatchPercent, settings.BatchMaxWidth));
        var kept = new AppSettings { CleanupDays = 90 };
        kept.Sanitize();
        Assert.Equal(90, kept.CleanupDays);
    }

    [AvaloniaFact]
    public void Combine_and_convert_open_with_the_choices_made_last()
    {
        var saved = AppServices.Settings;
        try
        {
            AppServices.Settings = new AppSettings
            {
                CombineDirection = "vertical", CombineAlign = "end", CombineSpacing = 42, CombineBackground = "black",
                BatchFormat = "webp", BatchResize = "maxwidth", BatchMaxWidth = 800,
            };
            var images = new[] { TestImages.Solid(40, 30, Colors.Red), TestImages.Solid(20, 30, Colors.Blue) };
            var layout = new CombineDialog(images).Current;
            Assert.Equal(CombineDirection.Vertical, layout.Direction);
            Assert.Equal(CombineAlign.End, layout.Align);
            Assert.Equal(42, layout.Spacing);
            Assert.Equal(Colors.Black, layout.Background);

            var options = new BatchDialog(["a.png"]).Current;
            Assert.Equal(BatchFormat.WebP, options.Format);
            Assert.Equal(BatchResize.MaxWidth, options.Resize);
            Assert.Equal(800, options.Value);
        }
        finally
        {
            AppServices.Settings = saved;
        }
    }
}
