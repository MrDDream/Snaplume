using System.Globalization;
using System.Text;
using Snaplume.Core;

namespace Snaplume.Export;

/// <summary>
/// A Markdown file and, next to it, a folder of the images it shows ("report.md" and "report_images/"), so that the
/// document can be put in a wiki, a repository or a ticket as it is. The images are copied unchanged, numbered in the
/// order of the document; their links are relative and escaped.
/// </summary>
internal static class MarkdownDocumentWriter
{
    /// <summary>The folder of the images of a document: "report_images" next to "report.md".</summary>
    public static string ImagesFolderOf(string outputPath) =>
        Path.Combine(Path.GetDirectoryName(Path.GetFullPath(outputPath))!, Path.GetFileNameWithoutExtension(outputPath) + "_images");

    /// <param name="path">Where the Markdown is written now (a temporary name, moved afterwards).</param>
    /// <param name="outputPath">Where it will be: the images go next to it.</param>
    public static void Write(IReadOnlyList<DocumentImage> images, DocumentOptions options, string path, string outputPath,
        IProgress<int>? progress, CancellationToken cancellation)
    {
        var folder = ImagesFolderOf(outputPath);
        var folderName = Path.GetFileName(folder);
        bool created = !Directory.Exists(folder);
        var copied = new List<string>();
        try
        {
            Directory.CreateDirectory(folder);
            var text = new StringBuilder();
            var title = options.Title.Trim();
            if (title.Length > 0) text.Append("# ").Append(CopyFormats.EscapeMarkdown(title)).Append("\n\n");
            if (options.IncludeDate)
                text.Append('_').Append(CopyFormats.EscapeMarkdown(DocumentGenerator.FormatDate(options, DateTime.Now, longFormat: true))).Append("_\n\n");

            int digits = Math.Max(2, images.Count.ToString(CultureInfo.InvariantCulture).Length);
            for (int i = 0; i < images.Count; i++)
            {
                cancellation.ThrowIfCancellationRequested();
                var image = images[i];
                var name = (i + 1).ToString(CultureInfo.InvariantCulture).PadLeft(digits, '0') + "-" + image.FileName;
                var target = Path.Combine(folder, name);
                File.Copy(image.Path, target, overwrite: true);
                copied.Add(target);

                var alt = CopyFormats.EscapeMarkdown(Path.GetFileNameWithoutExtension(image.FileName));
                text.Append("![").Append(alt).Append("](")
                    .Append(Uri.EscapeDataString(folderName)).Append('/').Append(Uri.EscapeDataString(name)).Append(")\n");
                if (DocumentGenerator.HasCaption(options))
                    text.Append('\n').Append('*').Append(CopyFormats.EscapeMarkdown(DocumentGenerator.Caption(options, image))).Append("*\n");
                text.Append('\n');
                if (options.OnePerPage && i < images.Count - 1) text.Append("---\n\n");
                progress?.Report(i + 1);
            }
            File.WriteAllText(path, text.ToString(), new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
        }
        catch
        {
            // Nothing half-made is left: the images copied go, and the folder if it was made here.
            foreach (var file in copied)
            {
                try
                {
                    File.Delete(file);
                }
                catch (Exception)
                {
                    // The original error matters more.
                }
            }
            try
            {
                if (created && Directory.Exists(folder) && !Directory.EnumerateFileSystemEntries(folder).Any()) Directory.Delete(folder);
            }
            catch (Exception)
            {
                // Same.
            }
            throw;
        }
    }
}
