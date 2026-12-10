using Avalonia.Headless.XUnit;
using Avalonia.Media;
using Snaplume.Core;
using Snaplume.Editor;
using Snaplume.Imaging;
using static Snaplume.Tests.TestImages;

namespace Snaplume.Tests;

/// <summary>What is kept of a capture's earlier look (text read, thumbnails) goes when it changes or goes.</summary>
[Collection(ApplicationState.Name)]
public class PrivacyTests
{
    [AvaloniaFact]
    public void Saving_in_the_editor_forgets_the_text_read_and_the_thumbnails()
    {
        using var folder = new TempFolder();
        using var cache = new TempFolder();
        var saved = ThumbnailStore.Folder;
        try
        {
            ThumbnailStore.Folder = cache.Path;
            var path = folder.File("secret.png");
            ImageIO.Save(Solid(40, 30, Colors.White), path);
            ImageText.Write(path, "password hunter2");
            var info = new FileInfo(path);
            ThumbnailStore.Write(ThumbnailStore.NameOf(path, info.LastWriteTimeUtc, info.Length, 200, 130), [1, 2, 3], "40 × 30");
            var other = folder.File("other.png");
            ThumbnailStore.Write(ThumbnailStore.NameOf(other, info.LastWriteTimeUtc, info.Length, 200, 130), [1, 2, 3], "");

            var document = EditorDocument.Load(path);
            document.Annotations.Add(new RectangleAnnotation { Start = new(2, 2), End = new(20, 20), Filled = true });
            document.Save();

            Assert.False(File.Exists(SidecarFiles.TextPath(path)));
            Assert.Single(Directory.GetFiles(cache.Path, "*" + ThumbnailStore.Extension));
        }
        finally
        {
            ThumbnailStore.Folder = saved;
        }
    }

    [Fact]
    public void Thumbnails_of_a_path_are_purged_when_it_is_renamed()
    {
        using var folder = new TempFolder();
        using var cache = new TempFolder();
        var saved = ThumbnailStore.Folder;
        try
        {
            ThumbnailStore.Folder = cache.Path;
            var path = folder.File("a.png");
            File.WriteAllBytes(path, [1]);
            var date = new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc);
            ThumbnailStore.Write(ThumbnailStore.NameOf(path, date, 1, 200, 130), [1], "");
            ThumbnailStore.Write(ThumbnailStore.NameOf(path, date, 1, 280, 182), [1], "");
            Assert.Equal(2, Directory.GetFiles(cache.Path).Length);

            var renamed = folder.File("b.png");
            File.Move(path, renamed);
            SidecarFiles.Rename(path, renamed);
            Assert.Empty(Directory.GetFiles(cache.Path));
        }
        finally
        {
            ThumbnailStore.Folder = saved;
        }
    }

    [Fact]
    public void Text_read_from_an_earlier_version_is_not_kept()
    {
        using var folder = new TempFolder();
        var path = folder.File("shot.png");
        File.WriteAllBytes(path, [1, 2, 3]);
        var signature = ImageText.SignatureOf(path);
        // Saved again while the text was being read.
        File.WriteAllBytes(path, [1, 2, 3, 4]);
        Assert.False(ImageText.Write(path, "old text", signature));
        Assert.Null(ImageText.Read(path));
        Assert.True(ImageText.Write(path, "new text", ImageText.SignatureOf(path)));
        Assert.Equal("new text", ImageText.Read(path));
    }
}
