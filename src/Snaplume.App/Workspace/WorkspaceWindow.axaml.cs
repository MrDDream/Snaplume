using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Snaplume.Core;
using Snaplume.Platform;
using Snaplume.Ui;

namespace Snaplume.Workspace;

/// <summary>
/// Full-size window: the workspaces (sub-folders) on the left, all the captures of the active one on the right.
/// </summary>
public partial class WorkspaceWindow : CaptureHostWindow
{
    /// <summary>
    /// Folder of the active workspace, read when the workspaces change: the status line is updated at each selection
    /// change, and the folder may be on a slow network share.
    /// </summary>
    private string _activeFolder;

    public WorkspaceWindow()
    {
        InitializeComponent();
        WindowFit.FitToScreen(this, maximize: true);
        _activeFolder = Workspaces.ActiveFolder;
        Host(Gallery, WorkspaceList);
        if (WorkspaceMenuButton.Flyout is MenuFlyout activeMenu) activeMenu.Opening += OnActiveWorkspaceMenuOpening;
        ScrollingButton.IsVisible = Has(PlatformFeatures.ScrollingCapture);
        SetUpSearchAndSort();
        UpdateState();
        if (Avalonia.Application.Current is App { Videos: { } videos }) OnRecordingChanged(videos.IsBusy);
    }

    protected override TextBlock StatusLine => StatusText;

    private bool _fillingFilters;

    /// <summary>
    /// The filters: all, images, videos, favorites, then one per tag of the folder ("#work"); the one chosen stays, or
    /// "All" when its tag is gone.
    /// </summary>
    private void FillFilters()
    {
        var filters = new List<ChoiceItem>
        {
            new(GalleryFilter.All, Loc.T("Gallery.Filter.All")),
            new(GalleryFilter.Images, Loc.T("Gallery.Filter.Images")),
            new(GalleryFilter.Videos, Loc.T("Gallery.Filter.Videos")),
            new(GalleryFilter.Favorites, Loc.T("Gallery.Filter.Favorites")),
        };
        filters.AddRange(Gallery.KnownTags.Select(tag => new ChoiceItem(tag, "#" + tag)));
        var tagged = Gallery.TagFilter;
        _fillingFilters = true;
        try
        {
            FilterBox.ItemsSource = filters;
            FilterBox.SelectedItem = tagged != null
                ? filters.FirstOrDefault(f => f.Value is string tag && string.Equals(tag, tagged, StringComparison.CurrentCultureIgnoreCase))
                : filters.First(f => Equals(f.Value, Gallery.Filter));
        }
        finally
        {
            _fillingFilters = false;
        }
        if (FilterBox.SelectedItem == null)
        {
            // Its tag is no longer used: back to all the captures.
            Gallery.TagFilter = null;
            FilterBox.SelectedItem = filters.First(f => Equals(f.Value, Gallery.Filter));
        }
    }

    protected override void UpdateState()
    {
        EditButton.IsEnabled = CopyButton.IsEnabled = DeleteButton.IsEnabled = Gallery.SelectedCount > 0;
        if (!IsShowingMessage) StatusText.Text = $"{Gallery.SummaryText}   •   {_activeFolder}";
    }

    protected override void OnRecordingChanged(bool recording)
    {
        VideoButtonText.Text = Loc.T(recording ? "Workspace.StopRecording" : "Workspace.Video");
        ToolTip.SetTip(VideoButton, Loc.T(recording ? "Workspace.StopRecordingTip" : "Workspace.VideoTip"));
        if (this.TryFindResource(recording ? "IconStop" : "IconVideo", out var data) && data is Avalonia.Media.Geometry geometry)
            VideoIcon.Data = geometry;
        if (recording) VideoIcon.Bind(Avalonia.Controls.Shapes.Shape.StrokeProperty, this.GetResourceObservable("RecordBrush"));
        else VideoIcon.ClearValue(Avalonia.Controls.Shapes.Shape.StrokeProperty);
    }

    // The workspace list follows the changes itself (WorkspaceList).
    protected override void OnWorkspacesChanged()
    {
        _activeFolder = Workspaces.ActiveFolder;
        UpdateState();
    }

    // ---- Workspace commands of the sidebar ----

    private void OnActiveWorkspaceMenuOpening(object? sender, EventArgs e)
    {
        var active = Workspaces.ActiveName;
        bool isBase = active.Length == 0, custom = Workspaces.IsCustom(active);
        RenameActiveItem.IsEnabled = DeleteActiveItem.IsEnabled = ChangeFolderActiveItem.IsEnabled = !isBase;
        DeleteActiveItem.Header = Loc.T(custom ? "Workspaces.Menu.Remove" : "Workspaces.Menu.Delete");
        DefaultFolderActiveItem.IsVisible = custom;
    }

    private void OnRenameActive(object? sender, RoutedEventArgs e) => _ = WorkspaceCommands.RenameAsync(this, Workspaces.ActiveName);
    private void OnDeleteActive(object? sender, RoutedEventArgs e) => _ = WorkspaceCommands.DeleteAsync(this, Workspaces.ActiveName);
    private void OnChangeFolderActive(object? sender, RoutedEventArgs e) => _ = WorkspaceCommands.ChangeFolderAsync(this, Workspaces.ActiveName);

    private void OnDefaultFolderActive(object? sender, RoutedEventArgs e) =>
        _ = WorkspaceCommands.ChangeFolderAsync(this, Workspaces.ActiveName, toDefault: true);

    // ---- Search and order ----

    /// <summary>Typing waits for a pause before filtering (each change rebuilds the list).</summary>
    private readonly DispatcherTimer _searchTimer = new() { Interval = TimeSpan.FromMilliseconds(200) };

    /// <summary>Size of the gallery items of this window (the quick panel keeps its own, small).</summary>
    private void ApplyThumbnailSize(GalleryThumbnailSize size)
    {
        var (width, height) = GalleryOrder.Dimensions(size);
        Resources["GalleryItemWidth"] = width;
        Resources["GalleryThumbnailHeight"] = height;
    }

    private void SetUpSearchAndSort()
    {
        var sorts = new List<ChoiceItem>
        {
            new(GallerySort.Newest, Loc.T("Gallery.Sort.Newest")),
            new(GallerySort.Oldest, Loc.T("Gallery.Sort.Oldest")),
            new(GallerySort.Name, Loc.T("Gallery.Sort.Name")),
            new(GallerySort.Size, Loc.T("Gallery.Sort.Size")),
        };
        FillFilters();
        Gallery.TagsChanged += FillFilters;
        FilterBox.SelectionChanged += (_, _) =>
        {
            if (_fillingFilters) return;
            switch (FilterBox.SelectedItem)
            {
                case ChoiceItem { Value: GalleryFilter filter }:
                    Gallery.TagFilter = null;
                    Gallery.Filter = filter;
                    break;
                case ChoiceItem { Value: string tag }:
                    Gallery.Filter = GalleryFilter.All;
                    Gallery.TagFilter = tag;
                    break;
            }
            UpdateState();
        };

        var sizes = new List<ChoiceItem>
        {
            new(GalleryThumbnailSize.Small, Loc.T("Gallery.Size.Small")),
            new(GalleryThumbnailSize.Medium, Loc.T("Gallery.Size.Medium")),
            new(GalleryThumbnailSize.Large, Loc.T("Gallery.Size.Large")),
        };
        var size = GalleryOrder.SizeFromId(AppServices.Settings.GalleryThumbnailSize);
        ApplyThumbnailSize(size);
        SizeBox.ItemsSource = sizes;
        SizeBox.SelectedItem = sizes.First(s => Equals(s.Value, size));
        SizeBox.SelectionChanged += (_, _) =>
        {
            if (SizeBox.SelectedItem is not ChoiceItem { Value: GalleryThumbnailSize chosen }) return;
            ApplyThumbnailSize(chosen);
            Gallery.ReloadThumbnails();
            var settings = AppServices.Settings;
            settings.GalleryThumbnailSize = GalleryOrder.Id(chosen);
            settings.TrySave();
        };

        SortBox.ItemsSource = sorts;
        SortBox.SelectedItem = sorts.First(s => Equals(s.Value, Gallery.Sort));
        SortBox.SelectionChanged += (_, _) =>
        {
            if (SortBox.SelectedItem is ChoiceItem { Value: GallerySort sort }) Gallery.Sort = sort;
            UpdateState();
        };
        // The search finds the text read in the captures too: the box says so.
        if (AppServices.Settings.SearchImageText && TextIndex.IsAvailable)
        {
            SearchBox.PlaceholderText = Loc.T("Gallery.SearchWatermarkText");
            Avalonia.Automation.AutomationProperties.SetName(SearchBox, SearchBox.PlaceholderText);
        }
        _searchTimer.Tick += (_, _) =>
        {
            _searchTimer.Stop();
            Gallery.Search = SearchBox.Text ?? "";
            UpdateState();
        };
        SearchBox.TextChanged += (_, _) =>
        {
            _searchTimer.Stop();
            _searchTimer.Start();
        };
        // Ctrl+F: to the search box.
        KeyDown += (_, e) =>
        {
            if (e.Key != Avalonia.Input.Key.F || e.KeyModifiers != Avalonia.Input.KeyModifiers.Control) return;
            SearchBox.Focus();
            SearchBox.SelectAll();
            e.Handled = true;
        };
        // Escape clears the search first, then (empty) does what it did.
        SearchBox.KeyDown += (_, e) =>
        {
            if (e.Key != Avalonia.Input.Key.Escape || string.IsNullOrEmpty(SearchBox.Text)) return;
            SearchBox.Text = "";
            _searchTimer.Stop();
            Gallery.Search = "";
            UpdateState();
            e.Handled = true;
        };
    }

    // ---- Toolbar ----

    private void OnDelete(object? sender, RoutedEventArgs e) => Gallery.DeleteSelection();
}
