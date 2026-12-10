using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Snaplume.Core;
using Snaplume.Editor;
using Snaplume.Imaging;
using Snaplume.Workspace;

namespace Snaplume.Tests;

/// <summary>Favorite captures, the filter and the size of the gallery thumbnails.</summary>
[Collection(ApplicationState.Name)]
public class GalleryFavoritesTests
{
    private sealed record Entry(string Path, DateTime Created, long Size, bool Favorite);

    [Fact]
    public void Filter_keeps_images_videos_or_favorites()
    {
        Entry[] files =
        [
            new("/c/a.png", new DateTime(2026, 1, 1), 1, true),
            new("/c/b.jpg", new DateTime(2026, 1, 2), 1, false),
            new("/c/clip.mp4", new DateTime(2026, 1, 3), 1, true),
            new("/c/anim.gif", new DateTime(2026, 1, 4), 1, false),
        ];
        List<string> Names(GalleryFilter filter, string? search = null) =>
            GalleryOrder.Arrange(files, f => f.Path, f => f.Created, f => f.Size, search, GallerySort.Oldest, filter, f => f.Favorite)
                .Select(f => Path.GetFileName(f.Path)).ToList();

        Assert.Equal(["a.png", "b.jpg", "clip.mp4", "anim.gif"], Names(GalleryFilter.All));
        Assert.Equal(["a.png", "b.jpg", "anim.gif"], Names(GalleryFilter.Images));
        Assert.Equal(["clip.mp4"], Names(GalleryFilter.Videos));
        Assert.Equal(["a.png", "clip.mp4"], Names(GalleryFilter.Favorites));
        // Combined with the search.
        Assert.Equal(["clip.mp4"], Names(GalleryFilter.Favorites, "cli"));
        // Without a way to know the favorites, none.
        Assert.Empty(GalleryOrder.Arrange(files, f => f.Path, f => f.Created, f => f.Size, null, GallerySort.Oldest, GalleryFilter.Favorites));
    }

    [Fact]
    public void Thumbnail_size_is_checked()
    {
        Assert.Equal(GalleryThumbnailSize.Large, GalleryOrder.SizeFromId("LARGE"));
        Assert.Equal(GalleryThumbnailSize.Medium, GalleryOrder.SizeFromId("huge"));
        Assert.Equal(GalleryThumbnailSize.Medium, GalleryOrder.SizeFromId(null));
        Assert.Equal((200.0, 130.0), GalleryOrder.Dimensions(GalleryThumbnailSize.Medium));
        Assert.True(GalleryOrder.Dimensions(GalleryThumbnailSize.Small).ItemWidth < GalleryOrder.Dimensions(GalleryThumbnailSize.Large).ItemWidth);

        var settings = new AppSettings { GalleryThumbnailSize = "enormous" };
        settings.Sanitize();
        Assert.Equal("medium", settings.GalleryThumbnailSize);
        Assert.Equal("medium", new AppSettings().GalleryThumbnailSize);
    }

    [Fact]
    public void Screen_readers_hear_that_a_capture_is_a_favorite()
    {
        var item = new Snaplume.Workspace.CaptureItem("/captures/Shot.png");
        var changed = new List<string?>();
        item.PropertyChanged += (_, e) => changed.Add(e.PropertyName);
        Assert.DoesNotContain(Loc.T("Gallery.Favorite"), item.AccessibleName);
        item.IsFavorite = true;
        Assert.StartsWith("Shot.png, " + Loc.T("Gallery.Favorite"), item.AccessibleName);
        Assert.Contains(nameof(item.AccessibleName), changed);
    }

    [Fact]
    public void Favorite_marker_follows_the_capture()
    {
        using var folder = new TempFolder();
        var capture = folder.File("Shot.png");
        File.WriteAllBytes(capture, [1]);
        Assert.False(SidecarFiles.IsFavorite(capture));
        Assert.Empty(SidecarFiles.FavoritesIn(folder.Path));

        SidecarFiles.SetFavorite(capture, true);
        SidecarFiles.SetFavorite(capture, true);
        Assert.True(SidecarFiles.IsFavorite(capture));
        Assert.Equal(0, new FileInfo(SidecarFiles.FavoritePath(capture)).Length);
        Assert.Equal(["Shot.png"], SidecarFiles.FavoritesIn(folder.Path));

        // Saved without annotations: still a favorite.
        SidecarFiles.Delete(capture);
        Assert.True(SidecarFiles.IsFavorite(capture));

        // Renamed: the mark follows.
        var renamed = folder.File("Renamed.png");
        File.Move(capture, renamed);
        SidecarFiles.Rename(capture, renamed);
        Assert.False(SidecarFiles.IsFavorite(capture));
        Assert.True(SidecarFiles.IsFavorite(renamed));

        // Moved to another folder too.
        var other = Path.Combine(folder.Path, "Other");
        Directory.CreateDirectory(other);
        var moved = Path.Combine(other, "Renamed.png");
        File.Move(renamed, moved);
        SidecarFiles.Move(renamed, moved);
        Assert.True(SidecarFiles.IsFavorite(moved));
        Assert.False(File.Exists(SidecarFiles.FavoritePath(renamed)));

        SidecarFiles.SetFavorite(moved, false);
        SidecarFiles.SetFavorite(moved, false);
        Assert.False(SidecarFiles.IsFavorite(moved));
    }

    [Fact]
    public void Rename_does_not_inherit_an_old_mark()
    {
        using var folder = new TempFolder();
        var a = folder.File("a.png");
        var b = folder.File("b.png");
        File.WriteAllBytes(a, [1]);
        File.WriteAllBytes(b, [1]);
        SidecarFiles.SetFavorite(b, true);
        // b deleted outside Snaplume, then a renamed to b: the old mark of b goes.
        File.Delete(b);
        File.Move(a, b);
        SidecarFiles.Rename(a, b);
        Assert.False(SidecarFiles.IsFavorite(b));
    }

    [Fact]
    public void Marks_of_deleted_captures_are_cleaned()
    {
        using var folder = new TempFolder();
        var kept = folder.File("kept.png");
        var gone = folder.File("gone.png");
        File.WriteAllBytes(kept, [1]);
        File.WriteAllBytes(gone, [1]);
        SidecarFiles.SetFavorite(kept, true);
        SidecarFiles.SetFavorite(gone, true);
        File.Delete(gone);
        SidecarFiles.CleanOrphans(folder.Path);
        Assert.True(SidecarFiles.IsFavorite(kept));
        Assert.False(File.Exists(SidecarFiles.FavoritePath(gone)));
    }

    [AvaloniaFact]
    public async Task Gallery_marks_and_filters_favorites()
    {
        using var themes = new AppUiTests.Themes();
        using var folder = new TempFolder();
        var png = ImageIO.EncodePng(TestImages.Solid(64, 48, Avalonia.Media.Colors.SteelBlue));
        foreach (var name in new[] { "a.png", "b.png", "c.png" }) File.WriteAllBytes(folder.File(name), png);
        File.WriteAllBytes(folder.File("clip.mp4"), [0, 0, 0]);
        SidecarFiles.SetFavorite(folder.File("c.png"), true);
        AppServices.Settings = new AppSettings { WorkspaceFolder = folder.Path };

        var gallery = new CaptureGallery();
        var window = new Window { Width = 800, Height = 600, Content = gallery };
        window.Resources["GalleryItemWidth"] = 150.0;
        window.Resources["GalleryThumbnailHeight"] = 96.0;
        window.Resources["GalleryTextAlignment"] = Avalonia.Media.TextAlignment.Center;
        try
        {
            window.Show();
            gallery.Reload();
            var list = gallery.FindControl<ListBox>("CaptureList")!;
            List<CaptureItem> Items() => ((IEnumerable<CaptureItem>)list.ItemsSource!).ToList();
            await QuickPanelTests.WaitForAsync(() => Items().Count == 4);
            Assert.Equal(["c.png"], Items().Where(i => i.IsFavorite).Select(i => i.Name));

            gallery.Filter = GalleryFilter.Favorites;
            Assert.Equal(["c.png"], Items().Select(i => i.Name));
            gallery.Filter = GalleryFilter.Videos;
            Assert.Equal(["clip.mp4"], Items().Select(i => i.Name));
            gallery.Filter = GalleryFilter.All;

            // Ctrl+D on a and c: not all favorites, so both become favorites.
            list.SelectedItems!.Clear();
            foreach (var item in Items().Where(i => i.Name is "a.png" or "c.png")) list.SelectedItems.Add(item);
            gallery.ToggleFavoriteOfSelection();
            Assert.True(SidecarFiles.IsFavorite(folder.File("a.png")));
            gallery.Filter = GalleryFilter.Favorites;
            Assert.Equal(["a.png", "c.png"], Items().Select(i => i.Name).Order());
            Assert.Contains("2", gallery.SummaryText);

            // Again: all favorites, so both are unmarked and leave the list.
            foreach (var item in Items()) list.SelectedItems.Add(item);
            gallery.ToggleFavoriteOfSelection();
            Assert.Empty(Items());
            Assert.Empty(SidecarFiles.FavoritesIn(folder.Path));
            Assert.Equal(Loc.T("Gallery.NoFavorite"), gallery.FindControl<TextBlock>("EmptyTitle")!.Text);
            Assert.True(gallery.FindControl<StackPanel>("EmptyHint")!.IsVisible);
        }
        finally
        {
            window.Close();
            gallery.Detach();
        }
    }
}
