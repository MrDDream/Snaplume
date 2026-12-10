using System.Diagnostics;

namespace Snaplume.Core;

/// <summary>What became of one capture of a series (<see cref="IntervalSeries"/>).</summary>
public enum ShotOutcome
{
    Saved,
    /// <summary>Another capture was in progress: this one is skipped, the series goes on.</summary>
    Skipped,
    /// <summary>The series ends here (selection cancelled, area no longer on screen, capture failed).</summary>
    Stop,
}

/// <param name="Saved">Captures saved.</param>
/// <param name="Skipped">Captures skipped because another one was in progress.</param>
/// <param name="Ended">The series ended before its last capture (stopped by the user or by a capture).</param>
public sealed record IntervalResult(int Saved, int Skipped, bool Ended);

/// <summary>
/// One capture every <see cref="IntervalSeconds"/>, <see cref="Count"/> times: the n-th is due n - 1 intervals after the end
/// of the first (which may include choosing the area: that time never shortens the first interval), so that a slow capture
/// does not shift the following ones. After a capture longer than the interval, the next one waits
/// for the next interval to start (never two in a row to catch up).
/// </summary>
public sealed class IntervalSeries
{
    public const int MinInterval = 1, MaxInterval = 3600, MinCount = 1, MaxCount = 1000;

    private readonly Func<TimeSpan, CancellationToken, Task> _delay;
    private readonly Func<TimeSpan> _clock;

    /// <param name="delay">Waits (Task.Delay by default); tests pass a fake one that moves <paramref name="clock"/>.</param>
    /// <param name="clock">Time elapsed since any fixed point (a stopwatch by default).</param>
    public IntervalSeries(int intervalSeconds, int count, Func<TimeSpan, CancellationToken, Task>? delay = null, Func<TimeSpan>? clock = null)
    {
        IntervalSeconds = Math.Clamp(intervalSeconds, MinInterval, MaxInterval);
        Count = Math.Clamp(count, MinCount, MaxCount);
        _delay = delay ?? Task.Delay;
        if (clock == null)
        {
            var watch = Stopwatch.StartNew();
            clock = () => watch.Elapsed;
        }
        _clock = clock;
    }

    public int IntervalSeconds { get; }
    public int Count { get; }

    /// <summary>Raised before each capture, with its number (from 1) and the count.</summary>
    public event Action<int, int>? Progress;

    /// <param name="shoot">Takes the capture of the given number (from 1).</param>
    /// <param name="stop">Ends the series; the capture in progress is not interrupted by it.</param>
    public async Task<IntervalResult> RunAsync(Func<int, Task<ShotOutcome>> shoot, CancellationToken stop)
    {
        var interval = TimeSpan.FromSeconds(IntervalSeconds);
        int saved = 0, skipped = 0;
        var start = TimeSpan.Zero; // when the first capture ended
        int next = 0; // intervals after the first capture
        for (int number = 1; number <= Count; number++)
        {
            if (number > 1)
            {
                var elapsed = _clock() - start;
                // The next interval not already over: a capture longer than the interval never makes two in a row.
                next = Math.Max(next + 1, (int)Math.Ceiling(elapsed / interval));
                var wait = start + interval * next - _clock();
                try
                {
                    if (wait > TimeSpan.Zero) await _delay(wait, stop);
                }
                catch (OperationCanceledException)
                {
                    return new IntervalResult(saved, skipped, true);
                }
            }
            if (stop.IsCancellationRequested) return new IntervalResult(saved, skipped, true);
            Progress?.Invoke(number, Count);
            var outcome = await shoot(number);
            if (number == 1) start = _clock();
            switch (outcome)
            {
                case ShotOutcome.Saved: saved++; break;
                case ShotOutcome.Skipped: skipped++; break;
                default: return new IntervalResult(saved, skipped, true);
            }
        }
        return new IntervalResult(saved, skipped, false);
    }
}

/// <summary>The capture modes of a series, as stored (<see cref="AppSettings.IntervalMode"/>).</summary>
public static class IntervalModes
{
    /// <summary>"screen" and "all" keep their mode; anything else is a region, chosen once.</summary>
    public static CaptureKind Parse(string? id) => id?.Trim().ToLowerInvariant() switch
    {
        "screen" => CaptureKind.Screen,
        "all" => CaptureKind.AllScreens,
        _ => CaptureKind.Region,
    };

    public static string Id(CaptureKind mode) => mode switch
    {
        CaptureKind.Screen => "screen",
        CaptureKind.AllScreens => "all",
        _ => "region",
    };

    /// <summary>
    /// The mode a series takes for a capture mode of the command line: a region for the modes that would ask each time or
    /// change from one capture to the next (window, scrolling), the last region for "repeat".
    /// </summary>
    public static CaptureKind ForSeries(CaptureKind mode) => mode switch
    {
        CaptureKind.Screen or CaptureKind.AllScreens or CaptureKind.RepeatLast => mode,
        _ => CaptureKind.Region,
    };
}
