using System.Buffers.Binary;
using Snaplume.Capturing;
using Snaplume.Core;
using Snaplume.Imaging;
using Snaplume.Platform;
using Snaplume.Platform.Linux.Shell;
using Snaplume.Platform.Linux.Wayland;

namespace Snaplume.Tests;

/// <summary>Capture sound and "capture the window" where the system picks it (Wayland portal).</summary>
public class CaptureSoundTests
{
    [Fact]
    public void Shutter_sound_is_a_short_valid_wave()
    {
        var wave = ShutterSound.Wave;
        Assert.Same(wave, ShutterSound.Wave);
        Assert.Equal("RIFF"u8.ToArray(), wave[..4]);
        Assert.Equal("WAVE"u8.ToArray(), wave[8..12]);
        Assert.Equal(wave.Length - 8, BinaryPrimitives.ReadInt32LittleEndian(wave.AsSpan(4)));
        Assert.Equal(1, BinaryPrimitives.ReadInt16LittleEndian(wave.AsSpan(20)));
        Assert.Equal(ShutterSound.SampleRate, BinaryPrimitives.ReadInt32LittleEndian(wave.AsSpan(24)));
        int data = BinaryPrimitives.ReadInt32LittleEndian(wave.AsSpan(40));
        Assert.Equal(wave.Length - 44, data);
        double seconds = data / 2.0 / ShutterSound.SampleRate;
        Assert.InRange(seconds, 0.1, 0.3);
        // Not silence, and it fades out.
        short Sample(int i) => BinaryPrimitives.ReadInt16LittleEndian(wave.AsSpan(44 + i * 2));
        Assert.Contains(Enumerable.Range(0, 200), i => Math.Abs((int)Sample(i)) > 1000);
        Assert.Equal(0, Sample(data / 2 - 1));
    }

    [Fact]
    public void Linux_sound_command_is_looked_up_without_failing()
    {
        var command = LinuxSound.FindCommand();
        if (command is { } found) Assert.False(string.IsNullOrEmpty(found.Program));
        // Playing never throws, whatever the machine has.
        new LinuxSound().PlayCaptureSound();
    }

    [Fact]
    public void Capture_sound_is_off_by_default() => Assert.False(new AppSettings().CaptureSound);

    [Fact]
    public void Window_capture_is_offered_with_the_active_window_or_an_interactive_capture()
    {
        Assert.True(App.CanCaptureWindow(new FakePlatform(PlatformFeatures.ActiveWindow, new PlainScreen())));
        Assert.False(App.CanCaptureWindow(new FakePlatform(PlatformFeatures.None, new PlainScreen())));
        Assert.True(App.CanCaptureWindow(new FakePlatform(PlatformFeatures.None, new WaylandScreenCapture(null))));
        Assert.Same(SilentSound.Instance, ((IPlatform)new FakePlatform(PlatformFeatures.None, new PlainScreen())).Sound);
    }

    private sealed class PlainScreen : IScreenCapture
    {
        public IReadOnlyList<MonitorInfo> Monitors => [];
        public Task<DesktopImage> CaptureDesktopAsync(bool includeCursor, CancellationToken cancel = default) => throw new NotSupportedException();
        public IScreenGrabber CreateGrabber(PixelRect area) => throw new NotSupportedException();
    }

    private sealed class FakePlatform(PlatformFeatures features, IScreenCapture screen) : IPlatform
    {
        public string Id => "test";
        public PlatformFeatures Features => features;
        public IScreenCapture Screen => screen;
        public IWindowLocator Windows => throw new NotSupportedException();
        public IPointerControl Pointer => throw new NotSupportedException();
        public IGlobalHotkeys Hotkeys => throw new NotSupportedException();
        public IScreenRecorderFactory Recorder => throw new NotSupportedException();
        public IVideoTools Video => throw new NotSupportedException();
        public IOcrEngine Ocr => throw new NotSupportedException();
        public IDesktopShell Shell => throw new NotSupportedException();
        public IImageClipboard Clipboard => throw new NotSupportedException();
        public INativeWindows NativeWindows => throw new NotSupportedException();
        public ISingleInstance SingleInstance => throw new NotSupportedException();
        public IUpdateInstaller Updates => throw new NotSupportedException();
        public ITray CreateTray(string tooltip) => throw new NotSupportedException();
    }
}
