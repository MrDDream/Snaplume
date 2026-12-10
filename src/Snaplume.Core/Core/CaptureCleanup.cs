using Snaplume.Editor;
using Snaplume.Imaging;

namespace Snaplume.Core;

/// <summary>
/// "Clean up old captures": the images and videos of a workspace older than a number of days go to the trash, with
/// their annotations. Favorites stay. Nothing is ever deleted for good: when the trash is not available (a network
/// share...), the files stay where they are.
/// </summary>
public static class CaptureCleanup
{
    /// <summary>The choices offered in the settings; 0 is off (the default).</summary>
    public static readonly int[] Choices = [0, 7, 30, 90, 365];

    /// <summary>A number of days read from the settings, made one of <see cref="Choices"/> (off when unknown).</summary>
    public static int Normalize(int days) => Choices.Contains(days) ? days : 0;

    /// <summary>
    /// The captures of <paramref name="folder"/> (not of its sub-folders) last changed more than
    /// <paramref name="days"/> days before <paramref name="nowUtc"/>, favorites aside; none when off.
    /// </summary>
    public static IReadOnlyList<string> Candidates(string folder, DateTime nowUtc, int days)
    {
        if (days <= 0 || !Directory.Exists(folder)) return [];
        var limit = nowUtc - TimeSpan.FromDays(days);
        var favorites = SidecarFiles.FavoritesIn(folder);
        var old = new List<string>();
        foreach (var file in Directory.EnumerateFiles(folder))
        {
            try
            {
                if (!ImageIO.IsCapture(file) || favorites.Contains(Path.GetFileName(file))) continue;
                if (File.GetLastWriteTimeUtc(file) < limit) old.Add(file);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // A file going away or locked: looked at again next time.
            }
        }
        return old;
    }

    /// <summary>
    /// Moves the old captures of each folder to the trash with <paramref name="trash"/>, then their annotations; the
    /// files <paramref name="skip"/> names (open in an editor...) stay. Returns how many captures went.
    /// </summary>
    public static int Run(IEnumerable<string> folders, DateTime nowUtc, int days, Func<IReadOnlyList<string>, bool> trash,
        Func<string, bool>? skip = null)
    {
        int moved = 0;
        foreach (var folder in folders)
        {
            try
            {
                var old = Candidates(folder, nowUtc, days).Where(f => skip?.Invoke(f) != true).ToList();
                if (old.Count == 0) continue;
                // A trash that refuses (none on this drive): nothing else is tried, nothing is deleted.
                if (!trash(old)) continue;
                var gone = old.Where(f => !File.Exists(f)).ToList();
                moved += gone.Count;
                var sidecars = gone.SelectMany(SidecarsOf).Where(File.Exists).ToList();
                if (sidecars.Count > 0) trash(sidecars);
            }
            catch (Exception ex)
            {
                ErrorLog.Write("Nettoyage des anciennes captures", ex);
            }
        }
        return moved;
    }

    /// <summary>The files kept beside a capture in the sidecar folder.</summary>
    private static IEnumerable<string> SidecarsOf(string file)
    {
        var (basePath, jsonPath) = SidecarFiles.PathsOf(file);
        return [basePath, jsonPath, SidecarFiles.FavoritePath(file)];
    }
}
