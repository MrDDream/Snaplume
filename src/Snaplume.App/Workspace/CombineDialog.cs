using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Snaplume.Core;
using Snaplume.Imaging;
using Snaplume.Ui;

namespace Snaplume.Workspace;

/// <summary>
/// "Combine": how the captures chosen in the gallery are put together (side by side or one under the other, the
/// space between them, their alignment, the background), with a preview and the size of the result.
/// </summary>
public sealed class CombineDialog : Window
{
    /// <summary>Largest side of the preview, in pixels of the reduced images.</summary>
    private const double PreviewSide = 460;

    private readonly IReadOnlyList<(int Width, int Height)> _sizes;
    /// <summary>The images reduced once, all by <see cref="_scale"/>: the preview is combined from them.</summary>
    private readonly List<PixelBuffer> _small;
    private readonly double _scale;

    private readonly RadioButton _horizontal = new() { GroupName = "CombineDirection", IsChecked = true, Margin = new Thickness(0, 0, 16, 0) };
    private readonly RadioButton _vertical = new() { GroupName = "CombineDirection" };
    private readonly Slider _spacing = new() { Minimum = 0, Maximum = 100, Value = 20, IsSnapToTickEnabled = true, TickFrequency = 1, Width = 200 };
    private readonly TextBlock _spacingText = new() { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(10, 0, 0, 0), MinWidth = 48 };
    private readonly ComboBox _align = new() { MinWidth = 200 };
    private readonly ComboBox _background = new() { MinWidth = 200 };
    private readonly Image _preview = new() { Stretch = Stretch.Uniform, Width = PreviewSide, Height = 260 };
    private readonly TextBlock _sizeText = new();
    private WriteableBitmap? _previewBitmap;

    /// <summary>The layout chosen; null when cancelled.</summary>
    public CombineLayout? Result { get; private set; }

    public CombineDialog(IReadOnlyList<PixelBuffer> images)
    {
        Title = Loc.T("Combine.Title");
        SizeToContent = SizeToContent.WidthAndHeight;
        CanResize = false;
        ShowInTaskbar = false;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        FlowDirection = Loc.IsRightToLeft ? FlowDirection.RightToLeft : FlowDirection.LeftToRight;

        _sizes = images.Select(i => (i.Width, i.Height)).ToList();
        long longest = Math.Max(_sizes.Sum(s => (long)s.Width), _sizes.Sum(s => (long)s.Height));
        _scale = Math.Min(1, PreviewSide / Math.Max(1, longest));
        _small = images.Select(i => _scale < 1
            ? ImageIO.Resize(i, Math.Max(1, (int)Math.Round(i.Width * _scale)), Math.Max(1, (int)Math.Round(i.Height * _scale)))
            : i).ToList();

        _horizontal.Content = Loc.T("Combine.Horizontal");
        _vertical.Content = Loc.T("Combine.Vertical");
        AutomationProperties.SetName(_spacing, Loc.T("Combine.Spacing"));
        AutomationProperties.SetName(_align, Loc.T("Combine.Align"));
        AutomationProperties.SetName(_background, Loc.T("Effects.Background"));
        AutomationProperties.SetName(_preview, Loc.T("Adjust.Preview"));
        _align.ItemsSource = new[] { Loc.T("Combine.Align.Start"), Loc.T("Combine.Align.Center"), Loc.T("Combine.Align.End") };
        _background.ItemsSource = new[] { Loc.T("Editor.Color.White"), Loc.T("Effects.Transparent"), Loc.T("Editor.Color.Black") };
        // The choices made last time.
        var settings = AppServices.Settings;
        _vertical.IsChecked = settings.CombineDirection == "vertical";
        _horizontal.IsChecked = !_vertical.IsChecked;
        _spacing.Value = Math.Clamp(settings.CombineSpacing, 0, 100);
        _align.SelectedIndex = Math.Max(0, Array.IndexOf(AlignIds, settings.CombineAlign));
        _background.SelectedIndex = Math.Max(0, Array.IndexOf(BackgroundIds, settings.CombineBackground));

        _horizontal.IsCheckedChanged += (_, _) => Update();
        _spacing.ValueChanged += (_, _) => Update();
        _align.SelectionChanged += (_, _) => Update();
        _background.SelectionChanged += (_, _) => Update();

        var ok = new Button { Content = Loc.T("Combine.Ok"), IsDefault = true, Padding = new Thickness(14, 4) };
        ok.Classes.Add("accent");
        ok.Click += (_, _) =>
        {
            Result = Current;
            Remember();
            Close();
        };
        var cancel = new Button { Content = Loc.T("Resize.Cancel"), IsCancel = true, Padding = new Thickness(14, 4) };
        cancel.Click += (_, _) => Close();

        TextBlock Label(string key) => new()
        {
            Text = Loc.T(key), FontWeight = FontWeight.SemiBold, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 12, 0),
        };
        var options = new Grid
        {
            ColumnDefinitions = new ColumnDefinitions("Auto,*"),
            RowDefinitions = new RowDefinitions("Auto,Auto,Auto,Auto"),
            RowSpacing = 8,
            Margin = new Thickness(0, 12, 0, 0),
        };
        void Row(int row, string key, Control control)
        {
            var label = Label(key);
            Grid.SetRow(label, row);
            Grid.SetRow(control, row);
            Grid.SetColumn(control, 1);
            options.Children.Add(label);
            options.Children.Add(control);
        }
        Row(0, "Combine.Direction", new WrapPanel { Children = { _horizontal, _vertical } });
        Row(1, "Combine.Spacing", new StackPanel { Orientation = Orientation.Horizontal, Children = { _spacing, _spacingText } });
        Row(2, "Combine.Align", _align);
        Row(3, "Effects.Background", _background);

        Content = new StackPanel
        {
            Margin = new Thickness(20, 16, 20, 18),
            Children =
            {
                new Border
                {
                    Child = _preview, Padding = new Thickness(6), CornerRadius = new CornerRadius(4),
                    [!Border.BackgroundProperty] = new Avalonia.Markup.Xaml.MarkupExtensions.DynamicResourceExtension("CanvasBrush"),
                },
                _sizeText,
                options,
                new StackPanel
                {
                    Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Spacing = 8,
                    Margin = new Thickness(0, 16, 0, 0), Children = { ok, cancel },
                },
            },
        };
        _sizeText.Margin = new Thickness(0, 6, 0, 0);
        _sizeText[!TextBlock.ForegroundProperty] = new Avalonia.Markup.Xaml.MarkupExtensions.DynamicResourceExtension("MutedTextBrush");
        Closed += (_, _) =>
        {
            _preview.Source = null;
            _previewBitmap?.Dispose();
        };
        Update();
    }

    /// <summary>The names in settings.json of the alignments and backgrounds, in the order of the lists.</summary>
    private static readonly string[] AlignIds = ["start", "center", "end"];
    private static readonly string[] BackgroundIds = ["white", "transparent", "black"];

    /// <summary>The choices are offered again next time.</summary>
    private void Remember()
    {
        var settings = AppServices.Settings;
        settings.CombineDirection = _vertical.IsChecked == true ? "vertical" : "horizontal";
        settings.CombineSpacing = (int)Math.Round(_spacing.Value);
        settings.CombineAlign = AlignIds[Math.Clamp(_align.SelectedIndex, 0, AlignIds.Length - 1)];
        settings.CombineBackground = BackgroundIds[Math.Clamp(_background.SelectedIndex, 0, BackgroundIds.Length - 1)];
        settings.TrySave();
    }

    /// <summary>Shows the dialog; the layout chosen, or null.</summary>
    public async Task<CombineLayout?> ShowAsync(Window owner)
    {
        await ShowDialog(owner);
        return Result;
    }

    /// <summary>The layout set in the dialog.</summary>
    public CombineLayout Current => new()
    {
        Direction = _vertical.IsChecked == true ? CombineDirection.Vertical : CombineDirection.Horizontal,
        Spacing = (int)Math.Round(_spacing.Value),
        Align = (CombineAlign)Math.Max(0, _align.SelectedIndex),
        Background = _background.SelectedIndex switch { 1 => Colors.Transparent, 2 => Colors.Black, _ => Colors.White },
    };

    private void Update()
    {
        var layout = Current;
        _spacingText.Text = Loc.T("Effects.Pixels", layout.Spacing);
        var (width, height, _) = ImageCombiner.Arrange(_sizes, layout);
        _sizeText.Text = Loc.T("Combine.Size", width, height);
        try
        {
            var preview = ImageCombiner.Combine(_small, layout with { Spacing = (int)Math.Round(layout.Spacing * _scale) });
            var bitmap = AvaloniaImages.ToBitmap(preview);
            _preview.Source = bitmap;
            _previewBitmap?.Dispose();
            _previewBitmap = bitmap;
        }
        catch (Exception ex)
        {
            ErrorLog.Write("Aperçu de la combinaison", ex);
        }
    }
}
