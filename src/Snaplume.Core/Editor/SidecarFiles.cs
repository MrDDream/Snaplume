using Snaplume.Core;

namespace Snaplume.Editor;

/// <summary>
/// Files keeping a capture editable, in a hidden ".snaplume" folder next to it: the base image (pixelated
/// areas burnt in) and the annotations; and an empty file marking a favorite capture. They follow the capture when
/// it is renamed, moved or deleted.
/// </summary>
public static class SidecarFiles
{
    public const string Folder = ".snaplume";
    private const string LegacyFolder = ".librecapture";
    public const string BaseSuffix = ".base.png";
    public const string JsonSuffix = ".json";

    /// <summary>
    /// Empty file marking a favorite capture. Not a ".json" file: older versions would delete it with the
    /// annotations when a capture is saved without them.
    /// </summary>
    public const string FavoriteSuffix = ".favorite";

    /// <summary>
    /// The text read in a capture, for the gallery's search (<see cref="Core.ImageText"/>). Not a ".json" file either:
    /// older versions leave it alone.
    /// </summary>
    public const string TextSuffix = ".ocr";

    /// <summary>
    /// Empty file marking a capture or video Snaplume made itself: only those are ever cleaned up
    /// (<see cref="Core.CaptureCleanup"/>), never a picture the user put in the folder. Not a ".json" file.
    /// </summary>
    public const string CapturedSuffix = ".captured";

    /// <summary>
    /// The tags and the note of a capture (<see cref="Core.CaptureTags"/>), as plain text. Not a ".json" file: older
    /// versions leave it alone.
    /// </summary>
    public const string TagsSuffix = ".tags";

    /// <summary>The files beside a capture other than its editable version: they follow it everywhere.</summary>
    private static readonly string[] MarkerSuffixes = [FavoriteSuffix, TextSuffix, CapturedSuffix, TagsSuffix];

    /// <summary>Ending of the files being written (renamed into place once complete).</summary>
    public const string TempSuffix = ".tmp";

    /// <summary>A temporary file older than this was left by an interrupted save: <see cref="CleanOrphans"/> deletes it.</summary>
    private static readonly TimeSpan StaleTempAge = TimeSpan.FromHours(1);

    /// <summary>Folders whose legacy sidecar folder was already looked for in this session.</summary>
    private static readonly HashSet<string> MigratedFolders = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Folders already cleaned in this session (see <see cref="CleanOrphans"/>).</summary>
    private static readonly HashSet<string> CleanedFolders = new(StringComparer.OrdinalIgnoreCase);

    public static (string BasePath, string JsonPath) PathsOf(string file)
    {
        var folder = Path.Combine(Path.GetDirectoryName(file)!, Folder);
        var name = Path.GetFileName(file);
        return (Path.Combine(folder, name + BaseSuffix), Path.Combine(folder, name + JsonSuffix));
    }

    public static string FavoritePath(string file) =>
        Path.Combine(Path.GetDirectoryName(file)!, Folder, Path.GetFileName(file) + FavoriteSuffix);

    public static bool IsFavorite(string file) => File.Exists(FavoritePath(file));

    public static string TextPath(string file) => SidePath(file, TextSuffix);

    public static string CapturedPath(string file) => SidePath(file, CapturedSuffix);

    public static string TagsPath(string file) => SidePath(file, TagsSuffix);

    private static string SidePath(string file, string suffix) =>
        Path.Combine(Path.GetDirectoryName(file)!, Folder, Path.GetFileName(file) + suffix);

    /// <summary>Every file kept beside a capture in the sidecar folder: what goes to the trash with it.</summary>
    public static IReadOnlyList<string> AllPathsOf(string file)
    {
        var (basePath, jsonPath) = PathsOf(file);
        return [basePath, jsonPath, .. MarkerSuffixes.Select(suffix => SidePath(file, suffix))];
    }

    /// <summary>
    /// Marks a file as made by Snaplume (a capture or a video it saved); a failure is only logged: the file is then
    /// simply never cleaned up.
    /// </summary>
    public static void MarkCaptured(string file)
    {
        try
        {
            var marker = CapturedPath(file);
            if (File.Exists(marker)) return;
            EnsureFolder(Path.GetDirectoryName(marker)!);
            File.WriteAllBytes(marker, Array.Empty<byte>());
        }
        catch (Exception ex)
        {
            ErrorLog.Write("Marque de capture", ex);
        }
    }

    public static bool IsCaptured(string file) => File.Exists(CapturedPath(file));

    /// <summary>Marks or unmarks a capture as a favorite.</summary>
    /// <exception cref="IOException">The marker could not be written or deleted.</exception>
    public static void SetFavorite(string file, bool favorite)
    {
        var marker = FavoritePath(file);
        if (!favorite)
        {
            if (File.Exists(marker)) File.Delete(marker);
            return;
        }
        if (File.Exists(marker)) return;
        EnsureFolder(Path.GetDirectoryName(marker)!);
        File.WriteAllBytes(marker, Array.Empty<byte>());
    }

    /// <summary>File names of the favorite captures of a folder (case as the file system compares them).</summary>
    public static HashSet<string> FavoritesIn(string dir) => MarkedIn(dir, FavoriteSuffix);

    /// <summary>File names of the files of a folder that Snaplume made (<see cref="MarkCaptured"/>).</summary>
    public static HashSet<string> CapturedIn(string dir) => MarkedIn(dir, CapturedSuffix);

    private static HashSet<string> MarkedIn(string dir, string suffix)
    {
        var names = new HashSet<string>(PathRules.Comparer);
        var folder = Path.Combine(dir, Folder);
        if (!Directory.Exists(folder)) return names;
        foreach (var marker in Directory.EnumerateFiles(folder, "*" + suffix))
        {
            var name = Path.GetFileName(marker);
            if (name.EndsWith(suffix, StringComparison.OrdinalIgnoreCase) && name.Length > suffix.Length)
                names.Add(name[..^suffix.Length]);
        }
        return names;
    }

    /// <summary>Creates the sidecar folder of a capture folder, hidden on Windows (the leading dot hides it elsewhere).</summary>
    public static void EnsureFolder(string sidecarFolder)
    {
        var info = Directory.CreateDirectory(sidecarFolder);
        if (OperatingSystem.IsWindows()) info.Attributes |= FileAttributes.Hidden;
    }

    /// <summary>Renames the sidecar folder of older versions (".librecapture"), once per folder and session.</summary>
    public static void MigrateLegacy(string dir)
    {
        lock (MigratedFolders)
        {
            if (!MigratedFolders.Add(Path.GetFullPath(dir))) return;
        }
        var folder = Path.Combine(dir, Folder);
        var legacy = Path.Combine(dir, LegacyFolder);
        if (Directory.Exists(folder) || !Directory.Exists(legacy)) return;
        try { Directory.Move(legacy, folder); }
        catch (Exception ex) { ErrorLog.Write("Migration des annotations", ex); }
    }

    /// <summary>
    /// Deletes the sidecar files whose capture no longer exists (deleted or renamed outside Snaplume), and the
    /// temporary files of saves interrupted more than an hour ago; once per folder and session.
    /// </summary>
    public static void CleanOrphans(string dir)
    {
        lock (CleanedFolders)
        {
            if (!CleanedFolders.Add(Path.GetFullPath(dir))) return;
        }
        try
        {
            var folder = Path.Combine(dir, Folder);
            if (!Directory.Exists(folder)) return;
            var staleBefore = DateTime.UtcNow - StaleTempAge;
            foreach (var file in Directory.EnumerateFiles(folder))
            {
                var name = Path.GetFileName(file);
                if (name.EndsWith(TempSuffix, StringComparison.OrdinalIgnoreCase))
                {
                    // A save in progress (another window) is younger than that.
                    if (File.GetLastWriteTimeUtc(file) < staleBefore) File.Delete(file);
                    continue;
                }
                string? capture = name.EndsWith(BaseSuffix, StringComparison.OrdinalIgnoreCase) ? name[..^BaseSuffix.Length]
                    : name.EndsWith(JsonSuffix, StringComparison.OrdinalIgnoreCase) ? name[..^JsonSuffix.Length]
                    : MarkerSuffixes.FirstOrDefault(m => name.EndsWith(m, StringComparison.OrdinalIgnoreCase)) is { } marker
                        ? name[..^marker.Length]
                    : null;
                if (string.IsNullOrEmpty(capture) || File.Exists(Path.Combine(dir, capture))) continue;
                File.Delete(file);
            }
        }
        catch (Exception ex)
        {
            ErrorLog.Write("Nettoyage des annotations orphelines", ex);
        }
    }

    /// <summary>Deletes a file left by a failed write; a failure is only logged (the write's own error matters more).</summary>
    internal static void DeleteQuietly(string path)
    {
        try
        {
            if (File.Exists(path)) File.Delete(path);
        }
        catch (Exception ex)
        {
            ErrorLog.Write("Suppression d'un fichier temporaire", ex);
        }
    }

    /// <summary>Deletes the editable version of a capture (saved without annotations); it stays a favorite.</summary>
    public static void Delete(string file)
    {
        MigrateLegacy(Path.GetDirectoryName(file)!);
        var (basePath, jsonPath) = PathsOf(file);
        if (File.Exists(basePath)) File.Delete(basePath);
        if (File.Exists(jsonPath)) File.Delete(jsonPath);
    }

    public static void Rename(string oldFile, string newFile)
    {
        Imaging.ThumbnailStore.Purge(oldFile);
        MigrateLegacy(Path.GetDirectoryName(oldFile)!);
        MigrateLegacy(Path.GetDirectoryName(newFile)!);
        var (oldBase, oldJson) = PathsOf(oldFile);
        var (newBase, newJson) = PathsOf(newFile);
        if (File.Exists(oldBase)) File.Move(oldBase, newBase, overwrite: true);
        if (File.Exists(oldJson)) File.Move(oldJson, newJson, overwrite: true);
        foreach (var suffix in MarkerSuffixes)
        {
            var (from, to) = (SidePath(oldFile, suffix), SidePath(newFile, suffix));
            if (File.Exists(from)) File.Move(from, to, overwrite: true);
            // Left by a capture of that name deleted outside Snaplume.
            else if (File.Exists(to)) File.Delete(to);
        }
    }

    /// <summary>
    /// The annotations follow a capture moved to another folder, on another drive too (the capture keeps its dates
    /// there, which the annotation file checks); a failure only loses them, not the capture.
    /// </summary>
    public static void Move(string oldFile, string newFile)
    {
        Imaging.ThumbnailStore.Purge(oldFile);
        try
        {
            var pairs = AllPathsOf(oldFile).Zip(AllPathsOf(newFile)).ToList();
            if (!pairs.Any(p => File.Exists(p.First))) return;
            EnsureFolder(Path.GetDirectoryName(pairs[0].Second)!);
            foreach (var (from, to) in pairs)
            {
                if (!File.Exists(from)) continue;
                // Left by a capture deleted outside Snaplume: replaced.
                if (File.Exists(to)) File.Delete(to);
                FileOps.MoveFile(from, to);
            }
        }
        catch (Exception ex)
        {
            ErrorLog.Write("Déplacement des annotations", ex);
        }
    }
}
