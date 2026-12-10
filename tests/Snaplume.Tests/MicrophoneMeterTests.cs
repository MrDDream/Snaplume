using Snaplume.Capturing;
using Snaplume.Platform.Linux.Media;
using Snaplume.Recording;

namespace Snaplume.Tests;

/// <summary>The microphone meter shown while recording, and the mouse pointer in the recordings.</summary>
public class MicrophoneMeterTests
{
    [Theory]
    [InlineData(0, 1)]
    [InlineData(-30, 0.5)]
    [InlineData(-60, 0)]
    [InlineData(-120, 0)]
    [InlineData(6, 1)]
    [InlineData(double.NaN, 0)]
    [InlineData(double.NegativeInfinity, 0)]
    public void Decibels_become_a_meter_position(double decibels, double position) =>
        Assert.Equal(position, AudioLevel.FromDecibels(decibels), 6);

    [Fact]
    public void Amplitudes_too()
    {
        Assert.Equal(1, AudioLevel.FromAmplitude(1), 6);
        Assert.Equal(1, AudioLevel.FromAmplitude(3), 6);
        Assert.Equal(0.5, AudioLevel.FromAmplitude(Math.Pow(10, -1.5)), 6);
        Assert.Equal(0, AudioLevel.FromAmplitude(0));
        Assert.Equal(0, AudioLevel.FromAmplitude(-1));
    }

    [Fact]
    public void Peak_is_read_from_the_level_message()
    {
        // As GStreamer 1.24 prints it, then as newer versions print arrays.
        const string message = "level, endtime=(guint64)100000000, rms=(GValueArray)< -13.4, -14 >, peak=(GValueArray)< -10.5, -8.25 >, decay=(GValueArray)< -1 >;";
        Assert.Equal(-8.25, GstRecording.ParsePeak(message));
        Assert.Equal(-3, GstRecording.ParsePeak("level, peak=(double){ -3, -inf };"));
        Assert.Equal(-3, GstRecording.ParsePeak("level, peak=(GValueArray)< -3, nan >"));
        // A microphone that starts muted: silence, not "no measure" (the meter shows, at zero).
        Assert.Equal(double.NegativeInfinity, GstRecording.ParsePeak("level, peak=(double){ -inf };"));
        Assert.Equal(double.NegativeInfinity, GstRecording.ParsePeak("level, peak=(GValueArray)< -inf, -INF >"));
        Assert.Equal(0, AudioLevel.FromDecibels(double.NegativeInfinity));
        Assert.Null(GstRecording.ParsePeak("level, rms=(GValueArray)< -13 >;"));
        Assert.Null(GstRecording.ParsePeak("level, peak=(GValueArray)< >;"));
    }

    [Fact]
    public void Microphone_alone_is_measured()
    {
        var source = new X11AreaSource(new PixelRect(0, 0, 800, 600), false);
        var both = RecordingPipeline.Build(source, 30, "x264enc", "avenc_aac", true, true, null, 800, 600, meterMicrophone: true);
        Assert.Contains("ximagesrc use-damage=false show-pointer=false", both);
        Assert.Contains($"name={RecordingPipeline.MicrophoneElement} ! audioconvert ! audioresample ! audio/x-raw,rate=48000,channels=2 ! level name={RecordingPipeline.LevelElement} interval=100000000 post-messages=true ! queue ! mix.", both);
        // The sound of the computer is not measured.
        Assert.Single(System.Text.RegularExpressions.Regex.Matches(both, "level name="));

        var micOnly = RecordingPipeline.Build(source, 30, "x264enc", "avenc_aac", false, true, null, 800, 600, meterMicrophone: true);
        Assert.Contains($"! level name={RecordingPipeline.LevelElement} interval=100000000 post-messages=true ! avenc_aac", micOnly);

        Assert.DoesNotContain("level", RecordingPipeline.Build(source, 30, "x264enc", "avenc_aac", true, true, null, 800, 600));
        Assert.DoesNotContain("level", RecordingPipeline.Build(source, 30, "x264enc", "avenc_aac", true, false, null, 800, 600, meterMicrophone: true));
    }

    [Fact]
    public void Pointer_is_recorded_unless_turned_off()
    {
        Assert.True(new Snaplume.Core.AppSettings().VideoShowCursor);
        var options = new Snaplume.Platform.RecordingOptions(new PixelRect(0, 0, 10, 10), false, false, false, 30, null);
        Assert.True(options.ShowCursor);
        Assert.False((options with { ShowCursor = false }).ShowCursor);
    }

    [Fact]
    public async Task Level_messages_feed_the_meter()
    {
        Assert.SkipUnless(GStreamerRuntime.TryInit(out _) && GStreamerRuntime.Has("level") && GStreamerRuntime.Has("audiotestsrc"),
            "GStreamer with the level and audiotestsrc elements is not installed");
        using var folder = new TempFolder();
        // A 440 Hz tone at half the full scale: about -6 dB.
        var recording = GstRecording.Start(
            $"audiotestsrc is-live=true volume=0.5 ! level name={RecordingPipeline.LevelElement} interval=100000000 post-messages=true ! filesink name=out",
            folder.File("sound.raw"));
        var completed = new TaskCompletionSource();
        recording.Completed += () => completed.TrySetResult();
        recording.Failed += error => completed.TrySetException(new Exception(error));
        try
        {
            var stopwatch = System.Diagnostics.Stopwatch.StartNew();
            while (recording.MicrophoneLevel is not > 0 && stopwatch.ElapsedMilliseconds < 5000) await Task.Delay(50);
            Assert.InRange(recording.MicrophoneLevel ?? -1, 0.85, 0.95);
        }
        finally
        {
            recording.Stop();
            await completed.Task.WaitAsync(TimeSpan.FromSeconds(20));
            recording.Dispose();
        }
    }
}
