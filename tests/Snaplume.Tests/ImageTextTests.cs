using Snaplume.Core;
using Snaplume.Editor;

namespace Snaplume.Tests;

/// <summary>The text read in the captures (<see cref="ImageText"/>), kept beside them, and the gallery's search in it.</summary>
public class ImageTextTests
{
    private static string Capture(TempFolder folder, string name)
    {
        var path = folder.File(name);
        File.WriteAllBytes(path, [1, 2, 3]);
        return path;
    }

    [Fact]
    public void The_text_is_kept_until_the_capture_changes()
    {
        using var folder = new TempFolder();
        var capture = Capture(folder, "shot.png");
        Assert.Null(ImageText.Read(capture));

        ImageText.Write(capture, "  Invoice\n  #42 \t total ");
        Assert.Equal("Invoice #42 total", ImageText.Read(capture));
        Assert.Equal("Invoice #42 total", ImageText.ReadFolder(folder.Path)["shot.png"]);
        Assert.EndsWith(Path.Combine(".snaplume", "shot.png.ocr"), SidecarFiles.TextPath(capture));

        // Edited since: read again.
        File.WriteAllBytes(capture, [1, 2, 3, 4]);
        Assert.Null(ImageText.Read(capture));
        Assert.Empty(ImageText.ReadFolder(folder.Path));
    }

    [Fact]
    public void Nothing_read_is_kept_too_and_long_texts_are_cut()
    {
        using var folder = new TempFolder();
        var capture = Capture(folder, "blank.png");
        ImageText.Write(capture, "");
        Assert.Equal("", ImageText.Read(capture));
        Assert.Equal(ImageText.MaxLength, ImageText.Clean(new string('a', ImageText.MaxLength + 50)).Length);
    }

    [Fact]
    public void The_text_follows_its_capture_and_goes_with_it()
    {
        using var folder = new TempFolder();
        var capture = Capture(folder, "a.png");
        ImageText.Write(capture, "hello");

        var renamed = folder.File("b.png");
        File.Move(capture, renamed);
        SidecarFiles.Rename(capture, renamed);
        Assert.Equal("hello", ImageText.Read(renamed));

        Directory.CreateDirectory(folder.File("Other"));
        var moved = folder.File(Path.Combine("Other", "b.png"));
        File.Move(renamed, moved);
        SidecarFiles.Move(renamed, moved);
        Assert.Equal("hello", ImageText.Read(moved));
        Assert.Contains(SidecarFiles.TextPath(moved), SidecarFiles.AllPathsOf(moved));

        // The capture deleted outside Snaplume: its text goes at the next cleanup of the folder.
        File.Delete(moved);
        SidecarFiles.CleanOrphans(Path.GetDirectoryName(moved)!);
        Assert.False(File.Exists(SidecarFiles.TextPath(moved)));
    }

    [Fact]
    public void The_search_finds_the_name_or_the_text_accents_and_case_aside()
    {
        var files = new[] { "Capture_1.png", "Capture_2.png", "Facture.png" };
        var texts = new Dictionary<string, string> { ["Capture_1.png"] = "Résumé de la réunion", ["Capture_2.png"] = "Error 404 page" };
        List<string> Search(string words) => GalleryOrder.Arrange(files, f => f, _ => DateTime.MinValue, _ => 0, words, GallerySort.Name,
            text: f => texts.GetValueOrDefault(f));

        Assert.Equal(["Capture_1.png"], Search("resume REUNION"));
        Assert.Equal(["Capture_2.png"], Search("capture 404"));
        Assert.Equal(["Facture.png"], Search("facture"));
        Assert.Empty(Search("404 facture"));
        Assert.Equal(files, Search(""));
    }
}
