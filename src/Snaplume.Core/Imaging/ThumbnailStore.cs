using System.Buffers.Binary;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using Snaplume.Core;

namespace Snaplume.Imaging;

/// <summary>
/// The gallery thumbnails kept on disk between sessions, so that a large folder shows at once the next time. One file
/// per capture version and size: its name is a hash of the path, then a hash of the size and date of the file and of
/// the box the thumbnail fits in, so that every thumbnail of a path can be found again (<see cref="Purge"/>). The files
/// used least recently go first past <see cref="MaxBytes"/>.
/// </summary>
public static class ThumbnailStore
{
    public const long MaxBytes = 300L * 1024 * 1024;
    public const string Extension = ".thumb";
    private static readonly byte[] Magic = "SLT1"u8.ToArray();
    /// <summary>The magic, then the length of the description (UTF-8 bytes).</summary>
    private const int HeaderLength = 8;
    private const int MaxDescriptionBytes = 256;

    /// <summary>Where the thumbnails go; null (the default, and in tests) keeps them in memory only.</summary>
    public static string? Folder { get; set; }

    /// <summary>
    /// The cache folder of the system: ~/.cache/Snaplume (or $XDG_CACHE_HOME) on Linux, %LOCALAPPDATA%\Snaplume on
    /// Windows; next to the settings when portable.
    /// </summary>
    public static string DefaultFolder()
    {
        if (AppSettings.IsPortable) return Path.Combine(AppSettings.SettingsFolder, "thumbnails");
        string root = OperatingSystem.IsWindows()
            ? Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData)
            : Environment.GetEnvironmentVariable("XDG_CACHE_HOME") is { Length: > 0 } xdg && Path.IsPathFullyQualified(xdg)
                ? xdg
                : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".cache");
        return Path.Combine(root, "Snaplume", "thumbnails");
    }

    /// <summary>The file name of a thumbnail: changes with the file's path, size and date, and with the box.</summary>
    public static string NameOf(string path, DateTime modifiedUtc, long length, int boxWidth, int boxHeight)
    {
        var version = string.Create(CultureInfo.InvariantCulture,
            $"{modifiedUtc.ToUniversalTime().Ticks}|{length}|{boxWidth}x{boxHeight}");
        return PrefixOf(path) + Hash(version, 8) + Extension;
    }

    /// <summary>The start of the names of every thumbnail of a path.</summary>
    private static string PrefixOf(string path)
    {
        var full = Path.GetFullPath(path);
        if (OperatingSystem.IsWindows()) full = full.ToUpperInvariant();
        return Hash(full, 16) + "-";
    }

    private static string Hash(string text, int bytes) =>
        Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(text)).AsSpan(0, bytes));

    /// <summary>
    /// Deletes every thumbnail of a path: the capture was edited, deleted, renamed or moved, and its earlier look (before
    /// a password was blurred...) must not stay on disk.
    /// </summary>
    public static void Purge(string path)
    {
        if (Folder is not { } folder || !Directory.Exists(folder)) return;
        try
        {
            foreach (var file in Directory.EnumerateFiles(folder, PrefixOf(path) + "*" + Extension))
                File.Delete(file);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
        {
            ErrorLog.Write("Nettoyage du cache des vignettes", ex);
        }
    }

    /// <summary>
    /// The thumbnail (PNG) and its description (the size of the image, "1920 × 1080", empty for a video); null when not
    /// kept. A thumbnail read is marked as used.
    /// </summary>
    public static (byte[] Png, string Description)? Read(string name)
    {
        if (Folder is not { } folder) return null;
        try
        {
            var path = Path.Combine(folder, name);
            if (!File.Exists(path)) return null;
            var data = File.ReadAllBytes(path);
            if (data.Length <= HeaderLength || !data.AsSpan(0, 4).SequenceEqual(Magic)) return null;
            int count = BinaryPrimitives.ReadInt32LittleEndian(data.AsSpan(4));
            if (count is < 0 or > MaxDescriptionBytes || data.Length <= HeaderLength + count) return null;
            var description = Encoding.UTF8.GetString(data, HeaderLength, count);
            File.SetLastWriteTimeUtc(path, DateTime.UtcNow);
            return (data[(HeaderLength + count)..], description);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    /// <summary>Keeps a thumbnail; a failure only costs decoding it again next time.</summary>
    public static void Write(string name, byte[] png, string description)
    {
        if (Folder is not { } folder) return;
        try
        {
            Directory.CreateDirectory(folder);
            var path = Path.Combine(folder, name);
            var temp = path + "." + Guid.NewGuid().ToString("N")[..8] + ".tmp";
            var text = Encoding.UTF8.GetBytes(description);
            if (text.Length > MaxDescriptionBytes) text = [];
            var data = new byte[HeaderLength + text.Length + png.Length];
            Magic.CopyTo(data, 0);
            BinaryPrimitives.WriteInt32LittleEndian(data.AsSpan(4), text.Length);
            text.CopyTo(data, HeaderLength);
            png.CopyTo(data, HeaderLength + text.Length);
            File.WriteAllBytes(temp, data);
            File.Move(temp, path, overwrite: true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Disk full, folder read-only...: the thumbnail stays in memory only.
        }
    }

    /// <summary>
    /// Deletes the thumbnails used least recently until the folder holds at most <paramref name="maxBytes"/>, and the
    /// files of writes left unfinished.
    /// </summary>
    public static void Trim(long maxBytes = MaxBytes)
    {
        if (Folder is not { } folder || !Directory.Exists(folder)) return;
        try
        {
            var files = new DirectoryInfo(folder).EnumerateFiles().ToList();
            foreach (var stale in files.Where(f => f.Extension == ".tmp" && f.LastWriteTimeUtc < DateTime.UtcNow.AddHours(-1)))
                stale.Delete();
            var thumbnails = files.Where(f => f.Extension == Extension).OrderBy(f => f.LastWriteTimeUtc).ToList();
            long total = thumbnails.Sum(f => f.Length);
            foreach (var oldest in thumbnails)
            {
                if (total <= maxBytes) break;
                total -= oldest.Length;
                oldest.Delete();
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            ErrorLog.Write("Nettoyage du cache des vignettes", ex);
        }
    }
}
