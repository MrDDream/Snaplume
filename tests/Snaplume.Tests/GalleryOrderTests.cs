using Snaplume.Core;
using Xunit;

namespace Snaplume.Tests;

public class GalleryOrderTests
{
    private sealed record Entry(string Path, DateTime Created, long Size);

    private static readonly Entry[] Files =
    [
        new("/c/Shot 10.png", new DateTime(2026, 1, 3), 300),
        new("/c/Shot 2.png", new DateTime(2026, 1, 1), 100),
        new("/c/Réunion équipe.jpg", new DateTime(2026, 1, 2), 900),
        new("/c/video.mp4", new DateTime(2026, 1, 4), 50),
    ];

    private static List<string> Names(string? search, GallerySort sort) =>
        GalleryOrder.Arrange(Files, f => f.Path, f => f.Created, f => f.Size, search, sort).Select(f => Path.GetFileName(f.Path)).ToList();

    [Fact]
    public void Captures_are_sorted_by_date_name_or_size()
    {
        Assert.Equal(["video.mp4", "Shot 10.png", "Réunion équipe.jpg", "Shot 2.png"], Names(null, GallerySort.Newest));
        Assert.Equal(["Shot 2.png", "Réunion équipe.jpg", "Shot 10.png", "video.mp4"], Names("", GallerySort.Oldest));
        Assert.Equal(["Réunion équipe.jpg", "Shot 2.png", "Shot 10.png", "video.mp4"], Names(" ", GallerySort.Name));
        Assert.Equal(["Réunion équipe.jpg", "Shot 10.png", "Shot 2.png", "video.mp4"], Names(null, GallerySort.Size));
    }

    [Fact]
    public void The_search_keeps_names_with_every_word_ignoring_case_and_accents()
    {
        Assert.Equal(["Shot 10.png", "Shot 2.png"], Names("shot", GallerySort.Newest));
        Assert.Equal(["Réunion équipe.jpg"], Names("REUNION  Equipe", GallerySort.Newest));
        Assert.Equal(["Shot 2.png"], Names("shot 2.", GallerySort.Newest));
        Assert.Empty(Names("missing", GallerySort.Newest));
        // The folder is not searched, only the file name.
        Assert.Empty(Names("/c/", GallerySort.Newest));
    }

    [Theory]
    [InlineData("newest", GallerySort.Newest)]
    [InlineData("SIZE", GallerySort.Size)]
    [InlineData("name", GallerySort.Name)]
    [InlineData("oldest", GallerySort.Oldest)]
    [InlineData("bogus", GallerySort.Newest)]
    [InlineData("7", GallerySort.Newest)]
    [InlineData(null, GallerySort.Newest)]
    public void The_saved_order_is_read_back(string? id, GallerySort expected)
    {
        Assert.Equal(expected, GalleryOrder.FromId(id));
        var settings = System.Text.Json.JsonSerializer.Deserialize<AppSettings>($$"""{"GallerySort": {{System.Text.Json.JsonSerializer.Serialize(id)}}}""")!;
        settings.Sanitize();
        Assert.Equal(GalleryOrder.Id(expected), settings.GallerySort);
    }

    [Theory]
    [InlineData("a2", "a10", -1)]
    [InlineData("a010", "a10", -1)] // same number: the text decides, never 0 for different names
    [InlineData("B", "a", 1)]
    [InlineData("x", "x", 0)]
    public void Numbers_in_names_compare_as_numbers(string a, string b, int sign) =>
        Assert.Equal(sign, Math.Sign(GalleryOrder.NaturalCompare(a, b)));
}
