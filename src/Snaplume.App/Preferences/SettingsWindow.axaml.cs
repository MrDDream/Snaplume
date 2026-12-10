using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using Snaplume.Capturing;
using Snaplume.Core;
using Snaplume.Recording;
using Snaplume.Editor;
using Snaplume.Platform;
using Snaplume.Ui;

namespace Snaplume.Preferences;

/// <summary>
/// The settings, edited on a copy (<see cref="Result"/>) that the application takes when the user saves.
/// Features the system lacks (Wayland...) are hidden or explained.
/// </summary>
public partial class SettingsWindow : Window
{
    private static readonly int[] Framerates = { 15, 24, 30, 60 };
    /// <summary>Webcam sizes offered, in % of the width of the recorded area.</summary>
    private static readonly (int Percent, string Key)[] WebcamSizes =
    {
        (15, "Settings.Video.WebcamSizeSmall"),
        (20, "Settings.Video.WebcamSizeMedium"),
        (30, "Settings.Video.WebcamSizeLarge"),
    };
    /// <summary>Name of the page shown last (the Tag of its navigation entry).</summary>
    private static string _lastPage = "";

    private readonly TaskCompletionSource<bool> _closed = new();
    /// <summary>The camera list is filled: until then, the saved camera is kept as is.</summary>
    private bool _webcamsLoaded;
    /// <summary>The microphone list is filled: until then, the saved microphone is kept as is.</summary>
    private bool _microphonesLoaded;
    private bool _saved;
    /// <summary>The newer version found by "Check for updates".</summary>
    private UpdateChecker.Release? _update;

    /// <summary>The settings as the window shows and edits them (see <see cref="MergeInto"/> to apply them).</summary>
    public AppSettings Result { get; }

    /// <summary>The values as the window opened: tells which ones the user changed.</summary>
    private readonly AppSettings _original;

    /// <summary>For the XAML designer only.</summary>
    public SettingsWindow() : this(new AppSettings())
    {
    }

    /// <param name="page">Page shown first ("PageVideo"...); the one shown last when null.</param>
    public SettingsWindow(AppSettings settings, string? page = null)
    {
        InitializeComponent();
        RowLabels.Apply(this);
        WindowFit.FitToScreen(this, maximize: false);
        Result = settings;
        _original = settings.Clone();

        var languages = new List<ChoiceItem> { new("", Loc.T("Settings.LanguageAutoSystem")) };
        languages.AddRange(Loc.Languages.Select(l => new ChoiceItem(l.Code, l.Name)));
        LanguageBox.ItemsSource = languages;
        LanguageBox.SelectedItem = languages.FirstOrDefault(l => Equals(l.Value, settings.Language)) ?? languages[0];
        var themes = new List<ChoiceItem>
        {
            new(ThemeManager.Auto, Loc.T("Settings.ThemeAutoSystem")),
            new(ThemeManager.Light, Loc.T("Settings.ThemeLight")),
            new(ThemeManager.Dark, Loc.T("Settings.ThemeDark")),
        };
        ThemeBox.ItemsSource = themes;
        ThemeBox.SelectedItem = themes.FirstOrDefault(t => Equals(t.Value, settings.Theme)) ?? themes[0];

        FolderBox.Text = settings.WorkspaceFolder;
        TemplateBox.Text = settings.FileNameTemplate;
        BuildTemplateTokens();
        var formats = new List<ChoiceItem>
        {
            new("png", Loc.T("Settings.General.FormatPng")),
            new("jpg", Loc.T("Settings.General.FormatJpeg")),
            new("webp", Loc.T("Settings.General.FormatWebp")),
        };
        FormatBox.ItemsSource = formats;
        FormatBox.SelectedItem = formats.FirstOrDefault(f => Equals(f.Value, settings.ImageFormat)) ?? formats[0];
        TemplateBox.TextChanged += (_, _) => UpdateTemplateExample();
        FormatBox.SelectionChanged += (_, _) => UpdateTemplateExample();
        var cleanups = CaptureCleanup.Choices
            .Select(days => new ChoiceItem(days, days == 0 ? Loc.T("Settings.General.CleanupNever") : Loc.Plural(days, "Settings.General.CleanupDays.One", "Settings.General.CleanupDays.Many")))
            .ToList();
        CleanupBox.ItemsSource = cleanups;
        SearchTextCheck.IsChecked = settings.SearchImageText;
        // Without an OCR engine there is no text to search.
        SearchTextRow.IsVisible = Workspace.TextIndex.IsAvailable;
        CleanupBox.SelectedItem = cleanups.FirstOrDefault(c => Equals(c.Value, CaptureCleanup.Normalize(settings.CleanupDays))) ?? cleanups[0];
        EditorCheck.IsChecked = settings.OpenEditorAfterCapture;
        ClipboardCheck.IsChecked = settings.CopyToClipboardAfterCapture;
        WorkspaceCheck.IsChecked = settings.ShowPanelAfterCapture;
        ClipboardOnlyCheck.IsChecked = settings.ClipboardOnly;
        // A capture copied only is always copied.
        ClipboardCheck.IsEnabled = !settings.ClipboardOnly;
        ClipboardOnlyCheck.IsCheckedChanged += (_, _) => ClipboardCheck.IsEnabled = ClipboardOnlyCheck.IsChecked != true;
        LoadWatermark(settings);
        StartupCheck.IsChecked = settings.StartWithSession;
        CursorCheck.IsChecked = settings.IncludeCursor;
        SoundCheck.IsChecked = settings.CaptureSound;
        CustomRatiosBox.Text = settings.CustomRatios;
        UpdateCustomRatios();
        CustomRatiosBox.TextChanged += (_, _) => UpdateCustomRatios();
        InitEditors(settings);
        var delays = AppSettings.DelayChoices.Select(d => new ChoiceItem(d, Loc.Plural(d, "Common.Second", "Common.Seconds"))).ToList();
        DelayBox.ItemsSource = delays;
        DelayBox.SelectedItem = delays.FirstOrDefault(d => Equals(d.Value, settings.DelaySeconds)) ?? delays.First(d => Equals(d.Value, 3));
        var notifications = AppSettings.CaptureNotifications
            .Select(n => new ChoiceItem(n, Loc.T("Settings.Capture.Notification." + char.ToUpperInvariant(n[0]) + n[1..]))).ToList();
        NotificationBox.ItemsSource = notifications;
        NotificationBox.SelectedItem = notifications.First(n => Equals(n.Value, settings.CaptureNotification));

        SystemAudioCheck.IsChecked = settings.VideoSystemAudio;
        MicrophoneCheck.IsChecked = settings.VideoMicrophone;
        MicrophoneCheck.IsCheckedChanged += (_, _) => MicrophoneOptions.IsEnabled = MicrophoneCheck.IsChecked == true;
        MicrophoneOptions.IsEnabled = settings.VideoMicrophone;
        _ = LoadMicrophonesAsync(settings.VideoMicrophoneDevice);
        CursorVideoCheck.IsChecked = settings.VideoShowCursor;
        ClicksCheck.IsChecked = settings.VideoShowClicks;
        ZoomCheck.IsChecked = settings.VideoClickZoom;
        var keyModes = KeystrokeModes.Ids.Select(id => new ChoiceItem(id, Loc.T("Settings.Video.Keys." + char.ToUpperInvariant(id[0]) + id[1..]))).ToList();
        KeysBox.ItemsSource = keyModes;
        KeysBox.SelectedItem = keyModes.First(k => Equals(k.Value, KeystrokeModes.Id(KeystrokeModes.Parse(settings.VideoKeystrokes))));
        KeysBox.SelectionChanged += (_, _) => UpdateKeysWarning();
        UpdateKeysWarning();
        var framerates = Framerates.Select(f => new ChoiceItem(f, Loc.T("Settings.Video.FramerateValue", f))).ToList();
        FramerateBox.ItemsSource = framerates;
        FramerateBox.SelectedItem = framerates.FirstOrDefault(f => Equals(f.Value, settings.VideoFramerate)) ?? framerates.First(f => Equals(f.Value, 30));
        WebcamCheck.IsChecked = settings.VideoWebcam;
        WebcamCheck.IsCheckedChanged += (_, _) => WebcamOptions.IsEnabled = WebcamCheck.IsChecked == true;
        WebcamOptions.IsEnabled = settings.VideoWebcam;
        var corners = AppSettings.WebcamCorners.Select(c => new ChoiceItem(c, Loc.T("Settings.Video.Corner" + c))).ToList();
        WebcamCornerBox.ItemsSource = corners;
        WebcamCornerBox.SelectedItem = corners.FirstOrDefault(c => Equals(c.Value, settings.VideoWebcamCorner)) ?? corners[^1];
        var sizes = WebcamSizes.Select(s => new ChoiceItem(s.Percent, Loc.T(s.Key, s.Percent))).ToList();
        // A size typed in settings.json is offered as is.
        if (sizes.All(s => !Equals(s.Value, settings.VideoWebcamSize)))
            sizes.Add(new ChoiceItem(settings.VideoWebcamSize, Loc.T("Settings.Video.WebcamSizeCustom", settings.VideoWebcamSize)));
        WebcamSizeBox.ItemsSource = sizes;
        WebcamSizeBox.SelectedItem = sizes.First(s => Equals(s.Value, settings.VideoWebcamSize));
        _ = LoadWebcamsAsync(settings.VideoWebcamDevice);
        LoadVideoFormat(settings);

        RegionHotkey.Hotkey = Parse(settings.HotkeyRegion);
        ScreenHotkey.Hotkey = Parse(settings.HotkeyScreen);
        WindowHotkey.Hotkey = Parse(settings.HotkeyWindow);
        RepeatHotkey.Hotkey = Parse(settings.HotkeyRepeat);
        DelayedHotkey.Hotkey = Parse(settings.HotkeyDelayed);
        VideoHotkey.Hotkey = Parse(settings.HotkeyVideo);
        TextHotkey.Hotkey = Parse(settings.HotkeyText);
        QrHotkey.Hotkey = Parse(settings.HotkeyQr);
        ColorHotkey.Hotkey = Parse(settings.HotkeyColorPicker);
        PinHotkey.Hotkey = Parse(settings.HotkeyPin);
        IntervalHotkey.Hotkey = Parse(settings.HotkeyInterval);
        EditLastHotkey.Hotkey = Parse(settings.HotkeyEditLast);
        CopyLastHotkey.Hotkey = Parse(settings.HotkeyCopyLast);
        OpenClipboardHotkey.Hotkey = Parse(settings.HotkeyOpenClipboard);
        // The notation itself, the same in every language: what is copied.
        var colorFormats = Enum.GetValues<ColorFormat>()
            .Select(f => new ChoiceItem(ColorFormats.Id(f), ColorFormats.Format(Color.FromRgb(0x29, 0xB6, 0xF6), f))).ToList();
        ColorFormatBox.ItemsSource = colorFormats;
        ColorFormatBox.SelectedItem = colorFormats.First(c => Equals(c.Value, ColorFormats.Id(ColorFormats.FromId(settings.ColorPickerFormat))));
        ScrollingHotkey.Hotkey = Parse(settings.HotkeyScrolling);
        PauseHotkey.Hotkey = Parse(settings.HotkeyPauseRecording);
        QuickPanelHotkey.Hotkey = Parse(settings.HotkeyQuickPanel);
        SnippingCheck.IsChecked = settings.ReplaceSnippingShortcut;

        VersionText.Text = Loc.T("Settings.About.Version", AppVersion);
        ToolTip.SetTip(RepositoryButton, Loc.T("Settings.About.ViewOnGitHub") + "\n" + ProjectLinks.Repository.Replace("https://", ""));
        LicenseText.Text = Loc.T("Settings.About.License", ProjectLinks.CopyrightYear, ProjectLinks.AuthorName);
        AutoUpdateCheck.IsChecked = settings.CheckForUpdates;
        if (settings.LastUpdateCheckUtc != default)
            UpdateStatus.Text = Loc.T("Update.LastChecked", settings.LastUpdateCheckUtc.ToLocalTime().ToString("g", Loc.Culture));

        AdaptToPlatform();
        Nav.SelectionChanged += OnNavChanged;
        ShowPage(page ?? (_lastPage.Length > 0 ? _lastPage : nameof(PageGeneral)));
        UpdateTemplateExample();
        _ = RefreshFfmpegAsync();
        Closed += (_, _) =>
        {
            _ffmpegDownload?.Cancel();
            _closed.TrySetResult(_saved);
        };
    }

    /// <summary>"Every key" shows what is typed, passwords included: said under the choice.</summary>
    private void UpdateKeysWarning() =>
        KeysWarning.IsVisible = KeysRow.IsEnabled && Equals((KeysBox.SelectedItem as ChoiceItem)?.Value, KeystrokeModes.Id(KeystrokeMode.All));

    /// <summary>Hides or explains what this system cannot do (start with the session, click highlight, global shortcuts...).</summary>
    private void AdaptToPlatform()
    {
        if (!AppServices.HasPlatform) return;
        var platform = AppServices.Platform;
        SystemSection.IsVisible = platform.Has(PlatformFeatures.StartWithSession);

        if (!platform.Has(PlatformFeatures.ClickHighlight))
        {
            ClicksRow.IsEnabled = false;
            ClicksDescription.Text = Loc.T("Settings.Video.ShowClicksUnavailable");
        }
        // The screenshot portal of Wayland never draws the pointer: the option would do nothing.
        if (platform.Id == "wayland")
        {
            CursorRow.IsEnabled = false;
            CursorDescription.Text = Loc.T("Settings.Capture.IncludeCursorUnavailable");
        }
        if (!platform.Has(PlatformFeatures.Keystrokes))
        {
            KeysRow.IsEnabled = false;
            KeysDescription.Text = Loc.T("Settings.Video.KeysUnavailable");
            UpdateKeysWarning();
        }
        if (!platform.Has(PlatformFeatures.ClickZoom))
        {
            ZoomRow.IsEnabled = false;
            ZoomDescription.Text = Loc.T("Recording.ZoomUnavailable");
        }

        // Without detection (Wayland), an area is chosen by dragging only.
        if (!platform.Has(PlatformFeatures.WindowDetection))
        {
            SelectionHelpText.Text = Loc.T("Settings.Capture.SelectionHelpDragOnly");
            RegionHotkeyLabel.Text = Loc.T("Settings.Hotkeys.Area");
        }
        WindowHotkeyRow.IsVisible = App.CanCaptureWindow(platform);
        ScrollingHotkeyRow.IsVisible = platform.Has(PlatformFeatures.ScrollingCapture);

        bool hotkeys = platform.Has(PlatformFeatures.GlobalHotkeys) && platform.Hotkeys.IsSupported;
        HotkeysUnsupported.IsVisible = !hotkeys;
        HotkeysCard.IsVisible = hotkeys;
        SnippingSection.IsVisible = hotkeys && platform.Has(PlatformFeatures.ReplaceSystemCapture);
        bool printScreenTaken;
        try
        {
            printScreenTaken = platform.Shell.PrintScreenTakenBySystem;
        }
        catch (Exception ex)
        {
            ErrorLog.Write("Touche Impr. écran", ex);
            printScreenTaken = false;
        }
        SnippingWarning.IsVisible = hotkeys && printScreenTaken;
        // The keyboard settings page only exists on Windows.
        KeyboardSettingsButton.IsVisible = platform.Id == "windows";
    }

    /// <summary>Shows the window (not modal: it may be opened from the tray, without owner) until it is closed.</summary>
    /// <returns>True when the user saved: <see cref="Result"/> holds the new settings.</returns>
    public Task<bool> ShowAndWaitAsync()
    {
        Show();
        Activate();
        return _closed.Task;
    }

    /// <summary>The shortcut boxes of the page, in its order.</summary>
    private HotkeyBox[] HotkeyBoxes() =>
    [
        RegionHotkey, ScreenHotkey, WindowHotkey, RepeatHotkey, DelayedHotkey, VideoHotkey, TextHotkey,
        QrHotkey, ColorHotkey, PinHotkey, IntervalHotkey, EditLastHotkey, CopyLastHotkey, OpenClipboardHotkey, ScrollingHotkey, PauseHotkey, QuickPanelHotkey,
    ];

    /// <summary>The action of a shortcut box: the title of its row.</summary>
    private static string HotkeyLabel(HotkeyBox box) =>
        (box.Parent as Panel)?.Children.OfType<TextBlock>().FirstOrDefault()?.Text ?? "";

    /// <summary>The positions of the first shortcut used more than once (empty ones aside), or null.</summary>
    public static IReadOnlyList<int>? FindDuplicate(IReadOnlyList<Hotkey> hotkeys) =>
        hotkeys.Select((hotkey, index) => (hotkey, index))
            .Where(h => !h.hotkey.IsEmpty)
            .GroupBy(h => h.hotkey)
            .FirstOrDefault(g => g.Count() > 1)?
            .Select(h => h.index)
            .ToList();

    private static Hotkey Parse(string text) => Hotkey.TryParse(text, out var hotkey) ? hotkey : default;

    /// <summary>
    /// Fills the camera list (enumerated off the UI thread: drivers can be slow to answer).
    /// A saved camera that is not connected stays selectable, so saving does not forget it.
    /// </summary>
    private async Task LoadWebcamsAsync(string saved)
    {
        var options = new List<ChoiceItem> { new("", Loc.T("Settings.Video.WebcamDefault")) };
        WebcamDeviceBox.ItemsSource = options;
        WebcamDeviceBox.SelectedItem = options[0];
        List<ChoiceItem> found;
        try
        {
            found = !AppServices.HasPlatform ? new List<ChoiceItem>() : await Task.Run(() => AppServices.Platform.Recorder.Webcams()
                .Where(c => !string.IsNullOrEmpty(c.Id))
                .Select(c => new ChoiceItem(c.Id, string.IsNullOrWhiteSpace(c.Name) ? c.Id : c.Name))
                .ToList());
        }
        catch (Exception ex)
        {
            ErrorLog.Write("Liste des webcams", ex);
            found = new List<ChoiceItem>();
        }
        var all = new List<ChoiceItem>(options);
        all.AddRange(found);
        if (saved.Length > 0 && found.All(c => !string.Equals((string)c.Value, saved, StringComparison.OrdinalIgnoreCase)))
            all.Add(new ChoiceItem(saved, Loc.T("Settings.Video.WebcamDisconnected")));
        WebcamDeviceBox.ItemsSource = all;
        WebcamDeviceBox.SelectedItem = all.FirstOrDefault(c => string.Equals((string)c.Value, saved, StringComparison.OrdinalIgnoreCase)) ?? all[0];
        _webcamsLoaded = true;
    }

    /// <summary>
    /// Fills the microphone list like the camera list (off the UI thread); the row is hidden when the recorder only
    /// takes the system's default microphone.
    /// </summary>
    private async Task LoadMicrophonesAsync(string saved)
    {
        var options = new List<ChoiceItem> { new("", Loc.T("Recording.MicrophoneDefault")) };
        MicrophoneDeviceBox.ItemsSource = options;
        MicrophoneDeviceBox.SelectedItem = options[0];
        List<ChoiceItem> found;
        try
        {
            found = !AppServices.HasPlatform ? new List<ChoiceItem>() : await Task.Run(() => AppServices.Platform.Recorder.Microphones()
                .Select(m => new ChoiceItem(m.Id, m.Name))
                .ToList());
        }
        catch (Exception ex)
        {
            ErrorLog.Write("Liste des microphones", ex);
            found = new List<ChoiceItem>();
        }
        var all = new List<ChoiceItem>(options);
        all.AddRange(found);
        if (saved.Length > 0 && found.All(m => !string.Equals((string)m.Value, saved, StringComparison.OrdinalIgnoreCase)))
            all.Add(new ChoiceItem(saved, Loc.T("Recording.MicrophoneDisconnected")));
        MicrophoneDeviceBox.ItemsSource = all;
        MicrophoneDeviceBox.SelectedItem = all.FirstOrDefault(m => string.Equals((string)m.Value, saved, StringComparison.OrdinalIgnoreCase)) ?? all[0];
        MicrophoneDeviceRow.IsVisible = all.Count > 1;
        MicrophoneRow.Classes.Set("last", !MicrophoneDeviceRow.IsVisible);
        _microphonesLoaded = true;
    }

    private Control[] Pages => new Control[] { PageGeneral, PageCapture, PageVideo, PageHotkeys, PageAbout };

    /// <summary>Selects the navigation entry whose Tag is the page name.</summary>
    internal void ShowPage(string page)
    {
        var entries = Nav.Items.OfType<ListBoxItem>().ToList();
        Nav.SelectedItem = entries.FirstOrDefault(i => i.Tag as string == page) ?? entries.First();
    }

    private void OnNavChanged(object? sender, SelectionChangedEventArgs e)
    {
        if (Nav.SelectedItem is not ListBoxItem { Tag: string page }) return;
        _lastPage = page;
        foreach (var panel in Pages) panel.IsVisible = panel.Name == page;
        ContentScroller.Offset = default;
    }

    /// <summary>What will be kept of the ratios typed: the valid ones, at most 8, or why none is.</summary>
    private void UpdateCustomRatios()
    {
        var ratios = CustomRatios.Parse(CustomRatiosBox.Text);
        CustomRatiosDescription.Text = ratios.Count > 0
            ? Loc.T("Settings.Capture.CustomRatiosKept", CustomRatios.Format(ratios))
            : string.IsNullOrWhiteSpace(CustomRatiosBox.Text)
                ? Loc.T("Settings.Capture.CustomRatiosDescription", CustomRatios.MaxCount, CustomRatios.MaxTerm)
                : Loc.T("Settings.Capture.CustomRatiosNone", CustomRatios.MaxTerm);
    }

    private void UpdateTemplateExample()
    {
        var extension = (FormatBox.SelectedItem as ChoiceItem)?.Value as string ?? "png";
        // Built like the real file name (CaptureService); only the sentence around it is translated.
        var name = FileNameTemplate.Format(TemplateBox.Text, DateTime.Now, Workspaces.DisplayName(Workspaces.ActiveName),
            context: new NameContext(Loc.T("Settings.General.SampleWindow"), "firefox", 1920, 1080));
        TemplateExample.Text = Loc.T("Settings.General.FileNameExample", $"{name}.{extension}");
    }

    /// <summary>One small button per token of <see cref="FileNameTemplate"/>, which types it at the caret.</summary>
    private void BuildTemplateTokens()
    {
        foreach (var token in FileNameTemplate.Tokens)
        {
            var button = new Button
            {
                Content = token,
                Classes = { "flat", "outlined" },
                Padding = new Avalonia.Thickness(6, 1),
                FontSize = 12,
            };
            ToolTip.SetTip(button, Loc.T("Settings.General.Token." + token.Trim('{', '}')));
            button.Click += (_, _) => InsertToken(token);
            TemplateTokens.Children.Add(button);
        }
    }

    private void InsertToken(string token)
    {
        var text = TemplateBox.Text ?? "";
        int start = Math.Min(TemplateBox.SelectionStart, TemplateBox.SelectionEnd), end = Math.Max(TemplateBox.SelectionStart, TemplateBox.SelectionEnd);
        start = Math.Clamp(start, 0, text.Length);
        end = Math.Clamp(end, start, text.Length);
        TemplateBox.Text = text[..start] + token + text[end..];
        TemplateBox.CaretIndex = start + token.Length;
        TemplateBox.Focus();
    }

    /// <summary>The folder typed, with %VARIABLES% (and ~ outside Windows) expanded and surrounding quotes removed.</summary>
    private string TypedFolder
    {
        get
        {
            var text = Environment.ExpandEnvironmentVariables((FolderBox.Text ?? "").Trim().Trim('"'));
            if (!OperatingSystem.IsWindows() && (text == "~" || text.StartsWith("~/", StringComparison.Ordinal)))
                text = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile) + text[1..];
            return text;
        }
    }

    private async void OnBrowse(object? sender, RoutedEventArgs e)
    {
        try
        {
            var typed = TypedFolder;
            var start = Path.IsPathFullyQualified(typed) && Directory.Exists(typed) ? typed : AppSettings.DefaultWorkspaceFolder;
            var options = new FolderPickerOpenOptions { Title = Loc.T("Settings.General.Folder") };
            if (Directory.Exists(start)) options.SuggestedStartLocation = await StorageProvider.TryGetFolderFromPathAsync(start);
            var folders = await StorageProvider.OpenFolderPickerAsync(options);
            if (folders.Count > 0 && folders[0].TryGetLocalPath() is { } path) FolderBox.Text = path;
        }
        catch (Exception ex)
        {
            ErrorLog.Write("Choix du dossier des captures", ex);
            await Dialogs.ShowAsync(this, Loc.T("Settings.BrowseFailed", ex.Message), "Snaplume", DialogButtons.Ok, DialogIcon.Warning);
        }
    }

    private void OnOpenFolder(object? sender, RoutedEventArgs e)
    {
        var folder = TypedFolder;
        if (!Path.IsPathFullyQualified(folder) || !Directory.Exists(folder)) return;
        OpenSafely(() => FileOps.OpenFolder(folder));
    }

    private void OnOpenSettingsFolder(object? sender, RoutedEventArgs e) => OpenSafely(() => FileOps.OpenFolder(AppSettings.SettingsFolder));

    private void OnOpenErrorLog(object? sender, RoutedEventArgs e)
    {
        if (File.Exists(ErrorLog.FilePath)) OpenOrWarn(ErrorLog.FilePath);
        else _ = Dialogs.ShowAsync(this, Loc.T("Settings.About.NoErrors"), "Snaplume", DialogButtons.Ok, DialogIcon.Information);
    }

    /// <summary>Asks GitHub for the latest version (the only request Snaplume sends, see <see cref="UpdateChecker"/>).</summary>
    private async void OnCheckUpdates(object? sender, RoutedEventArgs e)
    {
        CheckUpdateButton.IsEnabled = false;
        UpdateActions.IsVisible = false;
        UpdateStatus.Text = Loc.T("Update.Checking");
        try
        {
            var release = await UpdateChecker.GetLatestAsync();
            // Kept by the application whether this window is validated or not.
            var settings = AppServices.Settings;
            settings.LastUpdateCheckUtc = DateTime.UtcNow;
            if (release.IsNewer)
            {
                settings.UpdateNotifiedVersion = release.DisplayVersion;
                _update = release;
                UpdateStatus.Text = Loc.T("Update.Available", release.DisplayVersion, UpdateChecker.CurrentVersion.ToString(3));
                InstallUpdateButton.IsVisible = UpdateWindow.Plan(release) != null;
                UpdateActions.IsVisible = true;
            }
            else
            {
                UpdateStatus.Text = Loc.T("Update.UpToDate", UpdateChecker.CurrentVersion.ToString(3));
            }
        }
        catch (Exception ex) when (ex is System.Net.Http.HttpRequestException or TaskCanceledException)
        {
            UpdateStatus.Text = Loc.T("Update.Offline");
        }
        catch (Exception ex)
        {
            ErrorLog.Write("Vérification des mises à jour", ex);
            UpdateStatus.Text = Loc.T("Update.Failed", ex.Message);
        }
        finally
        {
            CheckUpdateButton.IsEnabled = true;
        }
    }

    private void OnOpenUpdate(object? sender, RoutedEventArgs e) => OpenOrWarn(_update?.Page ?? UpdateChecker.ReleasesPage);

    /// <summary>Downloads the package that fits this copy and installs it (see <see cref="UpdateWindow"/>).</summary>
    private void OnInstallUpdate(object? sender, RoutedEventArgs e)
    {
        if (_update != null) UpdateWindow.Show(this, _update, offer: false);
    }

    private void OnOpenKeyboardSettings(object? sender, RoutedEventArgs e) => OpenOrWarn("ms-settings:easeofaccess-keyboard");

    private static string AppVersion => typeof(App).Assembly.GetName().Version?.ToString(3) ?? "";

    private void OnOpenRepository(object? sender, RoutedEventArgs e) => OpenOrWarn(ProjectLinks.Repository);
    private void OnOpenReleaseNotes(object? sender, RoutedEventArgs e) => OpenOrWarn(UpdateChecker.ReleasesPage);
    private void OnOpenIssues(object? sender, RoutedEventArgs e) => OpenOrWarn(ProjectLinks.Issues);
    private void OnOpenLicense(object? sender, RoutedEventArgs e) => OpenOrWarn(ProjectLinks.License);

    /// <summary>Copies what a bug report needs (version, system, session, language), ready to paste into an issue.</summary>
    private async void OnCopySystemInfo(object? sender, RoutedEventArgs e)
    {
        var platformId = AppServices.HasPlatform ? AppServices.Platform.Id : "";
        var text = ProjectLinks.SystemInfo(AppVersion, platformId, Loc.Code);
        bool copied;
        try
        {
            copied = AppServices.HasPlatform && await AppServices.Platform.Clipboard.SetTextAsync(text);
        }
        catch (Exception ex)
        {
            ErrorLog.Write("Copie des infos système", ex);
            copied = false;
        }
        // Said on the button itself for a moment, so that the card keeps its size.
        CopySystemInfoLabel.Text = Loc.T(copied ? "Settings.About.Copied" : "Settings.About.CopyFailed");
        Avalonia.Threading.DispatcherTimer.RunOnce(() => CopySystemInfoLabel.Text = Loc.T("Settings.About.CopySystemInfo"),
            TimeSpan.FromSeconds(2));
    }

    /// <summary>Opens a file or a URI with its default application; FileOps logs the reason of a failure.</summary>
    private void OpenOrWarn(string target)
    {
        if (!FileOps.OpenWithDefaultApp(target)) ShowOpenFailed();
    }

    /// <summary>Runs an "open in the file manager" action, with a message instead of a crash when it fails.</summary>
    private void OpenSafely(Action open)
    {
        try
        {
            open();
        }
        catch (Exception ex)
        {
            ErrorLog.Write("Ouverture depuis les paramètres", ex);
            ShowOpenFailed();
        }
    }

    private void ShowOpenFailed() =>
        _ = Dialogs.ShowAsync(this, Loc.T("Settings.OpenFailed"), Loc.T("Settings.Title"), DialogButtons.Ok, DialogIcon.Warning);

    private void FocusFolder()
    {
        ShowPage(nameof(PageGeneral));
        FolderBox.Focus();
    }

    /// <summary>
    /// Checks the captures folder: absolute path, not too broad, created if needed, writable, and what the
    /// platform says of it (network or system location). Returns the normalized path, or null after telling
    /// the user what is wrong (or when they chose not to use it).
    /// </summary>
    private async Task<string?> ValidateFolderAsync()
    {
        var folder = TypedFolder;
        try
        {
            // A relative path would depend on the current directory of the moment.
            if (folder.Length == 0 || !Path.IsPathFullyQualified(folder))
                throw new ArgumentException(Loc.T("Settings.FolderNotAbsolute"));
            folder = Path.TrimEndingDirectorySeparator(Path.GetFullPath(folder));
            if (PathRules.IsTooBroad(folder))
            {
                FocusFolder();
                await Dialogs.ShowAsync(this, Loc.T("Settings.FolderTooBroad", folder, AppSettings.DefaultWorkspaceFolder), Loc.T("Settings.Title"),
                    DialogButtons.Ok, DialogIcon.Warning);
                return null;
            }
            Directory.CreateDirectory(folder);
            // Write access: create (and delete) a temporary file.
            var probe = Path.Combine(folder, $".snaplume-{Guid.NewGuid():N}.tmp");
            using (new FileStream(probe, FileMode.CreateNew, FileAccess.Write, FileShare.None, 1, FileOptions.DeleteOnClose))
            {
            }
        }
        catch (Exception ex)
        {
            FocusFolder();
            await Dialogs.ShowAsync(this, Loc.T("Settings.InvalidFolder", ex.Message), Loc.T("Settings.Title"), DialogButtons.Ok, DialogIcon.Warning);
            return null;
        }

        // E.g. deleted captures do not go to the trash on a network folder: they are lost. Asked only for a new folder.
        bool changed = !PathRules.SamePath(folder, Result.WorkspaceFolder);
        string? warning = null;
        bool network = false;
        if (changed && AppServices.HasPlatform)
        {
            try
            {
                warning = AppServices.Platform.Shell.CheckWorkspaceFolder(folder);
                network = AppServices.Platform.Shell.IsNetworkFolder(folder);
            }
            catch (Exception ex)
            {
                ErrorLog.Write("Vérification du dossier des captures", ex);
            }
        }
        if (warning != null &&
            await Dialogs.ShowAsync(this, Loc.T("Settings.FolderWarningConfirm", warning), Loc.T("Settings.Title"),
                DialogButtons.OkCancel, DialogIcon.Warning, DialogResult.Cancel) != DialogResult.Ok)
        {
            FocusFolder();
            return null;
        }
        if (network &&
            await Dialogs.ShowAsync(this, Loc.T("Settings.NetworkFolderWarning", folder), Loc.T("Settings.Title"),
                DialogButtons.OkCancel, DialogIcon.Warning, DialogResult.Cancel) != DialogResult.Ok)
        {
            FocusFolder();
            return null;
        }
        return folder;
    }

    /// <summary>
    /// Copies onto <paramref name="target"/> (a fresh copy of the current settings) the values the user changed in this
    /// window, and only those: what changed elsewhere while it was open (the active workspace, the quick panel, the
    /// recording bar, the update checks...) is kept.
    /// </summary>
    /// <summary>
    /// Cleanup turned on, made stricter, or kept on for another captures folder: says how many captures go to the trash
    /// now (in <paramref name="folder"/>, the captures folder being saved), and lets the user go back. True to go on saving.
    /// </summary>
    private async Task<bool> ConfirmCleanupAsync(string folder)
    {
        int days = (CleanupBox.SelectedItem as ChoiceItem)?.Value as int? ?? 0;
        int before = CaptureCleanup.Normalize(_original.CleanupDays);
        bool moved = !PathRules.SamePath(folder, _original.WorkspaceFolder);
        if (days == 0 || (before != 0 && days >= before && !moved)) return true;
        int count;
        try
        {
            var now = DateTime.UtcNow;
            var folders = moved ? App.CleanupFoldersUnder(folder) : App.CleanupFolders();
            count = await Task.Run(() => folders.Sum(f => CaptureCleanup.Candidates(f, now, days).Count));
        }
        catch (Exception ex)
        {
            ErrorLog.Write("Nettoyage des anciennes captures", ex);
            count = 0;
        }
        if (count == 0) return true;
        var answer = await Dialogs.ShowAsync(this, Loc.Plural(count, "Settings.General.CleanupConfirm.One", "Settings.General.CleanupConfirm.Many", days),
            Loc.T("Settings.General.Cleanup"), DialogButtons.YesNo, DialogIcon.Question, DialogResult.No);
        if (answer == DialogResult.Yes) return true;
        CleanupBox.Focus();
        return false;
    }

    public void MergeInto(AppSettings target)
    {
        void Take<T>(Func<AppSettings, T> get, Action<AppSettings, T> set)
        {
            var edited = get(Result);
            if (!EqualityComparer<T>.Default.Equals(edited, get(_original))) set(target, edited);
        }

        Take(s => s.WorkspaceFolder, (s, v) => s.WorkspaceFolder = v);
        Take(s => s.FileNameTemplate, (s, v) => s.FileNameTemplate = v);
        Take(s => s.ImageFormat, (s, v) => s.ImageFormat = v);
        Take(s => s.CleanupDays, (s, v) => s.CleanupDays = v);
        Take(s => s.SearchImageText, (s, v) => s.SearchImageText = v);
        Take(s => s.OpenEditorAfterCapture, (s, v) => s.OpenEditorAfterCapture = v);
        Take(s => s.CopyToClipboardAfterCapture, (s, v) => s.CopyToClipboardAfterCapture = v);
        Take(s => s.ShowPanelAfterCapture, (s, v) => s.ShowPanelAfterCapture = v);
        Take(s => s.ClipboardOnly, (s, v) => s.ClipboardOnly = v);
        Take(s => s.WatermarkEnabled, (s, v) => s.WatermarkEnabled = v);
        Take(s => s.WatermarkText, (s, v) => s.WatermarkText = v);
        Take(s => s.WatermarkImage, (s, v) => s.WatermarkImage = v);
        Take(s => s.WatermarkPosition, (s, v) => s.WatermarkPosition = v);
        Take(s => s.WatermarkSize, (s, v) => s.WatermarkSize = v);
        Take(s => s.WatermarkOpacity, (s, v) => s.WatermarkOpacity = v);
        Take(s => s.WatermarkMargin, (s, v) => s.WatermarkMargin = v);
        Take(s => s.WatermarkColor, (s, v) => s.WatermarkColor = v);
        Take(s => s.StartWithSession, (s, v) => s.StartWithSession = v);
        Take(s => s.IncludeCursor, (s, v) => s.IncludeCursor = v);
        Take(s => s.CaptureSound, (s, v) => s.CaptureSound = v);
        Take(s => s.CustomRatios, (s, v) => s.CustomRatios = v);
        // Compared by content: the list is a new one each time.
        if (!Result.ExternalEditors.Select(e => (e.Name, e.Path)).SequenceEqual(_original.ExternalEditors.Select(e => (e.Name, e.Path))))
            target.ExternalEditors = Result.ExternalEditors;
        Take(s => s.DelaySeconds, (s, v) => s.DelaySeconds = v);
        Take(s => s.CaptureNotification, (s, v) => s.CaptureNotification = v);
        Take(s => s.VideoSystemAudio, (s, v) => s.VideoSystemAudio = v);
        Take(s => s.VideoMicrophone, (s, v) => s.VideoMicrophone = v);
        Take(s => s.VideoMicrophoneDevice, (s, v) => s.VideoMicrophoneDevice = v);
        Take(s => s.VideoShowCursor, (s, v) => s.VideoShowCursor = v);
        Take(s => s.VideoShowClicks, (s, v) => s.VideoShowClicks = v);
        Take(s => s.VideoClickZoom, (s, v) => s.VideoClickZoom = v);
        Take(s => s.VideoKeystrokes, (s, v) => s.VideoKeystrokes = v);
        Take(s => s.VideoFramerate, (s, v) => s.VideoFramerate = v);
        Take(s => s.VideoWebcam, (s, v) => s.VideoWebcam = v);
        Take(s => s.VideoWebcamDevice, (s, v) => s.VideoWebcamDevice = v);
        Take(s => s.VideoWebcamCorner, (s, v) => s.VideoWebcamCorner = v);
        Take(s => s.VideoWebcamSize, (s, v) => s.VideoWebcamSize = v);
        Take(s => s.VideoFormat, (s, v) => s.VideoFormat = v);
        Take(s => s.VideoCompression, (s, v) => s.VideoCompression = v);
        Take(s => s.VideoCompressionMegabytes, (s, v) => s.VideoCompressionMegabytes = v);
        Take(s => s.VideoKeepOriginal, (s, v) => s.VideoKeepOriginal = v);
        Take(s => s.HotkeyRegion, (s, v) => s.HotkeyRegion = v);
        Take(s => s.HotkeyScreen, (s, v) => s.HotkeyScreen = v);
        Take(s => s.HotkeyWindow, (s, v) => s.HotkeyWindow = v);
        Take(s => s.HotkeyRepeat, (s, v) => s.HotkeyRepeat = v);
        Take(s => s.HotkeyDelayed, (s, v) => s.HotkeyDelayed = v);
        Take(s => s.HotkeyVideo, (s, v) => s.HotkeyVideo = v);
        Take(s => s.HotkeyText, (s, v) => s.HotkeyText = v);
        Take(s => s.HotkeyQr, (s, v) => s.HotkeyQr = v);
        Take(s => s.HotkeyColorPicker, (s, v) => s.HotkeyColorPicker = v);
        Take(s => s.HotkeyPin, (s, v) => s.HotkeyPin = v);
        Take(s => s.HotkeyInterval, (s, v) => s.HotkeyInterval = v);
        Take(s => s.HotkeyEditLast, (s, v) => s.HotkeyEditLast = v);
        Take(s => s.HotkeyCopyLast, (s, v) => s.HotkeyCopyLast = v);
        Take(s => s.HotkeyOpenClipboard, (s, v) => s.HotkeyOpenClipboard = v);
        Take(s => s.ColorPickerFormat, (s, v) => s.ColorPickerFormat = v);
        Take(s => s.HotkeyScrolling, (s, v) => s.HotkeyScrolling = v);
        Take(s => s.HotkeyPauseRecording, (s, v) => s.HotkeyPauseRecording = v);
        Take(s => s.HotkeyQuickPanel, (s, v) => s.HotkeyQuickPanel = v);
        Take(s => s.ReplaceSnippingShortcut, (s, v) => s.ReplaceSnippingShortcut = v);
        Take(s => s.Language, (s, v) => s.Language = v);
        Take(s => s.Theme, (s, v) => s.Theme = v);
        Take(s => s.CheckForUpdates, (s, v) => s.CheckForUpdates = v);
    }

    private void OnCancel(object? sender, RoutedEventArgs e) => Close();

    /// <summary>
    /// Settings that replace all the current ones (imported from a file, or the defaults) instead of the values of the
    /// window; null when the window was saved normally.
    /// </summary>
    public AppSettings? Replacement { get; private set; }

    /// <summary>Applies <paramref name="replacement"/> and closes the window, as if saved.</summary>
    private void SaveReplacement(AppSettings replacement)
    {
        Replacement = replacement;
        _saved = true;
        Close();
    }

    private static readonly FilePickerFileType SettingsFileType = new(Loc.T("Settings.Backup.FileType")) { Patterns = ["*.json"] };

    private async void OnExportSettings(object? sender, RoutedEventArgs e)
    {
        try
        {
            var file = await StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
            {
                Title = Loc.T("Settings.Backup.Export"),
                SuggestedFileName = "Snaplume-settings.json",
                DefaultExtension = "json",
                FileTypeChoices = [SettingsFileType],
                ShowOverwritePrompt = true,
            });
            if (file?.TryGetLocalPath() is not { } path) return;
            // The saved settings (what this window changes is not saved yet).
            await File.WriteAllTextAsync(path, AppServices.Settings.ToJson());
            await Dialogs.ShowAsync(this, Loc.T("Settings.Backup.Exported", path), Loc.T("Settings.Title"), DialogButtons.Ok, DialogIcon.Information);
        }
        catch (Exception ex)
        {
            ErrorLog.Write("Export des paramètres", ex);
            await Dialogs.ShowAsync(this, Loc.T("Settings.Backup.Failed", ex.Message), Loc.T("Settings.Title"), DialogButtons.Ok, DialogIcon.Warning);
        }
    }

    private async void OnImportSettings(object? sender, RoutedEventArgs e)
    {
        try
        {
            var files = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
            {
                Title = Loc.T("Settings.Backup.Import"),
                FileTypeFilter = [SettingsFileType, FilePickerFileTypes.All],
            });
            if (files.Count == 0 || files[0].TryGetLocalPath() is not { } path) return;
            if (new FileInfo(path).Length > AppSettings.MaxImportBytes) throw new InvalidDataException(Loc.T("Settings.Backup.Invalid"));
            var imported = AppSettings.Imported(await File.ReadAllTextAsync(path), AppServices.Settings);
            if (await Dialogs.ShowAsync(this, Loc.T("Settings.Backup.ImportConfirm", path), Loc.T("Settings.Title"),
                    DialogButtons.YesNo, DialogIcon.Question, DialogResult.No) != DialogResult.Yes)
                return;
            SaveReplacement(imported);
        }
        catch (Exception ex)
        {
            ErrorLog.Write("Import des paramètres", ex);
            await Dialogs.ShowAsync(this, Loc.T("Settings.Backup.Failed", ex.Message), Loc.T("Settings.Title"), DialogButtons.Ok, DialogIcon.Warning);
        }
    }

    private async void OnResetSettings(object? sender, RoutedEventArgs e)
    {
        if (await Dialogs.ShowAsync(this, Loc.T("Settings.Backup.ResetConfirm"), Loc.T("Settings.Title"),
                DialogButtons.YesNo, DialogIcon.Warning, DialogResult.No) != DialogResult.Yes)
            return;
        SaveReplacement(AppSettings.Reset(AppServices.Settings));
    }

    private async void OnOk(object? sender, RoutedEventArgs e)
    {
        // Rows hidden on this system (active window, scrolling capture) are not registered: not checked either.
        var boxes = HotkeyBoxes().Where(b => b.Parent?.Parent is Control { IsVisible: true }).ToList();
        // Shortcuts saved by an older version (or typed in settings.json) may lack a modifier.
        if (boxes.FirstOrDefault(b => !HotkeyBox.IsAllowed(b.Hotkey)) is { } invalid)
        {
            ShowPage(nameof(PageHotkeys));
            invalid.Focus();
            await Dialogs.ShowAsync(this, Loc.T(OperatingSystem.IsWindows() ? "Settings.HotkeyNeedsModifier" : "Settings.HotkeyNeedsModifierSystem",
                invalid.Hotkey.DisplayName), Loc.T("Settings.Title"), DialogButtons.Ok, DialogIcon.Warning);
            return;
        }
        if (FindDuplicate(boxes.Select(b => b.Hotkey).ToList()) is { } duplicate)
        {
            ShowPage(nameof(PageHotkeys));
            boxes[duplicate[^1]].Focus();
            var actions = string.Join("\n", duplicate.Select(i => "• " + HotkeyLabel(boxes[i])));
            await Dialogs.ShowAsync(this, Loc.T("Settings.DuplicateHotkeyNamed", boxes[duplicate[0]].Hotkey.DisplayName, actions),
                Loc.T("Settings.Title"), DialogButtons.Ok, DialogIcon.Warning);
            return;
        }

        if (!await SaveVideoFormatAsync()) return;
        if (await ValidateFolderAsync() is not { } folder) return;
        if (!await ConfirmCleanupAsync(folder)) return;

        Result.WorkspaceFolder = folder;
        Result.FileNameTemplate = string.IsNullOrWhiteSpace(TemplateBox.Text) ? FileNameTemplate.Default : TemplateBox.Text.Trim();
        Result.ImageFormat = (FormatBox.SelectedItem as ChoiceItem)?.Value as string ?? "png";
        Result.CleanupDays = (CleanupBox.SelectedItem as ChoiceItem)?.Value as int? ?? 0;
        if (SearchTextRow.IsVisible) Result.SearchImageText = SearchTextCheck.IsChecked == true;
        Result.OpenEditorAfterCapture = EditorCheck.IsChecked == true;
        Result.CopyToClipboardAfterCapture = ClipboardCheck.IsChecked == true;
        Result.ShowPanelAfterCapture = WorkspaceCheck.IsChecked == true;
        Result.ClipboardOnly = ClipboardOnlyCheck.IsChecked == true;
        SaveWatermark(Result);
        Result.StartWithSession = StartupCheck.IsChecked == true;
        Result.IncludeCursor = CursorCheck.IsChecked == true;
        Result.CaptureSound = SoundCheck.IsChecked == true;
        Result.CustomRatios = CustomRatios.Format(CustomRatios.Parse(CustomRatiosBox.Text));
        Result.DelaySeconds = (DelayBox.SelectedItem as ChoiceItem)?.Value as int? ?? 3;
        Result.CaptureNotification = (NotificationBox.SelectedItem as ChoiceItem)?.Value as string ?? "auto";
        Result.VideoSystemAudio = SystemAudioCheck.IsChecked == true;
        Result.VideoMicrophone = MicrophoneCheck.IsChecked == true;
        if (_microphonesLoaded) Result.VideoMicrophoneDevice = (MicrophoneDeviceBox.SelectedItem as ChoiceItem)?.Value as string ?? "";
        Result.VideoShowCursor = CursorVideoCheck.IsChecked == true;
        Result.VideoShowClicks = ClicksCheck.IsChecked == true;
        // Kept as it was where the system cannot zoom (the row is disabled).
        if (ZoomRow.IsEnabled) Result.VideoClickZoom = ZoomCheck.IsChecked == true;
        Result.ExternalEditors = ExternalEditors.Clean(_editors);
        if (KeysRow.IsEnabled) Result.VideoKeystrokes = (KeysBox.SelectedItem as ChoiceItem)?.Value as string ?? "shortcuts";
        Result.VideoFramerate = (FramerateBox.SelectedItem as ChoiceItem)?.Value as int? ?? 30;
        Result.VideoWebcam = WebcamCheck.IsChecked == true;
        if (_webcamsLoaded) Result.VideoWebcamDevice = (WebcamDeviceBox.SelectedItem as ChoiceItem)?.Value as string ?? "";
        Result.VideoWebcamCorner = (WebcamCornerBox.SelectedItem as ChoiceItem)?.Value as string ?? "BottomRight";
        Result.VideoWebcamSize = (WebcamSizeBox.SelectedItem as ChoiceItem)?.Value as int? ?? 20;
        Result.HotkeyRegion = RegionHotkey.Hotkey.ToString();
        Result.HotkeyScreen = ScreenHotkey.Hotkey.ToString();
        Result.HotkeyWindow = WindowHotkey.Hotkey.ToString();
        Result.HotkeyRepeat = RepeatHotkey.Hotkey.ToString();
        Result.HotkeyDelayed = DelayedHotkey.Hotkey.ToString();
        Result.HotkeyVideo = VideoHotkey.Hotkey.ToString();
        Result.HotkeyText = TextHotkey.Hotkey.ToString();
        Result.HotkeyQr = QrHotkey.Hotkey.ToString();
        Result.HotkeyColorPicker = ColorHotkey.Hotkey.ToString();
        Result.HotkeyPin = PinHotkey.Hotkey.ToString();
        Result.HotkeyInterval = IntervalHotkey.Hotkey.ToString();
        Result.HotkeyEditLast = EditLastHotkey.Hotkey.ToString();
        Result.HotkeyCopyLast = CopyLastHotkey.Hotkey.ToString();
        Result.HotkeyOpenClipboard = OpenClipboardHotkey.Hotkey.ToString();
        Result.ColorPickerFormat = (ColorFormatBox.SelectedItem as ChoiceItem)?.Value as string ?? "hex";
        Result.HotkeyScrolling = ScrollingHotkey.Hotkey.ToString();
        Result.HotkeyPauseRecording = PauseHotkey.Hotkey.ToString();
        Result.HotkeyQuickPanel = QuickPanelHotkey.Hotkey.ToString();
        Result.ReplaceSnippingShortcut = SnippingCheck.IsChecked == true;
        Result.Language = (LanguageBox.SelectedItem as ChoiceItem)?.Value as string ?? "";
        Result.Theme = (ThemeBox.SelectedItem as ChoiceItem)?.Value as string ?? ThemeManager.Auto;
        Result.CheckForUpdates = AutoUpdateCheck.IsChecked == true;
        _saved = true;
        Close();
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        // Escape cancels, unless it closes a drop-down list or is being recorded as a shortcut.
        if (e.Key == Key.Escape && !e.Handled)
        {
            e.Handled = true;
            Close();
        }
    }
}
