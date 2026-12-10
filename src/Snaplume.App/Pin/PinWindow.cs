using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Snaplume.Capturing;
using Snaplume.Core;
using Snaplume.Imaging;
using PixelRect = Snaplume.Capturing.PixelRect;

namespace Snaplume.Pin;

/// <summary>
/// A capture pinned on the screen: borderless, above the other windows, moved by dragging it. Wheel: zoom (10 to 400 %),
/// Ctrl+wheel: opacity, 0: back to 100 %, Ctrl+C: copy, Escape: close; right click for the other actions.
/// </summary>
public sealed class PinWindow : Window
{
    private static readonly List<PinWindow> Pinned = new();

    private readonly PixelBuffer _pixels;
    private readonly Bitmap _bitmap;
    private readonly Image _image;
    private double _zoom = 1;

    /// <summary>Where messages go (none in tests, where the application is another one).</summary>
    private static Platform.ITray? Tray => (Avalonia.Application.Current as App)?.Tray;

    /// <summary>The captures pinned now.</summary>
    public static IReadOnlyList<PinWindow> All => Pinned;

    /// <summary>Raised when a pin opens or closes (the tray menu offers to close them all).</summary>
    public static event Action? CountChanged;

    /// <summary>The file of the capture; null for a capture copied to the clipboard only, until it is saved (<see cref="_save"/>).</summary>
    public string? FilePath { get; private set; }
    public double Zoom => _zoom;
    /// <summary>Saves a capture that has no file yet, giving its path (null if it failed: already said).</summary>
    private readonly Func<Task<string?>>? _save;

    private PinWindow(string? path, PixelBuffer pixels, Func<Task<string?>>? save = null)
    {
        FilePath = path;
        _save = save;
        _pixels = pixels;
        _bitmap = AvaloniaImages.ToBitmap(pixels);
        Title = path == null ? "Snaplume" : Loc.T("Pin.Title", Path.GetFileName(path));
        WindowDecorations = WindowDecorations.None;
        CanResize = false;
        Topmost = true;
        ShowInTaskbar = false;
        SizeToContent = SizeToContent.WidthAndHeight;
        WindowStartupLocation = WindowStartupLocation.Manual;
        FlowDirection = FlowDirection.LeftToRight;
        // Pixels of the capture stay sharp at 100 % and when enlarged.
        _image = new Image { Source = _bitmap, Stretch = Stretch.Fill };
        RenderOptions.SetBitmapInterpolationMode(_image, BitmapInterpolationMode.None);
        // A thin border tells the pin from the screen around it.
        Content = new Border
        {
            BorderThickness = new Thickness(BorderWidth),
            BorderBrush = new SolidColorBrush(Color.FromArgb(0xC0, 0x29, 0xB6, 0xF6)),
            Child = _image,
        };
        ContextMenu = BuildMenu();
        ApplyZoom();
        ScalingChanged += (_, _) => ApplyZoom();
        Closed += (_, _) =>
        {
            Pinned.Remove(this);
            _bitmap.Dispose();
            CountChanged?.Invoke();
        };
    }

    /// <summary>Width of the border around the image, in device-independent pixels.</summary>
    private const double BorderWidth = 1;

    /// <summary>Width of the border in physical pixels on the window's screen.</summary>
    internal int BorderPixels => (int)Math.Round(BorderWidth * RenderScaling);

    /// <summary><see cref="Open(string, PixelRect?)"/>, the file read in the background (a large image never stalls the caller).</summary>
    public static async Task<PinWindow?> OpenAsync(string path)
    {
        PixelBuffer pixels;
        try
        {
            pixels = await Task.Run(() => ImageIO.Load(path));
        }
        catch (Exception ex)
        {
            ErrorLog.Write("Épingler", ex);
            Tray?.ShowError(Loc.T("Pin.Failed"), ex.Message);
            return null;
        }
        return Open(path, pixels);
    }

    /// <summary>Pins an image file; null with a message when it cannot be read.</summary>
    /// <param name="area">Where the capture was taken (absolute physical pixels): the pin covers it exactly. Else near the mouse.</param>
    public static PinWindow? Open(string path, PixelRect? area = null)
    {
        PixelBuffer pixels;
        try
        {
            pixels = ImageIO.Load(path);
        }
        catch (Exception ex)
        {
            ErrorLog.Write("Épingler", ex);
            Tray?.ShowError(Loc.T("Pin.Failed"), ex.Message);
            return null;
        }
        return Open(path, pixels, area);
    }

    /// <summary>Pins an image (e.g. the capture being edited, with its annotations); <paramref name="path"/> is its file.</summary>
    public static PinWindow Open(string path, PixelBuffer pixels, PixelRect? area = null) => Show(new PinWindow(path, pixels), area);

    /// <summary>
    /// Pins a capture that has no file (copied to the clipboard only): <paramref name="save"/> gives it one when it is
    /// edited or shown in its folder.
    /// </summary>
    public static PinWindow OpenUnsaved(PixelBuffer pixels, PixelRect? area, Func<Task<string?>> save) =>
        Show(new PinWindow(null, pixels, save), area);

    private static PinWindow Show(PinWindow window, PixelRect? area)
    {
        if (area is { } at) window.Position = new PixelPoint(at.X, at.Y);
        else if (AppServices.HasPlatform && AppServices.Platform.Pointer.TryGetPosition(out int x, out int y))
            window.Position = new PixelPoint(x - 40, y - 40);
        Pinned.Add(window);
        window.Show();
        // The border goes around the image: the window starts that much higher and to the left, so that the image itself
        // lies exactly on the area captured (its width in pixels is known once the window is on its screen).
        if (area is { } covered) window.Position = new PixelPoint(covered.X - window.BorderPixels, covered.Y - window.BorderPixels);
        window.Activate();
        CountChanged?.Invoke();
        return window;
    }

    public static void CloseAll()
    {
        foreach (var window in Pinned.ToList()) window.Close();
    }

    /// <summary>The image at the zoom, pixel for pixel at 100 % whatever the scaling of the monitor.</summary>
    private void ApplyZoom()
    {
        double scaling = RenderScaling > 0 ? RenderScaling : 1;
        _image.Width = Math.Max(8, _pixels.Width * _zoom / scaling);
        _image.Height = Math.Max(8, _pixels.Height * _zoom / scaling);
    }

    public void SetZoom(double zoom)
    {
        _zoom = Math.Clamp(zoom, PinView.MinZoom, PinView.MaxZoom);
        ApplyZoom();
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        if (e.GetCurrentPoint(this).Properties.IsLeftButtonPressed)
        {
            if (e.ClickCount == 2)
            {
                Edit();
            }
            else
            {
                BeginMoveDrag(e);
            }
            e.Handled = true;
        }
    }

    protected override void OnPointerWheelChanged(PointerWheelEventArgs e)
    {
        base.OnPointerWheelChanged(e);
        int direction = Math.Sign(e.Delta.Y);
        if (e.KeyModifiers.HasFlag(KeyModifiers.Control)) Opacity = PinView.NextOpacity(Opacity, direction);
        else SetZoom(PinView.NextZoom(_zoom, direction));
        e.Handled = true;
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (e.Handled) return;
        var modifiers = e.KeyModifiers & ~KeyModifiers.Meta;
        switch (e.Key)
        {
            case Key.Escape:
                Close();
                break;
            case Key.C when modifiers == KeyModifiers.Control:
                _ = CopyAsync();
                break;
            case Key.D0 or Key.NumPad0 when modifiers == KeyModifiers.None:
                SetZoom(1);
                Opacity = 1;
                break;
            case Key.Add or Key.OemPlus when modifiers is KeyModifiers.None or KeyModifiers.Shift:
                SetZoom(PinView.NextZoom(_zoom, 1));
                break;
            case Key.Subtract or Key.OemMinus when modifiers == KeyModifiers.None:
                SetZoom(PinView.NextZoom(_zoom, -1));
                break;
            default:
                return;
        }
        e.Handled = true;
    }

    private ContextMenu BuildMenu()
    {
        MenuItem Item(string key, Action action, string? gesture = null)
        {
            var item = new MenuItem { Header = Loc.T(key) };
            if (gesture != null) item.InputGesture = KeyGesture.Parse(gesture);
            item.Click += (_, _) => action();
            return item;
        }

        return new ContextMenu
        {
            Items =
            {
                Item("Gallery.Menu.Copy", () => _ = CopyAsync(), "Ctrl+C"),
                Item("Gallery.Menu.Edit", Edit),
                Item("Gallery.Menu.ShowInFolder", ShowInFolder),
                Item("Pin.ActualSize", () =>
                {
                    SetZoom(1);
                    Opacity = 1;
                }, "0"),
                new Separator(),
                Item("Pin.Close", Close, "Escape"),
                Item("Pin.CloseAll", CloseAll),
            },
        };
    }

    private async Task CopyAsync()
    {
        try
        {
            if (!await ClipboardCopy.CopyAsync(App.Instance.Platform.Clipboard, _pixels))
                Tray?.ShowWarning("Snaplume", Loc.T("Pin.CopyFailed"));
        }
        catch (Exception ex)
        {
            ErrorLog.Write("Copie de la capture épinglée", ex);
            Tray?.ShowError(Loc.T("Pin.CopyFailed"), ex.Message);
        }
    }

    /// <summary>The file of the capture, saved first if it has none; null if that failed.</summary>
    private async Task<string?> FileAsync()
    {
        if (FilePath == null && _save != null && await _save() is { } saved)
        {
            FilePath = saved;
            Title = Loc.T("Pin.Title", Path.GetFileName(saved));
        }
        return FilePath;
    }

    private async void Edit()
    {
        if (await FileAsync() is { } path) App.Instance.OpenEditor(path);
    }

    private async void ShowInFolder()
    {
        try
        {
            if (await FileAsync() is { } path) FileOps.Reveal(path);
        }
        catch (Exception ex)
        {
            ErrorLog.Write("Épingler : afficher dans le dossier", ex);
            App.Instance.Tray?.ShowWarning(Loc.T("Workspace.OpenFolderFailed"), ex.Message);
        }
    }
}
