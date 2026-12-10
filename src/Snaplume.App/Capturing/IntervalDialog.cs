using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Snaplume.Core;

namespace Snaplume.Capturing;

/// <summary>
/// "Interval capture...": what to capture, every how many seconds, how many times. The values are those of the last
/// series (<see cref="AppSettings.IntervalSeconds"/>...), saved when it starts.
/// </summary>
public sealed class IntervalDialog : Window
{
    private readonly ComboBox _mode = new() { MinWidth = 220 };
    private readonly NumericUpDown _seconds = new()
    {
        Minimum = IntervalSeries.MinInterval, Maximum = IntervalSeries.MaxInterval, Increment = 1, FormatString = "0",
    };
    private readonly NumericUpDown _count = new()
    {
        Minimum = IntervalSeries.MinCount, Maximum = IntervalSeries.MaxCount, Increment = 1, FormatString = "0",
    };
    private readonly TextBlock _summary = new() { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 14, 0, 0) };
    private readonly Button _ok = new() { IsDefault = true, Padding = new Thickness(14, 4) };
    private readonly Button _cancel = new() { IsCancel = true, Padding = new Thickness(14, 4) };
    private static readonly CaptureKind[] Modes = [CaptureKind.Region, CaptureKind.Screen, CaptureKind.AllScreens];

    /// <summary>The series asked for; null when the dialog was closed without starting.</summary>
    public (CaptureKind Mode, int Seconds, int Count)? Result { get; private set; }

    public IntervalDialog(AppSettings settings)
    {
        Title = Loc.T("Interval.Title");
        Width = 420;
        SizeToContent = SizeToContent.Height;
        CanResize = false;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        FlowDirection = Loc.IsRightToLeft ? FlowDirection.RightToLeft : FlowDirection.LeftToRight;

        _mode.ItemsSource = new[] { Loc.T("Interval.Mode.Region"), Loc.T("Tray.CaptureScreen"), Loc.T("Tray.CaptureAllScreens") };
        _mode.SelectedIndex = Math.Max(0, Array.IndexOf(Modes, IntervalModes.Parse(settings.IntervalMode)));
        _seconds.Value = settings.IntervalSeconds;
        _count.Value = settings.IntervalCount;
        AutomationProperties.SetName(_mode, Loc.T("Interval.Mode"));
        AutomationProperties.SetName(_seconds, Loc.T("Interval.Every"));
        AutomationProperties.SetName(_count, Loc.T("Interval.Count"));
        _ok.Content = Loc.T("Interval.Start");
        _ok.Classes.Add("accent");
        _cancel.Content = Loc.T("Resize.Cancel");
        _ok.Click += (_, _) =>
        {
            Result = Current;
            settings.IntervalMode = IntervalModes.Id(Result.Value.Mode);
            settings.IntervalSeconds = Result.Value.Seconds;
            settings.IntervalCount = Result.Value.Count;
            settings.TrySave();
            Close();
        };
        _cancel.Click += (_, _) => Close();
        _mode.SelectionChanged += (_, _) => Update();
        _seconds.ValueChanged += (_, _) => Update();
        _count.ValueChanged += (_, _) => Update();

        TextBlock Label(string key) => new() { Text = Loc.T(key), VerticalAlignment = VerticalAlignment.Center };
        var grid = new Grid
        {
            ColumnDefinitions = new ColumnDefinitions("*,Auto"),
            RowDefinitions = new RowDefinitions("Auto,Auto,Auto"),
            RowSpacing = 10,
            ColumnSpacing = 12,
        };
        void Add(Control control, int row, int column)
        {
            Grid.SetRow(control, row);
            Grid.SetColumn(control, column);
            grid.Children.Add(control);
        }
        Add(Label("Interval.Mode"), 0, 0);
        Add(_mode, 0, 1);
        Add(Label("Interval.Every"), 1, 0);
        Add(_seconds, 1, 1);
        Add(Label("Interval.Count"), 2, 0);
        Add(_count, 2, 1);
        _seconds.HorizontalAlignment = _count.HorizontalAlignment = _mode.HorizontalAlignment = HorizontalAlignment.Stretch;

        var note = new TextBlock { Text = Loc.T("Interval.Note"), TextWrapping = TextWrapping.Wrap, FontSize = 11.5, Margin = new Thickness(0, 10, 0, 0) };
        var muted = new Avalonia.Markup.Xaml.MarkupExtensions.DynamicResourceExtension("MutedTextBrush");
        note[!TextBlock.ForegroundProperty] = muted;
        _summary[!TextBlock.ForegroundProperty] = muted;
        Content = new StackPanel
        {
            Margin = new Thickness(20, 16, 20, 18),
            Children =
            {
                grid, _summary, note,
                new StackPanel
                {
                    Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Spacing = 8,
                    Margin = new Thickness(0, 16, 0, 0), Children = { _ok, _cancel },
                },
            },
        };
        Update();
    }

    /// <summary>The series set in the dialog.</summary>
    public (CaptureKind Mode, int Seconds, int Count) Current => (
        Modes[Math.Clamp(_mode.SelectedIndex, 0, Modes.Length - 1)],
        (int)Math.Clamp(_seconds.Value ?? 10, IntervalSeries.MinInterval, IntervalSeries.MaxInterval),
        (int)Math.Clamp(_count.Value ?? 10, IntervalSeries.MinCount, IntervalSeries.MaxCount));

    /// <summary>How long the series lasts, from the first capture to the last.</summary>
    private void Update()
    {
        var (_, seconds, count) = Current;
        _summary.Text = Loc.T("Interval.Duration", Duration(TimeSpan.FromSeconds((long)seconds * (count - 1))));
    }

    /// <summary>"1 h 05 min", "3 min 20 s", "40 s".</summary>
    public static string Duration(TimeSpan span) =>
        span.TotalHours >= 1 ? Loc.T("Interval.Hours", (int)span.TotalHours, span.Minutes.ToString("00"))
        : span.TotalMinutes >= 1 ? Loc.T("Interval.Minutes", span.Minutes, span.Seconds.ToString("00"))
        : Loc.T("Interval.Seconds", span.Seconds);

    /// <summary>Shows the dialog (over <paramref name="owner"/> if any); the series asked for, or null.</summary>
    public async Task<(CaptureKind Mode, int Seconds, int Count)?> ShowAsync(Window? owner)
    {
        if (owner != null)
        {
            await ShowDialog(owner);
            return Result;
        }
        var closed = new TaskCompletionSource();
        Closed += (_, _) => closed.TrySetResult();
        Show();
        Activate();
        await closed.Task;
        return Result;
    }
}
