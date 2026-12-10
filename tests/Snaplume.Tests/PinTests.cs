using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Snaplume.Capturing;
using Snaplume.Core;
using Snaplume.Imaging;
using Snaplume.Pin;
using Snaplume.Platform;
using Snaplume.Ui;
using static Snaplume.Tests.TestImages;

namespace Snaplume.Tests;

/// <summary>Captures pinned on the screen, and the notification with buttons.</summary>
[Collection(ApplicationState.Name)]
public class PinTests
{
    [Fact]
    public void Zoom_steps_stop_at_actual_size_and_stay_in_range()
    {
        Assert.Equal(1.1, PinView.NextZoom(1, +1));
        Assert.Equal(Math.Round(1 / 1.1, 4), PinView.NextZoom(1, -1));
        // Crossing 100 %, the zoom stops there.
        Assert.Equal(1, PinView.NextZoom(0.95, +1));
        Assert.Equal(1, PinView.NextZoom(1.05, -1));
        Assert.Equal(PinView.MaxZoom, PinView.NextZoom(3.9, +1));
        Assert.Equal(PinView.MinZoom, PinView.NextZoom(0.105, -1));
        Assert.Equal(2, PinView.NextZoom(2, 0));

        Assert.Equal(0.9, PinView.NextOpacity(1, -1));
        Assert.Equal(1, PinView.NextOpacity(1, +1));
        Assert.Equal(PinView.MinOpacity, PinView.NextOpacity(0.25, -1));
    }

    [Fact]
    public void Settings_and_command_line()
    {
        Assert.Equal("", new AppSettings().HotkeyPin);
        Assert.Equal("auto", new AppSettings().CaptureNotification);
        var settings = new AppSettings { CaptureNotification = "ALWAYS", HotkeyPin = null! };
        settings.Sanitize();
        Assert.Equal(("always", ""), (settings.CaptureNotification, settings.HotkeyPin));
        settings.CaptureNotification = "sometimes";
        settings.Sanitize();
        Assert.Equal("auto", settings.CaptureNotification);

        Assert.True(CommandLine.Parse(["--capture", "pin", "--exit"]).Pin);
        Assert.False(CommandLine.Parse(["--capture", "region"]).Pin);
    }

    [AvaloniaFact]
    public void A_pinned_capture_is_shown_pixel_for_pixel_and_zooms()
    {
        using var folder = new TempFolder();
        var path = folder.File("capture.png");
        ImageIO.Save(Solid(120, 80, Colors.Teal), path);
        var pin = PinWindow.Open(path, new PixelRect(30, 40, 120, 80))!;
        try
        {
            Dispatcher.UIThread.RunJobs();
            Assert.Contains(pin, PinWindow.All);
            Assert.True(pin.Topmost);
            // The image itself, inside the border, lies on the area captured.
            Assert.Equal(new Avalonia.PixelPoint(29, 39), pin.Position);
            var image = pin.GetVisualDescendants().OfType<Image>().Single();
            Assert.Equal((120.0, 80.0), (image.Width, image.Height));

            pin.SetZoom(2);
            Assert.Equal((240.0, 160.0), (image.Width, image.Height));
            pin.Opacity = 0.5;
            Press(pin, Key.D0);
            Assert.Equal((1.0, 1.0), (pin.Zoom, pin.Opacity));

            Press(pin, Key.Escape);
            Dispatcher.UIThread.RunJobs();
            Assert.DoesNotContain(pin, PinWindow.All);
        }
        finally
        {
            PinWindow.CloseAll();
        }
    }

    [AvaloniaFact]
    public void Close_all_closes_every_pin_and_an_unreadable_file_is_not_pinned()
    {
        using var folder = new TempFolder();
        var path = folder.File("capture.png");
        ImageIO.Save(Solid(20, 20, Colors.Red), path);
        int changes = 0;
        void Count() => changes++;
        PinWindow.CountChanged += Count;
        try
        {
            PinWindow.Open(path);
            PinWindow.Open(path);
            Assert.Equal(2, PinWindow.All.Count);
            PinWindow.CloseAll();
            Dispatcher.UIThread.RunJobs();
            Assert.Empty(PinWindow.All);
            Assert.Equal(4, changes);

            File.WriteAllText(folder.File("broken.png"), "not an image");
            Assert.Null(PinWindow.Open(folder.File("broken.png")));
            Assert.Empty(PinWindow.All);
        }
        finally
        {
            PinWindow.CountChanged -= Count;
            PinWindow.CloseAll();
        }
    }

    [AvaloniaFact]
    public async Task A_file_pinned_from_the_gallery_is_read_in_the_background()
    {
        using var folder = new TempFolder();
        var path = folder.File("capture.png");
        ImageIO.Save(Solid(30, 20, Colors.Blue), path);
        File.WriteAllText(folder.File("broken.png"), "not an image");
        try
        {
            var pin = await PinWindow.OpenAsync(path);
            Assert.NotNull(pin);
            Assert.Single(PinWindow.All);
            Assert.Null(await PinWindow.OpenAsync(folder.File("broken.png")));
            Assert.Single(PinWindow.All);
        }
        finally
        {
            PinWindow.CloseAll();
        }
    }

    [AvaloniaFact]
    public void The_toast_runs_its_buttons_then_closes()
    {
        string? ran = null;
        var toast = CaptureToast.Show("Capture saved", "capture.png", Solid(400, 300, Colors.Navy),
            [new NotificationAction("Edit", () => ran = "edit"), new NotificationAction("Pin", () => ran = "pin")], () => ran = "body");
        Dispatcher.UIThread.RunJobs();
        Assert.True(toast.IsVisible);
        Assert.False(toast.ShowActivated);
        // The thumbnail is small, whatever the size of the capture.
        var thumbnail = toast.GetVisualDescendants().OfType<Image>().Single();
        Assert.True(thumbnail.Source!.Size.Width <= 192);
        var pinButton = toast.GetVisualDescendants().OfType<Button>().Single(b => (b.Content as string) == "Pin");
        pinButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Dispatcher.UIThread.RunJobs();
        Assert.Equal("pin", ran);
        Assert.False(toast.IsVisible);

        // A second one takes the place of the first.
        var first = CaptureToast.Show("A", "a", null, [], null);
        var second = CaptureToast.Show("B", "b", null, [], null);
        Dispatcher.UIThread.RunJobs();
        Assert.False(first.IsVisible);
        Assert.True(second.IsVisible);
        second.Close();
    }

    [AvaloniaFact]
    public void The_toast_can_be_used_with_the_keyboard()
    {
        var toast = CaptureToast.Show("Capture saved", "capture.png", null, [new NotificationAction("Edit", () => { })], null);
        Dispatcher.UIThread.RunJobs();
        Assert.Equal("Capture saved. capture.png", Avalonia.Automation.AutomationProperties.GetName(toast));
        Assert.True(toast.ClosesSoon);
        // Activated (clicked or reached with Alt+Tab): it stays, its first button has the focus, Escape closes it.
        toast.Activate();
        Dispatcher.UIThread.RunJobs();
        Assert.False(toast.ClosesSoon);
        Assert.Equal("Edit", (toast.FocusManager?.GetFocusedElement() as Button)?.Content);
        Press(toast, Key.Escape);
        Dispatcher.UIThread.RunJobs();
        Assert.False(toast.IsVisible);
    }

    private static void Press(Window window, Key key) =>
        window.RaiseEvent(new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = key, Source = window });
}
