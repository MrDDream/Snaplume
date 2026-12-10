using Snaplume.Core;
using PixelRect = Snaplume.Capturing.PixelRect;

namespace Snaplume.Capturing;

/// <summary>
/// Captures at an interval (<see cref="IntervalSeries"/>): a region is chosen once, then captured again each time; the
/// screen modes keep their mode. Each capture is quiet and saved; one is skipped while another capture is in progress.
/// The tray menu stops the series, and shows where it is.
/// </summary>
public sealed class IntervalCapture
{
    private readonly App _app;
    private CancellationTokenSource? _stop;

    public IntervalCapture(App app) => _app = app;

    public bool IsRunning => _stop != null;

    /// <summary>The number of the capture in progress or last taken (from 1), and the count of the series running.</summary>
    public int Number { get; private set; }
    public int Count { get; private set; }

    /// <summary>Ends the series running, if any (the capture in progress is finished first).</summary>
    public void Stop() => _stop?.Cancel();

    /// <summary>Runs a series; null if one is already running.</summary>
    /// <param name="mode">Region, screen or all screens (<see cref="IntervalModes.ForSeries"/>); the last region for "repeat".</param>
    public async Task<IntervalResult?> RunAsync(CaptureKind mode, int intervalSeconds, int count)
    {
        if (_stop != null) return null;
        var stop = new CancellationTokenSource();
        _stop = stop;
        mode = IntervalModes.ForSeries(mode);
        PixelRect? area = null;
        if (mode == CaptureKind.RepeatLast)
        {
            area = _app.Captures.LastRegion;
            mode = CaptureKind.Region;
        }
        var series = new IntervalSeries(intervalSeconds, count);
        Number = 0;
        Count = series.Count;
        series.Progress += (number, total) =>
        {
            Number = number;
            _app.SetTrayStatus(Loc.T("Interval.Status", number, total));
        };
        bool lost = false, nothingChosen = false, anySaved = false;
        try
        {
            var result = await series.RunAsync(async number =>
            {
                if (_app.IsExiting) return ShotOutcome.Stop;
                var shot = await _app.Captures.CaptureSeriesShotAsync(mode, area, first: !anySaved);
                if (shot == SeriesShot.Saved) anySaved = true;
                // The region chosen for the first capture is the one of the whole series.
                if (shot == SeriesShot.Saved && mode == CaptureKind.Region && area == null) area = _app.Captures.LastRegion;
                if (shot == SeriesShot.AreaLost) lost = true;
                if (shot == SeriesShot.Cancelled && area == null && mode == CaptureKind.Region) nothingChosen = true;
                return shot switch
                {
                    SeriesShot.Saved => ShotOutcome.Saved,
                    SeriesShot.Busy => ShotOutcome.Skipped,
                    _ => ShotOutcome.Stop,
                };
            }, stop.Token);
            Announce(result, lost, nothingChosen);
            return result;
        }
        finally
        {
            _stop = null;
            stop.Dispose();
            _app.SetTrayStatus(null);
        }
    }

    /// <summary>The end of the series: what was saved, and why it ended early when it was not asked to.</summary>
    private void Announce(IntervalResult result, bool lost, bool nothingChosen)
    {
        // The selection of the first region cancelled, or Snaplume quitting: nothing to say.
        if ((nothingChosen && result.Saved == 0) || _app.IsExiting) return;
        var text = Text(result);
        if (lost)
        {
            _app.Tray?.ShowWarning(Loc.T("Interval.StoppedTitle"), Loc.T("Interval.AreaLost") + " " + text, App.OnUi(_app.ShowWorkspace));
        }
        else if (result.Saved > 0 || result.Skipped > 0)
        {
            _app.Tray?.ShowInfo(Loc.T("Interval.DoneTitle"), text, App.OnUi(_app.ShowWorkspace));
        }
    }

    /// <summary>"12 captures saved." and, if any, "2 skipped: another capture was in progress."</summary>
    public static string Text(IntervalResult result)
    {
        var text = Loc.Plural(result.Saved, "Interval.Saved.One", "Interval.Saved.Many");
        if (result.Skipped > 0) text += " " + Loc.Plural(result.Skipped, "Interval.Skipped.One", "Interval.Skipped.Many");
        return text;
    }
}
