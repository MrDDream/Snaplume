using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Markup.Xaml.MarkupExtensions;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using Snaplume.Core;
using Snaplume.Imaging;
using Snaplume.Platform;

namespace Snaplume.Ui;

/// <summary>
/// A small notification of Snaplume in the corner of the screen, with buttons: where the system's notifications have
/// none (Windows, some Linux desktops). It closes by itself after a while, unless the mouse is over it.
/// </summary>
public sealed class CaptureToast : Window
{
    private static readonly TimeSpan Lifetime = TimeSpan.FromSeconds(8);
    private static CaptureToast? _current;

    private readonly DispatcherTimer _timer;
    private readonly Bitmap? _thumbnail;
    private readonly Button? _firstButton;

    /// <summary>The timer that closes it is running (for the tests).</summary>
    public bool ClosesSoon => _timer.IsEnabled;

    private CaptureToast(string title, string text, PixelBuffer? image, IReadOnlyList<NotificationAction> actions, Action? onClick)
    {
        Title = title;
        WindowDecorations = WindowDecorations.None;
        CanResize = false;
        Topmost = true;
        ShowInTaskbar = false;
        ShowActivated = false;
        SizeToContent = SizeToContent.WidthAndHeight;
        WindowStartupLocation = WindowStartupLocation.Manual;
        FlowDirection = Loc.IsRightToLeft ? FlowDirection.RightToLeft : FlowDirection.LeftToRight;
        Background = Brushes.Transparent;

        var body = new StackPanel { Spacing = 4, MaxWidth = 300, VerticalAlignment = VerticalAlignment.Center };
        body.Children.Add(new TextBlock { Text = title, FontWeight = FontWeight.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis });
        var message = new TextBlock { Text = text, TextWrapping = TextWrapping.Wrap, FontSize = 12, MaxLines = 3 };
        message.Classes.Add("muted");
        // Screen readers announce it as it appears (the toast itself does not take the focus from the user's work).
        Avalonia.Automation.AutomationProperties.SetLiveSetting(message, Avalonia.Automation.AutomationLiveSetting.Assertive);
        Avalonia.Automation.AutomationProperties.SetName(this, title + ". " + text);
        body.Children.Add(message);
        var buttons = new WrapPanel { Margin = new Thickness(-4, 6, 0, 0) };
        foreach (var action in actions)
        {
            var button = new Button { Content = action.Label, Padding = new Thickness(8, 3), Margin = new Thickness(0, 0, 4, 0), FontSize = 12 };
            button.Classes.Add("flat");
            button.Click += (_, e) =>
            {
                e.Handled = true;
                Close();
                Run(action.Run);
            };
            buttons.Children.Add(button);
            _firstButton ??= button;
        }
        body.Children.Add(buttons);

        var row = new DockPanel();
        if (image != null)
        {
            _thumbnail = AvaloniaImages.ToBitmap(image);
            var picture = new Image { Source = _thumbnail, Width = 96, Height = 64, Stretch = Stretch.Uniform, VerticalAlignment = VerticalAlignment.Top };
            DockPanel.SetDock(picture, Dock.Left);
            picture.Margin = new Thickness(0, 2, 12, 0);
            row.Children.Add(picture);
        }
        var close = new Button { Content = "✕", Padding = new Thickness(6, 0), FontSize = 11, VerticalAlignment = VerticalAlignment.Top };
        close.Classes.Add("flat");
        ToolTip.SetTip(close, Loc.T("Notify.Close"));
        Avalonia.Automation.AutomationProperties.SetName(close, Loc.T("Notify.Close"));
        close.Click += (_, e) =>
        {
            e.Handled = true;
            Close();
        };
        DockPanel.SetDock(close, Dock.Right);
        row.Children.Add(close);
        row.Children.Add(body);

        var frame = new Border
        {
            Padding = new Thickness(12),
            CornerRadius = new CornerRadius(8),
            BorderThickness = new Thickness(1),
            Child = row,
            Cursor = onClick != null ? new Cursor(StandardCursorType.Hand) : null,
        };
        frame[!Border.BackgroundProperty] = new DynamicResourceExtension("WindowBrush");
        frame[!Border.BorderBrushProperty] = new DynamicResourceExtension("LineBrush");
        frame.PointerPressed += (_, e) =>
        {
            if (onClick == null || !e.GetCurrentPoint(frame).Properties.IsLeftButtonPressed) return;
            Close();
            Run(onClick);
        };
        // Tab goes round its buttons once the toast is activated (clicked, or reached with Alt+Tab).
        KeyboardNavigation.SetTabNavigation(frame, KeyboardNavigationMode.Cycle);
        Content = frame;

        _timer = new DispatcherTimer { Interval = Lifetime };
        _timer.Tick += (_, _) => Close();
        // It stays while the mouse is over it or while it has the keyboard, then closes after the usual delay.
        PointerEntered += (_, _) => _timer.Stop();
        PointerExited += (_, _) =>
        {
            if (!IsActive) _timer.Start();
        };
        Activated += (_, _) =>
        {
            _timer.Stop();
            (_firstButton ?? (Control)close).Focus(NavigationMethod.Tab);
        };
        Deactivated += (_, _) =>
        {
            if (!IsPointerOver) _timer.Start();
        };
        KeyDown += (_, e) =>
        {
            if (e.Key != Key.Escape) return;
            e.Handled = true;
            Close();
        };
        Opened += (_, _) =>
        {
            PlaceInCorner();
            _timer.Start();
        };
        Closed += (_, _) =>
        {
            _timer.Stop();
            _thumbnail?.Dispose();
            if (_current == this) _current = null;
        };
    }

    /// <summary>Shows the notification, in place of the one on screen.</summary>
    /// <param name="image">The capture, reduced to a thumbnail here.</param>
    public static CaptureToast Show(string title, string text, PixelBuffer? image, IReadOnlyList<NotificationAction> actions, Action? onClick)
    {
        _current?.Close();
        PixelBuffer? thumbnail = null;
        if (image != null)
        {
            double scale = Math.Min(1, Math.Min(192.0 / image.Width, 128.0 / image.Height));
            thumbnail = scale < 1
                ? ImageIO.Resize(image, Math.Max(1, (int)Math.Round(image.Width * scale)), Math.Max(1, (int)Math.Round(image.Height * scale)))
                : image;
        }
        var toast = new CaptureToast(title, text, thumbnail, actions, onClick);
        _current = toast;
        toast.Show();
        return toast;
    }

    /// <summary>Bottom right of the working area (left in right-to-left languages), above the taskbar.</summary>
    private void PlaceInCorner()
    {
        var screen = Screens.Primary ?? Screens.All.FirstOrDefault();
        if (screen == null) return;
        var area = screen.WorkingArea;
        double scaling = screen.Scaling > 0 ? screen.Scaling : 1;
        int width = (int)Math.Ceiling(Bounds.Width * scaling), height = (int)Math.Ceiling(Bounds.Height * scaling);
        int margin = (int)(16 * scaling);
        int x = Loc.IsRightToLeft ? area.X + margin : area.Right - width - margin;
        Position = new PixelPoint(x, area.Bottom - height - margin);
    }

    private static void Run(Action action)
    {
        try
        {
            action();
        }
        catch (Exception ex)
        {
            ErrorLog.Write("Action d'une notification", ex);
        }
    }
}
