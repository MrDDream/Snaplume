using System.Diagnostics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using Snaplume.Capturing;
using Snaplume.Core;
using Snaplume.Platform;
using PixelRect = Snaplume.Capturing.PixelRect;

namespace Snaplume.Recording;

/// <summary>
/// The keys pressed during a recording, shown as small dark labels at the bottom of the recorded area
/// (<see cref="AppSettings.VideoKeystrokes"/>). Unlike the frame and the bar, the window is recorded with the video;
/// clicks go through it. It is hidden <see cref="KeystrokeFeed.Hold"/> after the last key.
/// </summary>
public sealed class KeystrokeOverlay : Window
{
    /// <summary>Physical pixels between the labels and the bottom of the area.</summary>
    private const int BottomGap = 48;

    private readonly PixelRect _area;
    private readonly KeystrokeMode _mode;
    private readonly KeystrokeTracker _tracker = new();
    private readonly KeystrokeFeed _feed = new();
    private readonly Func<TimeSpan> _clock;
    private readonly StackPanel _line;
    private readonly DispatcherTimer _timer;
    private IDisposable? _watch;
    private bool _closed;

    /// <param name="area">Recorded area, absolute physical pixels.</param>
    /// <param name="clock">The time (tests); a stopwatch started now by default.</param>
    public KeystrokeOverlay(PixelRect area, KeystrokeMode mode, Func<TimeSpan>? clock = null)
    {
        _area = area;
        _mode = mode;
        if (clock == null)
        {
            var watch = Stopwatch.StartNew();
            clock = () => watch.Elapsed;
        }
        _clock = clock;
        WindowDecorations = WindowDecorations.None;
        TransparencyLevelHint = new[] { WindowTransparencyLevel.Transparent };
        Background = Brushes.Transparent;
        CanResize = false;
        ShowInTaskbar = false;
        ShowActivated = false;
        Topmost = true;
        IsHitTestVisible = false;
        SizeToContent = SizeToContent.WidthAndHeight;
        WindowStartupLocation = WindowStartupLocation.Manual;
        FlowDirection = FlowDirection.LeftToRight; // keys read left to right in every language
        Title = Loc.T("Recording.KeysTitle");
        Position = new PixelPoint(area.X + area.Width / 2, area.Y + area.Height - BottomGap);
        _line = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 14 };
        Content = _line;
        _timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(100) };
        _timer.Tick += (_, _) => Refresh();
        Opened += (_, _) =>
        {
            FloatingBar.ApplyNativeStyles(this, clickThrough: true, excluded: false);
            Place();
        };
        SizeChanged += (_, _) => Place();
        Closed += (_, _) =>
        {
            _closed = true;
            _timer.Stop();
            StopWatching();
        };
    }

    /// <summary>The labels shown now, one text per keystroke ("Ctrl+Maj+S", "← ×3"), for the tests and screen readers.</summary>
    public IReadOnlyList<string> Shown => _feed.Visible(_clock())
        .Select(e => string.Join("+", e.Stroke.Labels) + (e.Count > 1 ? " " + e.CountLabel : "")).ToList();

    /// <summary>Watches the keyboard through the platform; false when it cannot (nothing is shown then).</summary>
    public bool Start(IKeystrokeSource source)
    {
        if (_mode == KeystrokeMode.Off) return false;
        _watch = source.Watch(input => Dispatcher.UIThread.Post(() => Receive(input)));
        return _watch != null;
    }

    /// <summary>A key pressed or released (called on the UI thread).</summary>
    public void Receive(KeyInput input)
    {
        if (_closed) return;
        if (_tracker.Handle(input) is not { } stroke || !stroke.ShowsIn(_mode)) return;
        _feed.Add(stroke, _clock());
        Refresh();
    }

    /// <summary>Shows the keystrokes of the moment, or hides the window once there are none.</summary>
    public void Refresh()
    {
        if (_closed) return;
        var entries = _feed.Visible(_clock());
        if (entries.Count == 0)
        {
            _timer.Stop();
            _line.Children.Clear();
            if (IsVisible) Hide();
            return;
        }
        _line.Children.Clear();
        foreach (var entry in entries) _line.Children.Add(EntryView(entry));
        if (!IsVisible) Show();
        if (!_timer.IsEnabled) _timer.Start();
    }

    private static Control EntryView(KeystrokeFeed.Entry entry)
    {
        var keys = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 4 };
        foreach (var label in entry.Stroke.Labels)
        {
            keys.Children.Add(new Border
            {
                Background = new SolidColorBrush(Color.FromArgb(0xE6, 0x1F, 0x1F, 0x1F)),
                BorderBrush = new SolidColorBrush(Color.FromArgb(0x80, 0xFF, 0xFF, 0xFF)),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(6),
                Padding = new Thickness(10, 4),
                MinWidth = 34,
                Child = new TextBlock
                {
                    Text = label,
                    Foreground = Brushes.White,
                    FontSize = 20,
                    FontWeight = FontWeight.SemiBold,
                    HorizontalAlignment = HorizontalAlignment.Center,
                },
            });
        }
        if (entry.Count > 1)
        {
            keys.Children.Add(new Border
            {
                Background = new SolidColorBrush(Color.FromArgb(0xE6, 0x1F, 0x1F, 0x1F)),
                CornerRadius = new CornerRadius(6),
                Padding = new Thickness(8, 4),
                Child = new TextBlock { Text = entry.CountLabel, Foreground = Brushes.White, FontSize = 18, VerticalAlignment = VerticalAlignment.Center },
            });
        }
        return keys;
    }

    /// <summary>Centered at the bottom of the area, inside it.</summary>
    private void Place()
    {
        if (!IsVisible) return;
        double scaling = RenderScaling > 0 ? RenderScaling : 1;
        int width = (int)Math.Ceiling(ClientSize.Width * scaling), height = (int)Math.Ceiling(ClientSize.Height * scaling);
        int margin = Math.Min(BottomGap, Math.Max(0, (_area.Height - height) / 2));
        Position = new PixelPoint(_area.X + (_area.Width - width) / 2, _area.Y + _area.Height - height - margin);
    }

    private void StopWatching()
    {
        var watch = _watch;
        _watch = null;
        try
        {
            watch?.Dispose();
        }
        catch (Exception ex)
        {
            ErrorLog.Write("Touches à l'écran", ex);
        }
    }

    /// <summary>Stops watching the keyboard and closes the window.</summary>
    public void Stop()
    {
        StopWatching();
        Close();
    }
}
