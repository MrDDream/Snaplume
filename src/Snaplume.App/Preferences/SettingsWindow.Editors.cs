using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Platform.Storage;
using Snaplume.Core;
using Snaplume.Ui;

namespace Snaplume.Preferences;

/// <summary>
/// Settings › General › "External editors": the programs of "Open with" (gallery and editor). Each one is chosen with
/// a file dialog, named after the program, and can be renamed or removed; saved with the window.
/// </summary>
public partial class SettingsWindow
{
    private readonly List<ExternalEditor> _editors = new();

    /// <summary>The programs as listed now (tests).</summary>
    public IReadOnlyList<ExternalEditor> EditorsShown => _editors;

    private void InitEditors(AppSettings settings)
    {
        _editors.Clear();
        _editors.AddRange(settings.ExternalEditors.Select(e => new ExternalEditor { Name = e.Name, Path = e.Path }));
        AddEditorButton.Click += async (_, _) => await ChooseEditorAsync();
        ShowEditors();
    }

    /// <summary>Adds a program (tests; the button asks for it with a file dialog).</summary>
    public void AddEditor(string program)
    {
        if (_editors.Count >= ExternalEditors.MaxCount || _editors.Any(e => PathRules.SamePath(e.Path, program))) return;
        _editors.Add(new ExternalEditor { Name = ExternalEditors.NameOf(program), Path = program });
        ShowEditors();
    }

    private async Task ChooseEditorAsync()
    {
        try
        {
            var files = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
            {
                Title = Loc.T("Settings.Editors.Choose"),
                AllowMultiple = false,
            });
            if (files.Count == 0 || files[0].TryGetLocalPath() is not { } path) return;
            AddEditor(path);
        }
        catch (Exception ex)
        {
            ErrorLog.Write("Éditeurs externes", ex);
        }
    }

    private void ShowEditors()
    {
        EditorsList.Children.Clear();
        AddEditorButton.IsEnabled = _editors.Count < ExternalEditors.MaxCount;
        if (_editors.Count == 0)
        {
            EditorsList.Children.Add(new Border
            {
                Classes = { "row", "last" },
                Child = new TextBlock { Classes = { "row-description" }, Text = Loc.T("Settings.Editors.None") },
            });
            return;
        }
        for (int i = 0; i < _editors.Count; i++)
        {
            var editor = _editors[i];
            var name = new TextBox { Text = editor.Name, Width = 180, MaxLength = ExternalEditors.MaxNameLength, VerticalAlignment = VerticalAlignment.Center };
            Avalonia.Automation.AutomationProperties.SetName(name, Loc.T("Settings.Editors.Name"));
            name.PropertyChanged += (_, e) =>
            {
                if (e.Property == TextBox.TextProperty) editor.Name = name.Text ?? "";
            };
            var remove = new Button { Content = Loc.T("Settings.Editors.Remove"), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(8, 0, 0, 0) };
            remove.Click += (_, _) =>
            {
                _editors.Remove(editor);
                ShowEditors();
            };
            var path = new TextBlock
            {
                Classes = { "row-description" },
                Text = editor.Path,
                TextTrimming = Avalonia.Media.TextTrimming.PathSegmentEllipsis,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(12, 0, 0, 0),
            };
            ToolTip.SetTip(path, editor.Path);
            var row = new DockPanel();
            DockPanel.SetDock(remove, Dock.Right);
            DockPanel.SetDock(name, Dock.Left);
            row.Children.Add(remove);
            row.Children.Add(name);
            row.Children.Add(path);
            var border = new Border { Child = row };
            border.Classes.Add("row");
            if (i == _editors.Count - 1) border.Classes.Add("last");
            EditorsList.Children.Add(border);
        }
    }
}
