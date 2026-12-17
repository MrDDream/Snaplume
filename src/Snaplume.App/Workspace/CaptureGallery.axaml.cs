using System.Collections.ObjectModel;
using System.ComponentModel;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Snaplume.Core;
using Snaplume.Editor;
using Snaplume.Export;
using Snaplume.Imaging;
using Snaplume.Player;
using Snaplume.Ui;

namespace Snaplume.Workspace;

/// <summary>
/// Thumbnails of the captures stored in the active workspace folder, with the file commands.
/// Shared by the full workspace window and the quick panel.
/// </summary>
public partial class CaptureGallery : UserControl
{
    /// <summary>
    /// Data added to the captures dragged out of a gallery: the workspace list only accepts these. In-process only,
    /// so other applications see plain files.
    /// </summary>
    public static readonly DataFormat<string> DragFormat = DataFormat.CreateInProcessFormat<string>("Snaplume.GalleryCaptures");
    private const int MaxThumbnailRetries = 3;
    /// <summary>Distance (device-independent pixels) the mouse must move, button down, to start dragging.</summary>
    private const double DragDistance = 4;

    /// <summary>File information read in the background.</summary>
    private sealed record FileEntry(string Path, DateTime Created, DateTime CreatedUtc, DateTime ModifiedUtc, long Length);

    private readonly ObservableCollection<CaptureItem> _items = new();
    private readonly Dictionary<string, CaptureItem> _cache = new(PathRules.Comparer);
    /// <summary>Thumbnails being loaded, each with what cancels it (scrolled far away, file changed).</summary>
    private readonly Dictionary<CaptureItem, CancellationTokenSource> _loading = new();
    private readonly DispatcherTimer _refreshTimer;
    private ScrollViewer? _scroller;
    private bool _thumbnailPassQueued;
    private readonly DispatcherTimer _watcherRestartTimer;
    private FileSystemWatcher? _watcher;
    private string _folder = "";
    private CancellationTokenSource _thumbnails = new();
    private int _refreshRun;
    private bool _refreshPending = true;
    private bool _focusWhenLoaded;
    private bool _importing;
    private bool _attached;
    private string? _pendingSelection;
    private int? _pendingIndex;
    private Window? _hostWindow;
    private Point _dragStart;
    private bool _dragArmed;
    private bool _draggingOut;
    private PointerPressedEventArgs? _pressArgs;
    private ListBoxItem? _pressedSelectedItem;
    /// <summary>The folder as last read, before the search: the search and the order apply again without reading it.</summary>
    private List<FileEntry> _files = new();
    private bool _unavailable;
    private string _search = "";
    private GalleryFilter _filter = GalleryFilter.All;
    /// <summary>File names of the favorite captures of the folder, read with it.</summary>
    private HashSet<string> _favorites = new(PathRules.Comparer);
    /// <summary>The text read in the captures of the folder, by file name, for the search (<see cref="TextIndex"/>).</summary>
    private Dictionary<string, string> _texts = new(PathRules.Comparer);
    /// <summary>The tags and notes of the folder's captures, by file name.</summary>
    private Dictionary<string, TagNote> _tags = new(PathRules.Comparer);
    private string? _tagFilter;
    private bool _textSearchPending;

    /// <summary>A gallery changed favorites in a folder: the others showing it read it again.</summary>
    private static event Action<CaptureGallery, string>? FavoritesChanged;
    private GallerySort _sort = GalleryOrder.FromId(AppServices.Settings.GallerySort);

    /// <summary>Selection or item count changed.</summary>
    public event Action? SelectionChanged;
    /// <summary>Short feedback such as "Image copied".</summary>
    public event Action<string>? Message;

    public CaptureGallery()
    {
        InitializeComponent();
        CaptureList.ItemsSource = _items;
        _refreshTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(300) };
        _refreshTimer.Tick += (_, _) =>
        {
            _refreshTimer.Stop();
            Refresh();
        };
        // Debounces the restart of the folder watcher after an error (buffer overflow, network folder lost...).
        _watcherRestartTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(2) };
        _watcherRestartTimer.Tick += (_, _) =>
        {
            _watcherRestartTimer.Stop();
            Reload();
        };

        CaptureList.SelectionChanged += (_, _) => SelectionChanged?.Invoke();
        CaptureList.DoubleTapped += OnItemDoubleTapped;
        CaptureList.KeyDown += OnListKeyDown;
        CaptureList.AddHandler(PointerPressedEvent, OnListPointerPressed, RoutingStrategies.Tunnel);
        CaptureList.AddHandler(PointerMovedEvent, OnListPointerMoved, RoutingStrategies.Tunnel);
        CaptureList.AddHandler(PointerReleasedEvent, OnListPointerReleased, RoutingStrategies.Tunnel);
        CaptureList.AddHandler(DragDrop.DragEnterEvent, OnDragOver);
        CaptureList.AddHandler(DragDrop.DragOverEvent, OnDragOver);
        CaptureList.AddHandler(DragDrop.DropEvent, OnDrop);
        ItemMenu.Opening += OnItemMenuOpening;
        CaptureList.TemplateApplied += (_, e) =>
        {
            if (_scroller != null) _scroller.ScrollChanged -= OnScrollChanged;
            _scroller = e.NameScope.Find<ScrollViewer>("PART_ScrollViewer");
            if (_scroller != null) _scroller.ScrollChanged += OnScrollChanged;
        };

        if (Avalonia.Application.Current is App { Captures: { } captures } app)
        {
            captures.CaptureSaved += OnCaptureSaved;
            if (app.Texts != null) app.Texts.TextRead += OnTextRead;
            Workspaces.Changed += OnWorkspacesChanged;
            FavoritesChanged += OnFavoritesChanged;
            _attached = true;
            Reload();
        }
    }

    public int SelectedCount => CaptureList.SelectedItems?.Count ?? 0;

    public List<string> SelectedPaths => SelectedItems.Select(i => i.Path).ToList();

    private IEnumerable<CaptureItem> SelectedItems => CaptureList.SelectedItems?.OfType<CaptureItem>() ?? Enumerable.Empty<CaptureItem>();

    /// <summary>Selected captures in the order shown in the gallery (not the order they were clicked).</summary>
    public List<string> SelectedPathsInGalleryOrder
    {
        get
        {
            var selected = new HashSet<CaptureItem>(SelectedItems);
            return _items.Where(selected.Contains).Select(i => i.Path).ToList();
        }
    }

    /// <summary>Selected images, in gallery order (documents and printing leave the videos out).</summary>
    private List<string> SelectedImages => SelectedPathsInGalleryOrder.Where(ImageIO.IsImage).ToList();

    /// <summary>Only the captures whose name contains these words are shown; empty for all.</summary>
    public string Search
    {
        get => _search;
        set
        {
            value = value?.Trim() ?? "";
            if (value == _search) return;
            _search = value;
            if (!_refreshPending) Apply(_files, _unavailable);
        }
    }

    /// <summary>Only the images, the videos or the favorites are shown (for the session).</summary>
    public GalleryFilter Filter
    {
        get => _filter;
        set
        {
            if (value == _filter) return;
            _filter = value;
            if (!_refreshPending) Apply(_files, _unavailable);
        }
    }

    /// <summary>Only the captures with this tag are shown (for the session); null for all.</summary>
    public string? TagFilter
    {
        get => _tagFilter;
        set
        {
            if (string.IsNullOrEmpty(value)) value = null;
            if (value == _tagFilter) return;
            _tagFilter = value;
            if (!_refreshPending) Apply(_files, _unavailable);
        }
    }

    /// <summary>The tags used in the folder, sorted.</summary>
    public IReadOnlyList<string> KnownTags => CaptureTags.AllTags(_tags.Values);

    /// <summary>The tags of the folder changed (read again, or edited): the filter list follows.</summary>
    public event Action? TagsChanged;

    /// <summary>Order of the captures, remembered in the settings.</summary>
    public GallerySort Sort
    {
        get => _sort;
        set
        {
            if (value == _sort) return;
            _sort = value;
            if (!_refreshPending) Apply(_files, _unavailable);
            var settings = AppServices.Settings;
            if (settings.GallerySort == GalleryOrder.Id(value)) return;
            settings.GallerySort = GalleryOrder.Id(value);
            // The order still applies until Snaplume quits.
            settings.TrySave();
        }
    }

    public string SummaryText
    {
        get
        {
            var text = (_search.Length > 0 || _filter != GalleryFilter.All || _tagFilter != null) && _files.Count > 0
                ? Loc.T("Gallery.Summary.Filtered", _items.Count, Describe(_files.Select(f => f.Path)))
                : Describe(_items.Select(i => i.Path));
            if (SelectedCount > 1) text = Loc.T("Gallery.Summary.Selected", text, SelectedCount);
            return text;
        }
    }

    /// <summary>"12 screenshots", "3 videos", or "12 screenshots, 3 videos": videos are not counted as screenshots.</summary>
    public static string Describe(IEnumerable<string> paths)
    {
        int videos = 0, total = 0;
        foreach (var path in paths)
        {
            total++;
            if (ImageIO.IsVideo(path)) videos++;
        }
        int images = total - videos;
        var shots = Loc.Plural(images, "Gallery.Summary.One", "Gallery.Summary.Many");
        if (videos == 0) return shots;
        var clips = Loc.Plural(videos, "Gallery.Summary.Video.One", "Gallery.Summary.Video.Many");
        return images == 0 ? clips : Loc.T("Gallery.Summary.Both", shots, clips);
    }

    private Window? OwnerWindow => TopLevel.GetTopLevel(this) as Window;

    /// <summary>The window hosting the gallery is shown: a hidden window does not read its folder, it catches up when shown.</summary>
    private bool IsShown => OwnerWindow is { IsVisible: true };

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        if (_hostWindow != null) _hostWindow.PropertyChanged -= OnHostPropertyChanged;
        _hostWindow = OwnerWindow;
        if (_hostWindow != null) _hostWindow.PropertyChanged += OnHostPropertyChanged;
        // The window template (and so the gallery) is only attached when the window is first shown.
        if (_refreshPending && IsShown) Refresh();
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromVisualTree(e);
        if (_hostWindow != null) _hostWindow.PropertyChanged -= OnHostPropertyChanged;
        _hostWindow = null;
    }

    private void OnHostPropertyChanged(object? sender, AvaloniaPropertyChangedEventArgs e)
    {
        if (e.Property == Visual.IsVisibleProperty && _hostWindow is { IsVisible: true } && _refreshPending) Refresh();
    }

    /// <summary>Stops listening to the application (the window hosting the gallery is closed).</summary>
    public void Detach()
    {
        if (_attached && Avalonia.Application.Current is App { Captures: { } captures } app)
        {
            captures.CaptureSaved -= OnCaptureSaved;
            if (app.Texts != null) app.Texts.TextRead -= OnTextRead;
        }
        Workspaces.Changed -= OnWorkspacesChanged;
        FavoritesChanged -= OnFavoritesChanged;
        _attached = false;
        _refreshTimer.Stop();
        _watcherRestartTimer.Stop();
        _thumbnails.Cancel();
        _loading.Clear();
        _watcher?.Dispose();
        _watcher = null;
    }

    /// <summary>A capture was saved (maybe on another thread).</summary>
    private void OnCaptureSaved(string path) => Dispatcher.UIThread.Post(() =>
    {
        _pendingSelection = path;
        Refresh();
    });

    private void OnFavoritesChanged(CaptureGallery source, string folder)
    {
        if (source != this && PathRules.SamePath(folder, _folder)) ScheduleRefresh();
    }

    /// <summary>A capture's text was read: a search under way may now find it (shown at most once a second).</summary>
    private void OnTextRead(string path, string text)
    {
        if (Path.GetDirectoryName(path) is not { } folder || !PathRules.SamePath(folder, _folder)) return;
        _texts[Path.GetFileName(path)] = text;
        if (_search.Length == 0 || _textSearchPending || _refreshPending) return;
        _textSearchPending = true;
        DispatcherTimer.RunOnce(() =>
        {
            _textSearchPending = false;
            if (!_refreshPending) Apply(_files, _unavailable);
        }, TimeSpan.FromSeconds(1));
    }

    private void OnWorkspacesChanged()
    {
        // Another workspace was selected, or the active one renamed.
        if (!PathRules.SamePath(Workspaces.ActiveFolder, _folder)) Reload();
    }

    /// <summary>Starts watching the (possibly new) active workspace folder.</summary>
    public void Reload()
    {
        _watcherRestartTimer.Stop();
        _watcher?.Dispose();
        _watcher = null;
        _thumbnails.Cancel();
        _thumbnails = new CancellationTokenSource();
        _loading.Clear();
        // A reading of the folder still on its way is never shown (it may be of the previous folder).
        _refreshRun++;

        var folder = Workspaces.ActiveFolder;
        if (!PathRules.SamePath(folder, _folder))
        {
            _items.Clear();
            _cache.Clear();
        }
        _folder = folder;
        try
        {
            Directory.CreateDirectory(folder);
            // Not recursive: the sub-folders are the other workspaces.
            var watcher = new FileSystemWatcher(folder)
            {
                IncludeSubdirectories = false,
                NotifyFilter = NotifyFilters.FileName | NotifyFilters.LastWrite | NotifyFilters.Size,
            };
            FileSystemEventHandler changed = (_, _) => Dispatcher.UIThread.Post(ScheduleRefresh);
            watcher.Created += changed;
            watcher.Changed += changed;
            watcher.Deleted += changed;
            watcher.Renamed += (_, _) => Dispatcher.UIThread.Post(ScheduleRefresh);
            watcher.Error += (sender, e) =>
            {
                var error = e.GetException();
                Dispatcher.UIThread.Post(() => OnWatcherError(sender, error));
            };
            watcher.EnableRaisingEvents = true;
            _watcher = watcher;
            _watcherRetry = WatcherFirstRetry;
        }
        catch (Exception ex)
        {
            // Too many watchers on Linux (inotify limit), network folder gone...: try again later, less and less often;
            // each attempt also reads the folder again, so the gallery stays up to date meanwhile.
            ErrorLog.Write("Surveillance du dossier", ex);
            _watcherRestartTimer.Interval = _watcherRetry;
            _watcherRestartTimer.Start();
            _watcherRetry = NextWatcherRetry(_watcherRetry);
        }
        Refresh();
    }

    private static readonly TimeSpan WatcherFirstRetry = TimeSpan.FromSeconds(2);
    private static readonly TimeSpan WatcherLastRetry = TimeSpan.FromSeconds(30);
    private TimeSpan _watcherRetry = WatcherFirstRetry;

    /// <summary>Delay before the next attempt to watch the folder: doubled each time, from 2 to 30 seconds.</summary>
    public static TimeSpan NextWatcherRetry(TimeSpan current) =>
        current < WatcherFirstRetry ? WatcherFirstRetry : TimeSpan.FromTicks(Math.Min(current.Ticks * 2, WatcherLastRetry.Ticks));

    /// <summary>The watcher stops after an error: start a new one (and read the folder again) a bit later.</summary>
    private void OnWatcherError(object? sender, Exception ex)
    {
        // Ignore a watcher already replaced (e.g. the active workspace was renamed).
        if (_watcher == null || !ReferenceEquals(sender, _watcher)) return;
        ErrorLog.Write("Surveillance du dossier", ex);
        _watcher.Dispose();
        _watcher = null;
        _watcherRestartTimer.Stop();
        _watcherRestartTimer.Interval = WatcherFirstRetry;
        _watcherRestartTimer.Start();
    }

    public void FocusList()
    {
        if (_items.Count == 0)
        {
            // Not read yet (the window has just been shown): focus once the captures are listed.
            _focusWhenLoaded = true;
            CaptureList.Focus();
            return;
        }
        if (CaptureList.SelectedIndex < 0) CaptureList.SelectedIndex = 0;
        if (CaptureList.ContainerFromIndex(Math.Max(0, CaptureList.SelectedIndex)) is { } item) item.Focus();
        else CaptureList.Focus();
    }

    private void ScheduleRefresh()
    {
        _refreshTimer.Stop();
        _refreshTimer.Start();
    }

    /// <summary>Lists the folder in the background, then updates the gallery.</summary>
    private async void Refresh()
    {
        if (!IsShown)
        {
            _refreshPending = true;
            return;
        }
        _refreshPending = false;
        int run = ++_refreshRun;
        var folder = _folder;
        List<FileEntry> files;
        HashSet<string> favorites;
        Dictionary<string, string> texts;
        Dictionary<string, TagNote> tags;
        bool unavailable = false;
        try
        {
            (files, favorites, texts, tags) = await Task.Run(() => (ReadFolder(folder), ReadFavorites(folder), ReadTexts(folder), ReadTags(folder)));
        }
        catch (Exception ex)
        {
            // Network folder lost, access denied...: show it empty rather than failing.
            ErrorLog.Write($"Lecture du dossier {folder}", ex);
            files = new List<FileEntry>();
            favorites = new HashSet<string>(PathRules.Comparer);
            texts = new Dictionary<string, string>(PathRules.Comparer);
            tags = new Dictionary<string, TagNote>(PathRules.Comparer);
            unavailable = true;
        }
        // A newer refresh is on its way, or the gallery shows another folder now: this reading is never applied.
        if (run != _refreshRun || !PathRules.SamePath(folder, _folder)) return;
        try
        {
            _favorites = favorites;
            _texts = texts;
            bool tagsChanged = !tags.Keys.Order().SequenceEqual(_tags.Keys.Order()) || tags.Any(t => !_tags.TryGetValue(t.Key, out var old) || old.Describe() != t.Value.Describe());
            _tags = tags;
            Apply(files, unavailable);
            if (tagsChanged) TagsChanged?.Invoke();
        }
        catch (Exception ex)
        {
            ErrorLog.Write($"Affichage du dossier {folder}", ex);
        }
    }

    /// <summary>The favorites of the folder; none rather than an error (the captures matter more).</summary>
    private static HashSet<string> ReadFavorites(string folder)
    {
        try
        {
            return SidecarFiles.FavoritesIn(folder);
        }
        catch (Exception ex)
        {
            ErrorLog.Write($"Favoris du dossier {folder}", ex);
            return new HashSet<string>(PathRules.Comparer);
        }
    }

    /// <summary>The tags and notes of the folder; none rather than an error.</summary>
    private static Dictionary<string, TagNote> ReadTags(string folder)
    {
        try
        {
            return CaptureTags.ReadFolder(folder);
        }
        catch (Exception ex)
        {
            ErrorLog.Write($"Étiquettes du dossier {folder}", ex);
            return new Dictionary<string, TagNote>(PathRules.Comparer);
        }
    }

    /// <summary>The text read in the captures of the folder; none when the search in the text is off, or on failure.</summary>
    private static Dictionary<string, string> ReadTexts(string folder)
    {
        try
        {
            if (AppServices.Settings.SearchImageText) return ImageText.ReadFolder(folder);
        }
        catch (Exception ex)
        {
            ErrorLog.Write($"Texte des captures du dossier {folder}", ex);
        }
        return new Dictionary<string, string>(PathRules.Comparer);
    }

    private static List<FileEntry> ReadFolder(string folder)
    {
        var files = new List<FileEntry>();
        if (!Directory.Exists(folder)) return files;
        foreach (var file in new DirectoryInfo(folder).EnumerateFiles())
        {
            // Hidden files: the Windows attribute, or a leading dot (temporary files of ImageIO.Save among them).
            if (!ImageIO.IsCapture(file.Name) || file.Attributes.HasFlag(FileAttributes.Hidden) || file.Name.StartsWith('.')) continue;
            files.Add(new FileEntry(file.FullName, file.CreationTime, file.CreationTimeUtc, file.LastWriteTimeUtc, file.Length));
        }
        // Ordered by Apply (GalleryOrder), with the search.
        return files;
    }

    private void Apply(List<FileEntry> files, bool unavailable)
    {
        _files = files;
        _unavailable = unavailable;
        var all = new List<CaptureItem>(files.Count);
        foreach (var file in files)
        {
            if (!_cache.TryGetValue(file.Path, out var item))
            {
                item = new CaptureItem(file.Path);
                _cache[file.Path] = item;
            }
            if (item.Update(file.Created, file.ModifiedUtc, file.Length))
            {
                // Read again for the new content once near the visible part (the old one stays shown meanwhile).
                item.ThumbnailFailures = 0;
                item.ThumbnailCurrent = false;
                if (_loading.Remove(item, out var outdated)) outdated.Cancel();
            }
            item.IsFavorite = _favorites.Contains(Path.GetFileName(file.Path));
            item.Tags = _tags.GetValueOrDefault(Path.GetFileName(file.Path)) ?? TagNote.Empty;
            all.Add(item);
        }
        // The captures the search leaves out keep their thumbnails, for when it is cleared.
        if (_cache.Count > all.Count)
        {
            var present = new HashSet<CaptureItem>(all);
            foreach (var stale in _cache.Where(p => !present.Contains(p.Value)).ToList())
            {
                _cache.Remove(stale.Key);
                if (_loading.Remove(stale.Value, out var gone)) gone.Cancel();
            }
        }

        var items = GalleryOrder.Arrange(files, f => f.Path, f => f.CreatedUtc, f => f.Length, _search, _sort,
                _filter, f => _cache[f.Path].IsFavorite, f => _texts.GetValueOrDefault(Path.GetFileName(f.Path)),
                _tagFilter, f => _cache[f.Path].Tags)
            .Select(f => _cache[f.Path])
            .ToList();
        Synchronize(items);
        QueueThumbnailPass();

        if (_pendingSelection != null)
        {
            if (_cache.TryGetValue(_pendingSelection, out var created))
            {
                CaptureList.SelectedItems?.Clear();
                CaptureList.SelectedItem = created;
                CaptureList.ScrollIntoView(created);
                _pendingSelection = null;
            }
            else if (Path.GetDirectoryName(_pendingSelection) is not { } savedIn || !PathRules.SamePath(savedIn, _folder))
            {
                _pendingSelection = null; // saved in another workspace
            }
        }
        else if (_pendingIndex is int index && _items.Count > 0)
        {
            // After a deletion: select the capture that took the place of the deleted one.
            CaptureList.SelectedIndex = Math.Clamp(index, 0, _items.Count - 1);
            _focusWhenLoaded = true;
        }
        _pendingIndex = null;

        if (_focusWhenLoaded && _items.Count > 0)
        {
            _focusWhenLoaded = false;
            Dispatcher.UIThread.Post(FocusList, DispatcherPriority.Loaded);
        }

        EmptyHint.IsVisible = _items.Count == 0;
        if (_items.Count == 0 && files.Count > 0)
        {
            // Without search, only the filter leaves them out.
            bool byFilter = _search.Length == 0 && (_filter != GalleryFilter.All || _tagFilter != null);
            EmptyTitle.Text = Loc.T(byFilter && _filter == GalleryFilter.Favorites ? "Gallery.NoFavorite" : "Gallery.NoMatch");
            EmptyHintText.Text = Loc.T(!byFilter ? "Gallery.NoMatchHint"
                : _filter == GalleryFilter.Favorites ? "Gallery.NoFavoriteHint" : "Gallery.NoMatchFilterHint");
        }
        else if (unavailable)
        {
            EmptyTitle.Text = Loc.T("Gallery.FolderUnavailable");
            EmptyHintText.Text = _folder;
        }
        else
        {
            EmptyTitle.Text = Loc.T("Gallery.Empty");
            EmptyHintText.Text = Hotkey.TryParse(AppServices.Settings.HotkeyRegion, out var hotkey) && !hotkey.IsEmpty && HotkeysWork
                ? Loc.T("Gallery.EmptyHintHotkey", hotkey.DisplayName)
                : Loc.T("Gallery.EmptyHint");
        }
        SelectionChanged?.Invoke();
    }

    /// <summary>The global shortcuts work here (not under some Wayland desktops): the empty gallery may mention them.</summary>
    private static bool HotkeysWork => AppServices.HasPlatform && AppServices.Platform.Has(Platform.PlatformFeatures.GlobalHotkeys);

    /// <summary>
    /// Brings the displayed list to the new one with the fewest changes (remove, move, insert),
    /// so that the scroll position, the selection and the existing thumbnails are kept.
    /// </summary>
    private void Synchronize(List<CaptureItem> wanted)
    {
        var selected = SelectedItems.ToList();
        var keep = new HashSet<CaptureItem>(wanted);
        for (int i = _items.Count - 1; i >= 0; i--)
        {
            if (!keep.Contains(_items[i])) _items.RemoveAt(i);
        }
        for (int i = 0; i < wanted.Count; i++)
        {
            if (i < _items.Count && ReferenceEquals(_items[i], wanted[i])) continue;
            int current = -1;
            for (int j = i + 1; j < _items.Count; j++)
            {
                if (ReferenceEquals(_items[j], wanted[i]))
                {
                    current = j;
                    break;
                }
            }
            if (current >= 0) _items.Move(current, i);
            else _items.Insert(i, wanted[i]);
        }
        if (CaptureList.SelectedItems is { } list)
        {
            foreach (var item in selected.Where(i => keep.Contains(i) && !list.Contains(i))) list.Add(item);
        }
    }

    private void OnScrollChanged(object? sender, ScrollChangedEventArgs e) => QueueThumbnailPass();

    /// <summary>Thumbnails looked at again once the layout is done (scrolled, resized, captures added or moved).</summary>
    private void QueueThumbnailPass()
    {
        if (_thumbnailPassQueued) return;
        _thumbnailPassQueued = true;
        Dispatcher.UIThread.Post(UpdateThumbnails, DispatcherPriority.Background);
    }

    /// <summary>
    /// Loads the thumbnails of the captures near the visible part of the gallery and lets go of those far from it. The
    /// panel lays out every capture (it does not virtualize), so this keeps the memory bounded by what is on screen, not
    /// by the size of the folder; the shared cache (<see cref="ThumbnailCache"/>) makes scrolling back cheap.
    /// </summary>
    private void UpdateThumbnails()
    {
        _thumbnailPassQueued = false;
        if (_scroller is not { } scroller || CaptureList.ItemsPanelRoot is not { } panel || !IsShown) return;
        double viewport = scroller.Viewport.Height;
        if (viewport <= 0 || panel.TranslatePoint(default, scroller) is not { } origin) return;
        // Loaded up to a screen ahead (shown at once when scrolling), let go beyond three screens.
        double near = viewport, far = 3 * viewport;
        for (int i = 0; i < _items.Count; i++)
        {
            if (CaptureList.ContainerFromIndex(i) is not { } container) continue;
            double top = origin.Y + container.Bounds.Y, bottom = top + container.Bounds.Height;
            var item = _items[i];
            if (bottom >= -near && top <= viewport + near)
            {
                if (!item.ThumbnailCurrent && !_loading.ContainsKey(item)) LoadThumbnail(item);
            }
            else if (bottom < -far || top > viewport + far)
            {
                ReleaseThumbnail(item);
            }
        }
    }

    /// <summary>Lets go of the thumbnail of a capture far from the visible part (and stops loading it).</summary>
    private void ReleaseThumbnail(CaptureItem item)
    {
        if (_loading.Remove(item, out var loading)) loading.Cancel();
        if (item.Thumbnail == null) return;
        item.Thumbnail = null;
        item.ThumbnailCurrent = false;
    }

    /// <summary>Thumbnail from the shared cache, decoded at the displayed size.</summary>
    private async void LoadThumbnail(CaptureItem item)
    {
        using var loading = CancellationTokenSource.CreateLinkedTokenSource(_thumbnails.Token);
        _loading[item] = loading;
        var cancellation = loading.Token;
        var (width, height) = ThumbnailBox();
        var modified = item.Modified;
        var length = item.Length;
        bool retry = false;
        try
        {
            var thumbnail = await ThumbnailCache.GetAsync(item.Path, modified, length, item.IsVideo, width, height, cancellation);
            if (cancellation.IsCancellationRequested || item.Modified != modified || item.Length != length) return; // outdated
            item.ThumbnailFailures = 0;
            // Also without an image to show (unknown format, damaged file): not tried again until the file changes.
            item.ThumbnailCurrent = true;
            if (thumbnail == null) return;
            item.Thumbnail = thumbnail.Image;
            if (thumbnail.Dimensions.Length > 0) item.Dimensions = thumbnail.Dimensions;
        }
        catch (OperationCanceledException)
        {
        }
        catch (IOException)
        {
            // Locked by the program still writing it: try again a little later, a few times.
            if (cancellation.IsCancellationRequested) return;
            if (++item.ThumbnailFailures > MaxThumbnailRetries) item.ThumbnailCurrent = true;
            else retry = true;
        }
        catch (Exception ex)
        {
            ErrorLog.Write($"Miniature de {item.Path}", ex);
        }
        finally
        {
            if (_loading.TryGetValue(item, out var current) && current == loading) _loading.Remove(item);
        }
        if (!retry) return;
        await Task.Delay(TimeSpan.FromSeconds(item.ThumbnailFailures * 1.5));
        // Unless the gallery moved on meanwhile: another folder, the file changed or gone (the next pass loads it then).
        if (!cancellation.IsCancellationRequested && item.Modified == modified && _cache.ContainsKey(item.Path)) QueueThumbnailPass();
    }

    /// <summary>The thumbnails are read again at the new size (the current ones stay shown meanwhile).</summary>
    public void ReloadThumbnails()
    {
        foreach (var item in _cache.Values)
        {
            item.ThumbnailCurrent = false;
            item.ThumbnailFailures = 0;
            if (_loading.Remove(item, out var loading)) loading.Cancel();
        }
        QueueThumbnailPass();
    }

    /// <summary>Size of the thumbnail area in device pixels.</summary>
    private (int Width, int Height) ThumbnailBox()
    {
        double scale = TopLevel.GetTopLevel(this)?.RenderScaling ?? 1;
        double width = this.TryFindResource("GalleryItemWidth", out var w) && w is double dw ? dw : 200;
        double height = this.TryFindResource("GalleryThumbnailHeight", out var h) && h is double dh ? dh : 130;
        // Minus the frame (1 px) and the image margin (2 px) on each side.
        return ((int)Math.Ceiling((width - 6) * scale), (int)Math.Ceiling((height - 6) * scale));
    }

    // ---- Commands ----

    private void OnEdit(object? sender, RoutedEventArgs e) => EditSelection();

    private void OnItemDoubleTapped(object? sender, TappedEventArgs e)
    {
        if ((e.Source as Visual)?.FindAncestorOfType<ListBoxItem>(includeSelf: true) != null) EditSelection();
    }

    public void EditSelection() => _ = EditSelectionAsync();

    private async Task EditSelectionAsync()
    {
        foreach (var path in await PathsToOpenAsync()) App.Instance.OpenEditor(path);
    }

    /// <summary>
    /// The selected files to open: past <see cref="GalleryOrder.MaxOpenWithoutAsking"/>, the user is told that only the
    /// first ones open, and may cancel (empty).
    /// </summary>
    private async Task<List<string>> PathsToOpenAsync()
    {
        var paths = SelectedPathsInGalleryOrder;
        if (paths.Count <= GalleryOrder.MaxOpenWithoutAsking) return paths;
        if (await Dialogs.ShowAsync(OwnerWindow, Loc.T("Gallery.OpenCapped", GalleryOrder.MaxOpenWithoutAsking, paths.Count), "Snaplume",
                DialogButtons.OkCancel, DialogIcon.Question) != DialogResult.Ok)
            return new List<string>();
        return paths.Take(GalleryOrder.MaxOpenWithoutAsking).ToList();
    }

    /// <summary>Reads the text of the first selected image (OCR).</summary>
    public void ReadTextOfSelection()
    {
        if (SelectedPaths.FirstOrDefault(ImageIO.IsImage) is { } path) App.Instance.ShowOcr(path);
    }

    private void OnReadText(object? sender, RoutedEventArgs e) => ReadTextOfSelection();

    /// <summary>Decodes the QR codes of the first selected image.</summary>
    public void ReadQrOfSelection()
    {
        if (SelectedPaths.FirstOrDefault(ImageIO.IsImage) is { } path) App.Instance.ShowQr(path);
    }

    private void OnReadQr(object? sender, RoutedEventArgs e) => ReadQrOfSelection();

    /// <summary>Pins the selected images above the other windows (a few at most: each is a window).</summary>
    private void OnPin(object? sender, RoutedEventArgs e)
    {
        foreach (var path in SelectedPaths.Where(ImageIO.IsImage).Take(MaxPinnedAtOnce)) _ = Pin.PinWindow.OpenAsync(path);
    }

    private const int MaxPinnedAtOnce = 8;

    private void OnToggleFavorite(object? sender, RoutedEventArgs e) => ToggleFavoriteOfSelection();

    /// <summary>Marks the selected captures as favorites, or unmarks them when they all are.</summary>
    public void ToggleFavoriteOfSelection()
    {
        var items = SelectedItems.ToList();
        if (items.Count == 0) return;
        bool favorite = !items.All(i => i.IsFavorite);
        try
        {
            foreach (var item in items)
            {
                SidecarFiles.SetFavorite(item.Path, favorite);
                item.IsFavorite = favorite;
                if (favorite) _favorites.Add(item.Name);
                else _favorites.Remove(item.Name);
            }
        }
        catch (Exception ex)
        {
            ErrorLog.Write("Favoris", ex);
            Message?.Invoke(Loc.T("Gallery.Favorite.Failed"));
        }
        // Unmarked captures leave the favorites shown.
        if (_filter == GalleryFilter.Favorites) Apply(_files, _unavailable);
        FavoritesChanged?.Invoke(this, _folder);
    }

    private void OnEditTags(object? sender, RoutedEventArgs e) => _ = EditTagsOfSelectionAsync();

    /// <summary>"Tags and note" of the selected captures.</summary>
    public async Task EditTagsOfSelectionAsync()
    {
        var items = SelectedItems.ToList();
        if (items.Count == 0 || OwnerWindow is not { } owner) return;
        var current = items.Select(i => i.Tags).ToList();
        var common = CaptureTags.Common(current);
        bool sameNote = current.All(c => c.Note == current[0].Note);
        var dialog = new TagsDialog(common, sameNote ? current[0].Note : null, KnownTags, items.Count);
        await dialog.ShowDialog(owner);
        if (dialog.Result is not { } result) return;
        ApplyTags(items, common, result.Tags, result.Note);
    }

    /// <summary>Writes the tags and notes chosen for these captures (see <see cref="CaptureTags.Apply"/>).</summary>
    internal void ApplyTags(IReadOnlyList<CaptureItem> items, IReadOnlyList<string> common, IReadOnlyList<string> typed, string? note)
    {
        try
        {
            foreach (var item in items)
            {
                var next = CaptureTags.Apply(item.Tags, common, typed, note);
                CaptureTags.Write(item.Path, next);
                item.Tags = next;
                if (next.IsEmpty) _tags.Remove(item.Name);
                else _tags[item.Name] = next;
            }
        }
        catch (Exception ex)
        {
            ErrorLog.Write("Étiquettes", ex);
            Message?.Invoke(Loc.T("Tags.Failed"));
        }
        // A capture without the tag shown leaves the list; the search may find it, or no longer.
        Apply(_files, _unavailable);
        TagsChanged?.Invoke();
        FavoritesChanged?.Invoke(this, _folder);
    }

    /// <summary>"Create a document" dialog with the selected images.</summary>
    public void CreateDocumentFromSelection()
    {
        var images = SelectedImages;
        if (images.Count == 0) return;
        _ = DocumentWindow.ShowForAsync(OwnerWindow, images);
    }

    private void OnCreateDocument(object? sender, RoutedEventArgs e) => CreateDocumentFromSelection();

    public void PrintSelection()
    {
        var images = SelectedImages;
        if (images.Count == 0 || OwnerWindow is not { } owner) return;
        ShareService.Print(owner, images);
    }

    private void OnPrint(object? sender, RoutedEventArgs e) => PrintSelection();

    /// <summary>New message of the mail application with the selected captures attached (videos included).</summary>
    public void EmailSelection()
    {
        var paths = SelectedPathsInGalleryOrder;
        if (paths.Count == 0 || OwnerWindow is not { } owner) return;
        ShareService.Email(owner, paths);
    }

    private void OnEmail(object? sender, RoutedEventArgs e) => EmailSelection();

    private void OnCopy(object? sender, RoutedEventArgs e) => CopySelection();

    public void CopySelection() => _ = CopySelectionAsync();

    private async Task CopySelectionAsync()
    {
        var paths = SelectedPaths;
        if (paths.Count == 0) return;
        try
        {
            var clipboard = AppServices.Platform.Clipboard;
            if (paths.Count == 1 && ImageIO.IsImage(paths[0]))
            {
                var path = paths[0];
                var (image, png) = await Task.Run(() =>
                {
                    var loaded = ImageIO.Load(path);
                    return (loaded, ImageIO.EncodePng(loaded));
                });
                Message?.Invoke(await clipboard.SetImageAsync(image, png) ? Loc.T("Gallery.ImageCopied") : Loc.T("Ocr.CopyFailed"));
            }
            else
            {
                // Videos and multiple files are copied as files (paste in the file manager, mail, chat...).
                bool copied = await clipboard.SetFilesAsync(paths);
                Message?.Invoke(!copied ? Loc.T("Ocr.CopyFailed")
                    : paths.Count == 1 ? Loc.T("Gallery.FileCopied") : Loc.T("Gallery.FilesCopied", paths.Count));
            }
        }
        catch (Exception ex)
        {
            await ShowErrorAsync(Loc.T("Gallery.CopyFailed"), ex);
        }
    }

    /// <summary>"Copy as ▸": the path, a Markdown or HTML image, or the image itself as a data URI.</summary>
    private async void OnCopyAs(object? sender, RoutedEventArgs e)
    {
        var paths = SelectedPaths;
        if (paths.Count == 0 || sender is not MenuItem { Tag: string tag } || !Enum.TryParse<CopyFormat>(tag, out var format)) return;
        try
        {
            var text = await Task.Run(() => CopyFormats.Text(format, paths));
            if (text == null)
            {
                Message?.Invoke(Loc.T("CopyAs.TooLarge", CopyFormats.MaxDataUriBytes / (1024 * 1024)));
                return;
            }
            bool copied = await AppServices.Platform.Clipboard.SetTextAsync(text);
            Message?.Invoke(!copied ? Loc.T("Ocr.CopyFailed")
                : format == CopyFormat.Path ? Loc.Plural(paths.Count, "Gallery.PathCopied.One", "Gallery.PathCopied.Many")
                : Loc.T("CopyAs.Copied"));
        }
        catch (Exception ex)
        {
            await ShowErrorAsync(Loc.T("Gallery.CopyFailed"), ex);
        }
    }

    /// <summary>"Open with ▸": the selected files in a program chosen in Settings › General.</summary>
    private async Task OpenWithAsync(ExternalEditor editor)
    {
        foreach (var path in await PathsToOpenAsync())
        {
            try
            {
                ExternalEditors.Open(editor, path);
            }
            catch (Exception ex)
            {
                ErrorLog.Write("Ouvrir avec " + editor.Name, ex);
                await ShowErrorAsync(Loc.T("OpenWith.Failed", editor.Name), ex);
                return;
            }
        }
    }

    /// <summary>The programs of "Open with", then the way to add one.</summary>
    internal static List<Control> OpenWithItems(Func<ExternalEditor, Task> open, Action manage)
    {
        var items = new List<Control>();
        foreach (var editor in AppServices.Settings.ExternalEditors)
        {
            // A TextBlock, so that an underscore in the name is not taken for an access key.
            var item = new MenuItem { Header = new TextBlock { Text = editor.Name } };
            ToolTip.SetTip(item, editor.Path);
            var chosen = editor;
            item.Click += (_, _) => _ = open(chosen);
            items.Add(item);
        }
        if (items.Count > 0) items.Add(new Separator());
        var add = new MenuItem { Header = Loc.T("OpenWith.Manage") };
        add.Click += (_, _) => manage();
        items.Add(add);
        return items;
    }

    private async void OnOpenDefault(object? sender, RoutedEventArgs e)
    {
        foreach (var path in await PathsToOpenAsync())
        {
            // Fails when no application is associated with the file type, for instance (logged by FileOps).
            if (FileOps.OpenWithDefaultApp(path)) continue;
            _ = Dialogs.ShowAsync(OwnerWindow, Loc.T("Gallery.OpenFailed"), "Snaplume", DialogButtons.Ok, DialogIcon.Error);
            return;
        }
    }

    private void OnShowInFolder(object? sender, RoutedEventArgs e)
    {
        if (SelectedPaths.FirstOrDefault() is not { } path) return;
        try
        {
            FileOps.Reveal(path);
        }
        catch (Exception ex)
        {
            _ = ShowErrorAsync(Loc.T("Gallery.OpenFailed"), ex);
        }
    }

    private void OnRename(object? sender, RoutedEventArgs e) => RenameSelection();

    public void RenameSelection() => _ = RenameSelectionAsync();

    private async Task RenameSelectionAsync()
    {
        if (SelectedPaths.FirstOrDefault() is not { } path || OwnerWindow is not { } owner) return;
        var title = Loc.T("Gallery.Rename.Title");
        if (IsOpen(path))
        {
            await Dialogs.ShowAsync(owner, Loc.T("Gallery.Rename.CloseViewer"), title, DialogButtons.Ok, DialogIcon.Information);
            return;
        }
        var value = await InputDialog.AskAsync(owner, title, Loc.T("Gallery.Rename.Label"), Path.GetFileName(path));
        if (value == null) return;

        var typed = value.Trim();
        var extension = Path.GetExtension(path);
        // Windows drops trailing dots and spaces: remove them so the final name is the one shown (everywhere: captures move between systems).
        var name = FileOps.SanitizeFileName(typed).TrimEnd('.', ' ');
        // The extension tells the system how to open the file: always keep the original one.
        bool sameExtension = string.Equals(Path.GetExtension(name), extension, StringComparison.OrdinalIgnoreCase);
        var stem = sameExtension ? Path.GetFileNameWithoutExtension(name) : name;
        if (stem.Trim().TrimStart('.').Trim().Length == 0) return; // nothing left but the extension
        // No leading dot (the file would be hidden and left out of the gallery), and not too long for the annotation files.
        name = FileNameTemplate.Clip(stem) + extension;

        // Tell the user when the name is not exactly what was typed (invalid characters, other extension).
        bool typedOtherExtension = ImageIO.IsCapture(typed) &&
                                   !string.Equals(Path.GetExtension(typed), extension, StringComparison.OrdinalIgnoreCase);
        var expected = string.Equals(Path.GetExtension(typed), extension, StringComparison.OrdinalIgnoreCase) ? typed : typed + extension;
        if ((typedOtherExtension || !string.Equals(name, expected, StringComparison.Ordinal)) &&
            await Dialogs.ShowAsync(owner, Loc.T("Gallery.Rename.Adjusted", name), title, DialogButtons.OkCancel, DialogIcon.Information) != DialogResult.Ok)
            return;

        var target = Path.Combine(Path.GetDirectoryName(path)!, name);
        if (string.Equals(target, path, StringComparison.Ordinal)) return;
        // Another file with that name (only the case differs: the same file on Windows, which allows the rename).
        if (File.Exists(target) && !(OperatingSystem.IsWindows() && string.Equals(target, path, StringComparison.OrdinalIgnoreCase)))
        {
            await Dialogs.ShowAsync(owner, Loc.T("Gallery.Rename.NameTaken"), title, DialogButtons.Ok, DialogIcon.Warning);
            return;
        }
        try
        {
            File.Move(path, target);
        }
        catch (Exception ex)
        {
            await ShowErrorAsync(Loc.T("Gallery.Rename.Failed"), ex);
            return;
        }
        try
        {
            SidecarFiles.Rename(path, target);
        }
        catch (Exception ex)
        {
            // The capture is renamed; only its annotations stay behind (the image itself is intact).
            ErrorLog.Write("Renommage des annotations", ex);
        }
        _pendingSelection = target;
        Refresh();
    }

    private void OnDelete(object? sender, RoutedEventArgs e) => DeleteSelection();

    public void DeleteSelection() => _ = DeleteSelectionAsync();

    /// <summary>Asks before a deletion; Enter answers Yes, the captures can be taken back from the trash.</summary>
    public static async Task<bool> ConfirmDeletionAsync(Window owner, IReadOnlyList<string> paths)
    {
        var question = paths.Count == 1
            ? Loc.T("Gallery.Delete.ConfirmOne", Path.GetFileName(paths[0]))
            : Loc.T("Gallery.Delete.ConfirmMany", paths.Count);
        return await Dialogs.ShowAsync(owner, question, Loc.T("Gallery.Delete.Title"), DialogButtons.YesNo, DialogIcon.Question,
            DialogResult.Yes) == DialogResult.Yes;
    }

    /// <summary>Sends the selected captures to the trash, after a confirmation.</summary>
    private async Task DeleteSelectionAsync()
    {
        var paths = SelectedPaths;
        if (paths.Count == 0 || OwnerWindow is not { } owner) return;
        var title = Loc.T("Gallery.Delete.Title");
        if (paths.Any(IsOpen))
        {
            await Dialogs.ShowAsync(owner, Loc.T("Gallery.Delete.CloseViewer"), title, DialogButtons.Ok, DialogIcon.Information);
            return;
        }
        if (!await ConfirmDeletionAsync(owner, paths)) return;
        int index = CaptureList.SelectedIndex;
        bool deleted = await Task.Run(() => FileOps.MoveToTrash(paths));
        if (!deleted)
            await Dialogs.ShowAsync(owner, Loc.T("Gallery.Delete.Failed"), title, DialogButtons.Ok, DialogIcon.Warning);

        // The editable version (base image + annotations) goes to the trash with its capture.
        var sidecars = new List<string>();
        foreach (var path in paths.Where(p => !File.Exists(p)))
        {
            try
            {
                sidecars.AddRange(SidecarFiles.AllPathsOf(path));
                ThumbnailStore.Purge(path);
            }
            catch (Exception ex)
            {
                ErrorLog.Write("Suppression des annotations", ex);
            }
        }
        if (sidecars.Count > 0 && !await Task.Run(() => FileOps.MoveToTrash(sidecars)))
            ErrorLog.Write("Suppression des annotations", new IOException(string.Join(", ", sidecars.Where(File.Exists))));

        _pendingIndex = index;
        Refresh();
    }

    /// <summary>Moves captures (and their annotations) to another workspace.</summary>
    public async Task MoveToWorkspaceAsync(IReadOnlyList<string> paths, string workspace)
    {
        if (paths.Count == 0 || OwnerWindow is not { } owner) return;
        if (paths.Any(IsOpen))
        {
            await Dialogs.ShowAsync(owner, Loc.T("Gallery.Move.CloseViewer"), Loc.T("Gallery.Move.Title"), DialogButtons.Ok, DialogIcon.Information);
            return;
        }
        try
        {
            // The workspace resolved here (the settings belong to the UI thread); to another drive, a move is a copy: not
            // on the UI thread.
            var target = Workspaces.Resolve(workspace);
            var summary = await Task.Run(() => Workspaces.MoveFiles(paths, target));
            if (!string.IsNullOrEmpty(summary)) Message?.Invoke(summary);
        }
        catch (Exception ex)
        {
            await ShowErrorAsync(Loc.T("Gallery.Move.Failed"), ex);
        }
        Refresh();
    }

    /// <summary>
    /// Fills "Move to" with the other workspaces (as last read, see <see cref="WorkspaceListing"/>: the menu never waits
    /// for a network folder), and enables the commands that apply to the selection.
    /// </summary>
    private void OnItemMenuOpening(object? sender, CancelEventArgs e)
    {
        MoveToMenu.Items.Clear();
        var listing = WorkspaceListing.Current;
        WorkspaceListing.Refresh();
        // The workspace shown here is left out.
        foreach (var workspace in listing.Workspaces.Where(w => !PathRules.SamePath(w.Folder, _folder)))
        {
            // A TextBlock, so that an underscore in the name is not taken for an access key.
            // A workspace whose folder cannot be reached (unplugged drive) is shown, greyed.
            var item = new MenuItem { Header = new TextBlock { Text = Workspaces.DisplayName(workspace.Name) }, IsEnabled = !workspace.IsMissing };
            var target = workspace.Name;
            item.Click += (_, _) => _ = MoveToWorkspaceAsync(SelectedPaths, target);
            MoveToMenu.Items.Add(item);
        }
        if (MoveToMenu.Items.Count == 0)
            MoveToMenu.Items.Add(new MenuItem { Header = Loc.T("Gallery.Menu.NoOtherWorkspace"), IsEnabled = false });
        MoveToMenu.IsEnabled = SelectedCount > 0;
        OpenWithMenu.ItemsSource = OpenWithItems(OpenWithAsync, () => App.Instance.ShowSettings("PageGeneral"));
        OpenWithMenu.IsEnabled = CopyAsMenu.IsEnabled = SelectedCount > 0;
        // A few files at most: each one's size is read.
        CopyAsDataUriMenu.IsEnabled = SelectedCount is > 0 and <= 20 && SelectedPaths.All(CopyFormats.IsSmallImage);

        bool hasImage = SelectedPaths.Any(ImageIO.IsImage);
        ReadTextMenu.IsEnabled = ReadQrMenu.IsEnabled = PinMenu.IsEnabled = CreateDocumentMenu.IsEnabled = PrintMenu.IsEnabled = hasImage;
        EmailMenu.IsEnabled = SelectedCount > 0;
        CombineMenu.IsEnabled = SelectedImages.Count >= 2;
        ConvertMenu.IsEnabled = hasImage;
        FavoriteMenu.IsEnabled = TagsMenu.IsEnabled = SelectedCount > 0;
        FavoriteMenu.Header = Loc.T(SelectedCount > 0 && SelectedItems.All(i => i.IsFavorite) ? "Gallery.Menu.Unfavorite" : "Gallery.Menu.Favorite");
    }

    /// <summary>Most captures combined at once: each is held in memory while the result is made.</summary>
    private const int MaxCombined = 30;

    /// <summary>"Combine": the selected images, in the order shown, put together into a new capture of this workspace.</summary>
    private async void OnCombine(object? sender, RoutedEventArgs e)
    {
        var paths = SelectedImages;
        if (paths.Count < 2 || OwnerWindow is not { } owner) return;
        if (paths.Count > MaxCombined)
        {
            await Dialogs.ShowAsync(owner, Loc.T("Combine.TooMany", MaxCombined), Loc.T("Combine.Title"), DialogButtons.Ok, DialogIcon.Information);
            return;
        }
        try
        {
            // Read from the files' headers first: images that could never be combined are not loaded.
            var sizes = await Task.Run(() => paths.Select(p => ImageIO.ReadSize(p) ?? (0, 0)).ToList());
            if (!sizes.Contains((0, 0)) && !ImageCombiner.CanCombine(sizes))
            {
                await Dialogs.ShowAsync(owner, Loc.T("Combine.TooLarge"), Loc.T("Combine.Title"), DialogButtons.Ok, DialogIcon.Information);
                return;
            }
            var images = await Task.Run(() => paths.Select(ImageIO.Load).ToList());
            if (await new CombineDialog(images).ShowAsync(owner) is not { } layout) return;
            var settings = AppServices.Settings;
            var folder = _folder;
            var template = settings.FileNameTemplate;
            var extension = settings.ImageExtension;
            var workspace = PathRules.SamePath(folder, Workspaces.ActiveFolder) ? Workspaces.DisplayName(Workspaces.ActiveName) : Path.GetFileName(folder);
            int jpegQuality = settings.JpegQuality, webpQuality = settings.WebpQuality;
            var now = DateTime.Now;
            var created = await Task.Run(() =>
            {
                var combined = ImageCombiner.Combine(images, layout);
                var path = FileOps.UniquePath(folder, FileNameTemplate.Format(template, now, workspace, folder), extension);
                ImageIO.Save(combined, path, jpegQuality, webpQuality);
                return path;
            });
            Message?.Invoke(Loc.T("Combine.Done", Path.GetFileName(created)));
            Refresh();
        }
        catch (Exception ex)
        {
            await ShowErrorAsync(Loc.T("Combine.Failed"), ex);
        }
    }

    /// <summary>"Convert": the selected images to another format or size, as new files.</summary>
    private async void OnConvert(object? sender, RoutedEventArgs e)
    {
        var paths = SelectedImages;
        if (paths.Count == 0 || OwnerWindow is not { } owner) return;
        if (await new BatchDialog(paths).ShowAsync(owner) is not { } result) return;
        var text = Loc.Plural(result.Created.Count, "Batch.Done.One", "Batch.Done.Many");
        if (result.Failed > 0) text += " " + Loc.Plural(result.Failed, "Batch.Failed.One", "Batch.Failed.Many");
        Message?.Invoke(text);
        Refresh();
    }

    /// <summary>True when the capture is open in an editor or in the video player.</summary>
    internal static bool IsOpen(string path) =>
        App.Instance.OpenWindows.OfType<EditorWindow>().Any(w => App.IsSamePath(w.FilePath, path)) ||
        App.Instance.OpenWindows.OfType<PlayerWindow>().Any(w => App.IsSamePath(w.FilePath, path));

    /// <summary>
    /// True when a capture of this folder is open in an editor or in the video player, or a recording is being converted
    /// into it (<see cref="IsConvertingInto"/>).
    /// </summary>
    internal static bool IsAnyOpenIn(string folder) =>
        App.Instance.OpenWindows.OfType<EditorWindow>().Select(w => w.FilePath)
            .Concat(App.Instance.OpenWindows.OfType<PlayerWindow>().Select(w => w.FilePath))
            .Any(path => Path.GetDirectoryName(path) is { Length: > 0 } parent && PathRules.SamePath(parent, folder))
        || IsConvertingInto(folder);

    /// <summary>A recording waiting for its conversion, or being converted, goes to this folder.</summary>
    internal static bool IsConvertingInto(string folder) =>
        App.Instance.Conversions is { } conversions && conversions.PendingFolders.Any(pending => PathRules.SamePath(pending, folder));

    private Task ShowErrorAsync(string message, Exception ex) => WorkspaceCommands.ShowErrorAsync(OwnerWindow, message, ex);

    private void OnListKeyDown(object? sender, KeyEventArgs e)
    {
        switch (e.Key)
        {
            case Key.Enter: EditSelection(); break;
            case Key.Delete: DeleteSelection(); break;
            case Key.F2: RenameSelection(); break;
            case Key.T when e.KeyModifiers == KeyModifiers.None: _ = EditTagsOfSelectionAsync(); break;
            case Key.C when e.KeyModifiers == KeyModifiers.Control: CopySelection(); break;
            case Key.P when e.KeyModifiers == KeyModifiers.Control: PrintSelection(); break;
            // F, as in the menu; Ctrl+D as before (it duplicates in the editor, hence the new key).
            case Key.F when e.KeyModifiers == KeyModifiers.None:
            case Key.D when e.KeyModifiers == KeyModifiers.Control: ToggleFavoriteOfSelection(); break;
            default: return;
        }
        e.Handled = true;
    }

    // ---- Drag and drop ----

    private void OnListPointerPressed(object? sender, PointerPressedEventArgs e)
    {
        _dragArmed = false;
        _pressedSelectedItem = null;
        if (!e.GetCurrentPoint(CaptureList).Properties.IsLeftButtonPressed) return;
        _dragStart = e.GetPosition(CaptureList);
        var container = (e.Source as Visual)?.FindAncestorOfType<ListBoxItem>(includeSelf: true);
        _dragArmed = container != null;
        _pressArgs = e;
        // Pressing one of several selected captures keeps them all selected, so that they can be
        // dragged together; it becomes a single selection on release if no drag started.
        if (container is { IsSelected: true } && e.ClickCount == 1 && e.KeyModifiers == KeyModifiers.None && SelectedCount > 1)
        {
            _pressedSelectedItem = container;
            container.Focus();
            e.Handled = true;
        }
    }

    private void OnListPointerReleased(object? sender, PointerReleasedEventArgs e)
    {
        _dragArmed = false;
        _pressArgs = null;
        if (_pressedSelectedItem is not { } container) return;
        _pressedSelectedItem = null;
        if (container.DataContext is not CaptureItem item) return;
        CaptureList.SelectedItems?.Clear();
        CaptureList.SelectedItem = item;
    }

    /// <summary>Drag captures out to other applications (mail, chat, documents...) or to another workspace.</summary>
    private void OnListPointerMoved(object? sender, PointerEventArgs e)
    {
        if (!_dragArmed || _pressArgs is not { } press) return;
        if (!e.GetCurrentPoint(CaptureList).Properties.IsLeftButtonPressed)
        {
            _dragArmed = false;
            return;
        }
        var delta = e.GetPosition(CaptureList) - _dragStart;
        if (Math.Abs(delta.X) < DragDistance && Math.Abs(delta.Y) < DragDistance) return;

        _dragArmed = false;
        _pressedSelectedItem = null;
        _pressArgs = null;
        _ = DragOutAsync(press);
    }

    private async Task DragOutAsync(PointerPressedEventArgs press)
    {
        var paths = SelectedPaths;
        if (paths.Count == 0 || TopLevel.GetTopLevel(this)?.StorageProvider is not { } storage) return;
        _draggingOut = true;
        try
        {
            var data = new DataTransfer();
            foreach (var path in paths)
            {
                if (await storage.TryGetFileFromPathAsync(path) is { } file) data.Add(DataTransferItem.CreateFile(file));
            }
            data.Add(DataTransferItem.Create(DragFormat, string.Join("\n", paths)));
            // Copy only: other applications (file managers...) must never move captures out of the workspace.
            await DragDrop.DoDragDropAsync(press, data, DragDropEffects.Copy);
        }
        catch (Exception ex)
        {
            ErrorLog.Write("Glisser-déposer vers une autre application", ex);
        }
        finally
        {
            _draggingOut = false;
        }
    }

    /// <summary>Paths of a drag-and-drop that can be imported: captures that are not already in this workspace.</summary>
    private List<string> ImportableFiles(DragEventArgs e) =>
        (e.DataTransfer.TryGetFiles() ?? Array.Empty<IStorageItem>())
        .Select(item => item.TryGetLocalPath())
        .OfType<string>()
        .Where(f => ImageIO.IsCapture(f) && !(Path.GetDirectoryName(f) is { Length: > 0 } parent && PathRules.SamePath(parent, _folder)))
        .ToList();

    private void OnDragOver(object? sender, DragEventArgs e)
    {
        e.DragEffects = !_draggingOut && !_importing && ImportableFiles(e).Count > 0 ? DragDropEffects.Copy : DragDropEffects.None;
        e.Handled = true;
    }

    /// <summary>Drop image files in to add them to the workspace (copied in the background).</summary>
    private async void OnDrop(object? sender, DragEventArgs e)
    {
        if (_draggingOut || _importing) return;
        var files = ImportableFiles(e);
        if (files.Count == 0) return;
        e.Handled = true;
        _importing = true;
        var folder = _folder;
        Message?.Invoke(Loc.Plural(files.Count, "Gallery.Importing.One", "Gallery.Importing.Many"));
        try
        {
            var (last, failed) = await Task.Run(() => Import(files, folder));
            _pendingSelection = last;
            if (failed > 0)
                await Dialogs.ShowAsync(OwnerWindow, Loc.T("Gallery.ImportFailed", failed, files.Count), "Snaplume", DialogButtons.Ok, DialogIcon.Warning);
        }
        catch (Exception ex)
        {
            await ShowErrorAsync(Loc.T("Gallery.Import.Failed"), ex);
        }
        finally
        {
            _importing = false;
        }
        Refresh();
    }

    private static (string? Last, int Failed) Import(List<string> files, string folder)
    {
        string? last = null;
        int failed = 0;
        foreach (var file in files)
        {
            try
            {
                if (!File.Exists(file)) continue; // a folder, or gone meanwhile
                // A hidden file (".name", or the Hidden attribute on Windows) would be left out of the gallery.
                var target = FileOps.UniquePath(folder, FileNameTemplate.Clip(Path.GetFileNameWithoutExtension(file)), Path.GetExtension(file));
                File.Copy(file, target);
                if (OperatingSystem.IsWindows())
                {
                    var attributes = File.GetAttributes(target);
                    if ((attributes & FileAttributes.Hidden) != 0) File.SetAttributes(target, attributes & ~FileAttributes.Hidden);
                }
                try
                {
                    // Shown first, like a new capture: new dates (a copy keeps its source's last write time on Windows).
                    var now = DateTime.Now;
                    File.SetCreationTime(target, now);
                    File.SetLastWriteTime(target, now);
                }
                catch (Exception)
                {
                    // Not supported by this file system.
                }
                last = target;
            }
            catch (Exception ex)
            {
                failed++;
                ErrorLog.Write("Import par glisser-déposer", ex);
            }
        }
        return (last, failed);
    }
}
