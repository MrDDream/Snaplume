using Snaplume.Editor;
using Snaplume.Imaging;

namespace Snaplume.Core;

/// <summary>
/// "Clean up old captures": the images and videos of a workspace older than a number of days go to the trash, with
/// their annotations. Only what Snaplume made itself is concerned (<see cref="SidecarFiles.MarkCaptured"/>): never a
/// picture imported, put there by hand, or saved by a version without the mark. Favorites stay. Nothing is ever deleted
/// for good: when the trash is not available (a network share...), the files stay where they are.
/// </summary>
public static class CaptureCleanup
{
    /// <summary>The choices offered in the settings; 0 is off (the default).</summary>
    public static readonly int[] Choices = [0, 7, 30, 90, 365];

    /// <summary>A number of days read from the settings, made one of <see cref="Choices"/> (off when unknown).</summary>
    public static int Normalize(int days) => Choices.Contains(days) ? days : 0;

    /// <summary>
    /// The captures Snaplume made in <paramref name="folder"/> (not in its sub-folders) created and last changed more
    /// than <paramref name="days"/> days before <paramref name="nowUtc"/>, favorites aside; none when off.
    /// </summary>
    public static IReadOnlyList<string> Candidates(string folder, DateTime nowUtc, int days)
    {
        if (days <= 0 || !Directory.Exists(folder)) return [];
        var limit = nowUtc - TimeSpan.FromDays(days);
        var made = SidecarFiles.CapturedIn(folder);
        if (made.Count == 0) return [];
        var favorites = SidecarFiles.FavoritesIn(folder);
        var old = new List<string>();
        foreach (var file in Directory.EnumerateFiles(folder))
        {
            try
            {
                var name = Path.GetFileName(file);
                if (!made.Contains(name) || favorites.Contains(name) || !ImageIO.IsCapture(file)) continue;
                if (AgeOf(file) < limit) old.Add(file);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // A file going away or locked: looked at again next time.
            }
        }
        return old;
    }

    /// <summary>
    /// The folder is on a drive of this computer. Windows has no Recycle Bin on a network share and would delete for good
    /// (after asking): such folders are never cleaned. Under Linux the trash itself refuses another file system.
    /// </summary>
    public static bool HasLocalTrash(string folder)
    {
        if (!OperatingSystem.IsWindows()) return true;
        try
        {
            var full = Path.GetFullPath(folder);
            if (full.StartsWith(@"\\", StringComparison.Ordinal)) return false;
            var root = Path.GetPathRoot(full);
            return !string.IsNullOrEmpty(root) && new DriveInfo(root).DriveType is DriveType.Fixed or DriveType.Removable;
        }
        catch (Exception ex) when (ex is ArgumentException or IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    /// <summary>
    /// The last change date; under Windows the creation date when later: a file copied there keeps its source's change
    /// date. (Elsewhere the "creation" date is often the last status change, which says nothing of the file's age.)
    /// </summary>
    private static DateTime AgeOf(string file)
    {
        var changed = File.GetLastWriteTimeUtc(file);
        if (!OperatingSystem.IsWindows()) return changed;
        var created = File.GetCreationTimeUtc(file);
        return created > changed ? created : changed;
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
                // A trash that refuses (none on this drive) or stops halfway: the files beside each capture that
                // went follow it, the rest stays; nothing is deleted.
                trash(old);
                var gone = old.Where(f => !File.Exists(f)).ToList();
                if (gone.Count == 0) continue;
                moved += gone.Count;
                foreach (var file in gone) ThumbnailStore.Purge(file);
                var sidecars = gone.SelectMany(SidecarFiles.AllPathsOf).Where(File.Exists).ToList();
                if (sidecars.Count > 0) trash(sidecars);
            }
            catch (Exception ex)
            {
                ErrorLog.Write("Nettoyage des anciennes captures", ex);
            }
        }
        return moved;
    }
}
