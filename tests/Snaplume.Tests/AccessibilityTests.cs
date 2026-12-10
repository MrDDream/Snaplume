using Avalonia;
using Avalonia.Automation.Peers;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.LogicalTree;
using Avalonia.Media;
using Avalonia.Threading;
using Snaplume.Core;
using Snaplume.Editor;
using Snaplume.Imaging;
using Snaplume.Preferences;
using Snaplume.Ui;
using static Snaplume.Tests.TestImages;

namespace Snaplume.Tests;

/// <summary>What screen readers get: names of the settings, the editor with the keyboard.</summary>
[Collection(ApplicationState.Name)]
public class AccessibilityTests
{
    [AvaloniaFact]
    public void Every_input_of_the_settings_has_a_name()
    {
        using var themes = new AppUiTests.Themes();
        var window = new SettingsWindow(new AppSettings());
        try
        {
            window.Show();
            Dispatcher.UIThread.RunJobs();
            var inputs = window.GetLogicalDescendants().OfType<Control>().Where(RowLabels.IsInput).ToList();
            Assert.True(inputs.Count > 40, $"{inputs.Count} inputs");
            var unnamed = inputs.Where(c => string.IsNullOrWhiteSpace(ControlAutomationPeer.CreatePeerForElement(c).GetName()))
                .Select(c => $"{c.GetType().Name} {c.Name}").ToList();
            Assert.Empty(unnamed);
            // The description of the row is read as help.
            var editor = window.FindControl<ToggleSwitch>("EditorCheck")!;
            Assert.False(string.IsNullOrEmpty(Avalonia.Automation.AutomationProperties.GetHelpText(editor)));
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public void Tab_walks_through_the_annotations_and_the_image_says_which_one()
    {
        using var folder = new TempFolder();
        var path = folder.File("capture.png");
        ImageIO.Save(Solid(300, 200, Colors.White), path);
        var window = new EditorWindow(path) { Width = 1240, Height = 820 };
        try
        {
            window.Show();
            Dispatcher.UIThread.RunJobs();
            var canvas = window.FindControl<AnnotationCanvas>("AnnotCanvas")!;
            var document = canvas.Document!;
            var arrow = new ArrowAnnotation { Start = new(10, 10), End = new(100, 50) };
            var text = new TextAnnotation { Position = new(20, 80), Text = "Bonjour" };
            document.Annotations.Add(arrow);
            document.Annotations.Add(text);
            canvas.Focus();
            var peer = ControlAutomationPeer.CreatePeerForElement(canvas);
            Assert.Equal(Loc.T("Editor.A11y.Image", 300, 200, 2), peer.GetName());

            window.KeyPress(Key.Tab, RawInputModifiers.None, PhysicalKey.Tab, null);
            Assert.Same(arrow, canvas.Selected);
            window.KeyPress(Key.Tab, RawInputModifiers.None, PhysicalKey.Tab, null);
            Assert.Same(text, canvas.Selected);
            Assert.Contains("Bonjour", peer.GetName());
            Assert.Contains(Loc.T("Editor.A11y.Selected", "", 2, 2).Trim(',', ' ', '،'), peer.GetName());
            window.KeyPress(Key.Tab, RawInputModifiers.None, PhysicalKey.Tab, null);
            Assert.Same(arrow, canvas.Selected);
            window.KeyPress(Key.Tab, RawInputModifiers.Shift, PhysicalKey.Tab, null);
            Assert.Same(text, canvas.Selected);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public void F6_moves_between_the_image_and_the_toolbars()
    {
        using var themes = new AppUiTests.Themes();
        using var folder = new TempFolder();
        var path = folder.File("capture.png");
        ImageIO.Save(Solid(300, 200, Colors.White), path);
        var window = new EditorWindow(path) { Width = 1240, Height = 820 };
        try
        {
            window.Show();
            Dispatcher.UIThread.RunJobs();
            var canvas = window.FindControl<AnnotationCanvas>("AnnotCanvas")!;
            var save = window.FindControl<Button>("CropButton")!;
            Assert.False(save.Focusable);
            canvas.Focus();

            window.KeyPress(Key.F6, RawInputModifiers.None, PhysicalKey.F6, null);
            var focused = window.FocusManager!.GetFocusedElement() as Control;
            Assert.NotNull(focused);
            Assert.NotSame(canvas, focused);
            Assert.True(save.Focusable);

            window.KeyPress(Key.F6, RawInputModifiers.None, PhysicalKey.F6, null);
            Assert.Same(canvas, window.FocusManager.GetFocusedElement());
            Assert.False(save.Focusable);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public void High_contrast_replaces_the_theme_colors_and_goes_away()
    {
        using var themes = new AppUiTests.Themes();
        var app = Application.Current!;
        try
        {
            foreach (bool dark in new[] { false, true })
            {
                var colors = ThemeManager.HighContrastColors(dark);
                var text = ((SolidColorBrush)colors["TextBrush"]!).Color;
                var window = ((SolidColorBrush)colors["WindowBrush"]!).Color;
                Assert.Equal(dark ? Colors.White : Colors.Black, text);
                Assert.Equal(dark ? Colors.Black : Colors.White, window);
                // Every color replaced is one the theme has.
                foreach (var key in colors.Keys)
                    Assert.True(app.TryFindResource(key, ThemeVariant(dark), out _), $"{key}");
            }

            ThemeManager.ForceHighContrast = true;
            ThemeManager.UpdateContrast();
            Assert.True(app.TryFindResource("TextBrush", app.ActualThemeVariant, out var brush));
            var expected = app.ActualThemeVariant == Avalonia.Styling.ThemeVariant.Dark ? Colors.White : Colors.Black;
            Assert.Equal(expected, ((ISolidColorBrush)brush!).Color);

            ThemeManager.ForceHighContrast = false;
            ThemeManager.UpdateContrast();
            Assert.True(app.TryFindResource("TextBrush", app.ActualThemeVariant, out brush));
            Assert.NotEqual(expected, ((ISolidColorBrush)brush!).Color);
        }
        finally
        {
            ThemeManager.ForceHighContrast = null;
            ThemeManager.UpdateContrast();
        }
    }

    private static Avalonia.Styling.ThemeVariant ThemeVariant(bool dark) =>
        dark ? Avalonia.Styling.ThemeVariant.Dark : Avalonia.Styling.ThemeVariant.Light;
}
