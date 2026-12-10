using Avalonia.Threading;
using Snaplume.Core;
using Snaplume.Workspace;

namespace Snaplume;

/// <summary>
/// "Clean up old captures" (<see cref="CaptureCleanup"/>): at startup, then once a day, the captures older than the
/// chosen number of days go to the trash.
/// </summary>
public partial class App
{
    private DispatcherTimer? _cleanupTimer;
    private DateTime _lastCleanup = DateTime.MinValue;
    private bool _cleaning;

    /// <summary>
    /// The folders cleaned: those of the workspaces under the captures folder, when they can be reached. A folder the user
    /// chose for a workspace may hold more than captures (their pictures...): it is never cleaned.
    /// </summary>
    internal static IReadOnlyList<string> CleanupFolders() =>
        Workspaces.List().Where(n => !Workspaces.IsCustom(n) && Workspaces.IsAvailable(n)).Select(Workspaces.FolderOf)
            .Where(CaptureCleanup.HasLocalTrash).ToList();

    /// <summary>
    /// The folders a captures folder not yet saved in the settings would have cleaned: itself and its workspaces (its
    /// visible sub-folders).
    /// </summary>
    internal static IReadOnlyList<string> CleanupFoldersUnder(string root)
    {
        var folders = new List<string> { root };
        try
        {
            if (Directory.Exists(root))
                folders.AddRange(new DirectoryInfo(root).EnumerateDirectories()
                    .Where(d => !d.Name.StartsWith('.') && (d.Attributes & (FileAttributes.Hidden | FileAttributes.System)) == 0)
                    .Select(d => d.FullName));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            ErrorLog.Write("Nettoyage des anciennes captures", ex);
        }
        return folders.Where(CaptureCleanup.HasLocalTrash).ToList();
    }

    /// <summary>Starts the daily cleanup; the first one runs a minute after startup.</summary>
    private void StartCleanup()
    {
        _cleanupTimer = new DispatcherTimer { Interval = TimeSpan.FromHours(1) };
        _cleanupTimer.Tick += (_, _) => _ = CleanUpAsync(force: false);
        _cleanupTimer.Start();
        DispatcherTimer.RunOnce(() => _ = CleanUpAsync(force: false), TimeSpan.FromMinutes(1));
    }

    /// <summary>Moves the old captures to the trash, at most once a day unless <paramref name="force"/>.</summary>
    internal async Task CleanUpAsync(bool force)
    {
        int days = CaptureCleanup.Normalize(Settings.CleanupDays);
        if (days == 0 || _cleaning) return;
        if (!force && DateTime.UtcNow - _lastCleanup < TimeSpan.FromDays(1)) return;
        // Not while capturing or recording: the files are being written.
        if (Videos.IsBusy || Intervals.IsRunning) return;
        _cleaning = true;
        _lastCleanup = DateTime.UtcNow;
        try
        {
            // The captures open in an editor or the player stay (read on the UI thread, the cleanup runs aside).
            var open = OpenWindows.OfType<Editor.EditorWindow>().Select(w => w.FilePath)
                .Concat(OpenWindows.OfType<Player.PlayerWindow>().Select(w => w.FilePath))
                .Where(p => !string.IsNullOrEmpty(p)).Select(PathRules.Normalize).ToHashSet(PathRules.Comparer);
            int moved = await Task.Run(() => CaptureCleanup.Run(CleanupFolders(), DateTime.UtcNow, days, FileOps.MoveToTrash,
                skip: path => open.Contains(PathRules.Normalize(path))));
            if (moved > 0)
            {
                Tray?.ShowInfo(Loc.T("Cleanup.Title"), Loc.Plural(moved, "Cleanup.Done.One", "Cleanup.Done.Many", days));
                _workspace?.Reload();
                _quickPanel?.Reload();
            }
        }
        catch (Exception ex)
        {
            ErrorLog.Write("Nettoyage des anciennes captures", ex);
        }
        finally
        {
            _cleaning = false;
        }
    }
}
