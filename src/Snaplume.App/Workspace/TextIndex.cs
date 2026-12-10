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
                    if (await ReadAsync(path, stop) is { } text)
                    {
                        failures = 0;
                        TextRead?.Invoke(path, text);
                    }
                    // The engine itself fails (missing data...): tried again at the next change, not on every image.
                    else if (++failures >= 3) break;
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
        var read = ImageText.ReadFolder(folder);
        return new DirectoryInfo(folder).EnumerateFiles()
            .Where(f => ImageIO.IsImage(f.Name) && !f.Name.StartsWith('.') && !read.ContainsKey(f.Name))
            .Where(f => { lock (_failed) return !_failed.Contains(f.FullName); })
            .OrderByDescending(f => f.LastWriteTimeUtc)
            .Select(f => f.FullName)
            .ToList();
    }

    /// <summary>The text of one image, kept beside it; null when it could not be read.</summary>
    private async Task<string?> ReadAsync(string path, CancellationToken stop)
    {
        try
        {
            var ocr = AppServices.Platform.Ocr;
            var language = AppServices.Settings.OcrLanguage is { Length: > 0 } chosen ? chosen : ocr.DefaultLanguage?.Tag;
            var image = await Task.Run(() =>
            {
                var size = ImageIO.ReadSize(path);
                return size is { } s && (long)s.Width * s.Height <= MaxPixels ? ImageIO.Load(path) : null;
            }, stop);
            string text = image == null ? "" : ImageText.Clean(await ocr.RecognizeAsync(image, language, stop));
            await Task.Run(() => ImageText.Write(path, text), stop);
            return text;
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            lock (_failed) _failed.Add(path);
            ErrorLog.Write("Lecture du texte d'une capture", ex);
            return null;
        }
    }
}
