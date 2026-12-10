using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Snaplume.Core;
using Snaplume.Imaging;

namespace Snaplume.Workspace;

/// <summary>
/// "Convert": another format and/or a smaller size for the images chosen in the gallery, written as new files next to
/// them (see <see cref="BatchConvert"/>), with a progress bar and Cancel.
/// </summary>
public sealed class BatchDialog : Window
{
    private readonly IReadOnlyList<string> _paths;
    private readonly ComboBox _format = new() { MinWidth = 220 };
    private readonly RadioButton _noResize = new() { GroupName = "BatchResize", IsChecked = true };
    private readonly RadioButton _percent = new() { GroupName = "BatchResize" };
    private readonly RadioButton _maxWidth = new() { GroupName = "BatchResize" };
    private readonly NumericUpDown _percentValue = new() { Minimum = 1, Maximum = 99, Value = 50, Increment = 5, FormatString = "0", Width = 120 };
    private readonly NumericUpDown _widthValue = new() { Minimum = 16, Maximum = 20000, Value = 1280, Increment = 10, FormatString = "0", Width = 120 };
    private readonly ProgressBar _progress = new() { Minimum = 0, IsVisible = false, Margin = new Thickness(0, 14, 0, 0) };
    private readonly TextBlock _status = new() { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 8, 0, 0) };
    private readonly Button _ok = new() { IsDefault = true, Padding = new Thickness(14, 4) };
    private readonly Button _cancel = new() { IsCancel = true, Padding = new Thickness(14, 4) };
    private CancellationTokenSource? _running;

    /// <summary>What was done; null when the dialog was closed before converting.</summary>
    public BatchResult? Result { get; private set; }

    public BatchDialog(IReadOnlyList<string> paths)
    {
        _paths = paths;
        Title = Loc.T("Batch.Title");
        Width = 440;
        SizeToContent = SizeToContent.Height;
        CanResize = false;
        ShowInTaskbar = false;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        FlowDirection = Loc.IsRightToLeft ? FlowDirection.RightToLeft : FlowDirection.LeftToRight;

        _format.ItemsSource = new[]
        {
            Loc.T("Batch.Format.Keep"), Loc.T("Settings.General.FormatPng"), Loc.T("Settings.General.FormatJpeg"), Loc.T("Settings.General.FormatWebp"),
        };
        // The choices made last time.
        var settings = AppServices.Settings;
        _format.SelectedIndex = Math.Max(0, Array.IndexOf(FormatIds, settings.BatchFormat));
        _percent.IsChecked = settings.BatchResize == "percent";
        _maxWidth.IsChecked = settings.BatchResize == "maxwidth";
        _noResize.IsChecked = _percent.IsChecked != true && _maxWidth.IsChecked != true;
        _percentValue.Value = Math.Clamp(settings.BatchPercent, 1, 99);
        _widthValue.Value = Math.Clamp(settings.BatchMaxWidth, 16, 20000);
        AutomationProperties.SetName(_format, Loc.T("Batch.Format"));
        _noResize.Content = Loc.T("Batch.Resize.None");
        _percent.Content = Loc.T("Batch.Resize.Percent");
        _maxWidth.Content = Loc.T("Batch.Resize.MaxWidth");
        AutomationProperties.SetName(_percentValue, Loc.T("Batch.Resize.Percent"));
        AutomationProperties.SetName(_widthValue, Loc.T("Batch.Resize.MaxWidth"));
        _ok.Content = Loc.T("Batch.Ok");
        _ok.Classes.Add("accent");
        _cancel.Content = Loc.T("Resize.Cancel");
        _ok.Click += async (_, _) => await RunAsync();
        _cancel.Click += (_, _) =>
        {
            if (_running != null) _running.Cancel();
            else Close();
        };
        // Closing the window stops the conversion (the files done are kept), and closes it once the current file is done.
        Closing += (_, e) =>
        {
            if (_running == null) return;
            _running.Cancel();
            e.Cancel = true;
        };
        foreach (var control in new Control[] { _format, _noResize, _percent, _maxWidth }) control.PropertyChanged += (_, e) =>
        {
            if (e.Property == ComboBox.SelectedIndexProperty || e.Property == RadioButton.IsCheckedProperty) Update();
        };

        int images = paths.Count(ImageIO.IsImage);
        var resize = new StackPanel
        {
            Spacing = 6,
            Children =
            {
                _noResize,
                new StackPanel { Orientation = Orientation.Horizontal, Spacing = 10, Children = { _percent, _percentValue } },
                new StackPanel { Orientation = Orientation.Horizontal, Spacing = 10, Children = { _maxWidth, _widthValue } },
            },
        };
        TextBlock Header(string key) => new() { Text = Loc.T(key), FontWeight = FontWeight.SemiBold, Margin = new Thickness(0, 12, 0, 6) };
        var muted = new Avalonia.Markup.Xaml.MarkupExtensions.DynamicResourceExtension("MutedTextBrush");
        var count = new TextBlock { Text = Loc.Plural(images, "Batch.Count.One", "Batch.Count.Many"), [!TextBlock.ForegroundProperty] = muted };
        var note = new TextBlock { Text = Loc.T("Batch.Note"), TextWrapping = TextWrapping.Wrap, FontSize = 11.5, Margin = new Thickness(0, 12, 0, 0) };
        note[!TextBlock.ForegroundProperty] = muted;
        Content = new StackPanel
        {
            Margin = new Thickness(20, 16, 20, 18),
            Children =
            {
                count,
                Header("Batch.Format"), _format,
                Header("Batch.Resize"), resize,
                note, _progress, _status,
                new StackPanel
                {
                    Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Spacing = 8,
                    Margin = new Thickness(0, 16, 0, 0), Children = { _ok, _cancel },
                },
            },
        };
        Update();
    }

    /// <summary>The names in settings.json of the formats, in the order of the list.</summary>
    private static readonly string[] FormatIds = ["keep", "png", "jpeg", "webp"];

    /// <summary>The choices are offered again next time.</summary>
    private void Remember()
    {
        var settings = AppServices.Settings;
        settings.BatchFormat = FormatIds[Math.Clamp(_format.SelectedIndex, 0, FormatIds.Length - 1)];
        settings.BatchResize = _percent.IsChecked == true ? "percent" : _maxWidth.IsChecked == true ? "maxwidth" : "none";
        settings.BatchPercent = (int)(_percentValue.Value ?? 50);
        settings.BatchMaxWidth = (int)(_widthValue.Value ?? 1280);
        settings.TrySave();
    }

    /// <summary>Shows the dialog; what was converted, or null.</summary>
    public async Task<BatchResult?> ShowAsync(Window owner)
    {
        await ShowDialog(owner);
        return Result;
    }

    /// <summary>The options set in the dialog.</summary>
    public BatchOptions Current
    {
        get
        {
            var settings = AppServices.Settings;
            var resize = _percent.IsChecked == true ? BatchResize.Percent : _maxWidth.IsChecked == true ? BatchResize.MaxWidth : BatchResize.None;
            return new BatchOptions
            {
                Format = (BatchFormat)Math.Max(0, _format.SelectedIndex),
                Resize = resize,
                Value = (int)(resize == BatchResize.Percent ? _percentValue.Value ?? 50 : _widthValue.Value ?? 1280),
                JpegQuality = settings.JpegQuality,
                WebpQuality = settings.WebpQuality,
            };
        }
    }

    private void Update()
    {
        _percentValue.IsEnabled = _percent.IsChecked == true;
        _widthValue.IsEnabled = _maxWidth.IsChecked == true;
        _ok.IsEnabled = _running == null && Current.DoesSomething && _paths.Any(ImageIO.IsImage);
    }

    private async Task RunAsync()
    {
        if (_running != null) return;
        var options = Current;
        if (!options.DoesSomething) return;
        Remember();
        var running = new CancellationTokenSource();
        _running = running;
        _ok.IsEnabled = false;
        foreach (var control in new Control[] { _format, _noResize, _percent, _maxWidth, _percentValue, _widthValue }) control.IsEnabled = false;
        _progress.Maximum = _paths.Count;
        _progress.Value = 0;
        _progress.IsVisible = true;
        var progress = new Progress<int>(done =>
        {
            _progress.Value = done;
            _status.Text = Loc.T("Batch.Progress", done, _paths.Count);
        });
        try
        {
            Result = await Task.Run(() => BatchConvert.Run(_paths, options, progress, running.Token));
        }
        catch (Exception ex)
        {
            ErrorLog.Write("Conversion par lot", ex);
            Result = new BatchResult(Array.Empty<string>(), 0, _paths.Count, false);
        }
        finally
        {
            _running = null;
        }
        Close();
    }
}
