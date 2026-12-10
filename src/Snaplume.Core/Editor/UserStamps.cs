using System.Security.Cryptography;
using Avalonia;
using Avalonia.Media.Imaging;
using Snaplume.Core;
using Snaplume.Imaging;

namespace Snaplume.Editor;

/// <summary>
/// The stamps the user made from their own images (« My stamps »): PNG files in <see cref="Folder"/>, named after their
/// content, so the same image imported twice is one stamp. A placed stamp also carries its image
/// (<see cref="StampAnnotation.ImageData"/>): the document shows it on another computer, or once removed here.
/// </summary>
public static class UserStamps
{
    public const string Category = "Mine";
    public const string IdPrefix = "user:";
    /// <summary>Longest side of an imported image, in pixels.</summary>
    public const int MaxSide = 512;
    /// <summary>Largest PNG kept for a stamp (and so carried by each annotation).</summary>
    public const int MaxBytes = 1024 * 1024;
    /// <summary>Largest base64 text of <see cref="MaxBytes"/> bytes.</summary>
    public const int MaxDataLength = (MaxBytes + 2) / 3 * 4;
    /// <summary>Size of a new stamp, in image pixels, before the size slider: the longest side.</summary>
    private const double PlacedSide = 128;

    private static readonly object Gate = new();
    /// <summary>The stamps of the folder, oldest first; null until listed.</summary>
    private static List<(StampDefinition Definition, byte[] Png)>? _mine;
    /// <summary>Stamps known only from a document (decoded once per content).</summary>
    private static readonly Dictionary<string, StampDefinition?> Embedded = new();
    private static string? _folder;

    /// <summary>Where the stamps are kept; null (the default, and in tests) keeps them for the session only.</summary>
    public static string? Folder
    {
        get => _folder;
        set
        {
            lock (Gate)
            {
                _folder = value;
                _mine = null;
            }
        }
    }

    public static string DefaultFolder() => Path.Combine(AppSettings.SettingsFolder, "stamps");

    public static bool IsUserStamp(string? id) => id != null && id.StartsWith(IdPrefix, StringComparison.Ordinal);

    /// <summary>The user's stamps, in the order they were imported.</summary>
    public static IReadOnlyList<StampDefinition> All
    {
        get
        {
            lock (Gate) return Mine().Select(m => m.Definition).ToList();
        }
    }

    public static StampDefinition? Find(string id)
    {
        if (!IsUserStamp(id)) return null;
        lock (Gate) return Mine().FirstOrDefault(m => m.Definition.Id == id).Definition;
    }

    /// <summary>The image of a stamp of the folder, as written in a document; null for the others.</summary>
    public static string? DataOf(string id)
    {
        if (!IsUserStamp(id)) return null;
        lock (Gate)
        {
            var png = Mine().FirstOrDefault(m => m.Definition.Id == id).Png;
            return png == null ? null : Convert.ToBase64String(png);
        }
    }

    /// <summary>The stamp drawn from the image a document carries (checked and decoded once); null when unusable.</summary>
    public static StampDefinition? FromData(string id, string? data)
    {
        if (!IsUserStamp(id) || data == null || data.Length > MaxDataLength) return null;
        string key = id + "#" + data.Length.ToString(System.Globalization.CultureInfo.InvariantCulture);
        lock (Gate)
        {
            if (Embedded.TryGetValue(key, out var known)) return known;
            StampDefinition? definition = null;
            try
            {
                var png = Convert.FromBase64String(data);
                definition = Define(id, ImageIO.Decode(png));
            }
            catch (Exception ex) when (ex is FormatException or InvalidDataException or ArgumentException or IOException)
            {
                ErrorLog.Write("Tampon personnel illisible dans un document", ex);
            }
            Embedded[key] = definition;
            return definition;
        }
    }

    /// <summary>
    /// Makes a stamp of an image file (made smaller if needed). Returns null when the file cannot be read; the reason is
    /// in the log.
    /// </summary>
    public static StampDefinition? Import(string path)
    {
        byte[] png;
        PixelBuffer image;
        try
        {
            image = Fit(ImageIO.Load(path), MaxSide);
            png = ImageIO.EncodePng(image);
            // Photos with a lot of detail: smaller until the image is light enough to travel with each annotation.
            while (png.Length > MaxBytes && image.Width > 16 && image.Height > 16)
            {
                image = Fit(image, (int)(Math.Max(image.Width, image.Height) * 0.75));
                png = ImageIO.EncodePng(image);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException or ArgumentException or NotSupportedException)
        {
            ErrorLog.Write("Import d'un tampon personnel", ex);
            return null;
        }
        if (png.Length > MaxBytes) return null;
        string id = IdPrefix + Convert.ToHexString(SHA256.HashData(png), 0, 8).ToLowerInvariant();
        lock (Gate)
        {
            var mine = Mine();
            if (mine.FirstOrDefault(m => m.Definition.Id == id).Definition is { } existing) return existing;
            if (_folder != null)
            {
                try
                {
                    Directory.CreateDirectory(_folder);
                    File.WriteAllBytes(FileOf(_folder, id), png);
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                    ErrorLog.Write("Enregistrement d'un tampon personnel", ex);
                    return null;
                }
            }
            var definition = Define(id, image);
            mine.Add((definition, png));
            return definition;
        }
    }

    /// <summary>Takes a stamp out of the list (its file goes); the annotations already placed keep their image.</summary>
    public static bool Remove(string id)
    {
        lock (Gate)
        {
            var mine = Mine();
            int index = mine.FindIndex(m => m.Definition.Id == id);
            if (index < 0) return false;
            if (_folder != null)
            {
                try
                {
                    File.Delete(FileOf(_folder, id));
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                    ErrorLog.Write("Suppression d'un tampon personnel", ex);
                    return false;
                }
            }
            mine.RemoveAt(index);
            return true;
        }
    }

    private static string FileOf(string folder, string id) => Path.Combine(folder, id[IdPrefix.Length..] + ".png");

    /// <summary>The stamps of the folder, read once (call under <see cref="Gate"/>).</summary>
    private static List<(StampDefinition Definition, byte[] Png)> Mine()
    {
        if (_mine != null) return _mine;
        _mine = new();
        if (_folder == null || !Directory.Exists(_folder)) return _mine;
        try
        {
            foreach (var file in new DirectoryInfo(_folder).GetFiles("*.png").OrderBy(f => f.CreationTimeUtc).ThenBy(f => f.Name, StringComparer.Ordinal))
            {
                string name = Path.GetFileNameWithoutExtension(file.Name);
                if (name.Length != 16 || !name.All(Uri.IsHexDigit) || file.Length > MaxBytes) continue;
                try
                {
                    var png = File.ReadAllBytes(file.FullName);
                    _mine.Add((Define(IdPrefix + name, Fit(ImageIO.Decode(png), MaxSide)), png));
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException or ArgumentException)
                {
                    ErrorLog.Write("Lecture d'un tampon personnel", ex);
                }
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            ErrorLog.Write("Lecture des tampons personnels", ex);
        }
        return _mine;
    }

    private static PixelBuffer Fit(PixelBuffer image, int side)
    {
        int longest = Math.Max(image.Width, image.Height);
        if (longest <= side) return image;
        double scale = (double)side / longest;
        return ImageIO.Resize(image, Math.Max(1, (int)Math.Round(image.Width * scale)), Math.Max(1, (int)Math.Round(image.Height * scale)));
    }

    private static StampDefinition Define(string id, PixelBuffer image)
    {
        Bitmap bitmap = AvaloniaImages.ToBitmap(image);
        double scale = PlacedSide / Math.Max(image.Width, image.Height);
        double width = image.Width * scale, height = image.Height * scale;
        return new StampDefinition
        {
            Id = id,
            Category = Category,
            Name = Loc.T("Stamp.Name.Mine"),
            Width = width,
            Height = height,
            Draw = dc => dc.DrawImage(bitmap, new Rect(0, 0, width, height)),
        };
    }
}
