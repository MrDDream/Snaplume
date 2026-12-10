using System.Text.Json;
using Snaplume.Core;
using Snaplume.Workspace;
using Xunit;

namespace Snaplume.Tests;

[Collection(ApplicationState.Name)]
public class SettingsBackupTests : IDisposable
{
    private readonly string _folder = Path.Combine(Path.GetTempPath(), "snaplume-backup-" + Guid.NewGuid().ToString("N"));

    public SettingsBackupTests() => Directory.CreateDirectory(_folder);

    public void Dispose() => Directory.Delete(_folder, recursive: true);

    private AppSettings Current() => new()
    {
        WorkspaceFolder = _folder,
        WorkspaceFolders = { ["Project"] = Path.Combine(_folder, "elsewhere") },
        ActiveWorkspace = "Project",
        HotkeyRegion = "Ctrl+Alt+R",
        DelaySeconds = 10,
        StartWithSession = true,
        UpdateSkippedVersion = "9.9.9",
    };

    [Fact]
    public void Exported_settings_come_back_the_same()
    {
        var current = Current();
        var imported = AppSettings.Imported(current.ToJson(), new AppSettings());
        Assert.Equal("Ctrl+Alt+R", imported.HotkeyRegion);
        Assert.Equal(10, imported.DelaySeconds);
        Assert.Equal(_folder, imported.WorkspaceFolder);
        Assert.Equal(Path.Combine(_folder, "elsewhere"), imported.WorkspaceFolders["Project"]);
        // The active workspace and the update state are not taken from the file.
        Assert.Equal("", imported.ActiveWorkspace);
        Assert.Equal("", imported.UpdateSkippedVersion);
    }

    [Fact]
    public void A_folder_that_cannot_exist_here_keeps_the_current_one()
    {
        var other = Current();
        // A path that cannot be created here (a file stands where its parent folder should be).
        var blocker = Path.Combine(_folder, "file");
        File.WriteAllText(blocker, "");
        other.WorkspaceFolder = Path.Combine(blocker, "Captures");
        other.WorkspaceFolders.Clear();
        var current = Current();
        var imported = AppSettings.Imported(other.ToJson(), current);
        Assert.Equal(current.WorkspaceFolder, imported.WorkspaceFolder);
        Assert.True(imported.WorkspaceFolders.ContainsKey("Project"));
        Assert.Equal("Ctrl+Alt+R", imported.HotkeyRegion);
    }

    [Fact]
    public void A_missing_folder_is_not_created_before_the_import_is_confirmed()
    {
        var other = Current();
        other.WorkspaceFolder = Path.Combine(_folder, "New captures");
        var imported = AppSettings.Imported(other.ToJson(), Current());
        // Its parent exists: kept, and only created once the settings are applied.
        Assert.Equal(other.WorkspaceFolder, imported.WorkspaceFolder);
        Assert.False(Directory.Exists(other.WorkspaceFolder));

        other.WorkspaceFolder = Path.Combine(_folder, "missing", "deeper", "Captures");
        imported = AppSettings.Imported(other.ToJson(), Current());
        Assert.Equal(_folder, imported.WorkspaceFolder);
        Assert.False(Directory.Exists(Path.Combine(_folder, "missing")));
    }

    [Theory]
    [InlineData("not json")]
    [InlineData("[1, 2]")]
    [InlineData("{}")]
    [InlineData("""{"name": "another app"}""")]
    [InlineData("null")]
    public void Other_files_are_refused(string json) =>
        Assert.Throws<InvalidDataException>(() => AppSettings.Imported(json, Current()));

    [Fact]
    public void Values_out_of_range_are_corrected_on_import()
    {
        var imported = AppSettings.Imported("""{"DelaySeconds": -4, "Theme": null}""", Current());
        Assert.Equal(new AppSettings().Theme, imported.Theme);
        Assert.Equal(0, imported.DelaySeconds);
    }

    [Fact]
    public void Reset_keeps_the_folders_and_the_workspaces()
    {
        var current = Current();
        var reset = AppSettings.Reset(current);
        var defaults = new AppSettings();
        Assert.Equal(defaults.HotkeyRegion, reset.HotkeyRegion);
        Assert.Equal(defaults.DelaySeconds, reset.DelaySeconds);
        Assert.Equal(current.WorkspaceFolder, reset.WorkspaceFolder);
        Assert.Equal("Project", reset.ActiveWorkspace);
        Assert.Equal(current.WorkspaceFolders["Project"], reset.WorkspaceFolders["Project"]);
        Assert.True(reset.StartWithSession);
        Assert.Equal("9.9.9", reset.UpdateSkippedVersion);
        // A copy: the current settings are not changed.
        reset.WorkspaceFolders.Clear();
        Assert.Single(current.WorkspaceFolders);
    }

    [Fact]
    public void Watching_the_folder_is_tried_again_less_and_less_often()
    {
        var delay = TimeSpan.Zero;
        var delays = new List<double>();
        for (int i = 0; i < 6; i++)
        {
            delay = CaptureGallery.NextWatcherRetry(delay);
            delays.Add(delay.TotalSeconds);
        }
        Assert.Equal([2, 4, 8, 16, 30, 30], delays);
    }

    [Fact]
    public void A_json_file_is_valid_settings_json()
    {
        using var document = JsonDocument.Parse(Current().ToJson());
        Assert.Equal("Ctrl+Alt+R", document.RootElement.GetProperty("HotkeyRegion").GetString());
    }
}
