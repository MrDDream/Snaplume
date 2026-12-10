using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Snaplume.Core;
using Snaplume.Editor;
using Snaplume.Imaging;
using Snaplume.Workspace;

namespace Snaplume.Tests;

/// <summary>The tags and notes of the captures.</summary>
[Collection(ApplicationState.Name)]
public class TagsTests
{
    [Fact]
    public void Tags_typed_are_cleaned()
    {
        Assert.Equal(new[] { "work", "bug fix", "Été" }, CaptureTags.ParseTags(" #work, bug   fix,, WORK ; Été,\n"));
        Assert.Equal(CaptureTags.MaxTagLength, CaptureTags.ParseTags(new string('x', 100))[0].Length);
        Assert.Equal(CaptureTags.MaxTags, CaptureTags.ParseTags(string.Join(",", Enumerable.Range(0, 50))).Count);
        Assert.Empty(CaptureTags.ParseTags(null));
        Assert.Equal("a\nb", CaptureTags.CleanNote("  a\r\nb \u0001 "));
        Assert.Equal(CaptureTags.MaxNoteLength, CaptureTags.CleanNote(new string('n', 5000)).Length);
    }

    [Fact]
    public void The_file_keeps_the_tags_then_the_note()
    {
        using var folder = new TempFolder();
        var capture = folder.File("Shot.png");
        File.WriteAllBytes(capture, ImageIO.EncodePng(TestImages.Solid(4, 4, Avalonia.Media.Colors.Red)));
        var value = CaptureTags.Create(["work", "bug"], "First line\nsecond, with a comma");
        CaptureTags.Write(capture, value);

        var path = SidecarFiles.TagsPath(capture);
        Assert.EndsWith(".snaplume" + Path.DirectorySeparatorChar + "Shot.png.tags", path);
        Assert.Equal("work, bug\nFirst line\nsecond, with a comma\n", File.ReadAllText(path));
        var read = CaptureTags.Read(capture);
        Assert.Equal(value.Tags, read.Tags);
        Assert.Equal(value.Note, read.Note);
        Assert.Equal("#work  #bug\nFirst line\nsecond, with a comma", read.Describe());
        Assert.Single(CaptureTags.ReadFolder(folder.Path));

        // Nothing left: the file goes.
        CaptureTags.Write(capture, TagNote.Empty);
        Assert.False(File.Exists(path));
        Assert.True(CaptureTags.Read(capture).IsEmpty);
    }

    [Fact]
    public void Tags_follow_the_capture_when_renamed_moved_or_trashed()
    {
        using var folder = new TempFolder();
        var capture = folder.File("a.png");
        File.WriteAllBytes(capture, ImageIO.EncodePng(TestImages.Solid(4, 4, Avalonia.Media.Colors.Red)));
        CaptureTags.Write(capture, CaptureTags.Create(["kept"], "note"));

        var renamed = folder.File("b.png");
        File.Move(capture, renamed);
        SidecarFiles.Rename(capture, renamed);
        Assert.Equal(new[] { "kept" }, CaptureTags.Read(renamed).Tags);
        Assert.False(File.Exists(SidecarFiles.TagsPath(capture)));

        Directory.CreateDirectory(folder.File("other"));
        var moved = Path.Combine(folder.File("other"), "b.png");
        File.Move(renamed, moved);
        SidecarFiles.Move(renamed, moved);
        Assert.Equal("note", CaptureTags.Read(moved).Note);
        Assert.Contains(SidecarFiles.TagsPath(moved), SidecarFiles.AllPathsOf(moved));
    }

    [Fact]
    public void Several_captures_keep_their_own_tags_and_notes()
    {
        var a = CaptureTags.Create(["work", "bug", "red"], "note a");
        var b = CaptureTags.Create(["work", "bug"], "note b");
        var common = CaptureTags.Common([a, b]);
        Assert.Equal(new[] { "work", "bug" }, common);

        // "bug" removed, "urgent" added; the notes stay.
        var typed = new[] { "work", "urgent" };
        var nextA = CaptureTags.Apply(a, common, typed, null);
        var nextB = CaptureTags.Apply(b, common, typed, null);
        Assert.Equal(new[] { "work", "red", "urgent" }, nextA.Tags);
        Assert.Equal(new[] { "work", "urgent" }, nextB.Tags);
        Assert.Equal("note a", nextA.Note);
        Assert.Equal("same", CaptureTags.Apply(b, common, typed, "same").Note);
        Assert.Equal(new[] { "bug", "red", "urgent", "work" }, CaptureTags.AllTags([nextA, nextB, b]));
    }

    [Fact]
    public void Search_and_filter_look_at_the_tags()
    {
        var items = new[]
        {
            ("Shot 1.png", CaptureTags.Create(["Travail"], "")),
            ("Shot 2.png", CaptureTags.Create([], "le café du matin")),
            ("Shot 3.png", TagNote.Empty),
        };
        List<string> Arrange(string search, string? tag = null) => GalleryOrder.Arrange(items, i => i.Item1, _ => DateTime.MinValue, _ => 0,
            search, GallerySort.Name, tag: tag, tags: i => i.Item2).Select(i => i.Item1).ToList();

        Assert.Equal(new[] { "Shot 1.png" }, Arrange("travail"));
        Assert.Equal(new[] { "Shot 2.png" }, Arrange("cafe"));
        Assert.Equal(new[] { "Shot 1.png" }, Arrange("", "travail"));
        Assert.Empty(Arrange("matin", "Travail"));
        Assert.Equal(3, Arrange("").Count);
    }

    [AvaloniaFact]
    public void The_dialog_offers_the_known_tags_and_keeps_different_notes()
    {
        var dialog = new TagsDialog(["work"], null, ["bug", "work"], count: 2);
        Assert.Equal("work", dialog.TagsBox.Text);
        Assert.Equal(2, dialog.KnownTags.Children.Count);
        ((Button)dialog.KnownTags.Children[0]).RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
        dialog.AddTag("work");
        Assert.Equal("work, bug", dialog.TagsBox.Text);
        dialog.Accept();
        Assert.Equal(new[] { "work", "bug" }, dialog.Result!.Value.Tags);
        Assert.Null(dialog.Result.Value.Note);

        var single = new TagsDialog([], "old", [], count: 1);
        single.NoteBox.Text = "";
        single.Accept();
        Assert.Equal("", single.Result!.Value.Note);
    }
}
