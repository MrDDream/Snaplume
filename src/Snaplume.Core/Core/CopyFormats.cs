using System.Net;
using System.Text;
using Snaplume.Imaging;

namespace Snaplume.Core;

/// <summary>What "Copy as" puts on the clipboard for a capture.</summary>
public enum CopyFormat
{
    /// <summary>The path of the file.</summary>
    Path,
    /// <summary>A Markdown image, <c>![name](file:///…)</c>.</summary>
    Markdown,
    /// <summary>An HTML image tag with its size.</summary>
    Html,
    /// <summary>The image itself, as a <c>data:</c> URI (small images only).</summary>
    DataUri,
}

/// <summary>The texts of "Copy as" (gallery and editor). Pure: the paths are only read for the size and the data URI.</summary>
public static class CopyFormats
{
    /// <summary>Largest file put in a data URI: past it, the text would be too long for most places it is pasted into.</summary>
    public const long MaxDataUriBytes = 5L * 1024 * 1024;

    /// <summary>The file as a URI, every part escaped: <c>file:///home/me/My%20shot.png</c>, <c>file://server/share/a.png</c>.</summary>
    public static string FileUri(string path)
    {
        var full = System.IO.Path.GetFullPath(path);
        bool windows = full.Length >= 2 && (full[1] == ':' || full.StartsWith(@"\\", StringComparison.Ordinal));
        var parts = full.Split(windows ? new[] { '\\', '/' } : new[] { '/' });
        if (windows && full.StartsWith(@"\\", StringComparison.Ordinal))
        {
            // \\server\share\folder\a.png: the server is the host.
            var rest = parts.Skip(2).ToArray();
            return "file://" + rest[0] + "/" + string.Join("/", rest.Skip(1).Select(Uri.EscapeDataString));
        }
        if (windows) return "file:///" + parts[0] + "/" + string.Join("/", parts.Skip(1).Select(Uri.EscapeDataString));
        return "file://" + string.Join("/", parts.Select(Uri.EscapeDataString));
    }

    /// <summary>The text for these files, one per line; null when a file cannot go in it (see <see cref="CanCopy"/>).</summary>
    /// <exception cref="IOException">A file could not be read (data URI).</exception>
    public static string? Text(CopyFormat format, IReadOnlyList<string> paths)
    {
        if (paths.Count == 0 || !paths.All(p => CanCopy(format, p))) return null;
        var lines = paths.Select(p => format switch
        {
            CopyFormat.Markdown => Markdown(p),
            CopyFormat.Html => Html(p),
            CopyFormat.DataUri => DataUri(p),
            _ => System.IO.Path.GetFullPath(p),
        });
        return string.Join(Environment.NewLine, lines);
    }

    /// <summary>A data URI only for an image of at most <see cref="MaxDataUriBytes"/>; the other formats for any file.</summary>
    public static bool CanCopy(CopyFormat format, string path) => format != CopyFormat.DataUri || IsSmallImage(path);

    public static bool IsSmallImage(string path)
    {
        try
        {
            return ImageIO.IsImage(path) && new FileInfo(path).Length is > 0 and <= MaxDataUriBytes;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    /// <summary>An image shown (<c>![name](uri)</c>), a video or other file linked (<c>[name](uri)</c>).</summary>
    public static string Markdown(string path)
    {
        var name = EscapeMarkdown(System.IO.Path.GetFileNameWithoutExtension(path));
        var link = $"[{name}]({FileUri(path)})";
        return ImageIO.IsImage(path) || ImageIO.IsAnimation(path) ? "!" + link : link;
    }

    /// <summary>An image tag with its size in pixels when it can be read; a video tag for a video.</summary>
    public static string Html(string path)
    {
        var uri = WebUtility.HtmlEncode(FileUri(path));
        var name = WebUtility.HtmlEncode(System.IO.Path.GetFileNameWithoutExtension(path));
        if (ImageIO.IsVideo(path)) return $"<video src=\"{uri}\" title=\"{name}\" controls></video>";
        var size = "";
        try
        {
            if (ImageIO.ReadSize(path) is (int width, int height)) size = $" width=\"{width}\" height=\"{height}\"";
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException)
        {
            // Without its size: the tag still works.
        }
        return $"<img src=\"{uri}\" alt=\"{name}\"{size}>";
    }

    /// <summary><c>data:image/png;base64,…</c> of the file as it is.</summary>
    public static string DataUri(string path) => DataUri(File.ReadAllBytes(path), MimeTypeOf(path));

    public static string DataUri(byte[] bytes, string mimeType) => $"data:{mimeType};base64,{Convert.ToBase64String(bytes)}";

    public static string MimeTypeOf(string path) => System.IO.Path.GetExtension(path).ToLowerInvariant() switch
    {
        ".jpg" or ".jpeg" => "image/jpeg",
        ".gif" => "image/gif",
        ".bmp" => "image/bmp",
        ".webp" => "image/webp",
        _ => "image/png",
    };

    /// <summary>Text in a Markdown link or caption: the characters that would start markup are escaped.</summary>
    public static string EscapeMarkdown(string text)
    {
        var escaped = new StringBuilder(text.Length);
        foreach (var c in text)
        {
            if (c is '\\' or '[' or ']' or '*' or '_' or '`' or '<' or '>' or '#' or '!' or '|') escaped.Append('\\');
            escaped.Append(c);
        }
        return escaped.ToString();
    }
}
