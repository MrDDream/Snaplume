using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform.Storage;
using Snaplume.Core;
using Snaplume.Editor;
using Snaplume.Imaging;
using Snaplume.Ui;

namespace Snaplume.Preferences;

/// <summary>
/// Settings › General › Watermark: a text or a picture drawn on new captures, its place, size, opacity, margin and
/// color, with a preview on a sample capture.
/// </summary>
public partial class SettingsWindow
{
    private static readonly (string Hex, string Key)[] WatermarkColors =
    [
        ("#FFFFFFFF", "Editor.Color.White"),
        ("#FF212121", "Editor.Color.Black"),
        ("#FF9CA3AF", "Effects.Gray"),
    ];

    /// <summary>The picture chosen (kept while the text is shown, so that switching back does not lose it).</summary>
    private string _watermarkImage = "";
    private bool _loadingWatermark;
    private WriteableBitmap? _watermarkPreview;

    private void LoadWatermark(AppSettings settings)
    {
        _loadingWatermark = true;
        WatermarkCheck.IsChecked = settings.WatermarkEnabled;
        WatermarkTextBox.Text = settings.WatermarkText;
        _watermarkImage = settings.WatermarkImage;
        WatermarkImageMode.IsChecked = !string.IsNullOrEmpty(_watermarkImage);
        WatermarkTextMode.IsChecked = string.IsNullOrEmpty(_watermarkImage);

        var positions = Enum.GetValues<WatermarkPosition>()
            .Select(p => new ChoiceItem(Watermark.PositionId(p), Loc.T("Settings.Watermark.Position." + p))).ToList();
        WatermarkPositionBox.ItemsSource = positions;
        WatermarkPositionBox.SelectedItem = positions.FirstOrDefault(p => Equals(p.Value, settings.WatermarkPosition)) ?? positions[0];
        var colors = WatermarkColors.Select(c => new ChoiceItem(c.Hex, Loc.T(c.Key))).ToList();
        // A color set by hand in the settings file is offered too.
        if (colors.All(c => !string.Equals((string)c.Value, settings.WatermarkColor, StringComparison.OrdinalIgnoreCase)))
            colors.Add(new ChoiceItem(settings.WatermarkColor, settings.WatermarkColor));
        WatermarkColorBox.ItemsSource = colors;
        WatermarkColorBox.SelectedItem = colors.First(c => string.Equals((string)c.Value, settings.WatermarkColor, StringComparison.OrdinalIgnoreCase));
        WatermarkSizeSlider.Value = settings.WatermarkSize;
        WatermarkOpacitySlider.Value = settings.WatermarkOpacity;
        WatermarkMarginSlider.Value = settings.WatermarkMargin;
        _loadingWatermark = false;

        WatermarkCheck.IsCheckedChanged += (_, _) => ShowWatermark();
        WatermarkTextMode.IsCheckedChanged += (_, _) => ShowWatermark();
        WatermarkTextBox.TextChanged += (_, _) => ShowWatermark();
        WatermarkPositionBox.SelectionChanged += (_, _) => ShowWatermark();
        WatermarkColorBox.SelectionChanged += (_, _) => ShowWatermark();
        WatermarkSizeSlider.ValueChanged += (_, _) => ShowWatermark();
        WatermarkOpacitySlider.ValueChanged += (_, _) => ShowWatermark();
        WatermarkMarginSlider.ValueChanged += (_, _) => ShowWatermark();
        WatermarkBrowseButton.Click += async (_, _) => await BrowseWatermarkAsync();
        Closed += (_, _) =>
        {
            WatermarkPreview.Source = null;
            _watermarkPreview?.Dispose();
        };
        ShowWatermark();
    }

    /// <summary>The settings of the card into <paramref name="settings"/>.</summary>
    private void SaveWatermark(AppSettings settings)
    {
        settings.WatermarkEnabled = WatermarkCheck.IsChecked == true;
        settings.WatermarkText = WatermarkTextBox.Text?.Trim() ?? "";
        settings.WatermarkImage = WatermarkImageMode.IsChecked == true ? _watermarkImage : "";
        settings.WatermarkPosition = (WatermarkPositionBox.SelectedItem as ChoiceItem)?.Value as string ?? "bottom-right";
        settings.WatermarkColor = (WatermarkColorBox.SelectedItem as ChoiceItem)?.Value as string ?? "#FFFFFFFF";
        settings.WatermarkSize = (int)Math.Round(WatermarkSizeSlider.Value);
        settings.WatermarkOpacity = (int)Math.Round(WatermarkOpacitySlider.Value);
        settings.WatermarkMargin = (int)Math.Round(WatermarkMarginSlider.Value);
    }

    private async Task BrowseWatermarkAsync()
    {
        try
        {
            var files = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
            {
                Title = Loc.T("Settings.Watermark.Image"),
                FileTypeFilter = [FilePickerFileTypes.ImageAll, FilePickerFileTypes.All],
            });
            if (files.Count == 0 || files[0].TryGetLocalPath() is not { } path) return;
            // Read once now: a file that is not an image is refused here, not at each capture.
            await Task.Run(() => ImageIO.Load(path));
            _watermarkImage = path;
            WatermarkImageMode.IsChecked = true;
            ShowWatermark();
        }
        catch (Exception ex)
        {
            ErrorLog.Write("Image du filigrane", ex);
            await Dialogs.ShowAsync(this, Loc.T("Settings.Watermark.ImageFailed", ex.Message), Loc.T("Settings.Title"), DialogButtons.Ok, DialogIcon.Warning);
        }
    }

    private static string Percent(Slider slider) => (Math.Round(slider.Value) / 100).ToString("P0", Loc.Culture);

    /// <summary>Shows the options that apply and draws the preview.</summary>
    private void ShowWatermark()
    {
        if (_loadingWatermark) return;
        bool enabled = WatermarkCheck.IsChecked == true, image = WatermarkImageMode.IsChecked == true;
        WatermarkOptions.IsEnabled = enabled;
        WatermarkTextBox.IsVisible = !image;
        WatermarkImagePanel.IsVisible = image;
        WatermarkColorBox.IsEnabled = !image;
        WatermarkImageText.Text = string.IsNullOrEmpty(_watermarkImage) ? Loc.T("Settings.Watermark.NoImage") : Path.GetFileName(_watermarkImage);
        WatermarkSizeText.Text = Percent(WatermarkSizeSlider);
        WatermarkOpacityText.Text = Percent(WatermarkOpacitySlider);
        WatermarkMarginText.Text = Percent(WatermarkMarginSlider);

        var settings = new AppSettings();
        SaveWatermark(settings);
        settings.WatermarkEnabled = true;
        try
        {
            var sample = WatermarkSample();
            var shown = settings.CurrentWatermark() is { } watermark ? WatermarkRenderer.Apply(sample, watermark) : sample;
            var bitmap = AvaloniaImages.ToBitmap(shown);
            WatermarkPreview.Source = bitmap;
            _watermarkPreview?.Dispose();
            _watermarkPreview = bitmap;
        }
        catch (Exception ex)
        {
            ErrorLog.Write("Aperçu du filigrane", ex);
        }
    }

    /// <summary>A light capture of a window, drawn once: a title bar, lines of text and a picture.</summary>
    private static PixelBuffer WatermarkSample()
    {
        return _sample ??= DrawSample();
    }

    private static PixelBuffer? _sample;

    private static PixelBuffer DrawSample()
    {
        const int width = 400, height = 260;
        var image = new PixelBuffer(width, height);
        void Fill(int x0, int y0, int w, int h, Color c)
        {
            for (int y = y0; y < y0 + h; y++)
            for (int x = x0; x < x0 + w; x++)
            {
                int i = (y * width + x) * 4;
                image.Pixels[i] = c.B;
                image.Pixels[i + 1] = c.G;
                image.Pixels[i + 2] = c.R;
                image.Pixels[i + 3] = 255;
            }
        }
        Fill(0, 0, width, height, Color.FromRgb(0xF3, 0xF4, 0xF6));
        Fill(0, 0, width, 28, Color.FromRgb(0x37, 0x41, 0x51));
        for (int line = 0; line < 5; line++) Fill(24, 52 + line * 22, 200 - line * 17 % 60, 9, Color.FromRgb(0x9C, 0xA3, 0xAF));
        Fill(240, 50, 136, 120, Color.FromRgb(0x38, 0xBD, 0xF8));
        Fill(240, 130, 136, 40, Color.FromRgb(0x0E, 0x74, 0x90));
        Fill(24, 190, 352, 46, Color.FromRgb(0xE5, 0xE7, 0xEB));
        return image;
    }
}
