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

    /// <param name="made">Marked as made by Snaplume, as every capture it saves.</param>
    private static string Write(TempFolder folder, string name, int daysOld, bool made = true)
    {
        var path = folder.File(name);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllBytes(path, [1, 2, 3]);
        if (made) SidecarFiles.MarkCaptured(path);
        // Under Windows the age is also the creation date (a file copied there is new): both are set back.
        if (OperatingSystem.IsWindows()) File.SetCreationTimeUtc(path, Now - TimeSpan.FromDays(daysOld));
        File.SetLastWriteTimeUtc(path, Now - TimeSpan.FromDays(daysOld));
        return path;
    }

    [Fact]
    public void Files_Snaplume_did_not_make_are_never_candidates()
    {
        using var folder = new TempFolder();
        var made = Write(folder, "capture.png", 400);
        Write(folder, "holiday.jpg", 400, made: false);
        Write(folder, "imported.png", 400, made: false);
        Assert.Equal([made], CaptureCleanup.Candidates(folder.Path, Now, 7));

        // Nothing marked at all (a folder of pictures chosen as the captures folder): nothing.
        using var pictures = new TempFolder();
        Write(pictures, "photo.jpg", 4000, made: false);
        Assert.Empty(CaptureCleanup.Candidates(pictures.Path, Now, 7));
    }

    [Fact]
    public void The_mark_follows_a_capture_renamed_or_moved_and_goes_with_it()
    {
        using var folder = new TempFolder();
        var capture = Write(folder, "a.png", 40);
        var renamed = folder.File("b.png");
        File.Move(capture, renamed);
        SidecarFiles.Rename(capture, renamed);
        Assert.True(SidecarFiles.IsCaptured(renamed));
        Assert.False(SidecarFiles.IsCaptured(capture));

        var other = folder.File(Path.Combine("Other", "b.png"));
        Directory.CreateDirectory(Path.GetDirectoryName(other)!);
        File.Move(renamed, other);
        SidecarFiles.Move(renamed, other);
        Assert.True(SidecarFiles.IsCaptured(other));
        Assert.Contains(SidecarFiles.CapturedPath(other), SidecarFiles.AllPathsOf(other));
    }

    [Fact]
    public void A_trash_stopping_halfway_still_takes_the_files_beside_what_went()
    {
        using var folder = new TempFolder();
        var first = Write(folder, "first.png", 40);
        var second = Write(folder, "second.png", 40);
        var trashed = new List<string>();
        bool Trash(IReadOnlyList<string> paths)
        {
            // Only the first capture goes, and the call says it failed.
            IReadOnlyList<string> taken = paths.Contains(second) ? [paths[0] == second ? paths[1] : paths[0]] : paths;
            foreach (var path in taken) File.Delete(path);
            trashed.AddRange(taken);
            return taken.Count == paths.Count;
        }
        int moved = CaptureCleanup.Run([folder.Path], Now, 30, Trash);
        Assert.Equal(1, moved);
        Assert.True(File.Exists(second));
        Assert.Contains(SidecarFiles.CapturedPath(first), trashed);
        Assert.True(SidecarFiles.IsCaptured(second));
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
        Write(folder, "imported.png", 400, made: false);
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
        Assert.Equal([old, basePath, jsonPath, SidecarFiles.CapturedPath(old)], trashed);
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
