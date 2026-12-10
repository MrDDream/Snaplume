using Avalonia.Threading;
using Snaplume.Core;
using Snaplume.Imaging;

namespace Snaplume.Workspace;

/// <summary>
/// Reads the text of the captures of the active workspace in the background, for the gallery's search
/// (<see cref="ImageText"/>): one image at a time, the most recent first, then each new capture. It waits while a capture,
/// a recording or a series is going on, and starts again on another workspace.
/// </summary>
public sealed class TextIndex
{
    /// <summary>Pause between two images, so that reading a large gallery stays in the background.</summary>
    private static readonly TimeSpan Pause = TimeSpan.FromMilliseconds(300);

    /// <summary>Larger images are not read (a huge scan takes long and holds a lot of memory).</summary>
    private const long MaxPixels = 40_000_000;

    private readonly Func<bool> _busy;
    private readonly HashSet<string> _failed = new(PathRules.Comparer);
    /// <summary>Folders where the text cannot be kept (read-only, a share...): not read again in this session.</summary>
    private readonly HashSet<string> _unwritable = new(PathRules.Comparer);
    /// <summary>The OCR language of the last round: another one gives the images that failed another chance.</summary>
    private string? _language;
    private CancellationTokenSource? _round;
    private bool _again;

    /// <param name="busy">True while capturing or recording: the reading waits.</param>
    public TextIndex(Func<bool> busy) => _busy = busy;

    /// <summary>Raised on the UI thread with a capture whose text was just read, and that text.</summary>
    public event Action<string, string>? TextRead;

    /// <summary>An OCR engine is there, with at least one language: the search in the text can be offered.</summary>
    public static bool IsAvailable
    {
        get
        {
            try
            {
                return AppServices.Platform.Ocr is { } ocr && ocr.Languages.Count > 0;
            }
            catch (Exception)
            {
                return false;
            }
        }
    }

    private static bool Enabled => AppServices.Settings.SearchImageText && IsAvailable;

    /// <summary>Reads what is left to read in the active workspace (again from the start after a change).</summary>
    public void Restart()
    {
        _round?.Cancel();
        _round = null;
        if (!Enabled) return;
        string folder;
        try
        {
            folder = Workspaces.ActiveFolder;
        }
        catch (Exception ex)
        {
            ErrorLog.Write("Lecture du texte des captures", ex);
            return;
        }
        var language = AppServices.Settings.OcrLanguage;
        if (language != _language)
        {
            _language = language;
            lock (_failed) _failed.Clear();
            lock (_unwritable) _unwritable.Clear();
        }
        var round = new CancellationTokenSource();
        _round = round;
        _ = RunAsync(folder, round.Token);
    }

    /// <summary>A new capture: read once the current round is over (or now).</summary>
    public void Add(string path)
    {
        if (!Enabled || !ImageIO.IsImage(path)) return;
        if (_round == null) Restart();
        else _again = true;
    }

    public void Stop()
    {
        _round?.Cancel();
        _round = null;
    }

    private async Task RunAsync(string folder, CancellationToken stop)
    {
        try
        {
            do
            {
                _again = false;
                var pending = await Task.Run(() => Unread(folder), stop);
                int failures = 0;
                foreach (var path in pending)
                {
                    while (_busy()) await Task.Delay(TimeSpan.FromSeconds(2), stop);
                    await Task.Delay(Pause, stop);
                    if (!Enabled) return;
                    var (outcome, text) = await ReadAsync(path, stop);
                    if (outcome == ReadOutcome.Read)
                    {
                        failures = 0;
                        TextRead?.Invoke(path, text!);
                    }
                    // The text cannot be kept here: the rest of the folder neither.
                    else if (outcome == ReadOutcome.Unwritable) break;
                    // The engine itself fails (missing data...): tried again at the next change, not on every image.
                    else if (outcome == ReadOutcome.Failed && ++failures >= 3) break;
                }
            }
            while (_again && !stop.IsCancellationRequested);
        }
        catch (OperationCanceledException)
        {
            // Another workspace, or turned off.
        }
        catch (Exception ex)
        {
            ErrorLog.Write("Lecture du texte des captures", ex);
        }
        finally
        {
            if (_round?.Token == stop) _round = null;
        }
    }

    /// <summary>The images of the folder whose text was never read (or read before they changed), the most recent first.</summary>
    private List<string> Unread(string folder)
    {
        if (!Directory.Exists(folder)) return [];
        lock (_unwritable)
        {
            if (_unwritable.Contains(PathRules.Normalize(folder))) return [];
        }
        var read = ImageText.ReadFolder(folder);
        return new DirectoryInfo(folder).EnumerateFiles()
            .Where(f => ImageIO.IsImage(f.Name) && !f.Name.StartsWith('.') && !read.ContainsKey(f.Name))
            .Where(f => { lock (_failed) return !_failed.Contains(f.FullName); })
            .OrderByDescending(f => f.LastWriteTimeUtc)
            .Select(f => f.FullName)
            .ToList();
    }

    private enum ReadOutcome { Read, Skipped, Unwritable, Failed }

    /// <summary>
    /// The text of one image, kept beside it. Skipped: the image changed or went away meanwhile; Unwritable: the text
    /// could not be kept (the folder is read-only); Failed: the engine could not read it.
    /// </summary>
    private async Task<(ReadOutcome Outcome, string? Text)> ReadAsync(string path, CancellationToken stop)
    {
        string text;
        string? signature = null;
        try
        {
            var ocr = AppServices.Platform.Ocr;
            var language = AppServices.Settings.OcrLanguage is { Length: > 0 } chosen ? chosen : ocr.DefaultLanguage?.Tag;
            // Taken before the pixels: a capture saved again while it is read keeps no text of its earlier version.
            var image = await Task.Run(() =>
            {
                signature = ImageText.SignatureOf(path);
                var size = ImageIO.ReadSize(path);
                return size is { } s && (long)s.Width * s.Height <= MaxPixels ? ImageIO.Load(path) : null;
            }, stop);
            if (signature == null) return (ReadOutcome.Skipped, null);
            text = image == null ? "" : ImageText.Clean(await ocr.RecognizeAsync(image, language, stop));
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            lock (_failed) _failed.Add(path);
            ErrorLog.Write("Lecture du texte d'une capture", ex);
            return (ReadOutcome.Failed, null);
        }
        try
        {
            return await Task.Run(() => ImageText.Write(path, text, signature), stop) ? (ReadOutcome.Read, text) : (ReadOutcome.Skipped, null);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            lock (_unwritable) _unwritable.Add(PathRules.Normalize(Path.GetDirectoryName(path)!));
            ErrorLog.Write("Lecture du texte d'une capture : dossier en lecture seule", ex);
            return (ReadOutcome.Unwritable, null);
        }
    }
}
