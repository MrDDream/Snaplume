using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.LogicalTree;
using Avalonia.Threading;
using Snaplume.Capturing;
using Snaplume.Core;

namespace Snaplume.Tests;

/// <summary>In the collection of the tests that change the language: the texts compared are those of one language.</summary>
[Collection(ApplicationState.Name)]
public class IntervalCaptureTests
{
    /// <summary>A clock that only moves when the series waits, or when a capture "takes time".</summary>
    private sealed class FakeClock
    {
        public TimeSpan Now { get; set; }
        public List<TimeSpan> Waits { get; } = new();

        public Task Delay(TimeSpan wait, CancellationToken stop)
        {
            stop.ThrowIfCancellationRequested();
            Waits.Add(wait);
            Now += wait;
            return Task.CompletedTask;
        }
    }

    private static (IntervalSeries Series, FakeClock Clock) Series(int seconds, int count)
    {
        var clock = new FakeClock();
        return (new IntervalSeries(seconds, count, clock.Delay, () => clock.Now), clock);
    }

    [Fact]
    public async Task Captures_are_taken_every_interval_from_the_first()
    {
        var (series, clock) = Series(5, 4);
        var times = new List<TimeSpan>();
        var progress = new List<(int, int)>();
        series.Progress += (n, c) => progress.Add((n, c));
        var result = await series.RunAsync(_ =>
        {
            times.Add(clock.Now);
            clock.Now += TimeSpan.FromMilliseconds(700); // the capture itself takes time: no drift
            return Task.FromResult(ShotOutcome.Saved);
        }, CancellationToken.None);

        Assert.Equal(new IntervalResult(4, 0, false), result);
        // Counted from the end of the first capture.
        Assert.Equal(new[] { 0, 5.7, 10.7, 15.7 }.Select(s => TimeSpan.FromSeconds(s)), times);
        Assert.Equal(new[] { (1, 4), (2, 4), (3, 4), (4, 4) }, progress);
    }

    [Fact]
    public async Task A_capture_longer_than_the_interval_waits_for_the_next_one_without_catching_up()
    {
        var (series, clock) = Series(2, 3);
        var times = new List<TimeSpan>();
        await series.RunAsync(number =>
        {
            times.Add(clock.Now);
            if (number == 2) clock.Now += TimeSpan.FromSeconds(4.5);
            return Task.FromResult(ShotOutcome.Saved);
        }, CancellationToken.None);

        // The second ends at 6.5: the one due at 4 is missed, the third is at 8, not at once.
        Assert.Equal(new[] { 0, 2, 8 }.Select(s => TimeSpan.FromSeconds(s)), times);
    }

    [Fact]
    public async Task Choosing_the_area_never_shortens_the_first_interval()
    {
        var (series, clock) = Series(10, 2);
        var times = new List<TimeSpan>();
        await series.RunAsync(number =>
        {
            if (number == 1) clock.Now += TimeSpan.FromSeconds(9.5); // the user takes 9.5 s to select
            times.Add(clock.Now);
            return Task.FromResult(ShotOutcome.Saved);
        }, CancellationToken.None);
        Assert.Equal(TimeSpan.FromSeconds(10), times[1] - times[0]);
    }

    [Fact]
    public async Task Skipped_captures_count_and_a_stopping_one_ends_the_series()
    {
        var (series, _) = Series(1, 5);
        var result = await series.RunAsync(number => Task.FromResult(number switch
        {
            2 => ShotOutcome.Skipped,
            4 => ShotOutcome.Stop,
            _ => ShotOutcome.Saved,
        }), CancellationToken.None);
        Assert.Equal(new IntervalResult(2, 1, true), result);
    }

    [Fact]
    public async Task Stopping_during_the_wait_ends_the_series()
    {
        using var stop = new CancellationTokenSource();
        var (series, _) = Series(10, 100);
        int taken = 0;
        var result = await series.RunAsync(_ =>
        {
            if (++taken == 3) stop.Cancel();
            return Task.FromResult(ShotOutcome.Saved);
        }, stop.Token);
        Assert.Equal(new IntervalResult(3, 0, true), result);
    }

    [Fact]
    public void Interval_and_count_are_kept_in_range()
    {
        Assert.Equal((1, 1), (new IntervalSeries(0, 0).IntervalSeconds, new IntervalSeries(0, 0).Count));
        Assert.Equal((3600, 1000), (new IntervalSeries(99999, 5000).IntervalSeconds, new IntervalSeries(99999, 5000).Count));
    }

    [Fact]
    public void Command_line_reads_interval_and_count()
    {
        var args = CommandLine.Parse(["--capture", "screen", "--interval", "30", "--count", "12", "--exit"]);
        Assert.Equal(CaptureKind.Screen, args.Capture);
        Assert.Equal(30, args.IntervalSeconds);
        Assert.Equal(12, args.Count);
        Assert.True(args.Exit);

        var clamped = CommandLine.Parse(["--interval", "0", "--count", "99999"]);
        Assert.Equal(1, clamped.IntervalSeconds);
        Assert.Equal(1000, clamped.Count);

        var none = CommandLine.Parse(["--capture", "region"]);
        Assert.Equal(0, none.IntervalSeconds);
        Assert.Equal(0, none.Count);

        // The value is not taken for a path, like the one of --delay.
        Assert.Equal(["--interval", "5", "--count", "3"], CommandLine.WithFullPaths(["--interval", "5", "--count", "3"]));
        var help = CommandLine.HelpText("1.0");
        Assert.Contains("--interval N", help);
        Assert.Contains("--count N", help);
    }

    [Fact]
    public void Series_modes_are_a_region_or_a_screen_mode()
    {
        Assert.Equal(CaptureKind.Screen, IntervalModes.Parse("SCREEN"));
        Assert.Equal(CaptureKind.AllScreens, IntervalModes.Parse("all"));
        Assert.Equal(CaptureKind.Region, IntervalModes.Parse("nonsense"));
        Assert.Equal(CaptureKind.Region, IntervalModes.Parse(null));
        Assert.Equal("all", IntervalModes.Id(CaptureKind.AllScreens));
        Assert.Equal(CaptureKind.Region, IntervalModes.ForSeries(CaptureKind.ActiveWindow));
        Assert.Equal(CaptureKind.Region, IntervalModes.ForSeries(CaptureKind.Scrolling));
        Assert.Equal(CaptureKind.RepeatLast, IntervalModes.ForSeries(CaptureKind.RepeatLast));
    }

    [Fact]
    public void Settings_keep_the_last_series_in_range_and_have_no_shortcut_by_default()
    {
        var settings = new AppSettings { IntervalSeconds = -4, IntervalCount = 123456, IntervalMode = "window", HotkeyInterval = null! };
        settings.Sanitize();
        Assert.Equal(1, settings.IntervalSeconds);
        Assert.Equal(1000, settings.IntervalCount);
        Assert.Equal("region", settings.IntervalMode);
        Assert.Equal("", settings.HotkeyInterval);
        Assert.Equal("", new AppSettings().HotkeyInterval);
    }

    [Fact]
    public void End_text_says_what_was_saved_and_skipped()
    {
        Assert.Equal(Loc.Plural(12, "Interval.Saved.One", "Interval.Saved.Many"), IntervalCapture.Text(new IntervalResult(12, 0, false)));
        var both = IntervalCapture.Text(new IntervalResult(3, 2, true));
        Assert.Contains(Loc.Plural(2, "Interval.Skipped.One", "Interval.Skipped.Many"), both);
    }

    [AvaloniaFact]
    public void Dialog_shows_the_last_series_and_its_duration()
    {
        var settings = new AppSettings { IntervalMode = "all", IntervalSeconds = 30, IntervalCount = 5 };
        var dialog = new IntervalDialog(settings);
        dialog.Show();
        Dispatcher.UIThread.RunJobs();
        try
        {
            Assert.Equal((CaptureKind.AllScreens, 30, 5), dialog.Current);
            var texts = dialog.GetLogicalDescendants().OfType<TextBlock>().Select(t => t.Text).ToList();
            // From the first capture to the fifth: 4 intervals.
            Assert.Contains(Loc.T("Interval.Duration", IntervalDialog.Duration(TimeSpan.FromMinutes(2))), texts);
        }
        finally
        {
            dialog.Close();
        }
        Assert.Null(dialog.Result);
    }

    [Fact]
    public void Durations_are_written_with_their_largest_unit()
    {
        Assert.Equal(Loc.T("Interval.Seconds", 40), IntervalDialog.Duration(TimeSpan.FromSeconds(40)));
        Assert.Equal(Loc.T("Interval.Minutes", 3, "05"), IntervalDialog.Duration(TimeSpan.FromSeconds(185)));
        Assert.Equal(Loc.T("Interval.Hours", 2, "01"), IntervalDialog.Duration(TimeSpan.FromMinutes(121)));
    }
}
