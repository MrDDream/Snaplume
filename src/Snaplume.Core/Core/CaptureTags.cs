using System.Text;
using Snaplume.Editor;

namespace Snaplume.Core;

/// <summary>The tags and the note of a capture.</summary>
public sealed record TagNote(IReadOnlyList<string> Tags, string Note)
{
    public static readonly TagNote Empty = new(Array.Empty<string>(), "");

    public bool IsEmpty => Tags.Count == 0 && Note.Length == 0;

    /// <summary>What the gallery's search looks in: the tags, then the note.</summary>
    public string SearchText => string.Join(" ", Tags) + "\n" + Note;

    /// <summary>The tooltip of the thumbnail: "#tag #other" then the note.</summary>
    public string Describe()
    {
        var tags = string.Join("  ", Tags.Select(t => "#" + t));
        return tags.Length == 0 ? Note : Note.Length == 0 ? tags : tags + "\n" + Note;
    }

    public bool Has(string tag) => Tags.Contains(tag, StringComparer.CurrentCultureIgnoreCase);
}

/// <summary>
/// Tags and a note kept beside a capture, in <c>.snaplume/&lt;name&gt;.tags</c> (<see cref="SidecarFiles.TagsSuffix"/>):
/// plain UTF-8 text, the tags on the first line separated by commas, the note on the lines after. The file follows the
/// capture (rename, move, trash) and is deleted when both are empty.
/// </summary>
public static class CaptureTags
{
    public const int MaxTags = 20;
    public const int MaxTagLength = 40;
    public const int MaxNoteLength = 2000;
    /// <summary>A larger file is not read (hand-made or damaged).</summary>
    private const long MaxFileBytes = 64 * 1024;

    /// <summary>
    /// The tags typed by the user, "work, bug,  Work": trimmed, without '#', ',' or line breaks, once each (case
    /// ignored), <see cref="MaxTagLength"/> characters and <see cref="MaxTags"/> tags at most.
    /// </summary>
    public static List<string> ParseTags(string? text)
    {
        var tags = new List<string>();
        foreach (var part in (text ?? "").Split([',', ';', '\n', '\r'], StringSplitOptions.RemoveEmptyEntries))
        {
            var tag = string.Join(" ", part.Trim().TrimStart('#').Split(' ', StringSplitOptions.RemoveEmptyEntries));
            tag = new string(tag.Where(c => !char.IsControl(c)).ToArray());
            if (tag.Length == 0) continue;
            if (tag.Length > MaxTagLength) tag = tag[..MaxTagLength].TrimEnd();
            if (tags.Contains(tag, StringComparer.CurrentCultureIgnoreCase)) continue;
            tags.Add(tag);
            if (tags.Count == MaxTags) break;
        }
        return tags;
    }

    /// <summary>The note as kept: line breaks made "\n", trimmed, <see cref="MaxNoteLength"/> characters at most.</summary>
    public static string CleanNote(string? note)
    {
        var text = (note ?? "").Replace("\r\n", "\n").Replace('\r', '\n');
        text = new string(text.Where(c => c == '\n' || c == '\t' || !char.IsControl(c)).ToArray()).Trim();
        return text.Length > MaxNoteLength ? text[..MaxNoteLength] : text;
    }

    public static TagNote Create(IEnumerable<string> tags, string? note) => new(ParseTags(string.Join(",", tags)), CleanNote(note));

    public static TagNote Parse(string content)
    {
        var text = content.TrimStart('﻿').Replace("\r\n", "\n");
        int end = text.IndexOf('\n');
        var first = end < 0 ? text : text[..end];
        var rest = end < 0 ? "" : text[(end + 1)..];
        return new TagNote(ParseTags(first), CleanNote(rest));
    }

    public static string Format(TagNote value) => string.Join(", ", value.Tags) + "\n" + value.Note + (value.Note.Length > 0 ? "\n" : "");

    /// <summary>The tags and note of a capture; <see cref="TagNote.Empty"/> when it has none or the file cannot be read.</summary>
    public static TagNote Read(string capture)
    {
        try
        {
            var path = SidecarFiles.TagsPath(capture);
            var info = new FileInfo(path);
            if (!info.Exists || info.Length > MaxFileBytes) return TagNote.Empty;
            return Parse(File.ReadAllText(path, Encoding.UTF8));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            ErrorLog.Write("Étiquettes", ex);
            return TagNote.Empty;
        }
    }

    /// <summary>Writes the tags and note of a capture (the file is deleted when both are empty).</summary>
    /// <exception cref="IOException">The file could not be written.</exception>
    public static void Write(string capture, TagNote value)
    {
        var path = SidecarFiles.TagsPath(capture);
        var clean = Create(value.Tags, value.Note);
        if (clean.IsEmpty)
        {
            if (File.Exists(path)) File.Delete(path);
            return;
        }
        SidecarFiles.EnsureFolder(Path.GetDirectoryName(path)!);
        var temp = path + SidecarFiles.TempSuffix;
        File.WriteAllText(temp, Format(clean), new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
        File.Move(temp, path, overwrite: true);
    }

    /// <summary>The tags and notes of the captures of a folder, by file name.</summary>
    public static Dictionary<string, TagNote> ReadFolder(string folder)
    {
        var found = new Dictionary<string, TagNote>(PathRules.Comparer);
        var sidecars = Path.Combine(folder, SidecarFiles.Folder);
        if (!Directory.Exists(sidecars)) return found;
        foreach (var path in Directory.EnumerateFiles(sidecars, "*" + SidecarFiles.TagsSuffix))
        {
            var name = Path.GetFileName(path)[..^SidecarFiles.TagsSuffix.Length];
            if (name.Length == 0) continue;
            var value = Read(Path.Combine(folder, name));
            if (!value.IsEmpty) found[name] = value;
        }
        return found;
    }

    /// <summary>Every tag of these captures, sorted, once each (case ignored).</summary>
    public static List<string> AllTags(IEnumerable<TagNote> values) =>
        values.SelectMany(v => v.Tags).Distinct(StringComparer.CurrentCultureIgnoreCase)
            .Order(StringComparer.CurrentCultureIgnoreCase).ToList();

    /// <summary>
    /// The tags and note given to several captures at once: the tags all of them had (<paramref name="before"/>) and
    /// that are no longer typed are removed, the new ones added, the others each keeps; the note replaces each one's
    /// when it is given (null: each keeps its own).
    /// </summary>
    public static TagNote Apply(TagNote current, IReadOnlyList<string> commonBefore, IReadOnlyList<string> typed, string? note)
    {
        var removed = commonBefore.Where(t => !typed.Contains(t, StringComparer.CurrentCultureIgnoreCase)).ToList();
        var tags = current.Tags.Where(t => !removed.Contains(t, StringComparer.CurrentCultureIgnoreCase)).Concat(typed);
        return Create(tags, note ?? current.Note);
    }

    /// <summary>The tags every one of these captures has, in the order of the first.</summary>
    public static List<string> Common(IReadOnlyList<TagNote> values) =>
        values.Count == 0 ? new List<string>()
            : values[0].Tags.Where(t => values.All(v => v.Has(t))).ToList();
}
