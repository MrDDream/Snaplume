using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Snaplume.Core;
using Snaplume.Imaging;

namespace Snaplume.Editor;

/// <summary>
/// Brightness, contrast, black and white and negative of the image, or of an area of it, with a live preview of a
/// reduced copy. <see cref="Result"/> is applied by the editor as one undo step (see <see cref="EditorDocument.AdjustAsync"/>).
/// </summary>
public partial class AdjustDialog : Window
{
    /// <summary>Largest side of the copy the preview is drawn from.</summary>
    private const int PreviewSize = 520;

    private readonly PixelBuffer? _sample;
    /// <summary>The area in the pixels of <see cref="_sample"/>; null for the whole image.</summary>
    private readonly PixelRect? _sampleArea;
    private WriteableBitmap? _preview;
    private bool _syncing;

    /// <summary>The adjustment chosen, null when cancelled or when it changes nothing.</summary>
    public ImageAdjustment? Result { get; private set; }

    /// <summary>For the XAML previewer only.</summary>
    public AdjustDialog() => InitializeComponent();

    public AdjustDialog(EditorDocument document, PixelRect? area)
    {
        InitializeComponent();
        FlowDirection = Loc.IsRightToLeft ? FlowDirection.RightToLeft : FlowDirection.LeftToRight;
        var image = document.BaseImage.Pixels;
        double scale = Math.Min(1, (double)PreviewSize / Math.Max(image.Width, image.Height));
        int width = Math.Max(1, (int)Math.Round(image.Width * scale)), height = Math.Max(1, (int)Math.Round(image.Height * scale));
        try
        {
            _sample = scale < 1 ? ImageIO.Resize(image, width, height) : image;
        }
        catch (Exception ex)
        {
            // The adjustment stays possible without its preview.
            ErrorLog.Write("Aperçu des réglages", ex);
        }
        if (area is { } a)
        {
            _sampleArea = new PixelRect((int)Math.Floor(a.X * scale), (int)Math.Floor(a.Y * scale),
                Math.Max(1, (int)Math.Ceiling(a.Width * scale)), Math.Max(1, (int)Math.Ceiling(a.Height * scale)));
            AreaText.Text = Loc.T("Adjust.AreaNote", a.Width, a.Height);
        }
        else
        {
            AreaText.IsVisible = false;
        }

        BrightnessSlider.ValueChanged += (_, _) => Update();
        ContrastSlider.ValueChanged += (_, _) => Update();
        GrayscaleCheck.IsCheckedChanged += (_, _) => Update();
        InvertCheck.IsCheckedChanged += (_, _) => Update();
        ResetButton.Click += (_, _) => Show(ImageAdjustment.None);
        OkButton.Click += (_, _) =>
        {
            var chosen = Current;
            Result = chosen.IsNone ? null : chosen;
            Close();
        };
        CancelButton.Click += (_, _) => Close();
        Closed += (_, _) =>
        {
            PreviewImage.Source = null;
            _preview?.Dispose();
        };
        Opened += (_, _) => BrightnessSlider.Focus();
        Show(ImageAdjustment.None);
    }

    /// <summary>Shows the dialog; the adjustment chosen, or null.</summary>
    public async Task<ImageAdjustment?> ShowAsync(Window owner)
    {
        await ShowDialog(owner);
        return Result;
    }

    /// <summary>The adjustment set in the dialog.</summary>
    public ImageAdjustment Current => new()
    {
        Brightness = Math.Round(BrightnessSlider.Value),
        Contrast = Math.Round(ContrastSlider.Value),
        Grayscale = GrayscaleCheck.IsChecked == true,
        Invert = InvertCheck.IsChecked == true,
    };

    /// <summary>Sets the controls to <paramref name="adjustment"/>.</summary>
    public void Show(ImageAdjustment adjustment)
    {
        _syncing = true;
        BrightnessSlider.Value = adjustment.Brightness;
        ContrastSlider.Value = adjustment.Contrast;
        GrayscaleCheck.IsChecked = adjustment.Grayscale;
        InvertCheck.IsChecked = adjustment.Invert;
        _syncing = false;
        Update();
    }

    private void Update()
    {
        if (_syncing) return;
        var adjustment = Current;
        BrightnessText.Text = adjustment.Brightness.ToString("+0;-0;0", Loc.Culture);
        ContrastText.Text = adjustment.Contrast.ToString("+0;-0;0", Loc.Culture);
        ResetButton.IsEnabled = !adjustment.IsNone;
        if (_sample == null) return;
        var bitmap = AvaloniaImages.ToBitmap(adjustment.Apply(_sample, _sampleArea));
        PreviewImage.Source = bitmap;
        _preview?.Dispose();
        _preview = bitmap;
    }
}
