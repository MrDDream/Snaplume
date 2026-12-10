using PixelRect = Snaplume.Capturing.PixelRect;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.LogicalTree;
using Avalonia.Threading;
using Snaplume.Capturing;
using Snaplume.Core;
using Snaplume.Preferences;
using Xunit;

namespace Snaplume.Tests;

/// <summary>--output, --clipboard, --region and --format; the hotkeys page in cards.</summary>
[Collection(ApplicationState.Name)]
public class CommandLineCaptureTests
{
    [Fact]
    public void New_options_are_read()
    {
        using var folder = new TempFolder();
        var file = Path.Combine(folder.Path, "shot.jpg");
        var parsed = CommandLine.Parse(["--capture", "screen", "--output", file, "--format", "JPEG"]);
        Assert.Equal(CaptureKind.Screen, parsed.Capture);
        Assert.Equal(file, parsed.Output);
        Assert.Equal("jpg", parsed.Format);
        Assert.Equal(new CaptureTarget(folder.Path, "shot", ".jpg", false), parsed.Target);

        // A region alone is a region capture, without selection; copied only.
        parsed = CommandLine.Parse(["--region", "-10, 20, 300,200", "--clipboard"]);
        Assert.Equal(CaptureKind.Region, parsed.Capture);
        Assert.Equal(new PixelRect(-10, 20, 300, 200), parsed.Region);
        Assert.True(parsed.Clipboard);
        Assert.Equal(new CaptureTarget(null, null, null, true), parsed.Target);

        // Nothing asked: the workspace as before.
        Assert.Null(CommandLine.Parse(["--capture", "region"]).Target);
        Assert.Null(CommandLine.Error(["--capture", "region"]));
    }

    [Theory]
    [InlineData("0,0,800,600", true)]
    [InlineData("-1920, 0, 1920, 1080", true)]
    [InlineData("0,0,0,600", false)]
    [InlineData("0,0,800", false)]
    [InlineData("0,0,800,600,1", false)]
    [InlineData("a,0,800,600", false)]
    [InlineData("0,0,200000,600", false)]
    [InlineData("", false)]
    public void Regions_are_four_numbers(string text, bool valid) =>
        Assert.Equal(valid, CommandLine.ParseRegion(text) != null);

    [Fact]
    public void Wrong_combinations_are_refused()
    {
        try
        {
            Loc.Initialize("en");
            using var folder = new TempFolder();
            var png = Path.Combine(folder.Path, "a.png");
            Assert.Contains("--output", CommandLine.Error(["--capture", "screen", "--output"]));
            Assert.Contains("gif", CommandLine.Error(["--capture", "screen", "--format", "gif"]));
            Assert.Contains("1,2", CommandLine.Error(["--region", "1,2"]));
            Assert.Equal(Loc.T("Cli.Error.NotWithInterval"), CommandLine.Error(["--capture", "screen", "--interval", "5", "--output", png]));
            Assert.Equal(Loc.T("Cli.Error.NeedsCapture"), CommandLine.Error(["--capture", "text", "--clipboard"]));
            Assert.Equal(Loc.T("Cli.Error.NeedsCapture"), CommandLine.Error(["--output", png]));
            Assert.Equal(Loc.T("Cli.Error.RegionNeedsRegion"), CommandLine.Error(["--capture", "screen", "--region", "0,0,10,10"]));
            Assert.Equal(Loc.T("Cli.Error.ClipboardAndOutput"), CommandLine.Error(["--capture", "screen", "--clipboard", "--output", png]));
            Assert.Equal(Loc.T("Cli.Error.FormatMismatch", "a.png", "webp"), CommandLine.Error(["--capture", "screen", "--output", png, "--format", "webp"]));

            // Accepted: with or without the mode, a folder, the format matching the extension.
            Assert.Null(CommandLine.Error(["--capture", "region", "--region", "0,0,10,10", "--output", folder.Path + Path.DirectorySeparatorChar]));
            Assert.Null(CommandLine.Error(["--region", "0,0,10,10", "--clipboard"]));
            Assert.Null(CommandLine.Error(["--capture", "window", "--output", png, "--format", "png"]));
            Assert.Null(CommandLine.Error(["--capture", "scrolling", "--format", "webp"]));
        }
        finally
        {
            Loc.Initialize("fr");
        }
    }

    [Fact]
    public void Targets_are_a_folder_or_a_file()
    {
        using var folder = new TempFolder();
        // An existing folder, or a path ending with a separator: named by the template.
        Assert.Equal(new CaptureTarget(folder.Path, null, ".webp", false), CaptureTarget.Resolve(folder.Path, "webp", false));
        var missing = Path.Combine(folder.Path, "new");
        Assert.Equal(new CaptureTarget(missing, null, null, false), CaptureTarget.Resolve(missing + Path.DirectorySeparatorChar, null, false));
        // A file: its extension gives the format, or the format is added to its name.
        Assert.Equal(new CaptureTarget(folder.Path, "a", ".png", false), CaptureTarget.Resolve(Path.Combine(folder.Path, "a.PNG"), null, false));
        Assert.Equal(new CaptureTarget(folder.Path, "report.v2", ".jpg", false), CaptureTarget.Resolve(Path.Combine(folder.Path, "report.v2"), "jpeg", false));
        Assert.Equal(new CaptureTarget(folder.Path, "notes", null, false), CaptureTarget.Resolve(Path.Combine(folder.Path, "notes"), null, false));
    }

    [Fact]
    public void A_region_must_lie_on_the_screens()
    {
        PixelRect[] monitors = [new(0, 0, 1920, 1080), new(1920, 0, 1280, 1024)];
        Assert.True(CaptureTarget.FitsOn(new PixelRect(100, 100, 400, 300), monitors));
        Assert.True(CaptureTarget.FitsOn(new PixelRect(1800, 0, 300, 1000), monitors)); // across both
        Assert.False(CaptureTarget.FitsOn(new PixelRect(1800, 1000, 300, 50), monitors)); // under the second one
        Assert.False(CaptureTarget.FitsOn(new PixelRect(-10, 0, 100, 100), monitors));
        Assert.False(CaptureTarget.FitsOn(new PixelRect(5000, 5000, 10, 10), monitors));
    }

    [Fact]
    public void The_output_is_made_absolute_for_the_running_instance()
    {
        var args = CommandLine.WithFullPaths(["--capture", "screen", "--output", "shots", "--format", "png", "--region", "0,0,10,10"]);
        Assert.Equal(Path.GetFullPath("shots"), args[3]);
        Assert.Equal(["png", "0,0,10,10"], new[] { args[5], args[7] });
    }

    [AvaloniaFact]
    public void Hotkeys_are_in_cards_cleared_and_restored()
    {
        using var themes = new AppUiTests.Themes();
        var settings = new AppSettings { HotkeyRegion = "Ctrl+Shift+F1", HotkeyQr = "Ctrl+Alt+Q" };
        var window = new SettingsWindow(settings.Clone());
        try
        {
            window.Show();
            Dispatcher.UIThread.RunJobs();
            var page = window.FindControl<StackPanel>("HotkeysCard")!;
            var boxes = page.GetLogicalDescendants().OfType<HotkeyBox>().ToList();
            Assert.Equal(17, boxes.Count);
            // Every box sits in a row of a card, after one of the 4 headers.
            Assert.All(boxes, b => Assert.Contains("card", ((Control)b.Parent!.Parent!.Parent!.Parent!).Classes));
            Assert.Equal(4, page.Children.OfType<TextBlock>().Count(t => t.Classes.Contains("card-header")));

            // "Clear": greyed when empty.
            var qr = boxes.Single(b => b.Name == "QrHotkey");
            var clear = ((Panel)qr.Parent!).Children.OfType<Button>().Single();
            Assert.True(clear.IsEnabled);
            clear.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
            Assert.True(qr.Hotkey.IsEmpty);
            Assert.False(clear.IsEnabled);

            window.ResetHotkeysAsync(confirmed: true).GetAwaiter().GetResult();
            var defaults = new AppSettings();
            Assert.Equal(defaults.HotkeyRegion, boxes.Single(b => b.Name == "RegionHotkey").Hotkey.ToString());
            Assert.Equal(defaults.HotkeyScreen, boxes.Single(b => b.Name == "ScreenHotkey").Hotkey.ToString());
            Assert.True(qr.Hotkey.IsEmpty);
            Assert.False(clear.IsEnabled);
        }
        finally
        {
            window.Close();
        }
    }
}
