using System.ComponentModel;
using System.Runtime.CompilerServices;
using Avalonia.Media.Imaging;
using Snaplume.Core;
using Snaplume.Imaging;

namespace Snaplume.Workspace;

/// <summary>
/// One capture of the gallery. The same instance is kept while the file exists, so that the
/// selection survives refreshes; its file information is updated in place.
/// </summary>
public sealed class CaptureItem : INotifyPropertyChanged
{
    private Bitmap? _thumbnail;
    private string _dimensions = "";

    public CaptureItem(string path)
    {
        Path = path;
        IsVideo = ImageIO.IsVideo(path);
    }

    public string Path { get; }
    public string Name => System.IO.Path.GetFileName(Path);
    public bool IsVideo { get; }
    public DateTime Created { get; private set; }
    /// <summary>Used to detect that the thumbnail must be reloaded.</summary>
    public DateTime Modified { get; private set; }
    public long Length { get; private set; }

    /// <summary>Failed attempts to read the thumbnail (file locked by another program).</summary>
    internal int ThumbnailFailures { get; set; }

    /// <summary>
    /// The thumbnail was read for the current file content (or the file has none to show): nothing to load until the
    /// file changes or the thumbnail is let go (<see cref="Thumbnail"/> set to null, far from the visible part).
    /// </summary>
    internal bool ThumbnailCurrent { get; set; }

    /// <summary>Takes the current file information.</summary>
    /// <returns>True when the content changed: the thumbnail must be reloaded.</returns>
    public bool Update(DateTime created, DateTime modifiedUtc, long length)
    {
        bool contentChanged = modifiedUtc != Modified || length != Length;
        bool changed = contentChanged || created != Created;
        Created = created;
        Modified = modifiedUtc;
        Length = length;
        if (changed) OnDetailsChanged();
        return contentChanged;
    }

    public string Details
    {
        get
        {
            var date = Created.ToString("g", Loc.Culture);
            var size = IsVideo ? Loc.T("Gallery.VideoSize", Length / (1024.0 * 1024)) : _dimensions;
            // The size never splits: on small thumbnails it goes whole to a second line.
            return string.IsNullOrEmpty(size) ? date : $"{date}  •  {size.Replace(' ', '\u00A0')}";
        }
    }

    public Bitmap? Thumbnail
    {
        get => _thumbnail;
        set
        {
            _thumbnail = value;
            OnPropertyChanged();
        }
    }

    private bool _favorite;

    /// <summary>Marked as a favorite (an empty file in the sidecar folder, see <see cref="Editor.SidecarFiles"/>).</summary>
    public bool IsFavorite
    {
        get => _favorite;
        set
        {
            if (value == _favorite) return;
            _favorite = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(AccessibleName));
        }
    }

    public string Dimensions
    {
        get => _dimensions;
        set
        {
            _dimensions = value;
            OnPropertyChanged();
            OnDetailsChanged();
        }
    }

    /// <summary>What a screen reader says of the capture: the star alone is not announced.</summary>
    public string AccessibleName => IsFavorite ? $"{Name}, {Loc.T("Gallery.Favorite")}, {Details}" : $"{Name}, {Details}";

    private void OnDetailsChanged()
    {
        OnPropertyChanged(nameof(Details));
        OnPropertyChanged(nameof(AccessibleName));
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    private void OnPropertyChanged([CallerMemberName] string? name = null) =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
}
