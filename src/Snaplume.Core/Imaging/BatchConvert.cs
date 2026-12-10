using Snaplume.Core;

namespace Snaplume.Imaging;

public enum BatchFormat
{
    /// <summary>The format of each file.</summary>
    Keep,
    Png,
    Jpeg,
    WebP,
}

public enum BatchResize
{
    None,
    /// <summary>To <see cref="BatchOptions.Value"/> percent.</summary>
    Percent,
    /// <summary>No wider than <see cref="BatchOptions.Value"/> pixels.</summary>
    MaxWidth,
}

/// <summary>What <see cref="BatchConvert"/> does to each image.</summary>
public sealed record BatchOptions
{
    public BatchFormat Format { get; init; } = BatchFormat.Png;
    public BatchResize Resize { get; init; }
    public int Value { get; init; } = 50;
    public int JpegQuality { get; init; } = 90;
    public int WebpQuality { get; init; } = ImageIO.WebPLossless;

    /// <summary>Something would change: another format, or a size.</summary>
    public bool DoesSomething => Format != BatchFormat.Keep || Resize != BatchResize.None;
}

/// <summary>
/// Converts images to another format or size: a new file next to each one, never written over an existing file
/// (the originals and their annotations stay as they are). Videos and other files are left out.
/// </summary>
public static class BatchConvert
{
    /// <summary>The extension of the result (with its dot).</summary>
    public static string ExtensionFor(string source, BatchFormat format) => format switch
    {
        BatchFormat.Png => ".png",
        BatchFormat.Jpeg => ".jpg",
        BatchFormat.WebP => ".webp",
        _ => Path.GetExtension(source).ToLowerInvariant(),
    };

    /// <summary>Size after the resize: never enlarged, never empty.</summary>
    public static (int Width, int Height) TargetSize(int width, int height, BatchOptions options)
    {
        double scale = options.Resize switch
        {
            BatchResize.Percent => Math.Clamp(options.Value, 1, 100) / 100.0,
            BatchResize.MaxWidth when width > options.Value => Math.Max(1, options.Value) / (double)width,
            _ => 1,
        };
        return scale >= 1 ? (width, height) : (Math.Max(1, (int)Math.Round(width * scale)), Math.Max(1, (int)Math.Round(height * scale)));
    }

    /// <summary>
    /// The new file for <paramref name="source"/> of this size: same folder, the name followed by the size when it is
    /// resized, and _2, _3... when that file exists (the source itself included).
    /// </summary>
    public static string TargetPath(string source, int width, int height, (int Width, int Height) target, BatchOptions options)
    {
        var folder = Path.GetDirectoryName(source) ?? ".";
        var name = Path.GetFileNameWithoutExtension(source);
        if (target != (width, height)) name += $"_{target.Width}x{target.Height}";
        return FileOps.UniquePath(folder, name, ExtensionFor(source, options.Format));
    }

    /// <summary>Converts one image (any thread).</summary>
    /// <returns>The new file; null when there was nothing to do (same format and size).</returns>
    public static string? Convert(string source, BatchOptions options)
    {
        var image = ImageIO.Load(source);
        var original = (image.Width, image.Height);
        var size = TargetSize(image.Width, image.Height, options);
        var extension = Path.GetExtension(source);
        bool sameFormat = string.Equals(ExtensionFor(source, options.Format), extension, StringComparison.OrdinalIgnoreCase)
                          || (options.Format == BatchFormat.Jpeg && extension.Equals(".jpeg", StringComparison.OrdinalIgnoreCase));
        if (sameFormat && size == original) return null;
        var target = TargetPath(source, original.Width, original.Height, size, options);
        if (size != original) image = ImageIO.Resize(image, size.Width, size.Height);
        ImageIO.Save(image, target, options.JpegQuality, options.WebpQuality);
        return target;
    }

    /// <summary>
    /// Converts the images among <paramref name="paths"/> one after the other (videos and other files left out), until
    /// cancelled; a file that fails is counted and the others go on.
    /// </summary>
    public static BatchResult Run(IReadOnlyList<string> paths, BatchOptions options, IProgress<int>? progress, CancellationToken cancel)
    {
        var created = new List<string>();
        int failed = 0, skipped = 0, done = 0;
        foreach (var path in paths)
        {
            if (cancel.IsCancellationRequested) break;
            if (!ImageIO.IsImage(path))
            {
                skipped++;
            }
            else
            {
                try
                {
                    if (Convert(path, options) is { } result) created.Add(result);
                    else skipped++;
                }
                catch (Exception ex)
                {
                    ErrorLog.Write($"Conversion de {path}", ex);
                    failed++;
                }
            }
            progress?.Report(++done);
        }
        return new BatchResult(created, skipped, failed, cancel.IsCancellationRequested);
    }
}

/// <param name="Created">The new files.</param>
/// <param name="Skipped">Videos, other files, and images already in the format and size asked.</param>
public sealed record BatchResult(IReadOnlyList<string> Created, int Skipped, int Failed, bool Cancelled);
