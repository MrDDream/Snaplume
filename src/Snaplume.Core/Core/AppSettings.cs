using System.Text.Json;
using System.Text.Json.Serialization;

namespace Snaplume.Core;

public sealed class AppSettings
{
    /// <summary>Interface language code ("fr", "en"...), empty for the system language.</summary>
    public string Language { get; set; } = "";
    /// <summary>"auto" (follows the system), "light" or "dark".</summary>
    public string Theme { get; set; } = "auto";
    /// <summary>Root capture folder (the "Base" workspace).</summary>
    public string WorkspaceFolder { get; set; } = DefaultWorkspaceFolder;
    /// <summary>Active workspace: a direct sub-folder of <see cref="WorkspaceFolder"/> or a custom one, empty for the root.</summary>
    public string ActiveWorkspace { get; set; } = "";
    /// <summary>
    /// Workspaces whose captures are in a folder of the user's choice (name → absolute path), anywhere; the others are
    /// the sub-folders of <see cref="WorkspaceFolder"/>. Absent from older settings files: no custom folder.
    /// </summary>
    public Dictionary<string, string> WorkspaceFolders { get; set; } = new(StringComparer.OrdinalIgnoreCase);
    /// <summary>Name of the captures, with tokens (<see cref="Snaplume.Core.FileNameTemplate"/>).</summary>
    public string FileNameTemplate { get; set; } = global::Snaplume.Core.FileNameTemplate.Default;
    /// <summary>
    /// Settings written before <see cref="FileNameTemplate"/>: the start of the names, followed by the date and time.
    /// Read once, turned into a template by <see cref="Sanitize"/>, never written again.
    /// </summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? FileNamePrefix { get; set; }
    /// <summary>"png", "jpg" or "webp".</summary>
    public string ImageFormat { get; set; } = "png";
    public int JpegQuality { get; set; } = 90;
    /// <summary>100: lossless WebP (the default); 10 to 99: lossy WebP of that quality (Imaging.ImageIO.WebPLossless).</summary>
    public int WebpQuality { get; set; } = 100;

    /// <summary>Extension of the captures saved in <see cref="ImageFormat"/> (".png", ".jpg" or ".webp").</summary>
    [JsonIgnore]
    public string ImageExtension => ImageFormat switch
    {
        "jpg" => ".jpg",
        "webp" => ".webp",
        _ => ".png",
    };

    /// <summary>Order of the gallery: "newest", "oldest", "name" or "size" (<see cref="GalleryOrder"/>).</summary>
    public string GallerySort { get; set; } = "newest";

    /// <summary>Thumbnails of the workspaces window: "small", "medium" or "large" (the quick panel keeps small ones).</summary>
    public string GalleryThumbnailSize { get; set; } = "medium";

    /// <summary>"Show the workspaces" of the quick panel: the side panel is open.</summary>
    public bool PanelWorkspacesOpen { get; set; }

    public bool OpenEditorAfterCapture { get; set; }
    public bool CopyToClipboardAfterCapture { get; set; } = true;

    /// <summary>
    /// A capture goes to the clipboard only: no file, unless the copy fails, the capture is edited or saved from its
    /// notification, or it is taken from the command line or in a series.
    /// </summary>
    public bool ClipboardOnly { get; set; }

    /// <summary>A watermark is drawn on new captures (see <see cref="CurrentWatermark"/>).</summary>
    public bool WatermarkEnabled { get; set; }
    public string WatermarkText { get; set; } = "";
    /// <summary>A picture used instead of the text; empty for the text.</summary>
    public string WatermarkImage { get; set; } = "";
    /// <summary>"bottom-right", "bottom-left", "top-right", "top-left" or "center".</summary>
    public string WatermarkPosition { get; set; } = "bottom-right";
    /// <summary>Height, in percent of the shorter side of the capture.</summary>
    public int WatermarkSize { get; set; } = 4;
    /// <summary>In percent.</summary>
    public int WatermarkOpacity { get; set; } = 60;
    /// <summary>From the edges, in percent of the shorter side of the capture.</summary>
    public int WatermarkMargin { get; set; } = 2;
    public string WatermarkColor { get; set; } = "#FFFFFFFF";

    /// <summary>The watermark for a new capture, or null when there is none (off, or nothing to draw).</summary>
    public Imaging.Watermark? CurrentWatermark()
    {
        if (!WatermarkEnabled) return null;
        var watermark = new Imaging.Watermark
        {
            Text = WatermarkText?.Trim() ?? "",
            ImagePath = string.IsNullOrWhiteSpace(WatermarkImage) ? null : WatermarkImage.Trim(),
            Position = Imaging.Watermark.PositionFromId(WatermarkPosition),
            Size = WatermarkSize,
            Opacity = WatermarkOpacity / 100.0,
            Margin = WatermarkMargin,
            Color = Editor.HexColor.TryParse(WatermarkColor, out var color) ? color : Avalonia.Media.Colors.White,
        };
        return watermark.IsValid() ? watermark : null;
    }
    /// <summary>Shows the quick panel after a capture (stored under its former name).</summary>
    [JsonPropertyName("ShowWorkspaceAfterCapture")]
    public bool ShowPanelAfterCapture { get; set; } = true;
    public bool IncludeCursor { get; set; }

    /// <summary>A short sound when a capture is saved or copied (off by default); once per interval series.</summary>
    public bool CaptureSound { get; set; }
    public int DelaySeconds { get; set; } = 3;
    /// <summary>The timer delays offered (settings, tray menu), in seconds.</summary>
    public static readonly int[] DelayChoices = [1, 2, 3, 5, 10, 15];

    /// <summary>The delays of the tray menu: <see cref="DelayChoices"/> and the one chosen in the settings, if typed by hand.</summary>
    public static IReadOnlyList<int> TimerChoices(int chosen) =>
        DelayChoices.Append(chosen).Where(d => d > 0).Distinct().Order().ToList();
    /// <summary>Starts with the user session, in the tray (stored under its former name).</summary>
    [JsonPropertyName("StartWithWindows")]
    public bool StartWithSession { get; set; }

    public string HotkeyRegion { get; set; } = "PrintScreen";
    public string HotkeyScreen { get; set; } = "Shift+PrintScreen";
    public string HotkeyWindow { get; set; } = "Alt+PrintScreen";
    public string HotkeyRepeat { get; set; } = "Ctrl+PrintScreen";
    public string HotkeyDelayed { get; set; } = "Ctrl+Shift+PrintScreen";
    public string HotkeyVideo { get; set; } = "Ctrl+Alt+PrintScreen";
    /// <summary>Text capture (OCR); none by default, PrintScreen combinations are all taken.</summary>
    public string HotkeyText { get; set; } = "";
    /// <summary>Reads a QR code or barcode; none by default.</summary>
    public string HotkeyQr { get; set; } = "";
    /// <summary>Scrolling capture, where the platform has it; none by default.</summary>
    public string HotkeyScrolling { get; set; } = "";
    /// <summary>Pauses or resumes the running recording; none by default.</summary>
    public string HotkeyPauseRecording { get; set; } = "";
    /// <summary>Shows or hides the quick panel ("My captures"); none by default.</summary>
    public string HotkeyQuickPanel { get; set; } = "";
    /// <summary>Picks the color of a pixel of the screen and copies it (no key by default).</summary>
    public string HotkeyColorPicker { get; set; } = "";
    /// <summary>Captures an area and pins it on the screen (no key by default).</summary>
    public string HotkeyPin { get; set; } = "";
    /// <summary>Starts or stops a series of captures at an interval (no key by default).</summary>
    public string HotkeyInterval { get; set; } = "";
    /// <summary>Opens the last capture in the editor (no key by default).</summary>
    public string HotkeyEditLast { get; set; } = "";
    /// <summary>Copies the last capture (no key by default).</summary>
    public string HotkeyCopyLast { get; set; } = "";
    /// <summary>Opens the image of the clipboard in the editor, as a new capture (no key by default).</summary>
    public string HotkeyOpenClipboard { get; set; } = "";
    /// <summary>Last values of the interval capture dialog: seconds between captures, number of captures.</summary>
    public int IntervalSeconds { get; set; } = 10;
    public int IntervalCount { get; set; } = 10;
    /// <summary>Last mode of the interval capture dialog: "region", "screen" or "all".</summary>
    public string IntervalMode { get; set; } = "region";
    /// <summary>Win+Shift+S captures an area with Snaplume instead of opening the Snipping Tool (Windows).</summary>
    public bool ReplaceSnippingShortcut { get; set; }
    /// <summary>OCR language tag ("fr-FR"...), empty for the system language.</summary>
    public string OcrLanguage { get; set; } = "";

    public bool VideoSystemAudio { get; set; } = true;
    public bool VideoMicrophone { get; set; }
    /// <summary>Microphone id (see IScreenRecorderFactory.Microphones), empty for the system's default one.</summary>
    public string VideoMicrophoneDevice { get; set; } = "";
    public bool VideoShowClicks { get; set; }
    /// <summary>The mouse pointer is drawn in the recordings.</summary>
    public bool VideoShowCursor { get; set; } = true;
    /// <summary>The video zooms in briefly around each mouse click.</summary>
    public bool VideoClickZoom { get; set; }
    /// <summary>
    /// Keys shown on screen during a recording: "off", "shortcuts" (combinations with Ctrl, Alt or Win, never what is
    /// typed) or "all" (Recording.KeystrokeModes).
    /// </summary>
    public string VideoKeystrokes { get; set; } = "shortcuts";
    public int VideoFramerate { get; set; } = 30;
    /// <summary>Webcam inlaid in a corner of the recording (picture-in-picture).</summary>
    public bool VideoWebcam { get; set; }
    /// <summary>Camera device name (ScreenRecorderLib), empty for the first camera found.</summary>
    public string VideoWebcamDevice { get; set; } = "";
    /// <summary>"TopLeft", "TopRight", "BottomLeft" or "BottomRight".</summary>
    public string VideoWebcamCorner { get; set; } = "BottomRight";
    /// <summary>Width of the webcam picture, in % of the width of the recorded area.</summary>
    public int VideoWebcamSize { get; set; } = 20;

    // Format of the recordings (Settings › Video › Video format, see Player.RecordingFormats). The defaults record
    // MP4 H.264 as always, with no conversion afterwards.
    /// <summary>"mp4", "hevc", "av1" or "webm" (Player.WebFormats.Id; animated WebP is not a recording format).</summary>
    public string VideoFormat { get; set; } = "mp4";
    /// <summary>"none", "high", "medium", "light", "discord", "nitro", "email" or "custom" (Player.RecordingCompression).</summary>
    public string VideoCompression { get; set; } = "none";
    /// <summary>Largest file for "custom", in MB.</summary>
    public double VideoCompressionMegabytes { get; set; } = 25;
    /// <summary>A recording converted afterwards keeps its MP4 H.264 original next to the converted file.</summary>
    public bool VideoKeepOriginal { get; set; }

    // Last choices of the player's "Export / compress" dialog (see Player.WebExportForm).
    /// <summary>"mp4", "hevc", "av1", "webm" or "webp" (Player.WebFormats.Id).</summary>
    public string WebExportFormat { get; set; } = "mp4";
    /// <summary>"high", "medium" or "light", used without a size to reach.</summary>
    public string WebExportQuality { get; set; } = "medium";
    /// <summary>"off", "discord", "nitro", "email" or "custom" (Player.SizeTargets).</summary>
    public string WebExportTarget { get; set; } = "off";
    /// <summary>Size typed for "custom", in MB.</summary>
    public double WebExportMegabytes { get; set; } = 10;

    /// <summary>
    /// Background of the space added around an image in the editor ("#AARRGGBB": white, transparent, black or a color
    /// of the user's), last chosen in the "Canvas size" dialog. Absent from older settings files: white.
    /// </summary>
    public string EditorCanvasBackground { get; set; } = "#FFFFFFFF";

    /// <summary>The colors chosen last, "#RRGGBB", the most recent first (<see cref="Editor.RecentColors"/>).</summary>
    public List<string> RecentColors { get; set; } = new();
    /// <summary>The programs of "Open with" (gallery and editor), chosen in Settings › General.</summary>
    public List<ExternalEditor> ExternalEditors { get; set; } = new();

    /// <summary>How the screen color picker copies a color: "hex", "rgb" or "hsl" (<see cref="Editor.ColorFormats"/>).</summary>
    public string ColorPickerFormat { get; set; } = "hex";

    /// <summary>The ratio of the last area selected: "free", "16:9", "4:3" or "1:1" (R during the selection).</summary>
    public string SelectionRatio { get; set; } = "free";

    /// <summary>Ratios added to the selection (R) and to the Crop tool, such as "9:16, 3:2" (<see cref="Capturing.CustomRatios"/>).</summary>
    public string CustomRatios { get; set; } = "";

    /// <summary>
    /// Captures older than this many days go to the trash (<see cref="CaptureCleanup"/>): 0 (off, the default), 7, 30,
    /// 90 or 365.
    /// </summary>
    public int CleanupDays { get; set; }

    // Last choices of the gallery's "Combine" dialog.
    /// <summary>"horizontal" or "vertical".</summary>
    public string CombineDirection { get; set; } = "horizontal";
    /// <summary>"start", "center" or "end".</summary>
    public string CombineAlign { get; set; } = "center";
    public int CombineSpacing { get; set; } = 20;
    /// <summary>"white", "transparent" or "black".</summary>
    public string CombineBackground { get; set; } = "white";

    // Last choices of the gallery's "Convert" dialog.
    /// <summary>"keep", "png", "jpeg" or "webp".</summary>
    public string BatchFormat { get; set; } = "png";
    /// <summary>"none", "percent" or "maxwidth".</summary>
    public string BatchResize { get; set; } = "none";
    public int BatchPercent { get; set; } = 50;
    public int BatchMaxWidth { get; set; } = 1280;

    /// <summary>
    /// The text of the captures is read in the background (OCR), and the gallery's search finds it; offered when an OCR
    /// engine is there.
    /// </summary>
    public bool SearchImageText { get; set; } = true;

    /// <summary>The ratio of the editor's Crop tool: "free", "original", "16:9", "4:3", "1:1" or "9:16".</summary>
    public string CropRatio { get; set; } = "free";

    /// <summary>The fixed size of the last area selected, "800x600"; empty for a free area (S during the selection).</summary>
    public string SelectionFixedSize { get; set; } = "";

    /// <summary>
    /// When a capture is announced by a notification with buttons: "auto" when neither the quick panel nor the editor
    /// shows it, "always" or "never". Problems (nothing scrolled, too large to copy) are always told.
    /// </summary>
    public string CaptureNotification { get; set; } = "auto";

    public static readonly string[] CaptureNotifications = ["auto", "always", "never"];

    /// <summary>
    /// Asks GitHub at startup and once a day whether a newer version was published (see <see cref="UpdateChecker"/>). Off by
    /// default: Snaplume contacts nothing unless the user asks for it.
    /// </summary>
    public bool CheckForUpdates { get; set; }
    public DateTime LastUpdateCheckUtc { get; set; }
    /// <summary>Version already announced by a notification: each new version is announced once.</summary>
    public string UpdateNotifiedVersion { get; set; } = "";
    /// <summary>Version the user asked not to be reminded of ("Don't remind me"): a newer one is offered again.</summary>
    public string UpdateSkippedVersion { get; set; } = "";

    /// <summary>Corners the webcam picture can be placed in (values of <see cref="VideoWebcamCorner"/>).</summary>
    public static readonly string[] WebcamCorners = { "TopLeft", "TopRight", "BottomLeft", "BottomRight" };

    public static string DefaultWorkspaceFolder =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyPictures), "Snaplume");

    /// <summary>
    /// Settings live next to the executable when a "portable" marker file is present
    /// (run without installation), otherwise in %APPDATA%\Snaplume (Windows) or ~/.config/Snaplume (Linux).
    /// </summary>
    public static string SettingsFolder { get; } = IsPortable
        ? AppContext.BaseDirectory
        : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Snaplume");

    internal static bool IsPortable => File.Exists(Path.Combine(AppContext.BaseDirectory, PortableUpdate.Marker));

    private static string SettingsFile => Path.Combine(SettingsFolder, "settings.json");

    /// <summary>Numbers written as text in a hand-edited file ("DelaySeconds": "5") are read too.</summary>
    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true, NumberHandling = JsonNumberHandling.AllowReadingFromString };

    /// <summary>Settings folder used before the project was renamed Snaplume.</summary>
    private const string LegacyName = "LibreCapture";

    /// <summary>
    /// settings.json exists but could not be read (<see cref="Load"/>): the defaults are used, and a copy of the file
    /// was kept as settings.json.bak before the next save replaces it. Not saved; for the interface to tell the user.
    /// </summary>
    [JsonIgnore]
    public bool LoadFailed { get; private set; }

    public static AppSettings Load()
    {
        var migrated = MigrateLegacyFolder();
        AppSettings? settings = null;
        bool failed = false;
        if (File.Exists(SettingsFile))
        {
            try
            {
                settings = JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(SettingsFile), JsonOptions)
                           ?? throw new JsonException("settings.json ne contient que null");
            }
            catch (Exception ex)
            {
                ErrorLog.Write("Lecture des paramètres", ex);
                failed = true;
                // The defaults will overwrite the file on the next save: keep a copy for the user.
                BackUpUnreadableFile();
            }
        }
        settings ??= new AppSettings();
        settings.LoadFailed = failed;
        settings.Sanitize();
        // The installer may have registered the start with the session: show it checked, so that saving keeps it.
        if (!settings.StartWithSession && AppServices.HasPlatform && AppServices.Platform.Shell.StartsWithSession) settings.StartWithSession = true;
        if (migrated && settings.StartWithSession)
        {
            try
            {
                settings.ApplyStartWithSession();
            }
            catch (Exception ex)
            {
                ErrorLog.Write("Démarrage avec la session", ex);
            }
        }
        return settings;
    }

    /// <summary>
    /// The language saved in the settings, read without loading them (no migration, no side effect): for the answers
    /// given before the application starts (--help). Empty for the system language.
    /// </summary>
    public static string PeekLanguage()
    {
        try
        {
            if (!File.Exists(SettingsFile)) return "";
            using var document = JsonDocument.Parse(File.ReadAllText(SettingsFile));
            return document.RootElement.ValueKind == JsonValueKind.Object
                   && document.RootElement.TryGetProperty(nameof(Language), out var language)
                   && language.ValueKind == JsonValueKind.String
                ? language.GetString() ?? ""
                : "";
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            return "";
        }
    }

    private static void BackUpUnreadableFile()
    {
        try
        {
            File.Copy(SettingsFile, SettingsFile + ".bak", overwrite: true);
        }
        catch (Exception ex)
        {
            ErrorLog.Write("Copie des paramètres illisibles", ex);
        }
    }

    /// <summary>
    /// Repairs values a hand-edited or older settings.json may contain: null texts,
    /// relative folders, out-of-range numbers.
    /// </summary>
    public void Sanitize()
    {
        var defaults = new AppSettings();
        Language ??= defaults.Language;
        Theme ??= defaults.Theme;
        if (FileNamePrefix is { } prefix) FileNameTemplate = global::Snaplume.Core.FileNameTemplate.FromLegacyPrefix(prefix);
        FileNamePrefix = null;
        if (string.IsNullOrWhiteSpace(FileNameTemplate)) FileNameTemplate = defaults.FileNameTemplate;
        GallerySort = GalleryOrder.Id(GalleryOrder.FromId(GallerySort));
        GalleryThumbnailSize = GalleryOrder.Id(GalleryOrder.SizeFromId(GalleryThumbnailSize));
        ImageFormat = ImageFormat is "png" or "jpg" or "webp" ? ImageFormat : defaults.ImageFormat;
        HotkeyRegion ??= defaults.HotkeyRegion;
        HotkeyScreen ??= defaults.HotkeyScreen;
        HotkeyWindow ??= defaults.HotkeyWindow;
        HotkeyRepeat ??= defaults.HotkeyRepeat;
        HotkeyDelayed ??= defaults.HotkeyDelayed;
        HotkeyVideo ??= defaults.HotkeyVideo;
        HotkeyText ??= defaults.HotkeyText;
        HotkeyQr ??= defaults.HotkeyQr;
        HotkeyScrolling ??= defaults.HotkeyScrolling;
        HotkeyPauseRecording ??= defaults.HotkeyPauseRecording;
        HotkeyQuickPanel ??= defaults.HotkeyQuickPanel;
        HotkeyColorPicker ??= defaults.HotkeyColorPicker;
        HotkeyPin ??= defaults.HotkeyPin;
        HotkeyInterval ??= defaults.HotkeyInterval;
        HotkeyEditLast ??= defaults.HotkeyEditLast;
        HotkeyCopyLast ??= defaults.HotkeyCopyLast;
        HotkeyOpenClipboard ??= defaults.HotkeyOpenClipboard;
        IntervalSeconds = Math.Clamp(IntervalSeconds, IntervalSeries.MinInterval, IntervalSeries.MaxInterval);
        IntervalCount = Math.Clamp(IntervalCount, IntervalSeries.MinCount, IntervalSeries.MaxCount);
        IntervalMode = IntervalModes.Id(IntervalModes.Parse(IntervalMode));
        ExternalEditors = global::Snaplume.Core.ExternalEditors.Clean(ExternalEditors);
        RecentColors = Editor.RecentColors.Read(RecentColors).Select(c => Editor.ColorFormats.Format(c, Editor.ColorFormat.Hex)).ToList();
        ColorPickerFormat = Editor.ColorFormats.Id(Editor.ColorFormats.FromId(ColorPickerFormat));
        CaptureNotification = CaptureNotifications.FirstOrDefault(n => string.Equals(n, CaptureNotification?.Trim(), StringComparison.OrdinalIgnoreCase))
                              ?? defaults.CaptureNotification;
        CustomRatios = Capturing.CustomRatios.Format(Capturing.CustomRatios.Parse(CustomRatios));
        var selectionRatios = Capturing.SelectionShape.RatiosWith(CustomRatios);
        SelectionRatio = selectionRatios[Capturing.SelectionShape.RatioIndex(SelectionRatio, selectionRatios)].Name;
        var cropRatios = Editor.CropRatios.AllWith(CustomRatios);
        CropRatio = cropRatios[Editor.CropRatios.Index(CropRatio, cropRatios)].Name;
        CleanupDays = CaptureCleanup.Normalize(CleanupDays);
        CombineDirection = CombineDirection is "horizontal" or "vertical" ? CombineDirection : defaults.CombineDirection;
        CombineAlign = CombineAlign is "start" or "center" or "end" ? CombineAlign : defaults.CombineAlign;
        CombineSpacing = Math.Clamp(CombineSpacing, 0, 100);
        CombineBackground = CombineBackground is "white" or "transparent" or "black" ? CombineBackground : defaults.CombineBackground;
        BatchFormat = BatchFormat is "keep" or "png" or "jpeg" or "webp" ? BatchFormat : defaults.BatchFormat;
        BatchResize = BatchResize is "none" or "percent" or "maxwidth" ? BatchResize : defaults.BatchResize;
        BatchPercent = Math.Clamp(BatchPercent, 1, 99);
        BatchMaxWidth = Math.Clamp(BatchMaxWidth, 16, 20000);
        SelectionFixedSize = Capturing.SelectionShape.ParseSize(SelectionFixedSize) is { } fixedSize ? Capturing.SelectionShape.FormatSize(fixedSize) : "";
        OcrLanguage ??= defaults.OcrLanguage;
        UpdateNotifiedVersion ??= defaults.UpdateNotifiedVersion;
        UpdateSkippedVersion ??= defaults.UpdateSkippedVersion;
        if (LastUpdateCheckUtc > DateTime.UtcNow) LastUpdateCheckUtc = default;

        WorkspaceFolder = NormalizeFolder(WorkspaceFolder) ?? defaults.WorkspaceFolder;
        // A leading dot would be a hidden folder, not a workspace (".snaplume" holds the annotations).
        ActiveWorkspace = ActiveWorkspace?.Trim() is { } active && Workspaces.IsPlainName(active) && !active.StartsWith('.') ? active : "";
        // Valid names and absolute folders only, names compared without case like the sub-folders.
        var customFolders = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var (name, folder) in WorkspaceFolders ?? new())
        {
            if (name is { } n && Workspaces.IsPlainName(n) && !n.StartsWith('.') && NormalizeFolder(folder) is { } full) customFolders.TryAdd(n, full);
        }
        WorkspaceFolders = customFolders;

        JpegQuality = Math.Clamp(JpegQuality, 10, 100);
        WebpQuality = Math.Clamp(WebpQuality, 10, 100);
        DelaySeconds = Math.Clamp(DelaySeconds, 0, 60);
        VideoFramerate = Math.Clamp(VideoFramerate, 5, 60);
        VideoMicrophoneDevice = VideoMicrophoneDevice?.Trim() ?? defaults.VideoMicrophoneDevice;
        VideoWebcamDevice = VideoWebcamDevice?.Trim() ?? defaults.VideoWebcamDevice;
        VideoKeystrokes = global::Snaplume.Recording.KeystrokeModes.Id(global::Snaplume.Recording.KeystrokeModes.Parse(VideoKeystrokes));
        VideoWebcamCorner = WebcamCorners.FirstOrDefault(c => string.Equals(c, VideoWebcamCorner, StringComparison.OrdinalIgnoreCase))
                            ?? defaults.VideoWebcamCorner;
        VideoWebcamSize = Math.Clamp(VideoWebcamSize, 10, 40);
        WebExportFormat = Player.WebFormats.Id(Player.WebFormats.FromId(WebExportFormat));
        // "original" is the conversion of recordings, not a choice of the export dialog.
        WebExportQuality = Player.WebFormats.QualityFromId(WebExportQuality) is var quality && quality != Player.WebQuality.Original
            ? Player.WebFormats.QualityId(quality)
            : defaults.WebExportQuality;
        VideoFormat = Player.WebFormats.Id(Player.RecordingFormats.FromId(VideoFormat));
        VideoCompression = Player.RecordingCompression.Normalize(VideoCompression);
        VideoCompressionMegabytes = double.IsFinite(VideoCompressionMegabytes)
            ? Math.Clamp(VideoCompressionMegabytes, Player.SizeTargets.MinMegabytes, Player.SizeTargets.MaxMegabytes)
            : defaults.VideoCompressionMegabytes;
        WebExportTarget = WebExportTarget is Player.SizeTargets.Discord or Player.SizeTargets.Nitro or Player.SizeTargets.Email or Player.SizeTargets.Custom
            ? WebExportTarget
            : Player.SizeTargets.Off;
        WebExportMegabytes = double.IsFinite(WebExportMegabytes)
            ? Math.Clamp(WebExportMegabytes, Player.SizeTargets.MinMegabytes, Player.SizeTargets.MaxMegabytes)
            : defaults.WebExportMegabytes;
        WatermarkText = (WatermarkText ?? "").Trim() is var watermarkText && watermarkText.Length > 200 ? watermarkText[..200] : watermarkText;
        WatermarkImage = WatermarkImage?.Trim() is { Length: > 0 } image && Imaging.Watermark.IsSafeImagePath(image) ? image : "";
        WatermarkPosition = Imaging.Watermark.PositionId(Imaging.Watermark.PositionFromId(WatermarkPosition));
        WatermarkSize = Math.Clamp(WatermarkSize, (int)Imaging.Watermark.MinSize, (int)Imaging.Watermark.MaxSize);
        WatermarkOpacity = Math.Clamp(WatermarkOpacity, 10, 100);
        WatermarkMargin = Math.Clamp(WatermarkMargin, 0, (int)Imaging.Watermark.MaxMargin);
        WatermarkColor = Editor.HexColor.TryParse(WatermarkColor, out var watermarkColor)
            ? Editor.HexColor.Format(watermarkColor)
            : defaults.WatermarkColor;
        EditorCanvasBackground = Editor.HexColor.TryParse(EditorCanvasBackground, out var canvasBackground)
            ? Editor.HexColor.Format(canvasBackground)
            : defaults.EditorCanvasBackground;
    }

    /// <summary>Full path of a folder, or null if it is relative or invalid.</summary>
    private static string? NormalizeFolder(string? folder)
    {
        if (string.IsNullOrWhiteSpace(folder) || !Path.IsPathFullyQualified(folder)) return null;
        try
        {
            return Path.GetFullPath(folder);
        }
        catch (Exception)
        {
            return null;
        }
    }

    /// <summary>Moves %APPDATA%\LibreCapture to %APPDATA%\Snaplume on first launch after the rename.</summary>
    private static bool MigrateLegacyFolder()
    {
        if (IsPortable) return false;
        var legacy = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), LegacyName);
        if (Directory.Exists(SettingsFolder) || !Directory.Exists(legacy)) return false;
        try
        {
            Directory.Move(legacy, SettingsFolder);
            return true;
        }
        catch (Exception ex)
        {
            ErrorLog.Write("Migration des paramètres", ex);
            return false;
        }
    }

    /// <summary>Configured folder replaced for this session by <see cref="UseFallbackFolder"/>.</summary>
    private string? _unavailableFolder;
    private string? _fallbackFolder;

    /// <summary>
    /// Uses another capture folder for this session only, when the configured one cannot be
    /// created (USB drive or network share not connected): settings.json keeps the configured one.
    /// </summary>
    public void UseFallbackFolder(string folder)
    {
        _unavailableFolder ??= WorkspaceFolder;
        _fallbackFolder = folder;
        WorkspaceFolder = folder;
    }

    /// <summary>Writes the settings atomically (a crash never leaves a truncated file). Throws on failure.</summary>
    /// <summary>
    /// Raised when <see cref="TrySave"/> fails (read-only file, full disk...): the app tells the user once, since the
    /// choices made meanwhile would be lost at the next start.
    /// </summary>
    public static event Action<Exception>? SaveFailed;

    /// <summary><see cref="Save"/> for a choice remembered on the way (a sort order, a panel opened...): a failure is logged and reported through <see cref="SaveFailed"/>.</summary>
    public bool TrySave()
    {
        try
        {
            Save();
            return true;
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            // The choice still applies until Snaplume quits.
            ErrorLog.Write("Enregistrement des paramètres", ex);
            SaveFailed?.Invoke(ex);
            return false;
        }
    }

    /// <summary>The settings as written to the disk: the configured folder, even while a fallback one is used.</summary>
    private AppSettings ForDisk()
    {
        if (_unavailableFolder == null || !string.Equals(WorkspaceFolder, _fallbackFolder, StringComparison.OrdinalIgnoreCase)) return this;
        var data = Clone();
        data.WorkspaceFolder = _unavailableFolder;
        return data;
    }

    /// <summary>The settings as a JSON file, the same as settings.json (Settings › General › Export).</summary>
    public string ToJson() => JsonSerializer.Serialize(ForDisk(), JsonOptions);

    /// <summary>Largest settings file accepted by <see cref="Imported"/>.</summary>
    public const int MaxImportBytes = 1024 * 1024;

    /// <summary>
    /// Settings read from an exported file, to replace <paramref name="current"/>: checked and completed like settings.json.
    /// What belongs to this computer stays: the update state, and the capture folder when the file's does not exist here
    /// (with the workspaces that have their own folder).
    /// </summary>
    /// <exception cref="InvalidDataException">Not a settings file of Snaplume.</exception>
    public static AppSettings Imported(string json, AppSettings current)
    {
        AppSettings? imported;
        try
        {
            using (var document = JsonDocument.Parse(json))
            {
                // Any JSON object would give the defaults: at least one name must be a setting.
                if (document.RootElement.ValueKind != JsonValueKind.Object ||
                    !document.RootElement.EnumerateObject().Any(p => typeof(AppSettings).GetProperty(p.Name) != null))
                    throw new InvalidDataException(Loc.T("Settings.Backup.Invalid"));
            }
            imported = JsonSerializer.Deserialize<AppSettings>(json, JsonOptions);
        }
        catch (JsonException ex)
        {
            throw new InvalidDataException(Loc.T("Settings.Backup.Invalid"), ex);
        }
        if (imported == null) throw new InvalidDataException(Loc.T("Settings.Backup.Invalid"));
        imported.Sanitize();
        bool folderHere;
        try
        {
            // Nothing is created before the user confirms: a missing folder whose parent exists is created when applied.
            string folder = Path.GetFullPath(imported.WorkspaceFolder);
            folderHere = Directory.Exists(folder) || Path.GetDirectoryName(folder) is { } parent && Directory.Exists(parent);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            folderHere = false;
        }
        if (!folderHere)
        {
            imported.WorkspaceFolder = current.WorkspaceFolder;
            imported.WorkspaceFolders = new Dictionary<string, string>(current.WorkspaceFolders, StringComparer.OrdinalIgnoreCase);
        }
        imported.ActiveWorkspace = "";
        imported.KeepLocalStateOf(current);
        return imported;
    }

    /// <summary>The default settings in place of <paramref name="current"/>, keeping the capture folder and the workspaces.</summary>
    public static AppSettings Reset(AppSettings current)
    {
        var reset = new AppSettings
        {
            WorkspaceFolder = current.WorkspaceFolder,
            WorkspaceFolders = new Dictionary<string, string>(current.WorkspaceFolders, StringComparer.OrdinalIgnoreCase),
            ActiveWorkspace = current.ActiveWorkspace,
            // Registered with the system (by the installer, often): not a preference to reset.
            StartWithSession = current.StartWithSession,
        };
        reset.Sanitize();
        reset.KeepLocalStateOf(current);
        return reset;
    }

    private void KeepLocalStateOf(AppSettings current)
    {
        LastUpdateCheckUtc = current.LastUpdateCheckUtc;
        UpdateNotifiedVersion = current.UpdateNotifiedVersion;
        UpdateSkippedVersion = current.UpdateSkippedVersion;
    }

    public void Save()
    {
        var data = ForDisk();
        Directory.CreateDirectory(SettingsFolder);
        var temp = SettingsFile + ".tmp";
        try
        {
            // Flushed to the disk before the rename: a power cut then leaves the old file or the new one, never an empty one.
            using (var stream = new FileStream(temp, FileMode.Create, FileAccess.Write, FileShare.None))
            {
                JsonSerializer.Serialize(stream, data, JsonOptions);
                stream.Flush(flushToDisk: true);
            }
            File.Move(temp, SettingsFile, overwrite: true);
        }
        catch
        {
            try
            {
                File.Delete(temp);
            }
            catch (Exception)
            {
                // The original error matters more.
            }
            throw;
        }
    }

    /// <summary>
    /// A copy to edit (the settings dialog) with its own list of workspace folders. The folder used in place of an
    /// unavailable one (<see cref="UseFallbackFolder"/>) is kept: saved unchanged, the copy still writes the configured one.
    /// </summary>
    public AppSettings Clone()
    {
        var copy = (AppSettings)MemberwiseClone();
        copy.WorkspaceFolders = new Dictionary<string, string>(WorkspaceFolders, StringComparer.OrdinalIgnoreCase);
        copy.RecentColors = new List<string>(RecentColors);
        copy.ExternalEditors = ExternalEditors.Select(e => new ExternalEditor { Name = e.Name, Path = e.Path }).ToList();
        return copy;
    }

    /// <summary>Turns the start with the user session on or off, as <see cref="StartWithSession"/> says.</summary>
    public void ApplyStartWithSession()
    {
        if (AppServices.Platform.Has(Platform.PlatformFeatures.StartWithSession))
            AppServices.Platform.Shell.SetStartWithSession(StartWithSession);
    }
}
