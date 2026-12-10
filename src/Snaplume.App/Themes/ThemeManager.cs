using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Platform;
using Avalonia.Styling;

namespace Snaplume.Ui;

/// <summary>
/// Light or dark interface (<see cref="Core.AppSettings.Theme"/>). "auto" lets Avalonia follow the system mode,
/// even when it changes while Snaplume runs; the colors of Themes/Colors.axaml switch live (DynamicResource), and
/// the title bars follow on their own. When the system asks for high contrast, plain colors of strong contrast
/// replace them (<see cref="HighContrastColors"/>), light or dark like the theme.
/// </summary>
public static class ThemeManager
{
    public const string Auto = "auto";
    public const string Light = "light";
    public const string Dark = "dark";

    private static ResourceDictionary? _contrast;
    private static bool? _contrastShown;
    private static bool _watching;

    /// <summary>For the tests: high contrast on or off whatever the system says; null to follow it.</summary>
    public static bool? ForceHighContrast { get; set; }

    /// <summary>Applies a mode of the settings; anything unknown is "auto".</summary>
    public static void Apply(string? mode)
    {
        if (Avalonia.Application.Current is not { } app) return;
        app.RequestedThemeVariant = mode switch
        {
            Light => ThemeVariant.Light,
            Dark => ThemeVariant.Dark,
            _ => ThemeVariant.Default,
        };
        if (!_watching)
        {
            _watching = true;
            app.ActualThemeVariantChanged += (_, _) => UpdateContrast();
            if (app.PlatformSettings is { } platform) platform.ColorValuesChanged += (_, _) => UpdateContrast();
        }
        UpdateContrast();
    }

    /// <summary>The system asks for high contrast (Windows contrast themes; the desktop's setting elsewhere, when told).</summary>
    public static bool IsHighContrast
    {
        get
        {
            if (ForceHighContrast is { } forced) return forced;
            try
            {
                return Avalonia.Application.Current?.PlatformSettings?.GetColorValues().ContrastPreference == ColorContrastPreference.High;
            }
            catch (Exception)
            {
                return false;
            }
        }
    }

    /// <summary>Puts the high contrast colors on, or takes them off, as the system asks.</summary>
    public static void UpdateContrast()
    {
        if (Avalonia.Application.Current is not { } app) return;
        bool high = IsHighContrast;
        bool dark = app.ActualThemeVariant == ThemeVariant.Dark;
        var shown = high ? dark : (bool?)null;
        if (_contrast != null && shown == _contrastShown) return;
        if (_contrast != null) app.Resources.MergedDictionaries.Remove(_contrast);
        _contrast = null;
        _contrastShown = shown;
        if (!high) return;
        _contrast = HighContrastColors(dark);
        // Searched before the theme's colors (the last merged dictionary comes first).
        app.Resources.MergedDictionaries.Add(_contrast);
    }

    /// <summary>
    /// The colors of the interface in high contrast: black and white surfaces, text and lines of the opposite color,
    /// a yellow (dark) or dark blue (light) accent, and selections that keep the text readable.
    /// </summary>
    public static ResourceDictionary HighContrastColors(bool dark)
    {
        Color background = dark ? Colors.Black : Colors.White;
        Color text = dark ? Colors.White : Colors.Black;
        Color accent = dark ? Color.Parse("#FFFF00") : Color.Parse("#00009F");
        Color onAccent = dark ? Colors.Black : Colors.White;
        Color selection = dark ? Color.Parse("#1A1A80") : Color.Parse("#CCE0FF");
        Color link = dark ? Color.Parse("#00FFFF") : Color.Parse("#00009F");
        // Pairs rather than a dictionary by color: two roles may share a color (accent and links, in light).
        var colors = new List<(Color Color, string[] Keys)>
        {
            (background,
            [
                "WindowBrush", "SurfaceBrush", "SidebarBrush", "ToolbarBrush", "CardBrush", "CanvasBrush", "PopupBrush", "TileBrush",
                "InputBrush", "PanelBrush", "ChipBrush", "GalleryBackgroundBrush", "GalleryThumbnailBrush", "ButtonBackground",
                "ComboBoxBackground", "ComboBoxBackgroundUnfocused", "ComboBoxDropDownBackground", "TextControlBackground",
                "TextControlBackgroundFocused", "TextControlBackgroundPointerOver", "MenuFlyoutPresenterBackground", "ToolTipBackground",
                "WarningBrush", "ErrorBrush", "SuccessBrush", "OnAccentBrush:accent",
            ]),
            (text,
            [
                "TextBrush", "MutedTextBrush", "IconBrush", "GalleryTextBrush", "GalleryMutedTextBrush", "ButtonForeground",
                "ButtonForegroundPointerOver", "ButtonForegroundPressed", "ComboBoxItemForeground", "ComboBoxItemForegroundPointerOver",
                "ComboBoxItemForegroundSelected", "ComboBoxItemForegroundSelectedPointerOver", "ComboBoxDropDownGlyphForeground",
                "TextControlForeground", "TextControlForegroundFocused", "TextControlForegroundPointerOver", "MenuFlyoutItemForeground",
                "MenuFlyoutItemForegroundPointerOver", "MenuFlyoutItemForegroundPressed", "MenuFlyoutItemKeyboardAcceleratorTextForeground",
                "MenuFlyoutItemKeyboardAcceleratorTextForegroundPointerOver", "MenuFlyoutSubItemChevron", "ToolTipForeground",
                "WarningTextBrush", "ErrorTextBrush", "SuccessTextBrush",
                "LineBrush", "CardBorderBrush", "PopupBorderBrush", "InputBorderBrush", "RowLineBrush", "PanelBorderBrush",
                "ChipBorderBrush", "ButtonBorderBrush", "ComboBoxBorderBrush", "TextControlBorderBrush", "MenuFlyoutPresenterBorderBrush",
                "ToolTipBorderBrush", "ComboBoxDropDownBorderBrush", "GalleryThumbnailBorderBrush", "WarningBorderBrush",
                "ErrorBorderBrush", "SuccessBorderBrush", "SwatchOutlineBrush", "ToggleSwitchStrokeOff", "ToggleSwitchKnobFillOff",
            ]),
            (selection,
            [
                "HoverBrush", "PressedBrush", "CheckedBrush", "NavHoverBrush", "NavSelectedBrush", "GalleryHoverBrush",
                "GallerySelectedBrush", "ButtonBackgroundPointerOver", "ButtonBackgroundPressed", "ComboBoxBackgroundPointerOver",
                "ComboBoxBackgroundPressed", "ComboBoxItemBackgroundPointerOver", "ComboBoxItemBackgroundPressed",
                "ComboBoxItemBackgroundSelected", "ComboBoxItemBackgroundSelectedPointerOver", "ComboBoxItemBackgroundSelectedPressed",
                "MenuFlyoutItemBackgroundPointerOver", "MenuFlyoutItemBackgroundPressed",
            ]),
            (accent,
            [
                "AccentBrush", "GallerySelectedBorderBrush", "TextControlBorderBrushFocused", "TextControlBorderBrushPointerOver",
                "ButtonBorderBrushPointerOver", "ComboBoxBorderBrushPointerOver", "ToggleSwitchFillOn", "ToggleSwitchFillOnPointerOver",
                "ToggleSwitchStrokeOn", "AccentButtonBackground", "AccentButtonBackgroundPointerOver", "AccentButtonBackgroundPressed",
                "AccentButtonBorderBrush", "GalleryBadgeBrush", "DropTargetBrush",
            ]),
            (link, ["LinkBrush"]),
        };
        var dictionary = new ResourceDictionary();
        foreach (var (color, keys) in colors)
        {
            foreach (var key in keys)
            {
                // "OnAccentBrush:accent": the color on the accent, which is the background's.
                dictionary[key.Split(':')[0]] = new SolidColorBrush(key.EndsWith(":accent", StringComparison.Ordinal) ? onAccent : color);
            }
        }
        foreach (var key in new[] { "AccentButtonForeground", "AccentButtonForegroundPointerOver", "AccentButtonForegroundPressed",
                     "ToggleSwitchKnobFillOn", "ToggleSwitchKnobFillOnPointerOver", "GalleryBadgeIconBrush" })
            dictionary[key] = new SolidColorBrush(onAccent);
        dictionary["SystemAccentColor"] = accent;
        dictionary["SystemAccentColorDark1"] = accent;
        dictionary["SystemAccentColorLight1"] = accent;
        return dictionary;
    }
}
