using System.Globalization;
using Snaplume.Editor;

namespace Snaplume.Core;

/// <summary>
/// The text read in a capture by OCR, kept in <c>.snaplume/&lt;name&gt;.ocr</c> for the gallery's search. Its first line
/// is the size and the date of the capture when it was read: a capture changed since (edited, replaced) is read again.
/// </summary>
public static class ImageText
{
    /// <summary>At most this much text is kept per capture (a page of code, a long article...).</summary>
    public const int MaxLength = 20_000;

    /// <summary>What the first line holds: the size and the last write time of the capture, in UTC ticks.</summary>
    public static string Signature(long length, DateTime lastWriteUtc) =>
        string.Create(CultureInfo.InvariantCulture, $"{length} {lastWriteUtc.ToUniversalTime().Ticks}");

    /// <summary>The signature of the capture as it is now; null when it is gone.</summary>
    public static string? SignatureOf(string file)
    {
        var info = new FileInfo(file);
        return info.Exists ? Signature(info.Length, info.LastWriteTimeUtc) : null;
    }

    /// <summary>The text read in the capture; null when never read, or read before the capture changed.</summary>
    public static string? Read(string file)
    {
        try
        {
            var path = SidecarFiles.TextPath(file);
            if (!File.Exists(path)) return null;
            var content = File.ReadAllText(path);
            int newline = content.IndexOf('\n');
            if (newline < 0) return null;
            var signature = content[..newline].TrimEnd('\r');
            return signature == SignatureOf(file) ? content[(newline + 1)..] : null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    /// <summary>Keeps the text read in the capture (possibly empty: nothing to read, not to be read again).</summary>
    /// <param name="readSignature">
    /// The signature of the capture when its pixels were read: when it changed since (saved again during the reading),
    /// nothing is written, the text being that of the earlier version.
    /// </param>
    /// <returns>False when nothing was written for that reason.</returns>
    public static bool Write(string file, string text, string? readSignature = null)
    {
        if (SignatureOf(file) is not { } signature) return false;
        if (readSignature != null && readSignature != signature) return false;
        var path = SidecarFiles.TextPath(file);
        SidecarFiles.EnsureFolder(Path.GetDirectoryName(path)!);
        text = Clean(text);
        var temp = path + SidecarFiles.TempSuffix;
        File.WriteAllText(temp, signature + "\n" + text);
        File.Move(temp, path, overwrite: true);
        return true;
    }

    /// <summary>
    /// Forgets what was kept of a capture's earlier look: its text and its thumbnails. Called when it is saved again (a
    /// blurred password must not stay searchable), deleted, renamed or moved. A failure is only logged.
    /// </summary>
    public static void Forget(string file)
    {
        try
        {
            var path = SidecarFiles.TextPath(file);
            if (File.Exists(path)) File.Delete(path);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            ErrorLog.Write("Oubli du texte d'une capture", ex);
        }
        Imaging.ThumbnailStore.Purge(file);
    }

    /// <summary>The words on one line, spaces collapsed, cut at <see cref="MaxLength"/>.</summary>
    public static string Clean(string text)
    {
        var words = (text ?? "").Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        var joined = string.Join(' ', words);
        return joined.Length > MaxLength ? joined[..MaxLength] : joined;
    }

    /// <summary>The texts already read for the captures of a folder, by file name; those out of date are left out.</summary>
    public static Dictionary<string, string> ReadFolder(string folder)
    {
        var texts = new Dictionary<string, string>(PathRules.Comparer);
        var sidecars = Path.Combine(folder, SidecarFiles.Folder);
        if (!Directory.Exists(sidecars)) return texts;
        foreach (var path in Directory.EnumerateFiles(sidecars, "*" + SidecarFiles.TextSuffix))
        {
            var name = Path.GetFileName(path)[..^SidecarFiles.TextSuffix.Length];
            if (name.Length == 0) continue;
            if (Read(Path.Combine(folder, name)) is { } text) texts[name] = text;
        }
        return texts;
    }
}
