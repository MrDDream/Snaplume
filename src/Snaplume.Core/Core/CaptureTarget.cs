using Snaplume.Capturing;

namespace Snaplume.Core;

/// <summary>
/// Where a capture of the command line goes instead of the workspace: a folder (named by the template), a file, or the
/// clipboard only; and in which format.
/// </summary>
/// <param name="Folder">Folder of the file; null for the active workspace.</param>
/// <param name="FileName">Name without extension of the file (replaced if it exists); null to name it by the template.</param>
/// <param name="Extension">".png", ".jpg" or ".webp"; null for the one of the settings.</param>
/// <param name="ClipboardOnly">Copied, no file.</param>
public sealed record CaptureTarget(string? Folder, string? FileName, string? Extension, bool ClipboardOnly)
{
    /// <summary>"png", "jpg" or "webp" for a format or extension typed ("JPEG", ".jpg"...); null for another one.</summary>
    public static string? FormatOf(string? text) => (text ?? "").Trim().TrimStart('.').ToLowerInvariant() switch
    {
        "png" => "png",
        "jpg" or "jpeg" => "jpg",
        "webp" => "webp",
        _ => null,
    };

    /// <param name="output">A folder (existing, or ending with a separator) or a file; null for the workspace.</param>
    /// <param name="format">png, jpeg or webp; null for the extension of the file, else the settings.</param>
    public static CaptureTarget Resolve(string? output, string? format, bool clipboard)
    {
        var chosen = FormatOf(format);
        if (output == null) return new CaptureTarget(null, null, chosen == null ? null : "." + chosen, clipboard);
        var full = Path.GetFullPath(output);
        if (Directory.Exists(full) || output.EndsWith(Path.DirectorySeparatorChar) || output.EndsWith(Path.AltDirectorySeparatorChar))
            return new CaptureTarget(full.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar), null, chosen == null ? null : "." + chosen, clipboard);
        var typed = FormatOf(Path.GetExtension(full));
        // "report" or "report.v2": the extension of the format is added.
        var name = typed != null ? Path.GetFileNameWithoutExtension(full) : Path.GetFileName(full);
        var extension = chosen ?? typed;
        return new CaptureTarget(Path.GetDirectoryName(full), name, extension == null ? null : "." + extension, clipboard);
    }

    /// <summary>
    /// The area is entirely on the monitors (none of it off the screens): the command line refuses it otherwise, rather
    /// than saving a cropped or black image.
    /// </summary>
    public static bool FitsOn(PixelRect area, IEnumerable<PixelRect> monitors)
    {
        if (area.IsEmpty) return false;
        long covered = 0;
        foreach (var monitor in monitors)
        {
            int left = Math.Max(area.X, monitor.X), top = Math.Max(area.Y, monitor.Y);
            int right = Math.Min(area.Right, monitor.Right), bottom = Math.Min(area.Bottom, monitor.Bottom);
            if (right > left && bottom > top) covered += (long)(right - left) * (bottom - top);
        }
        return covered >= area.Area;
    }
}
