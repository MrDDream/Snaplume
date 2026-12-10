namespace Snaplume.Core;

/// <summary>Order of the captures in the gallery (<see cref="AppSettings.GallerySort"/>).</summary>
public enum GallerySort
{
    /// <summary>Most recent first (the default).</summary>
    Newest,
    Oldest,
    /// <summary>By file name, numbers in natural order ("Shot 2" before "Shot 10").</summary>
    Name,
    /// <summary>Largest first.</summary>
    Size,
}

/// <summary>Which captures the gallery shows (for the session only).</summary>
public enum GalleryFilter
{
    All,
    Images,
    Videos,
    Favorites,
}

/// <summary>Size of the gallery thumbnails (<see cref="AppSettings.GalleryThumbnailSize"/>).</summary>
public enum GalleryThumbnailSize
{
    Small,
    Medium,
    Large,
}

/// <summary>Search and order of the gallery, apart from its display.</summary>
public static class GalleryOrder
{
    /// <summary>At most this many files are opened at once (editor, default application) without asking.</summary>
    public const int MaxOpenWithoutAsking = 10;

    public static string Id(GallerySort sort) => sort.ToString().ToLowerInvariant();

    public static GallerySort FromId(string? id) =>
        Enum.TryParse<GallerySort>(id, ignoreCase: true, out var sort) && Enum.IsDefined(sort) ? sort : GallerySort.Newest;

    public static string Id(GalleryThumbnailSize size) => size.ToString().ToLowerInvariant();

    public static GalleryThumbnailSize SizeFromId(string? id) =>
        Enum.TryParse<GalleryThumbnailSize>(id, ignoreCase: true, out var size) && Enum.IsDefined(size) ? size : GalleryThumbnailSize.Medium;

    /// <summary>Width of a gallery item and height of its thumbnail, in device-independent pixels.</summary>
    public static (double ItemWidth, double ThumbnailHeight) Dimensions(GalleryThumbnailSize size) => size switch
    {
        GalleryThumbnailSize.Small => (150, 96),
        GalleryThumbnailSize.Large => (280, 182),
        _ => (200, 130),
    };

    /// <summary>
    /// The items where every word of <paramref name="search"/> is found (case and accents ignored), in the file name or
    /// in the <paramref name="text"/> read in the image or in its <paramref name="tags"/> and note, and that pass the
    /// <paramref name="filter"/> and have the <paramref name="tag"/>, in the <paramref name="sort"/> order; equal items
    /// keep the file name order, so the list never jumps.
    /// </summary>
    public static List<T> Arrange<T>(IEnumerable<T> items, Func<T, string> path, Func<T, DateTime> created, Func<T, long> size,
        string? search, GallerySort sort, GalleryFilter filter = GalleryFilter.All, Func<T, bool>? favorite = null,
        Func<T, string?>? text = null, string? tag = null, Func<T, TagNote?>? tags = null)
    {
        var words = (search ?? "").Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        var compare = System.Globalization.CultureInfo.InvariantCulture.CompareInfo;
        const System.Globalization.CompareOptions loose =
            System.Globalization.CompareOptions.IgnoreCase | System.Globalization.CompareOptions.IgnoreNonSpace;
        items = filter switch
        {
            GalleryFilter.Images => items.Where(i => !Imaging.ImageIO.IsVideo(path(i))),
            GalleryFilter.Videos => items.Where(i => Imaging.ImageIO.IsVideo(path(i))),
            GalleryFilter.Favorites => items.Where(i => favorite?.Invoke(i) == true),
            _ => items,
        };
        if (!string.IsNullOrEmpty(tag)) items = items.Where(i => tags?.Invoke(i)?.Has(tag) == true);
        var kept = words.Length == 0
            ? items
            : items.Where(i =>
            {
                var name = Path.GetFileName(path(i));
                var read = text?.Invoke(i);
                var described = tags?.Invoke(i)?.SearchText;
                return words.All(w => compare.IndexOf(name, w, loose) >= 0 || (read != null && compare.IndexOf(read, w, loose) >= 0)
                                      || (described != null && compare.IndexOf(described, w, loose) >= 0));
            });

        var byName = Comparer<T>.Create((a, b) => NaturalCompare(Path.GetFileName(path(a)), Path.GetFileName(path(b))));
        IOrderedEnumerable<T> ordered = sort switch
        {
            GallerySort.Oldest => kept.OrderBy(created),
            GallerySort.Name => kept.OrderBy(i => i, byName),
            GallerySort.Size => kept.OrderByDescending(size),
            _ => kept.OrderByDescending(created),
        };
        return ordered.ThenBy(i => i, byName).ToList();
    }

    /// <summary>Compares file names with their numbers as numbers ("2" before "10"), case ignored.</summary>
    public static int NaturalCompare(string a, string b)
    {
        int i = 0, j = 0;
        while (i < a.Length && j < b.Length)
        {
            if (char.IsAsciiDigit(a[i]) && char.IsAsciiDigit(b[j]))
            {
                int si = i, sj = j;
                while (i < a.Length && char.IsAsciiDigit(a[i])) i++;
                while (j < b.Length && char.IsAsciiDigit(b[j])) j++;
                var na = a[si..i].TrimStart('0');
                var nb = b[sj..j].TrimStart('0');
                int byNumber = na.Length != nb.Length ? na.Length.CompareTo(nb.Length) : string.CompareOrdinal(na, nb);
                if (byNumber != 0) return byNumber;
                continue;
            }
            int byChar = char.ToLowerInvariant(a[i]).CompareTo(char.ToLowerInvariant(b[j]));
            if (byChar != 0) return byChar;
            i++;
            j++;
        }
        int byLength = (a.Length - i).CompareTo(b.Length - j);
        return byLength != 0 ? byLength : string.CompareOrdinal(a, b);
    }
}
