using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Snaplume.Core;
using Snaplume.Ui;

namespace Snaplume.Preferences;

/// <summary>
/// Settings › Hotkeys: the shortcut boxes, grouped in cards (capture, video, tools, last capture), each with a "Clear"
/// button; "Restore the default shortcuts" puts back those of a new installation (after confirmation).
/// </summary>
public partial class SettingsWindow
{
    /// <summary>Shows the shortcuts of these settings in the boxes.</summary>
    private void LoadHotkeys(AppSettings settings)
    {
        RegionHotkey.Hotkey = Parse(settings.HotkeyRegion);
        ScreenHotkey.Hotkey = Parse(settings.HotkeyScreen);
        WindowHotkey.Hotkey = Parse(settings.HotkeyWindow);
        RepeatHotkey.Hotkey = Parse(settings.HotkeyRepeat);
        DelayedHotkey.Hotkey = Parse(settings.HotkeyDelayed);
        ScrollingHotkey.Hotkey = Parse(settings.HotkeyScrolling);
        IntervalHotkey.Hotkey = Parse(settings.HotkeyInterval);
        VideoHotkey.Hotkey = Parse(settings.HotkeyVideo);
        PauseHotkey.Hotkey = Parse(settings.HotkeyPauseRecording);
        TextHotkey.Hotkey = Parse(settings.HotkeyText);
        QrHotkey.Hotkey = Parse(settings.HotkeyQr);
        ColorHotkey.Hotkey = Parse(settings.HotkeyColorPicker);
        PinHotkey.Hotkey = Parse(settings.HotkeyPin);
        OpenClipboardHotkey.Hotkey = Parse(settings.HotkeyOpenClipboard);
        QuickPanelHotkey.Hotkey = Parse(settings.HotkeyQuickPanel);
        EditLastHotkey.Hotkey = Parse(settings.HotkeyEditLast);
        CopyLastHotkey.Hotkey = Parse(settings.HotkeyCopyLast);
    }

    /// <summary>Adds the "Clear" button of each row, right of its box; greyed while the box is empty.</summary>
    private void InitHotkeyRows()
    {
        foreach (var box in HotkeyBoxes())
        {
            if (box.Parent is not DockPanel row) continue;
            var label = Loc.T("Settings.Hotkeys.ClearNamed", HotkeyLabel(box));
            var icon = new Avalonia.Controls.Shapes.Path { Data = Resource<Geometry>("IconClose"), Width = 10, Height = 10, Stretch = Stretch.Uniform, Margin = new Thickness(3) };
            icon.Classes.Add("icon");
            var clear = new Button
            {
                Content = icon,
                Margin = new Thickness(6, 0, 0, 0),
                VerticalAlignment = VerticalAlignment.Center,
                Tag = "ClearHotkey",
            };
            clear.Classes.Add("flat");
            ToolTip.SetTip(clear, Loc.T("Settings.Hotkeys.Clear"));
            Avalonia.Automation.AutomationProperties.SetName(clear, label);
            DockPanel.SetDock(clear, Dock.Right);
            clear.Click += (_, _) =>
            {
                box.Hotkey = default;
                box.Focus();
            };
            void Update() => clear.IsEnabled = !box.Hotkey.IsEmpty;
            box.PropertyChanged += (_, e) =>
            {
                if (e.Property == TextBox.TextProperty) Update();
            };
            Update();
            // First of the docked children: the rightmost one.
            row.Children.Insert(0, clear);
        }
    }

    /// <summary>Puts back the shortcuts of a new installation, after confirmation (tests: <paramref name="confirmed"/>).</summary>
    public async Task ResetHotkeysAsync(bool confirmed = false)
    {
        if (!confirmed && await Dialogs.ShowAsync(this, Loc.T("Settings.Hotkeys.ResetConfirm"), Loc.T("Settings.Title"),
                DialogButtons.YesNo, DialogIcon.Question, DialogResult.No) != DialogResult.Yes)
            return;
        LoadHotkeys(new AppSettings());
    }

    private async void OnResetHotkeys(object? sender, RoutedEventArgs e) => await ResetHotkeysAsync();
}
