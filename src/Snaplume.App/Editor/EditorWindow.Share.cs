using Avalonia.Controls;
using Avalonia.Threading;
using Snaplume.Core;
using Snaplume.Imaging;
using Snaplume.Ui;
using Snaplume.Workspace;

namespace Snaplume.Editor;

/// <summary>
/// "Copy as ▸" and "Open with ▸" of the editor (right click on Copy, or on the image away from the annotations). The
/// capture is saved first for what refers to its file; after "Open with", a change of the file by the other program
/// is offered to be opened again here.
/// </summary>
public partial class EditorWindow
{
    private FileSystemWatcher? _externalWatcher;
    private DispatcherTimer? _externalSettle;
    private (long Length, DateTime WriteTime) _externalStart;

    private void WireShareMenus()
    {
        CopyButton.ContextMenu = new ContextMenu();
        CopyButton.ContextMenu.Opening += (_, _) => CopyButton.ContextMenu.ItemsSource = ShareItems();
        Closed += (_, _) => StopWatchingExternalChanges();
    }

    /// <summary>"Copy as ▸" then "Open with ▸".</summary>
    private List<Control> ShareItems()
    {
        var copyAs = new MenuItem { Header = Loc.T("CopyAs.Menu") };
        copyAs.ItemsSource = new[]
        {
            (CopyFormat.Path, "Gallery.Menu.CopyPath"), (CopyFormat.Markdown, "CopyAs.Markdown"),
            (CopyFormat.Html, "CopyAs.Html"), (CopyFormat.DataUri, "CopyAs.DataUri"),
        }.Select(f =>
        {
            var item = new MenuItem { Header = Loc.T(f.Item2) };
            item.Click += (_, _) => _ = CopyAsAsync(f.Item1);
            return item;
        }).ToList();
        var openWith = new MenuItem
        {
            Header = Loc.T("OpenWith.Menu"),
            ItemsSource = CaptureGallery.OpenWithItems(OpenWithAsync, () => App.Instance.ShowSettings("PageGeneral")),
        };
        return [copyAs, openWith];
    }

    /// <summary>Puts the capture on the clipboard as a text: its path, a Markdown or HTML image, or a data URI.</summary>
    public async Task CopyAsAsync(CopyFormat format)
    {
        if (_busy || !EndPendingEdits()) return;
        try
        {
            string? text;
            if (format == CopyFormat.DataUri)
            {
                // The image as it looks now, annotations included, saved or not.
                var image = _document.Flatten();
                var png = await Task.Run(() => ImageIO.EncodePng(image));
                text = png.Length <= CopyFormats.MaxDataUriBytes ? CopyFormats.DataUri(png, "image/png") : null;
            }
            else
            {
                // The file must be what is seen.
                if (_document.IsDirty && !await SaveAsync()) return;
                text = CopyFormats.Text(format, [FilePath]);
            }
            if (text == null)
            {
                InfoText.Text = Loc.T("CopyAs.TooLarge", CopyFormats.MaxDataUriBytes / (1024 * 1024));
                return;
            }
            bool copied = await App.Instance.Platform.Clipboard.SetTextAsync(text);
            InfoText.Text = Loc.T(!copied ? "Ocr.CopyFailed" : format == CopyFormat.Path ? "Gallery.PathCopied.One" : "CopyAs.Copied");
        }
        catch (Exception ex)
        {
            ErrorLog.Write("Copier comme", ex);
            await Dialogs.ShowAsync(this, Loc.T("Editor.CopyFailed", ex.Message), "Snaplume", DialogButtons.Ok, DialogIcon.Error);
        }
    }

    /// <summary>Saves, opens the file in the program, and watches for the program to change it.</summary>
    private async Task OpenWithAsync(ExternalEditor editor)
    {
        if (_busy || !EndPendingEdits()) return;
        if (_document.IsDirty && !await SaveAsync()) return;
        try
        {
            ExternalEditors.Open(editor, FilePath);
            WatchExternalChanges();
        }
        catch (Exception ex)
        {
            ErrorLog.Write("Ouvrir avec " + editor.Name, ex);
            await Dialogs.ShowAsync(this, Loc.T("OpenWith.Failed", editor.Name) + Environment.NewLine + ex.Message, "Snaplume",
                DialogButtons.Ok, DialogIcon.Error);
        }
    }

    private void WatchExternalChanges()
    {
        StopWatchingExternalChanges();
        try
        {
            var file = new FileInfo(FilePath);
            _externalStart = (file.Length, file.LastWriteTimeUtc);
            var watcher = new FileSystemWatcher(file.DirectoryName!, file.Name)
            {
                NotifyFilter = NotifyFilters.LastWrite | NotifyFilters.Size | NotifyFilters.FileName,
            };
            // Programs write in several steps (or to a new file renamed over it): the change settles first.
            void Changed() => Dispatcher.UIThread.Post(() =>
            {
                if (_externalWatcher != watcher) return;
                _externalSettle?.Stop();
                _externalSettle = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(800) };
                _externalSettle.Tick += (_, _) =>
                {
                    _externalSettle?.Stop();
                    _ = OfferReloadAsync();
                };
                _externalSettle.Start();
            });
            watcher.Changed += (_, _) => Changed();
            watcher.Created += (_, _) => Changed();
            watcher.Renamed += (_, _) => Changed();
            watcher.EnableRaisingEvents = true;
            _externalWatcher = watcher;
        }
        catch (Exception ex)
        {
            // Without the watch, the file is simply not offered again.
            ErrorLog.Write("Ouvrir avec", ex);
        }
    }

    private void StopWatchingExternalChanges()
    {
        _externalSettle?.Stop();
        _externalSettle = null;
        var watcher = _externalWatcher;
        _externalWatcher = null;
        watcher?.Dispose();
    }

    /// <summary>The other program saved the file: opened again here (its annotations no longer match it).</summary>
    private async Task OfferReloadAsync()
    {
        if (_externalWatcher == null || !IsVisible) return;
        try
        {
            var file = new FileInfo(FilePath);
            if (!file.Exists || (file.Length, file.LastWriteTimeUtc) == _externalStart) return;
        }
        catch (Exception)
        {
            return;
        }
        StopWatchingExternalChanges();
        var question = Loc.T(_document.IsDirty ? "OpenWith.ChangedLoseEdits" : "OpenWith.Changed", Path.GetFileName(FilePath));
        if (await Dialogs.ShowAsync(this, question, "Snaplume", DialogButtons.YesNo, DialogIcon.Question, DialogResult.Yes) != DialogResult.Yes)
            return;
        var path = FilePath;
        _closeConfirmed = true;
        Close();
        App.Instance.OpenEditor(path);
    }
}
