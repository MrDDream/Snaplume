using Snaplume.Core;
using Snaplume.Workspace;

namespace Snaplume.Tests;

/// <summary>The gallery's summary and the command line checked before starting.</summary>
[Collection(ApplicationState.Name)]
public class FinishingTests
{
    [Fact]
    public void Videos_are_not_counted_as_screenshots()
    {
        var saved = Loc.Code;
        try
        {
            Loc.Initialize("en");
            Assert.Equal("2 screenshots", CaptureGallery.Describe(["a.png", "b.jpg"]));
            Assert.Equal("1 video", CaptureGallery.Describe(["a.mp4"]));
            Assert.Equal("2 screenshots, 3 videos", CaptureGallery.Describe(["a.png", "b.png", "c.mp4", "d.webm", "e.MP4"]));
            Assert.Equal("0 screenshots", CaptureGallery.Describe([]));
        }
        finally
        {
            Loc.Initialize(saved);
        }
    }

    [Fact]
    public void Unknown_capture_or_record_modes_are_errors()
    {
        Assert.Null(CommandLine.Error(["--capture", "region", "--delay", "3"]));
        Assert.Null(CommandLine.Error(["--capture", "Scrolling"]));
        Assert.Null(CommandLine.Error(["--record", "screen", "--duration", "10"]));
        Assert.Null(CommandLine.Error(["picture.png"]));
        Assert.NotNull(CommandLine.Error(["--capture", "regoin"]));
        Assert.NotNull(CommandLine.Error(["--record", "window"]));
        Assert.NotNull(CommandLine.Error(["--capture"]));
        Assert.Contains("regoin", CommandLine.Error(["--capture", "regoin"]));
    }
}
