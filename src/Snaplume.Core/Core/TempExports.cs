using Snaplume.Imaging;

namespace Snaplume.Core;

/// <summary>
/// Files written for other applications to take (a capture dragged out of the editor, or copied as a file): each in a
/// folder of its own under the temporary folder, so that it keeps the name of the capture. Folders older than a day are
/// removed at start-up: the other application has long read them.
/// </summary>
public static class TempExports
{
    public const string Prefix = "snaplume-out-";

    /// <summary>The temporary folder the exports go to (tests use one of their own).</summary>
    public static string Root { get; set; } = Path.GetTempPath();

    /// <summary>Writes <paramref name="image"/> as <paramref name="fileName"/> (its extension giving the format) in a new folder.</summary>
    /// <returns>The path of the file.</returns>
    public static string Write(PixelBuffer image, string fileName, int jpegQuality = 90, int webpQuality = ImageIO.WebPLossless)
    {
        var name = FileOps.SanitizeFileName(Path.GetFileName(fileName));
        if (string.IsNullOrWhiteSpace(Path.GetFileNameWithoutExtension(name))) name = "capture.png";
        var folder = Path.Combine(Root, Prefix + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        var path = Path.Combine(folder, name);
        ImageIO.Save(image, path, jpegQuality, webpQuality);
        return path;
    }

    /// <summary>Removes the folders of exports older than <paramref name="age"/> (by their date); never fails.</summary>
    /// <returns>How many were removed.</returns>
    public static int CleanOld(TimeSpan age, DateTime? nowUtc = null)
    {
        var limit = (nowUtc ?? DateTime.UtcNow) - age;
        int removed = 0;
        try
        {
            foreach (var folder in Directory.EnumerateDirectories(Root, Prefix + "*"))
            {
                try
                {
                    if (Directory.GetLastWriteTimeUtc(folder) > limit) continue;
                    Directory.Delete(folder, recursive: true);
                    removed++;
                }
                catch (Exception)
                {
                    // Still open in another application: removed next time.
                }
            }
        }
        catch (Exception ex)
        {
            ErrorLog.Write("Nettoyage des fichiers temporaires", ex);
        }
        return removed;
    }
}
