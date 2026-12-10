using Snaplume.Capturing;
using Snaplume.Core;
using Snaplume.Imaging;

namespace Snaplume;

/// <summary>The last capture (edit, copy, show in its folder) and the image of the clipboard, from the tray or a shortcut.</summary>
public partial class App
{
    /// <summary>The capture or video saved last in this session.</summary>
    private string? _lastCapture;

    /// <summary>The capture saved last in this session if it still exists, else the newest one of the active workspace.</summary>
    private async Task<string?> FindLastCaptureAsync()
    {
        if (_lastCapture is { } last && File.Exists(last)) return last;
        var folder = Workspaces.ActiveFolder;
        try
        {
            // Read in the background: the folder may be on a slow network share.
            return await Task.Run(() => Directory.Exists(folder)
                ? new DirectoryInfo(folder).EnumerateFiles().Where(f => ImageIO.IsCapture(f.FullName))
                    .MaxBy(f => f.LastWriteTimeUtc)?.FullName
                : null);
        }
        catch (Exception ex)
        {
            ErrorLog.Write("Dernière capture", ex);
            return null;
        }
    }

    /// <summary>The last capture, or null after saying there is none.</summary>
    private async Task<string?> LastCaptureOrSayAsync()
    {
        if (await FindLastCaptureAsync() is { } path) return path;
        Tray?.ShowInfo(Loc.T("Tray.LastCapture"), Loc.T("App.NoLastCapture"));
        return null;
    }

    /// <summary>Opens the last capture in the editor (a video in the player).</summary>
    public async void EditLastCapture()
    {
        if (await LastCaptureOrSayAsync() is not { } path) return;
        if (ImageIO.IsVideo(path)) OpenPlayer(path);
        else OpenEditor(path);
    }

    /// <summary>Copies the last capture: the image itself, or the file of a video.</summary>
    public async Task CopyLastCaptureAsync()
    {
        if (await LastCaptureOrSayAsync() is not { } path) return;
        try
        {
            bool copied;
            if (ImageIO.IsImage(path))
            {
                var image = await Task.Run(() => ImageIO.Load(path));
                copied = !ClipboardCopy.IsTooLarge(image) && await ClipboardCopy.CopyAsync(Platform.Clipboard, image);
            }
            else
            {
                copied = await Platform.Clipboard.SetFilesAsync(new[] { path });
            }
            if (copied) Tray?.ShowInfo(Loc.T("Capture.Copied"), Path.GetFileName(path));
            else Tray?.ShowWarning(Loc.T("Tray.LastCapture"), Loc.T("App.CopyLastFailed", Path.GetFileName(path)));
        }
        catch (Exception ex)
        {
            ErrorLog.Write("Copie de la dernière capture", ex);
            Tray?.ShowError(Loc.T("Tray.LastCapture"), ex.Message);
        }
    }

    /// <summary>Shows the last capture in the file manager.</summary>
    public async void ShowLastCaptureInFolder()
    {
        if (await LastCaptureOrSayAsync() is not { } path) return;
        try
        {
            FileOps.Reveal(path);
        }
        catch (Exception ex)
        {
            ErrorLog.Write("Dernière capture : afficher dans le dossier", ex);
            Tray?.ShowWarning(Loc.T("Workspace.OpenFolderFailed"), ex.Message);
        }
    }

    /// <summary>The image of the clipboard, saved as a new capture of the active workspace and opened in the editor.</summary>
    public async Task OpenClipboardImageAsync()
    {
        try
        {
            if (await Platform.Clipboard.GetImageAsync() is not { } image)
            {
                Tray?.ShowInfo(Loc.T("Tray.OpenClipboard"), Loc.T("App.ClipboardNoImage"));
                return;
            }
            ImageIO.CheckSize(image.Width, image.Height);
            OpenEditor(await Captures.SaveImageAsync(image));
        }
        catch (Exception ex)
        {
            ErrorLog.Write("Image du presse-papiers", ex);
            Tray?.ShowError(Loc.T("Tray.OpenClipboard"), ex.Message);
        }
    }
}
