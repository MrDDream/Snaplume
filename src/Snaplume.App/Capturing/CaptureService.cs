using System.Globalization;
using Avalonia.Controls;
using Avalonia.Threading;
using Snaplume.Capturing;
using Snaplume.Editor;
using Snaplume.Imaging;
using Snaplume.Platform;
using PixelRect = Snaplume.Capturing.PixelRect;

namespace Snaplume.Core;

/// <summary>
/// Screenshots: area selection, monitor, all monitors, active window, same area again, scrolling capture; then
/// saved into the active workspace, copied, and shown as the settings ask. Also the text (OCR) and code (QR)
/// captures, and picking an image to insert in the editor. Every screen access goes through the platform services.
/// </summary>
public sealed class CaptureService
{
    private readonly App _app;
    private readonly ScreenOperation _operation = new();
    private PixelRect? _lastRegion; // absolute screen coordinates
    /// <summary>The area of the interval capture in progress (<see cref="CaptureSeriesShotAsync"/>), absolute.</summary>
    private PixelRect? _seriesArea;
    /// <summary>The area of the series was no longer entirely on the screen.</summary>
    private bool _seriesAreaLost;
    /// <summary>Where the capture of the command line goes (<c>--output</c>, <c>--format</c>, <c>--clipboard</c>).</summary>
    private CaptureTarget? _target;
    /// <summary>A shot of an interval series after the first: no capture sound.</summary>
    private bool _seriesSilent;
    /// <summary>Cancelled by <see cref="StopThen"/>: the capture in progress ends as soon as possible.</summary>
    private CancellationTokenSource _stop = new();
    private Action? _afterEnd;

    public event Action<string>? CaptureSaved;

    public CaptureService(App app) => _app = app;

    private AppSettings Settings => _app.Settings;
    private IPlatform Platform => _app.Platform;

    /// <summary>The last capture failed (an error was shown), rather than being cancelled: the command line exits with 1.</summary>
    public bool LastCaptureFailed { get; private set; }

    /// <summary>True while a capture (or a text or code capture) is in progress.</summary>
    public bool IsBusy => _operation.IsBusy;

    /// <summary>Announces a file added to the workspace by another feature (e.g. a video).</summary>
    /// <summary>The file is marked as made by Snaplume (<see cref="SidecarFiles.MarkCaptured"/>), then announced.</summary>
    public void NotifySaved(string path)
    {
        SidecarFiles.MarkCaptured(path);
        CaptureSaved?.Invoke(path);
    }

    /// <summary>
    /// Ends the capture in progress as soon as possible (countdown and selection cancelled, scrolling
    /// stopped: what was captured is still saved, and the mouse put back), then runs the action once
    /// the service is idle (immediately, through the dispatcher, if nothing is being captured).
    /// </summary>
    public void StopThen(Action action)
    {
        if (!IsBusy)
        {
            Dispatcher.UIThread.Post(action);
            return;
        }
        _afterEnd += action;
        _stop.Cancel();
        RegionSelectorWindow.CancelCurrent();
    }

    /// <param name="delaySeconds">Timer, e.g. to capture an open menu.</param>
    /// <param name="hide">Window to hide during the capture (e.g. the workspace).</param>
    /// <param name="settleMs">Pause letting a menu or window disappear before the screenshot.</param>
    /// <param name="quiet">Only save (and copy): no editor, no workspace, no notification.</param>
    /// <param name="forceSave">Saved even when <see cref="AppSettings.ClipboardOnly"/> (command line).</param>
    /// <returns>Path of the saved file, or null if cancelled (or copied to the clipboard only, see <see cref="AppSettings.ClipboardOnly"/>).</returns>
    public async Task<string?> CaptureAsync(CaptureKind mode, int delaySeconds = 0, Window? hide = null, int settleMs = 0, bool quiet = false,
        bool forceSave = false) =>
        (await CaptureCoreAsync(mode, delaySeconds, hide, settleMs, quiet, forceSave))?.Path;

    /// <summary>The area of the last region capture (absolute screen coordinates), or null.</summary>
    public PixelRect? LastRegion => _lastRegion;

    /// <summary>
    /// A capture of the command line: <paramref name="region"/> taken as it is (no selection), kept where
    /// <paramref name="target"/> says. Quiet when Snaplume quits after it.
    /// </summary>
    /// <returns>Saved (or copied), cancelled, or an area not entirely on the screens.</returns>
    public async Task<SeriesShot> CaptureForCommandLineAsync(CaptureKind mode, int delaySeconds, CaptureTarget? target, PixelRect? region, bool quiet)
    {
        _target = target;
        _seriesArea = region;
        _seriesAreaLost = false;
        try
        {
            // Always saved without --clipboard, even with "clipboard only": a script expects a file.
            var shot = await CaptureCoreAsync(region != null ? CaptureKind.RepeatLast : mode, delaySeconds, null, 100, quiet, forceSave: true);
            return shot != null ? SeriesShot.Saved : _seriesAreaLost ? SeriesShot.AreaLost : SeriesShot.Cancelled;
        }
        finally
        {
            _target = null;
            _seriesArea = null;
        }
    }

    /// <summary>
    /// One capture of a series (<see cref="Capturing.IntervalCapture"/>): quiet and always saved. With an area, that very area
    /// (never the selection, even when it left the screen); otherwise <paramref name="mode"/>, the selection for a region.
    /// </summary>
    public async Task<SeriesShot> CaptureSeriesShotAsync(CaptureKind mode, PixelRect? area, bool first = true)
    {
        // Another capture, or a video choosing its area.
        if (!_operation.CanBegin) return SeriesShot.Busy;
        _seriesArea = area;
        _seriesAreaLost = false;
        _seriesSilent = !first;
        try
        {
            var path = await CaptureAsync(area != null ? CaptureKind.RepeatLast : mode, quiet: true);
            return path != null ? SeriesShot.Saved : _seriesAreaLost ? SeriesShot.AreaLost : SeriesShot.Cancelled;
        }
        finally
        {
            _seriesArea = null;
            _seriesSilent = false;
        }
    }

    /// <summary>
    /// <see cref="CaptureAsync"/>, also giving the captured pixels (as taken, before a lossy format, watermark included).
    /// The path is null for a capture copied to the clipboard only; a quiet capture always has a file.
    /// </summary>
    private async Task<(string? Path, PixelBuffer Image)?> CaptureCoreAsync(CaptureKind mode, int delaySeconds, Window? hide, int settleMs, bool quiet,
        bool forceSave = false)
    {
        if (!Begin(hide, out var stop)) return null;
        LastCaptureFailed = false;
        try
        {
            bool clipboardOnly = _target is { } target ? target.ClipboardOnly : Settings.ClipboardOnly && !quiet && !forceSave;
            if (await CaptureAndSaveAsync(mode, delaySeconds, settleMs, clipboardOnly, stop) is not { } saved)
                return null;
            PlayShutter();
            var (path, image, nothingScrolled, keep) = saved;
            if (path == null)
            {
                try
                {
                    if (!stop.IsCancellationRequested) ShowClipboardResult(image, keep, nothingScrolled);
                }
                catch (Exception ex)
                {
                    ErrorLog.Write("Capture copiée, suite", ex);
                }
                return (null, image);
            }

            // The file is saved: what follows may fail without losing it, and its path is returned.
            try
            {
                await AfterSaveAsync(path, image, nothingScrolled, quiet, stop);
            }
            catch (Exception ex)
            {
                ErrorLog.Write("Capture enregistrée, suite", ex);
                _app.Tray?.ShowWarning(Loc.T("Capture.Saved"), Loc.T("Capture.AfterSaveFailed", Path.GetFileName(path), ex.Message));
            }
            return (path, image);
        }
        catch (OperationCanceledException)
        {
            // Stopped, or the system's permission to capture the screen refused (Wayland portal).
            return null;
        }
        catch (Exception ex)
        {
            ErrorLog.Write("Capture", ex);
            LastCaptureFailed = true;
            _app.Tray?.ShowError(Loc.T("Capture.Failed"), ex.Message);
            return null;
        }
        finally
        {
            End();
        }
    }

    /// <summary>The capture sound, when chosen; once per interval series (its first shot).</summary>
    private void PlayShutter()
    {
        if (!Settings.CaptureSound || _seriesSilent) return;
        try
        {
            Platform.Sound.PlayCaptureSound();
        }
        catch (Exception ex)
        {
            ErrorLog.Write("Son de capture", ex);
        }
    }

    /// <summary>Countdown, area, screenshot (or scrolling capture), then the file written into the workspace.</summary>
    /// <returns>The saved file and its image; null if cancelled.</returns>
    /// <param name="clipboardOnly">Copied instead of saved; saved all the same, with a warning, when the copy fails.</param>
    /// <returns>
    /// The saved file (null when copied only) and the image as it leaves Snaplume (watermark included); <c>Keep</c>
    /// saves it later (the capture as taken and its watermark), from the notification of a capture copied only.
    /// </returns>
    private async Task<(string? Path, PixelBuffer Image, bool NothingScrolled, Func<Task<string?>> Keep)?> CaptureAndSaveAsync(CaptureKind mode,
        int delaySeconds, int settleMs, bool clipboardOnly, CancellationToken stop)
    {
        await _operation.SettleAsync(settleMs);
        if (delaySeconds > 0) await CountdownAsync(delaySeconds, stop);
        if (stop.IsCancellationRequested) return null;

        var platform = Platform;
        string? title = null;
        // The active window is read before anything of Snaplume can take its place.
        var window = FileNameTemplate.UsesWindow(Settings.FileNameTemplate) ? ReadWindowInfo(platform) : null;
        PixelRect? activeWindow = null;
        if (mode == CaptureKind.ActiveWindow)
        {
            if (platform.Has(PlatformFeatures.ActiveWindow)) activeWindow = ReadForegroundWindow(platform);
            if (activeWindow == null && platform.Screen is IInteractiveCapture interactive)
            {
                // Wayland: the desktop's own dialog lets the user pick the window; its image follows the usual way.
                var picked = await interactive.CaptureInteractiveAsync(stop);
                return await FinishAsync(picked, false);
            }
            if (activeWindow == null)
            {
                // Not possible here (Wayland) or unknown: the user clicks the window instead, and is told why.
                mode = CaptureKind.Region;
                title = Loc.T("Capture.ActiveWindowUnavailable");
            }
        }
        if (mode == CaptureKind.Scrolling && !platform.Has(PlatformFeatures.ScrollingCapture))
        {
            mode = CaptureKind.Region;
            title = Loc.T("Scroll.Unavailable");
        }

        // The desktop image (every monitor) is held only while the area is chosen.
        if (await SelectAreaAsync(mode, activeWindow, title, stop) is not { } selected) return null;
        if (mode is CaptureKind.Region or CaptureKind.RepeatLast) _lastRegion = selected.Area;

        PixelBuffer image;
        bool nothingScrolled = false;
        if (selected.Image is { } cropped)
        {
            image = cropped;
        }
        else
        {
            var result = await RunScrollingAsync(platform, selected.Monitors, selected.Area, stop);
            if (result == null)
            {
                _app.Tray?.ShowWarning(Loc.T("Scroll.PointerRefusedTitle"), Loc.T("Scroll.PointerRefused"));
                return null;
            }
            image = result.Image;
            nothingScrolled = result.NothingScrolled;
        }
        return await FinishAsync(image, nothingScrolled);

        async Task<(string? Path, PixelBuffer Image, bool NothingScrolled, Func<Task<string?>> Keep)?> FinishAsync(PixelBuffer image,
            bool nothingScrolled)
        {
            var watermark = Settings.CurrentWatermark();
            var output = image;
            if (watermark != null)
            {
                try
                {
                    output = WatermarkRenderer.Apply(image, watermark);
                }
                catch (Exception ex)
                {
                    // The capture is kept without it.
                    ErrorLog.Write("Filigrane", ex);
                    watermark = null;
                }
            }
            if (clipboardOnly)
            {
                if (await CopyOnlyAsync(Platform.Clipboard, output))
                    return (null, output, nothingScrolled, Keeper(image, output, watermark, window));
                // Never lost: saved, and said why.
                _app.Tray?.ShowWarning(Loc.T("Capture.Saved"), Loc.T("Capture.ClipboardOnlyFailed"));
            }
            // Even when Snaplume is quitting: what was captured is kept.
            var saved = await SaveToWorkspaceAsync(image, output, watermark, window);
            return (saved, output, nothingScrolled, SaveOnce.Saved(saved).GetAsync);
        }
    }

    /// <summary>
    /// Saves a capture copied only, when asked from its notification, pin or editor: once, however many times it is asked
    /// (the same task while it is being written), and again if the file was deleted since. With a watermark, the capture
    /// as taken waits in a temporary file rather than in memory: the notification may be kept for the whole session.
    /// </summary>
    private Func<Task<string?>> Keeper(PixelBuffer image, PixelBuffer output, Watermark? watermark, ActiveWindowInfo? window)
    {
        Task<string>? clean = null;
        if (watermark != null)
        {
            // Lossless, in the background; on failure the image itself is kept.
            var taken = image;
            clean = Task.Run(() => TempExports.Write(taken, "capture.png"));
            image = null!;
        }
        async Task<string?> SaveAsync()
        {
            try
            {
                var original = image;
                if (clean != null)
                {
                    try
                    {
                        original = await Task.Run(async () => ImageIO.Load(await clean));
                    }
                    catch (Exception ex)
                    {
                        // The temporary file is gone: the watermarked image is saved as it is.
                        ErrorLog.Write("Capture copiée : image d'origine", ex);
                        original = output;
                    }
                }
                var path = await SaveToWorkspaceAsync(original, output, original == output ? null : watermark, window);
                CaptureSaved?.Invoke(path);
                return path;
            }
            catch (Exception ex)
            {
                ErrorLog.Write("Enregistrement de la capture copiée", ex);
                _app.Tray?.ShowError(Loc.T("Capture.Failed"), ex.Message);
                return null;
            }
        }
        return new SaveOnce(SaveAsync).GetAsync;
    }

    /// <summary>Announces, copies and shows a capture once saved.</summary>
    private async Task AfterSaveAsync(string path, PixelBuffer image, bool nothingScrolled, bool quiet, CancellationToken stop)
    {
        try
        {
            CaptureSaved?.Invoke(path);
        }
        catch (Exception ex)
        {
            // The gallery could not show it yet: the file is in the workspace all the same.
            ErrorLog.Write("Annonce de la capture", ex);
        }

        bool tooLargeToCopy = Settings.CopyToClipboardAfterCapture && ClipboardCopy.IsTooLarge(image);
        bool copied = Settings.CopyToClipboardAfterCapture && !tooLargeToCopy && await TryCopyAsync(Platform, image);
        if (tooLargeToCopy) ErrorLog.Write("Copie de la capture", $"{image.Width} x {image.Height} px : trop grande, non copiée");
        if (nothingScrolled) ErrorLog.Write("Capture défilante", "Rien n'a défilé");

        if (!quiet && !stop.IsCancellationRequested) ShowResult(path, image, copied, tooLargeToCopy, nothingScrolled);
        WarnIfWorkspaceUnavailable();
    }

    private static PixelRect? ReadForegroundWindow(IPlatform platform)
    {
        try
        {
            return platform.Windows.ForegroundWindowBounds();
        }
        catch (Exception ex)
        {
            ErrorLog.Write("Capture de la fenêtre active", ex);
            return null;
        }
    }

    /// <summary>Scrolls the area and stitches it, with the Stop bar next to it.</summary>
    /// <param name="monitors">Bounds of the monitors, absolute physical coordinates.</param>
    /// <returns>Null if the system refused the control of the mouse.</returns>
    private async Task<ScrollCaptureResult?> RunScrollingAsync(IPlatform platform, IReadOnlyList<PixelRect> monitors, PixelRect area,
        CancellationToken stop)
    {
        var capture = new ScrollingCapture(platform.Pointer, platform.Screen.CreateGrabber, monitors)
        {
            CreateBar = (target, stopClicked) =>
            {
                var bar = new ScrollStopBar(target);
                bar.StopClicked += stopClicked;
                bar.Show();
                return bar;
            },
            // A selection opening (another feature) must not have the wheel turning under it.
            ExternalStop = () => _app.IsExiting || RegionSelectorWindow.IsOpen,
        };
        return await capture.RunAsync(area, stop);
    }

    /// <summary>Hidden window back, editor or quick panel, and a notification when nothing else shows the result.</summary>
    private void ShowResult(string path, PixelBuffer image, bool copied, bool tooLargeToCopy, bool nothingScrolled)
    {
        var panelShown = true;
        if (_operation.HasHiddenWindow)
        {
            // Bring back the window hidden for the capture (quick panel or workspace).
            _operation.RestoreWindow(activate: true);
        }
        else if (Settings.ShowPanelAfterCapture)
        {
            _app.ShowQuickPanel();
        }
        else panelShown = false;

        if (Settings.OpenEditorAfterCapture) _app.OpenEditor(path);

        var name = Path.GetFileName(path);
        void Open() => _app.OpenEditor(path);
        // Problems are always told, whatever else shows the capture.
        if (nothingScrolled)
            _app.Tray?.ShowWarning(Loc.T("Scroll.NothingScrolledTitle"), Loc.T("Scroll.NothingScrolled", name), Open);
        else if (tooLargeToCopy)
            _app.Tray?.ShowInfo(Loc.T("Capture.Saved"), Loc.T("Capture.TooLargeToCopy", name), Open);
        else if (Settings.CaptureNotification switch { "always" => true, "never" => false, _ => !panelShown && !Settings.OpenEditorAfterCapture })
            _ = NotifyCaptureAsync(path, image, copied ? Loc.T("Capture.SavedAndCopied", name) : name);
    }

    /// <summary>
    /// A capture copied to the clipboard only: the hidden window back or the quick panel, the editor (the capture then
    /// saved) and the notification "Copied", whose buttons save, edit or pin it.
    /// </summary>
    private void ShowClipboardResult(PixelBuffer image, Func<Task<string?>> keep, bool nothingScrolled)
    {
        var panelShown = true;
        if (_operation.HasHiddenWindow) _operation.RestoreWindow(activate: true);
        else if (Settings.ShowPanelAfterCapture) _app.ShowQuickPanel();
        else panelShown = false;

        async Task Edit()
        {
            if (await keep() is { } path) _app.OpenEditor(path);
        }
        async Task Save()
        {
            if (await keep() is { } path)
                _app.Tray?.ShowInfo(Loc.T("Capture.Saved"), Path.GetFileName(path), () => _app.OpenEditor(path));
        }
        if (Settings.OpenEditorAfterCapture) _ = Edit();

        var title = Loc.T("Capture.Copied");
        var text = nothingScrolled ? Loc.T("Scroll.NothingScrolledTitle") : Loc.T("Capture.CopiedOnly");
        if (!nothingScrolled && !(Settings.CaptureNotification switch
            { "always" => true, "never" => false, _ => !panelShown && !Settings.OpenEditorAfterCapture }))
            return;
        var others = new List<NotificationAction>
        {
            new(Loc.T("Notify.Save"), () => _ = Save()),
            new(Loc.T("Notify.Pin"), () => Pin.PinWindow.OpenUnsaved(image, null, keep)),
        };
        _ = ShowActionsAsync(title, text, image, others, () => _ = Edit());
    }

    /// <summary>A notification with buttons where the system shows them, else the toast of Snaplume ("Edit" first).</summary>
    private async Task ShowActionsAsync(string title, string text, PixelBuffer image, List<NotificationAction> others, Action open)
    {
        try
        {
            // The body of the system notification opens the editor: its buttons are the other actions.
            if (_app.Tray != null && await _app.Tray.ShowActionsAsync(title, text, others, open)) return;
            Ui.CaptureToast.Show(title, text, image, others.Prepend(new NotificationAction(Loc.T("Notify.Edit"), open)).ToList(), open);
        }
        catch (Exception ex)
        {
            ErrorLog.Write("Notification de la capture", ex);
            _app.Tray?.ShowInfo(title, text, open);
        }
    }

    /// <summary>
    /// "Capture saved" with buttons: edit, copy, pin, open the folder. A notification of the system where it shows
    /// buttons, else a small one of Snaplume in the corner of the screen.
    /// </summary>
    private async Task NotifyCaptureAsync(string path, PixelBuffer image, string text)
    {
        void Open() => _app.OpenEditor(path);
        var others = new List<NotificationAction>
        {
            new(Loc.T("Notify.Copy"), () => _ = CopyFileAsync(path)),
            new(Loc.T("Notify.Pin"), () => _ = Pin.PinWindow.OpenAsync(path)),
            new(Loc.T("Notify.Folder"), () => FileOps.Reveal(path)),
        };
        await ShowActionsAsync(Loc.T("Capture.Saved"), text, image, others, Open);
    }

    /// <summary>Copies a capture again (from a notification): read from its file, it may have changed since.</summary>
    private async Task CopyFileAsync(string path)
    {
        try
        {
            var image = await Task.Run(() => ImageIO.Load(path));
            if (!await ClipboardCopy.CopyAsync(Platform.Clipboard, image)) _app.Tray?.ShowWarning("Snaplume", Loc.T("Pin.CopyFailed"));
        }
        catch (Exception ex)
        {
            ErrorLog.Write("Copie depuis la notification", ex);
            _app.Tray?.ShowError(Loc.T("Pin.CopyFailed"), ex.Message);
        }
    }

    /// <summary>
    /// Copies a capture taken "clipboard only" (<see cref="AppSettings.ClipboardOnly"/>); false when it must be saved
    /// instead: too big to copy, or the clipboard unavailable or failing.
    /// </summary>
    public static async Task<bool> CopyOnlyAsync(IImageClipboard clipboard, PixelBuffer image)
    {
        if (ClipboardCopy.IsTooLarge(image)) return false;
        try
        {
            return await ClipboardCopy.CopyAsync(clipboard, image);
        }
        catch (Exception ex)
        {
            ErrorLog.Write("Copie de la capture (presse-papiers seul)", ex);
            return false;
        }
    }

    /// <summary>The capture is saved even if the clipboard is unavailable (held by another application).</summary>
    private static async Task<bool> TryCopyAsync(IPlatform platform, PixelBuffer image)
    {
        try
        {
            return await ClipboardCopy.CopyAsync(platform.Clipboard, image);
        }
        catch (Exception ex)
        {
            ErrorLog.Write("Copie de la capture", ex);
            return false;
        }
    }

    /// <summary>Select an area of the screen and read its text (OCR); nothing is saved in the workspace.</summary>
    /// <returns>The window showing the text, or null if cancelled or failed.</returns>
    public async Task<Window?> CaptureTextAsync(Window? hide = null, int settleMs = 0) =>
        (await PickAreaAsync(Loc.T("Ocr.SelectTitle"), includeCursor: false, hide, settleMs, activateHidden: false, "OCR", "Ocr.Failed",
            image => _app.ShowOcr(image))).Result;

    /// <summary>Select an area of the screen and read the QR codes and barcodes in it; nothing is saved in the workspace.</summary>
    /// <returns>The window showing the codes, or null if cancelled or failed.</returns>
    public async Task<Window?> CaptureQrAsync(Window? hide = null, int settleMs = 0) =>
        (await PickAreaAsync(Loc.T("Qr.SelectTitle"), includeCursor: false, hide, settleMs, activateHidden: false, "QR code", "Qr.Failed",
            image => _app.ShowQr(image))).Result;

    /// <summary>
    /// Captures an area and pins it where it was taken, above the other windows (saved and copied as usual, without
    /// the quick panel, the editor or a notification).
    /// </summary>
    /// <returns>The pinned window, or null if cancelled or failed.</returns>
    public async Task<Window?> PinCaptureAsync(Window? hide = null, int settleMs = 0)
    {
        // The pixels taken, not the file read back: a JPEG or lossy WebP would show its artifacts over the original.
        if (await CaptureCoreAsync(CaptureKind.Region, 0, hide, settleMs, quiet: true) is not { Path: { } path } captured) return null;
        return Pin.PinWindow.Open(path, captured.Image, _lastRegion);
    }

    /// <summary>
    /// Picks the color of a pixel of the screen, copies it as text in the format of the settings and adds it to the
    /// recent colors (color dialog). A notification tells the color copied.
    /// </summary>
    /// <returns>The text copied, or null if cancelled or failed.</returns>
    public async Task<string?> PickColorAsync(Window? hide = null, int settleMs = 0)
    {
        var format = Editor.ColorFormats.FromId(Settings.ColorPickerFormat);
        var picked = (await PickAreaAsync(null, includeCursor: false, hide, settleMs, activateHidden: false, "Pipette", "Color.Failed",
            image => new PickedColor(Avalonia.Media.Color.FromRgb(image.Pixels[2], image.Pixels[1], image.Pixels[0])), pointOnly: true)).Result;
        if (picked == null) return null;
        var text = Editor.ColorFormats.Format(picked.Color, format);
        Settings.RecentColors = Editor.RecentColors.Add(Settings.RecentColors, picked.Color);
        Settings.TrySave();
        bool copied;
        try
        {
            copied = await Platform.Clipboard.SetTextAsync(text);
        }
        catch (Exception ex)
        {
            ErrorLog.Write("Pipette", ex);
            copied = false;
        }
        if (copied) _app.Tray?.ShowInfo(Loc.T("Color.Copied"), text);
        else _app.Tray?.ShowWarning(Loc.T("Color.Failed"), Loc.T("Color.CopyFailed", text));
        return copied ? text : null;
    }

    private sealed record PickedColor(Avalonia.Media.Color Color);

    /// <summary>
    /// Select an area of the screen and return its image, e.g. to insert it into a capture being edited;
    /// nothing is saved or copied. <paramref name="hide"/> is hidden meanwhile, then brought back.
    /// </summary>
    /// <returns>The image (null if cancelled or failed), or <see cref="ImagePick.Busy"/> when another capture is in progress.</returns>
    public async Task<ImagePick> PickImageAsync(Window? hide)
    {
        var (image, busy) = await PickAreaAsync(null, Settings.IncludeCursor, hide, 0, activateHidden: true, "Capture à insérer", "Capture.Failed",
            image => image);
        return new ImagePick(image, busy);
    }

    /// <summary>
    /// Lets the user select an area, then hands its image to <paramref name="use"/> (e.g. a window working on that part
    /// of the screen). Errors are logged and notified.
    /// </summary>
    /// <param name="activateHidden">The hidden window comes back activated (else it comes back without the focus).</param>
    /// <param name="logContext">Label of the error log.</param>
    /// <param name="failedKey">Title of the notification shown on failure.</param>
    /// <returns>
    /// What <paramref name="use"/> returned (null if cancelled or failed); Busy when another operation was running
    /// (here, or a video choosing its area), nothing being done.
    /// </returns>
    /// <param name="pointOnly">One pixel is picked (screen color picker).</param>
    private async Task<(T? Result, bool Busy)> PickAreaAsync<T>(string? title, bool includeCursor, Window? hide, int settleMs,
        bool activateHidden, string logContext, string failedKey, Func<PixelBuffer, T?> use, bool pointOnly = false) where T : class
    {
        if (!Begin(hide, out var stop)) return (null, true);
        try
        {
            await _operation.SettleAsync(settleMs);
            if (stop.IsCancellationRequested) return (null, false);
            var image = await PickImageOfAreaAsync(title, includeCursor, stop, pointOnly);
            return (image != null ? use(image) : null, false);
        }
        catch (OperationCanceledException)
        {
            return (null, false);
        }
        catch (Exception ex)
        {
            ErrorLog.Write(logContext, ex);
            _app.Tray?.ShowError(Loc.T(failedKey), ex.Message);
            return (null, false);
        }
        finally
        {
            if (activateHidden) _operation.RestoreWindow(activate: true);
            End();
        }
    }

    /// <summary>The image of the area the user selects; the desktop image is released once the area is cropped.</summary>
    private async Task<PixelBuffer?> PickImageOfAreaAsync(string? title, bool includeCursor, CancellationToken stop, bool pointOnly = false)
    {
        var desktop = await Platform.Screen.CaptureDesktopAsync(includeCursor, stop);
        if (await RegionSelectorWindow.PickAsync(desktop, title, pointOnly) is not PixelRect rect || rect.IsEmpty || stop.IsCancellationRequested) return null;
        return desktop.Image.Crop(rect.X, rect.Y, rect.Width, rect.Height);
    }

    /// <summary>Starts an operation, unless one is already running (here, or a video choosing its area).</summary>
    private bool Begin(Window? hide, out CancellationToken stop)
    {
        stop = default;
        if (!_operation.TryBegin(hide)) return false;
        if (_stop.IsCancellationRequested)
        {
            _stop.Dispose();
            _stop = new CancellationTokenSource();
        }
        stop = _stop.Token;
        return true;
    }

    /// <summary>Ends the operation, then runs the <see cref="StopThen"/> actions.</summary>
    private void End()
    {
        _operation.End();
        var after = _afterEnd;
        _afterEnd = null;
        if (after != null) Dispatcher.UIThread.Post(after);
    }

    /// <summary>The area chosen, absolute physical coordinates, with its image (null for a scrolling capture: it takes its own).</summary>
    /// <param name="Monitors">Bounds of the monitors, absolute physical coordinates.</param>
    private sealed record SelectedArea(PixelRect Area, PixelBuffer? Image, IReadOnlyList<PixelRect> Monitors);

    /// <summary>
    /// Takes the desktop image and the area of the capture (chosen by the user when <paramref name="mode"/> needs it), then
    /// crops the area: the desktop image, often much larger, is released as soon as this returns.
    /// </summary>
    /// <returns>Null if cancelled or empty.</returns>
    private async Task<SelectedArea?> SelectAreaAsync(CaptureKind mode, PixelRect? activeWindow, string? title, CancellationToken stop)
    {
        // A scrolling capture takes its own frames, without the cursor (it is moved into the area).
        bool scrolling = mode == CaptureKind.Scrolling;
        var desktop = await Platform.Screen.CaptureDesktopAsync(Settings.IncludeCursor && !scrolling, stop);
        if (stop.IsCancellationRequested) return null;
        var area = await SelectAreaAsync(mode, desktop, activeWindow, title);
        if (area is not PixelRect rect || rect.IsEmpty || stop.IsCancellationRequested) return null;

        var monitors = desktop.Monitors.Select(m => m.Bounds).ToList();
        if (monitors.Count == 0) monitors.Add(desktop.Bounds);
        var image = scrolling ? null : desktop.Image.Crop(rect.X, rect.Y, rect.Width, rect.Height);
        return new SelectedArea(CaptureGeometry.ToScreen(rect, desktop.Bounds), image, monitors);
    }

    private async Task<PixelRect?> SelectAreaAsync(CaptureKind mode, DesktopImage desktop, PixelRect? activeWindow, string? title)
    {
        var full = new PixelRect(0, 0, desktop.Bounds.Width, desktop.Bounds.Height);
        switch (mode)
        {
            case CaptureKind.Screen:
                return MonitorUnderCursor(desktop);

            case CaptureKind.AllScreens:
                return full;

            case CaptureKind.ActiveWindow when activeWindow is PixelRect window:
                var visible = CaptureGeometry.ToDesktop(window, desktop.Bounds);
                return visible.IsEmpty ? null : visible;

            case CaptureKind.Scrolling:
                return await RegionSelectorWindow.PickAsync(desktop, Loc.T("Scroll.SelectTitle"));

            case CaptureKind.RepeatLast when _seriesArea is PixelRect series:
                // A series keeps its size from one capture to the next: an area partly off the screen ends it.
                var onScreen = CaptureGeometry.ToDesktop(series, desktop.Bounds);
                if (onScreen.Width == series.Width && onScreen.Height == series.Height) return onScreen;
                _seriesAreaLost = true;
                return null;

            case CaptureKind.RepeatLast when _lastRegion is PixelRect last:
                var relative = CaptureGeometry.ToDesktop(last, desktop.Bounds);
                return relative.IsEmpty ? await RegionSelectorWindow.PickAsync(desktop, title, remember: true) : relative;

            default:
                return await RegionSelectorWindow.PickAsync(desktop, title, remember: true);
        }
    }

    /// <summary>Monitor under the mouse (relative to the desktop image); the primary one if the mouse is unknown.</summary>
    private PixelRect MonitorUnderCursor(DesktopImage desktop)
    {
        (int X, int Y)? cursor = desktop.Cursor;
        if (cursor == null && Platform.Pointer.TryGetPosition(out int x, out int y)) cursor = (x, y);
        return CaptureGeometry.MonitorUnderCursor(desktop.Monitors, cursor) is { } monitor
            ? monitor.Bounds.Offset(-desktop.Bounds.X, -desktop.Bounds.Y)
            : new PixelRect(0, 0, desktop.Bounds.Width, desktop.Bounds.Height);
    }

    /// <summary>The time left is shown in the tooltip of the tray icon (a window could close the menu to capture).</summary>
    private async Task CountdownAsync(int seconds, CancellationToken stop)
    {
        try
        {
            for (int remaining = seconds; remaining > 0; remaining--)
            {
                _app.SetTrayStatus(Loc.T("Capture.Countdown", remaining));
                await Task.Delay(1000, stop);
            }
        }
        finally
        {
            _app.SetTrayStatus(null);
        }
    }

    /// <summary>
    /// Captures and videos went to Base because the folder chosen for the active workspace cannot be reached (unplugged
    /// drive, offline share): said after each of them, with the folder, until it is back or another workspace is chosen.
    /// </summary>
    internal void WarnIfWorkspaceUnavailable()
    {
        if (Workspaces.UnavailableActive is not { } name) return;
        _app.Tray?.ShowWarning(Loc.T("Workspaces.Folder.FallbackTitle"),
            Loc.T("Workspaces.Folder.Fallback", Workspaces.DisplayName(name), Workspaces.FolderOf(name)));
    }

    /// <summary>An image from elsewhere (the clipboard) saved as a new capture of the active workspace, without watermark.</summary>
    public async Task<string> SaveImageAsync(PixelBuffer image)
    {
        var path = await SaveToWorkspaceAsync(image, image, null);
        CaptureSaved?.Invoke(path);
        return path;
    }

    /// <summary>
    /// Saves into the active workspace (created again if it was deleted meanwhile). The folder and the
    /// name are chosen now; encoding and writing run in the background (a scrolling capture can take
    /// seconds to encode).
    /// </summary>
    /// <param name="output">The capture with its watermark: the file written (see <see cref="EditorDocument.SaveCapture"/>).</param>
    /// <param name="window">The window active when the capture started, for {window} and {app}.</param>
    private Task<string> SaveToWorkspaceAsync(PixelBuffer image, PixelBuffer output, Watermark? watermark, ActiveWindowInfo? window = null)
    {
        var context = new NameContext(window?.Title ?? "", window?.App ?? "", output.Width, output.Height);
        var target = _target;
        var folder = target?.Folder ?? Workspaces.ActiveFolder;
        var extension = target?.Extension ?? Settings.ImageExtension;
        var template = Settings.FileNameTemplate;
        var workspace = Workspaces.DisplayName(Workspaces.ActiveName);
        var now = DateTime.Now;
        int quality = Settings.JpegQuality, webpQuality = Settings.WebpQuality;
        return Task.Run(() =>
        {
            Directory.CreateDirectory(folder);
            // A file named on the command line is replaced; otherwise named in the background ({counter} reads the folder).
            var path = target?.FileName is { } named
                ? Path.Combine(folder, named + extension)
                : FileOps.UniquePath(folder, FileNameTemplate.Format(template, now, workspace, folder, context), extension);
            EditorDocument.SaveCapture(path, image, output, watermark, quality, webpQuality);
            // Made by Snaplume: the automatic cleanup may take it one day, never a picture the user put here. A place
            // chosen on the command line is the script's: nothing is added there.
            if (target?.Folder == null) SidecarFiles.MarkCaptured(path);
            return path;
        });
    }

    /// <summary>Title and program of the active window, for the file name; null when unknown.</summary>
    private static ActiveWindowInfo? ReadWindowInfo(IPlatform platform)
    {
        try
        {
            return platform.Windows.ForegroundWindowInfo();
        }
        catch (Exception ex)
        {
            ErrorLog.Write("Fenêtre active (nom de fichier)", ex);
            return null;
        }
    }

    /// <summary>Date and time for file names, identical in every language.</summary>
    internal static string TimeStamp() => DateTime.Now.ToString("yyyy-MM-dd_HH-mm-ss", CultureInfo.InvariantCulture);
}

/// <summary>An image picked on the screen (<see cref="CaptureService.PickImageAsync"/>).</summary>
/// <param name="Image">Null when cancelled or failed, or when <paramref name="Busy"/>.</param>
/// <param name="Busy">Another capture, or a video choosing its area, was in progress: nothing was done.</param>
public sealed record ImagePick(PixelBuffer? Image, bool Busy);

/// <summary>What became of one capture of a series (<see cref="CaptureService.CaptureSeriesShotAsync"/>).</summary>
public enum SeriesShot
{
    Saved,
    /// <summary>Another capture was in progress: nothing was done.</summary>
    Busy,
    /// <summary>Selection cancelled, or the capture failed (already said).</summary>
    Cancelled,
    /// <summary>The area of the series is no longer entirely on the screen.</summary>
    AreaLost,
}
