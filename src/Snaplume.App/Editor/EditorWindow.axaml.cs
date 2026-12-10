using System.Text.Json;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Controls.Primitives;
using Avalonia.Interactivity;
using Avalonia.LogicalTree;
using Avalonia.Layout;
using Avalonia.Markup.Xaml.MarkupExtensions;
using Avalonia.Media;
using Avalonia.Media.Immutable;
using Avalonia.Media.Imaging;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Snaplume.Core;
using Snaplume.Export;
using Snaplume.Imaging;
using Snaplume.Ui;
using IconPath = Avalonia.Controls.Shapes.Path;
using Path = System.IO.Path;

namespace Snaplume.Editor;

/// <summary>
/// The image editor: tools rail, properties bar, the capture with its annotations and effects, and the commands
/// (save, export, copy, print, e-mail, OCR, insert an image, crop, resize). Closing asks to save the changes.
/// </summary>
public partial class EditorWindow : Window
{
    private static readonly (Color Color, string Name)[] Palette =
    {
        (Color.FromRgb(0xE5, 0x39, 0x35), Loc.T("Editor.Color.Red")),
        (Color.FromRgb(0xFB, 0x8C, 0x00), Loc.T("Editor.Color.Orange")),
        (Color.FromRgb(0xFD, 0xD8, 0x35), Loc.T("Editor.Color.Yellow")),
        (Color.FromRgb(0x43, 0xA0, 0x47), Loc.T("Editor.Color.Green")),
        (Color.FromRgb(0x1E, 0x88, 0xE5), Loc.T("Editor.Color.Blue")),
        (Color.FromRgb(0x8E, 0x24, 0xAA), Loc.T("Editor.Color.Purple")),
        (Color.FromRgb(0x21, 0x21, 0x21), Loc.T("Editor.Color.Black")),
        (Color.FromRgb(0xFF, 0xFF, 0xFF), Loc.T("Editor.Color.White")),
    };

    private static readonly double[] Thicknesses = { 1, 2, 3, 4, 6, 8, 12, 16, 24 };
    private static readonly double[] FontSizes = { 10, 12, 14, 16, 20, 24, 32, 40, 48, 64, 80 };
    /// <summary>Zoom factors of the magnifier offered in the properties bar.</summary>
    private static readonly double[] LensZooms = { 1.5, 2, 2.5, 3, 4 };
    private static readonly double[] Opacities = { 1, 0.85, 0.7, 0.5, 0.3 };

    /// <summary>Colors offered for the background of the image effects; transparent stays see-through in PNG only.</summary>
    private static readonly (Color Color, string Name)[] EffectBackgrounds =
    {
        (Colors.Transparent, Loc.T("Effects.Transparent")),
        (Colors.White, Loc.T("Editor.Color.White")),
        (Color.FromRgb(0xF3, 0xF4, 0xF6), Loc.T("Effects.LightGray")),
        (Color.FromRgb(0x1F, 0x29, 0x37), Loc.T("Effects.DarkGray")),
        (Colors.Black, Loc.T("Editor.Color.Black")),
    };

    /// <summary>End colors offered for a gradient backdrop (from the background color).</summary>
    private static readonly (Color Color, string Name)[] GradientEnds =
    {
        (Color.FromRgb(0x63, 0x66, 0xF1), Loc.T("Effects.Indigo")),
        (Color.FromRgb(0xA8, 0x55, 0xF7), Loc.T("Editor.Color.Purple")),
        (Color.FromRgb(0xEC, 0x48, 0x99), Loc.T("Effects.Pink")),
        (Color.FromRgb(0xF9, 0x73, 0x16), Loc.T("Editor.Color.Orange")),
        (Color.FromRgb(0x14, 0xB8, 0xA6), Loc.T("Effects.Teal")),
    };

    /// <summary>A gradient started without a background color of its own goes from this blue.</summary>
    private static readonly Color GradientStart = Color.FromRgb(0x0E, 0xA5, 0xE9);

    /// <summary>Margin given to the backdrop when a gradient or a shape is chosen without one.</summary>
    private const double DefaultFrame = 48;

    /// <summary>Formats the export can write, the first one being the default.</summary>
    private static readonly string[] ExportExtensions = { ".png", ".jpg", ".webp", ".bmp" };

    private static readonly Dictionary<Key, EditorTool> ToolKeys = new()
    {
        [Key.V] = EditorTool.Select,
        [Key.A] = EditorTool.Arrow,
        [Key.L] = EditorTool.Line,
        [Key.R] = EditorTool.Rectangle,
        [Key.E] = EditorTool.Ellipse,
        [Key.T] = EditorTool.Text,
        [Key.H] = EditorTool.Highlight,
        [Key.B] = EditorTool.Pixelate,
        [Key.O] = EditorTool.Spotlight,
        [Key.N] = EditorTool.Step,
        [Key.S] = EditorTool.Stamp,
        [Key.P] = EditorTool.Pen,
        [Key.C] = EditorTool.Crop,
        [Key.M] = EditorTool.Magnifier,
    };

    /// <summary>Name and usage hint shown in the properties bar.</summary>
    private static readonly Dictionary<EditorTool, (string Name, string Hint)> ToolInfo = new()
    {
        [EditorTool.Select] = (Loc.T("Editor.Tool.Select"), Loc.T("Editor.Hint.Select")),
        [EditorTool.Arrow] = (Loc.T("Editor.Tool.Arrow"), Loc.T("Editor.Hint.Arrow")),
        [EditorTool.Line] = (Loc.T("Editor.Tool.Line"), Loc.T("Editor.Hint.Line")),
        [EditorTool.Rectangle] = (Loc.T("Editor.Tool.Rectangle"), Loc.T("Editor.Hint.Rectangle")),
        [EditorTool.Ellipse] = (Loc.T("Editor.Tool.Ellipse"), Loc.T("Editor.Hint.Ellipse")),
        [EditorTool.Pen] = (Loc.T("Editor.Tool.Pen"), Loc.T("Editor.Hint.Pen")),
        [EditorTool.Text] = (Loc.T("Editor.Tool.Text"), Loc.T("Editor.Hint.Text")),
        [EditorTool.Step] = (Loc.T("Editor.Tool.Step"), Loc.T("Editor.Hint.Step")),
        [EditorTool.Stamp] = (Loc.T("Editor.Tool.Stamp"), Loc.T("Editor.Hint.Stamp")),
        [EditorTool.Highlight] = (Loc.T("Editor.Tool.Highlight"), Loc.T("Editor.Hint.Highlight")),
        [EditorTool.Spotlight] = (Loc.T("Editor.Tool.Spotlight"), Loc.T("Editor.Hint.Spotlight")),
        [EditorTool.Pixelate] = (Loc.T("Editor.Tool.Pixelate"), Loc.T("Editor.Hint.Pixelate")),
        [EditorTool.Crop] = (Loc.T("Editor.Tool.Crop"), Loc.T("Editor.Hint.Crop")),
        [EditorTool.Magnifier] = (Loc.T("Editor.Tool.Magnifier"), Loc.T("Editor.Hint.Magnifier")),
    };

    // Same order as the ArrowHeads and StepShape enums.
    private static readonly string[] ArrowHeadNames =
    {
        "→  " + Loc.T("Editor.ArrowHead.End"), "↔  " + Loc.T("Editor.ArrowHead.Both"), "—  " + Loc.T("Editor.ArrowHead.None"),
    };
    private static readonly string[] StepShapeNames =
    {
        Loc.T("Editor.StepShape.Circle"), Loc.T("Editor.StepShape.Leader"), Loc.T("Editor.StepShape.Tail"),
        Loc.T("Editor.StepShape.Pin"), Loc.T("Editor.StepShape.Dark"),
    };
    // Same order as the MagnifierShape enum.
    private static readonly string[] LensShapeNames = { Loc.T("Editor.Lens.Circle"), Loc.T("Editor.Lens.RoundedRect") };
    /// <summary>In the order of <see cref="RedactMode"/>.</summary>
    private static readonly string[] RedactModeNames = { Loc.T("Editor.Redact.Pixelate"), Loc.T("Editor.Redact.Blur"), Loc.T("Editor.Redact.Solid") };

    private static readonly Dictionary<EditorTool, string> PresetTitles = new()
    {
        [EditorTool.Arrow] = Loc.T("Preset.Title.Arrow"),
        [EditorTool.Line] = Loc.T("Preset.Title.Line"),
        [EditorTool.Rectangle] = Loc.T("Preset.Title.Rectangle"),
        [EditorTool.Ellipse] = Loc.T("Preset.Title.Ellipse"),
        [EditorTool.Pen] = Loc.T("Preset.Title.Pen"),
        [EditorTool.Text] = Loc.T("Preset.Title.Text"),
        [EditorTool.Step] = Loc.T("Preset.Title.Step"),
        [EditorTool.Highlight] = Loc.T("Preset.Title.Highlight"),
        [EditorTool.Magnifier] = Loc.T("Preset.Title.Magnifier"),
    };

    /// <summary>Names of the border presets in the gallery, by <see cref="BorderPreset.Id"/>.</summary>
    private static readonly Dictionary<string, string> BorderPresetNames = new()
    {
        ["None"] = Loc.T("Borders.None"),
        ["ThinBlack"] = Loc.T("Borders.ThinBlack"),
        ["ThickBlack"] = Loc.T("Borders.ThickBlack"),
        ["Gray"] = Loc.T("Borders.Gray"),
        ["WhiteFrame"] = Loc.T("Borders.WhiteFrame"),
        ["Shadow"] = Loc.T("Borders.Shadow"),
        ["RoundedShadow"] = Loc.T("Borders.RoundedShadow"),
        ["RoundedBorder"] = Loc.T("Borders.RoundedBorder"),
        ["TornBottom"] = Loc.T("Borders.TornBottom"),
        ["TornTopBottom"] = Loc.T("Borders.TornTopBottom"),
        ["Ocean"] = Loc.T("Borders.Ocean"),
        ["Sunset"] = Loc.T("Borders.Sunset"),
        ["Night"] = Loc.T("Borders.Night"),
    };

    /// <summary>Size of a sample in the border gallery; the capture is reduced to twice that, for high-density screens.</summary>
    private const double BorderSampleWidth = 108, BorderSampleHeight = 68;

    private readonly EditorDocument _document = null!;
    /// <summary>Last color used with each tool (yellow highlighter, red arrows...).</summary>
    private readonly Dictionary<EditorTool, Color> _toolColors = new() { [EditorTool.Highlight] = Palette[2].Color, [EditorTool.Pixelate] = Colors.Black };
    private bool _ready;
    private bool _syncingUi;
    /// <summary>Kind of annotation the properties bar currently edits (selection or next drawn).</summary>
    private EditorTool? _contextKind;
    /// <summary>Tool whose presets are shown in the preset popup.</summary>
    private EditorTool _presetTool;
    /// <summary>Tool whose choices fill the variant box (arrow heads or bullet shapes).</summary>
    private EditorTool? _variantKind;
    private double _zoom = 1;

    private TextBox? _textEditor;
    private TextAnnotation? _editingText;
    /// <summary>Document before the text edit, recorded as one undo step if the text or its style changed.</summary>
    private EditorDocument.Snapshot? _textCheckpoint;
    private (string Text, DrawingStyle? Style) _textBefore;

    // Arrow-key moves of the same annotation, with nothing else in between, make one undo step.
    private Annotation? _nudged;
    private long _nudgeVersion = -1;

    // Moves of the same effect slider, with nothing else in between, make one undo step (see ChangeEffects).
    private bool _syncingEffects;
    private string? _effectsKey;
    private long _effectsVersion = -1;
    /// <summary>Effects shown in the panel (see <see cref="ShowEffects"/>); null when it must be filled again.</summary>
    private ImageEffects? _shownEffects;
    /// <summary>Last slider move not applied yet: the moves are applied once per idle moment, not at each tick.</summary>
    private (string Slider, Func<ImageEffects, ImageEffects> Change)? _pendingSlider;
    /// <summary>Which color of the effects a round button of the panel shows and changes.</summary>
    private enum EffectColor { Border, Background, GradientEnd }

    private readonly List<(Border Dot, EffectColor Kind)> _effectColorDots = new();

    // Border gallery: its tiles, the reduced capture they are drawn from, and the document state they show
    // (the samples keep the background and the torn shape of the current effects, see BorderPreset.ApplyTo).
    private readonly List<(Button Tile, BorderPreset Preset)> _borderTiles = new();
    /// <summary>The effects of the samples, which own their outlines and shadows: disposed with the tiles.</summary>
    private readonly List<EffectsLayout> _borderLayouts = new();
    private Bitmap? _borderSample;
    private (long Version, ImageEffects Kept)? _bordersShown;

    /// <summary>Size of the capture when the image was inserted: the view is fitted again if placing it made the capture grow.</summary>
    private (int Width, int Height) _sizeBeforeInsert;

    // Closing: the question is asked after cancelling the first close, then the window closes for good.
    private bool _closeConfirmed;
    private bool _closeAsking;
    /// <summary>A command is running (saving, copying, a dialog of its own...): the others wait for it to end (see <see cref="TryBeginCommand"/>).</summary>
    private bool _busy;
    /// <summary>The window was asked to close while a command was running: closed once it ends.</summary>
    private bool _closePending;

    /// <summary>For the XAML previewer only.</summary>
    public EditorWindow() => InitializeComponent();

    /// <summary>Opens the capture (and its annotations) for editing.</summary>
    /// <exception cref="InvalidDataException">Not a readable image, or too large.</exception>
    public EditorWindow(string path)
    {
        InitializeComponent();
        WindowFit.FitToScreen(this, maximize: false);
        FlowDirection = Loc.IsRightToLeft ? FlowDirection.RightToLeft : FlowDirection.LeftToRight;
        _document = EditorDocument.Load(path);
        AnnotCanvas.Document = _document;
        Backdrop.Document = _document;

        foreach (var (color, name) in Palette)
            PalettePanel.Children.Add(Swatch(color, name, () => SetCurrentColor(color, applyToSelection: true)));
        ThicknessBox.ItemsSource = Thicknesses.Select(t => Loc.T("Effects.Pixels", t)).ToArray();
        FontSizeBox.ItemsSource = FontSizes.Select(f => Loc.T("Editor.FontSizeValue", f)).ToArray();
        LensZoomBox.ItemsSource = LensZooms.Select(z => z.ToString("0.#", Loc.Culture) + " ×").ToArray();
        BuildEffectSwatches();
        SetCurrentColor(Palette[0].Color, applyToSelection: false);
        StampSizeText.Text = StampSizeSlider.Value.ToString("P0", Loc.Culture);
        BuildStampCatalog();
        SetCurrentStamp(AnnotCanvas.CurrentStampId);
        WireEvents();

        AnnotCanvas.SelectionChanged += OnSelectionChanged;
        AnnotCanvas.DescribeAnnotation = SelectionName;
        AnnotCanvas.TextEditRequested += BeginTextEdit;
        AnnotCanvas.FloatingImageChanged += OnFloatingImageChanged;
        AnnotCanvas.FloatingImageFailed += ex => _ = ShowInsertErrorAsync(ex);
        AnnotCanvas.CanvasBackground = CanvasSize.BackgroundFrom(AppServices.Settings.EditorCanvasBackground);
        AnnotCanvas.CanvasResized += OnCanvasResized;
        AnnotCanvas.CanvasResizeFailed += ex => _ = ShowCanvasErrorAsync(ex);
        _document.Changed += UpdateUi;

        Opened += (_, _) =>
        {
            ApplyZoom();
            // Once laid out: the size of the view is known.
            Dispatcher.UIThread.Post(() =>
            {
                ZoomToFit(onlyShrink: true);
                AnnotCanvas.Focus();
            }, DispatcherPriority.Background);
        };
        ScalingChanged += (_, _) => ApplyZoom();
        // The preset popup stays open until the user draws, so that the first click on the image is not lost.
        AnnotCanvas.AddHandler(PointerPressedEvent, (_, _) =>
        {
            PresetPopup.IsOpen = false;
            // Back to the mouse: the toolbars leave the focus on the image again.
            SetToolbarsFocusable(false);
        }, RoutingStrategies.Tunnel);
        Deactivated += (_, _) => PresetPopup.IsOpen = false;
        PositionChanged += (_, _) => PresetPopup.IsOpen = false;

        _ready = true;
        UpdateUi();
        UpdateContext();
    }

    /// <summary>The capture being edited.</summary>
    public string FilePath => _document.FilePath;

    /// <summary>The document being edited (tests, and the windows that open the editor).</summary>
    internal EditorDocument Document => _document;

    private void WireEvents()
    {
        SaveButton.Click += (_, _) => _ = SaveAsync();
        ActionsBar.SizeChanged += (_, _) => UpdateCompactActions();
        CopyButton.Click += (_, _) => _ = CopyAsync();
        WireShareMenus();
        // The file is written when the pointer comes over the handle (once per version of the image), the drag starts
        // when the pointer moves with the button down: a click alone writes nothing more and only says how to use it.
        DragOutButton.PointerEntered += (_, _) =>
        {
            if (!_busy && _textEditor == null) PrepareExportFile();
        };
        DragOutButton.AddHandler(PointerPressedEvent, (_, e) =>
        {
            if (!e.GetCurrentPoint(DragOutButton).Properties.IsLeftButtonPressed || _busy || !EndPendingEdits()) return;
            _dragPress = e;
            _dragReleased = false;
            _dragStart = e.GetPosition(DragOutButton);
            PrepareExportFile();
        }, RoutingStrategies.Tunnel, handledEventsToo: true);
        DragOutButton.AddHandler(PointerMovedEvent, (_, e) =>
        {
            if (_dragPress is not { } press) return;
            var delta = e.GetPosition(DragOutButton) - _dragStart;
            if (Math.Abs(delta.X) < DragDistance && Math.Abs(delta.Y) < DragDistance) return;
            _ = DragOutAsync(press);
        }, RoutingStrategies.Tunnel, handledEventsToo: true);
        DragOutButton.AddHandler(PointerReleasedEvent, (_, _) =>
        {
            _dragPress = null;
            _dragReleased = true;
        }, RoutingStrategies.Tunnel, handledEventsToo: true);
        DragOutButton.Click += (_, _) => InfoText.Text = Loc.T("Editor.DragOutHint");
        ExportButton.Click += (_, _) => _ = ExportAsync();
        PrintButton.Click += (_, _) => _ = PrintAsync();
        EmailButton.Click += (_, _) => _ = EmailAsync();
        PinButton.Click += (_, _) => PinImage();
        UndoButton.Click += (_, _) => Undo();
        RedoButton.Click += (_, _) => Redo();
        ReadTextButton.Click += (_, _) => ReadText();
        AutoRedactButton.Click += async (_, _) => await HideSensitiveDataAsync();
        ResizeButton.Click += (_, _) => _ = ResizeAsync();
        AdjustImageItem.Click += (_, _) => _ = AdjustAsync(pickArea: false);
        AdjustAreaItem.Click += (_, _) => _ = AdjustAsync(pickArea: true);
        GrayscaleItem.Click += (_, _) => _ = ApplyAdjustmentAsync(new ImageAdjustment { Grayscale = true }, null, GrayscaleItem);
        InvertItem.Click += (_, _) => _ = ApplyAdjustmentAsync(new ImageAdjustment { Invert = true }, null, InvertItem);
        RotateRightItem.Click += (_, _) => Transform(() => _document.Rotate(clockwise: true), RotateRightItem);
        RotateLeftItem.Click += (_, _) => Transform(() => _document.Rotate(clockwise: false), RotateLeftItem);
        FlipHorizontalItem.Click += (_, _) => Transform(() => _document.Flip(horizontal: true), FlipHorizontalItem);
        FlipVerticalItem.Click += (_, _) => Transform(() => _document.Flip(horizontal: false), FlipVerticalItem);
        CropButton.Click += (_, _) => SelectTool(EditorTool.Crop);
        TrimEdgesItem.Click += (_, _) => _ = TrimEdgesAsync();
        TrimEdgesButton.Click += (_, _) => _ = TrimEdgesAsync();
        CropRatioBox.ItemsSource = CropRatios.All.Select(r => r.Name switch
        {
            "free" => Loc.T("Editor.CropRatio.Free"),
            "original" => Loc.T("Editor.CropRatio.Original"),
            _ => r.Name,
        }).ToList();
        CropRatioBox.SelectedIndex = CropRatios.Index(AppServices.Settings.CropRatio);
        AnnotCanvas.CropRatio = CropRatios.All[CropRatioBox.SelectedIndex].Name;
        CropRatioBox.SelectionChanged += (_, _) => OnCropRatioChanged();
        InsertPasteItem.Click += (_, _) => _ = PasteImageAsync();
        AnnotCanvas.ContextRequested += OnCanvasContextRequested;
        InsertFileItem.Click += (_, _) => _ = InsertFromFileAsync();
        InsertCaptureItem.Click += (_, _) => _ = InsertCaptureAsync();
        DeleteButton.Click += (_, _) => DeleteSelected();
        CustomColorButton.Click += async (_, _) =>
        {
            if (await ColorPickerDialog.PickAsync(this, AnnotCanvas.CurrentStyle.Color, PickColorFromImageAsync) is Color color) SetCurrentColor(color, applyToSelection: true);
        };
        ThicknessBox.SelectionChanged += (_, _) => OnThicknessChanged();
        FontSizeBox.SelectionChanged += (_, _) => OnFontSizeChanged();
        VariantBox.SelectionChanged += (_, _) => OnVariantChanged();
        LensZoomBox.SelectionChanged += (_, _) => OnLensZoomChanged();
        OpacityBox.ItemsSource = Opacities.Select(o => o.ToString("P0", Loc.Culture)).ToList();
        OpacityBox.SelectionChanged += (_, _) => OnOpacityChanged();
        FillBox.IsCheckedChanged += (_, _) => OnFillChanged();
        TextAlignBox.ItemsSource = new[] { Loc.T("Editor.Align.Start"), Loc.T("Editor.Align.Center"), Loc.T("Editor.Align.End") };
        TextAlignBox.SelectionChanged += (_, _) =>
        {
            if (_ready && !_syncingUi && TextAlignBox.SelectedIndex >= 0) ChangeTextStyle(s => s with { Align = (TextAlign)TextAlignBox.SelectedIndex });
        };
        // The color in use (shown only when it is not one of the four) comes before "Other outline…", a command that never
        // stays selected: choosing it again always opens the color dialog.
        _customOutlineSwatch = new Border { Width = 14, Height = 14, CornerRadius = new CornerRadius(3), BorderThickness = new Thickness(1),
            BorderBrush = Brushes.Gray, Margin = new Thickness(0, 0, 6, 0), VerticalAlignment = VerticalAlignment.Center };
        _customOutlineItem = new ComboBoxItem
        {
            IsVisible = false,
            Content = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                Children = { _customOutlineSwatch, new TextBlock { Text = Loc.T("Editor.Outline.Current"), VerticalAlignment = VerticalAlignment.Center } },
            },
        };
        AutomationProperties.SetName(_customOutlineItem, Loc.T("Editor.Outline.Current"));
        OutlineBox.ItemsSource = new object[]
        {
            Loc.T("Editor.Outline.Auto"), Loc.T("Editor.Outline.None"), Loc.T("Editor.Outline.Black"), Loc.T("Editor.Outline.White"),
            _customOutlineItem, Loc.T("Editor.Outline.Custom"),
        };
        OutlineBox.SelectionChanged += (_, _) => _ = OnOutlineChangedAsync();
        BoldToggle.IsCheckedChanged += (_, _) =>
        {
            if (_ready && !_syncingUi) ChangeTextStyle(s => s with { Bold = BoldToggle.IsChecked == true });
        };
        BubbleToggle.IsCheckedChanged += (_, _) =>
        {
            if (_ready && !_syncingUi) ChangeTextStyle(s => s with { Bubble = BubbleToggle.IsChecked == true });
        };
        ItalicToggle.IsCheckedChanged += (_, _) =>
        {
            if (_ready && !_syncingUi) ChangeTextStyle(s => s with { Italic = ItalicToggle.IsChecked == true });
        };
        FontNameBox.SelectionChanged += (_, _) =>
        {
            if (_ready && !_syncingUi && FontNameBox.SelectedIndex >= 0)
                ChangeTextStyle(s => s with { FontName = FontNameBox.SelectedIndex == 0 ? "" : (string)FontNameBox.SelectedItem! });
        };
        StampSizeSlider.ValueChanged += (_, e) =>
        {
            if (!_ready) return;
            AnnotCanvas.CurrentStampScale = e.NewValue;
            StampSizeText.Text = e.NewValue.ToString("P0", Loc.Culture);
        };

        foreach (var button in ToolButtons.Children.OfType<RadioButton>())
        {
            button.IsCheckedChanged += OnToolChecked;
            button.Click += OnToolClicked;
        }

        // Toggle buttons opening a popup: the popup lets them take the click that closes it.
        StampPopup.PlacementTarget = StampPickerButton;
        StampPopup.OverlayInputPassThroughElement = StampPickerButton;
        StampPickerButton.IsCheckedChanged += (_, _) => StampPopup.IsOpen = StampPickerButton.IsChecked == true;
        StampPopup.Closed += (_, _) => StampPickerButton.IsChecked = false;
        EffectsPopup.PlacementTarget = EffectsButton;
        EffectsPopup.OverlayInputPassThroughElement = EffectsButton;
        EffectsButton.IsCheckedChanged += (_, _) =>
        {
            if (EffectsButton.IsChecked == true) OpenEffects();
            else EffectsPopup.IsOpen = false;
        };
        EffectsPopup.Closed += (_, _) => OnEffectsClosed();
        BordersPopup.PlacementTarget = BordersButton;
        BordersPopup.OverlayInputPassThroughElement = BordersButton;
        BordersButton.IsCheckedChanged += (_, _) =>
        {
            if (BordersButton.IsChecked == true) OpenBorders();
            else BordersPopup.IsOpen = false;
        };
        BordersPopup.Closed += (_, _) => OnBordersClosed();
        // The detailed settings of the effects, from the preset shown.
        BordersAdvancedButton.Click += (_, _) =>
        {
            BordersPopup.IsOpen = false;
            EffectsButton.IsChecked = true;
        };
        // A slider released: its last move is applied, its next move starts a new undo step.
        EffectsPanel.AddHandler(PointerReleasedEvent, (_, _) =>
        {
            ApplyPendingSlider();
            _effectsKey = null;
        }, RoutingStrategies.Tunnel, handledEventsToo: true);
        foreach (var slider in new[] { ShadowBlurSlider, ShadowOpacitySlider, ShadowOffsetSlider, BorderWidthSlider, CornerSlider, TornSizeSlider,
                     FrameSlider, FrameAngleSlider })
            slider.ValueChanged += (_, e) => OnEffectsSlider(slider, e.NewValue);
        foreach (var check in new[] { ShadowCheck, BorderCheck, TornTopCheck, TornBottomCheck, TornLeftCheck, TornRightCheck })
            check.IsCheckedChanged += (_, _) => OnEffectsCheck();
        TornReseedButton.Click += (_, _) => ChangeEffects(null, fx => fx with
        {
            TornSeed = fx.TornSeed == int.MaxValue ? 1 : fx.TornSeed + 1,
            TornEdges = fx.TornEdges == TornEdges.None ? TornEdges.Bottom : fx.TornEdges,
        });
        // "None": every effect off, their settings kept for this session.
        EffectsNoneButton.Click += (_, _) => ChangeEffects(null, fx => fx with
        {
            Shadow = false, Border = false, CornerRadius = 0, TornEdges = TornEdges.None, Frame = 0, FrameRatio = FrameRatio.Free,
        });
        GradientCheck.IsCheckedChanged += (_, _) =>
        {
            bool on = GradientCheck.IsChecked == true;
            ChangeEffects(null, fx => on ? WithBackdrop(fx) with { FrameEnd = fx.FrameEnd ?? GradientEnds[0].Color } : fx with { FrameEnd = null });
        };
        FrameRatioBox.ItemsSource = new[]
        {
            Loc.T("Effects.Shape.Free"), Loc.T("Effects.Shape.Wide"), Loc.T("Effects.Shape.Standard"), Loc.T("Effects.Shape.Square"),
        };
        FrameRatioBox.SelectionChanged += (_, _) =>
        {
            if (FrameRatioBox.SelectedIndex is var index and >= 0)
                ChangeEffects(null, fx => (index == 0 ? fx : WithBackdrop(fx)) with { FrameRatio = (FrameRatio)index });
        };

        PresetCloseButton.Click += (_, _) => PresetPopup.IsOpen = false;
        PresetAddButton.Click += (_, _) => OnPresetAdd();
        PresetResetButton.Click += (_, _) =>
        {
            ToolPresets.Reset(_presetTool);
            BuildPresetPanel();
        };

        ZoomInButton.Click += (_, _) => SetZoom(_zoom * 1.25);
        ZoomOutButton.Click += (_, _) => SetZoom(_zoom * 0.8);
        ZoomActualButton.Click += (_, _) => SetZoom(1);
        ZoomFitButton.Click += (_, _) => ZoomToFit(onlyShrink: false);
        Scroller.AddHandler(PointerWheelChangedEvent, OnScrollerWheel, RoutingStrategies.Tunnel);
        Scroller.AddHandler(DragDrop.DragOverEvent, OnImageDragOver);
        Scroller.AddHandler(DragDrop.DropEvent, OnImageDrop);
        AddHandler(KeyDownEvent, OnPreviewKeyDown, RoutingStrategies.Tunnel);
    }

    /// <summary>Square color button of the palettes.</summary>
    private static Button Swatch(Color color, string name, Action click)
    {
        var swatch = new Button
        {
            Width = 20,
            Height = 20,
            Margin = new Thickness(2, 0),
            Padding = default,
            Focusable = false,
            Background = ColorBrush(color),
        };
        swatch.Classes.Add("swatch");
        ToolTip.SetTip(swatch, name);
        AutomationProperties.SetName(swatch, name);
        swatch.Click += (_, _) => click();
        return swatch;
    }

    /// <summary>White and grey squares, under a color that is not opaque (transparent background of the effects).</summary>
    internal static readonly IBrush Checkerboard = new DrawingBrush(new DrawingGroup
    {
        Children =
        {
            new GeometryDrawing { Brush = Brushes.White, Geometry = new RectangleGeometry(new Rect(0, 0, 8, 8)) },
            new GeometryDrawing { Brush = new ImmutableSolidColorBrush(Color.FromRgb(0xC8, 0xCC, 0xD2)), Geometry = Geometry.Parse("M0,0 H4 V4 H0 Z M4,4 H8 V8 H4 Z") },
        },
    })
    {
        TileMode = TileMode.Tile,
        DestinationRect = new RelativeRect(0, 0, 8, 8, RelativeUnit.Absolute),
    };

    /// <summary>The color of a swatch; a checkerboard shows through a transparent one.</summary>
    internal static IBrush ColorBrush(Color color) => color.A == 255 ? new ImmutableSolidColorBrush(color) : Checkerboard;

    // ---- Tools and style ----

    private void OnToolChecked(object? sender, RoutedEventArgs e)
    {
        if (!_ready || sender is not RadioButton { IsChecked: true, Tag: string tag }) return;
        EndPendingEdits();
        var tool = Enum.Parse<EditorTool>(tag);
        // A tool chosen with the keyboard: the presets of the previous one no longer apply.
        if (tool != _presetTool) PresetPopup.IsOpen = false;
        AnnotCanvas.Tool = tool;
        if (tool is not (EditorTool.Select or EditorTool.Crop or EditorTool.Stamp))
            SetCurrentColor(_toolColors.GetValueOrDefault(tool, Palette[0].Color), applyToSelection: false);
        UpdateContext();
        if (tool == EditorTool.Stamp && IsVisible) StampPickerButton.IsChecked = true;
    }

    private void SelectTool(EditorTool tool)
    {
        var button = ToolButtons.Children.OfType<RadioButton>().FirstOrDefault(b => (string?)b.Tag == tool.ToString());
        if (button != null) button.IsChecked = true;
    }

    /// <summary>Shows only the properties that apply to the current tool, or to the selection.</summary>
    private void UpdateContext()
    {
        var tool = AnnotCanvas.Tool;
        var selected = AnnotCanvas.Selected;
        var info = ToolInfo[tool];
        ToolName.Text = AnnotCanvas.IsMultiSelection ? Loc.T("Editor.Selection.Many", AnnotCanvas.Selection.Count)
            : selected != null && tool == EditorTool.Select ? SelectionName(selected) : info.Name;
        ToolHint.Text = info.Hint;

        // What the properties apply to: the selection when there is one, else the next annotation drawn.
        var kind = selected?.Kind ?? (tool is EditorTool.Select or EditorTool.Crop ? null : tool);
        _contextKind = kind;

        // A hidden area has a color only as a solid box.
        ColorSection.IsVisible = kind is not (null or EditorTool.Pixelate or EditorTool.Spotlight or EditorTool.Stamp)
                                 || (kind == EditorTool.Pixelate && AnnotCanvas.CurrentStyle.Redact == RedactMode.Solid);
        OpacitySection.IsVisible = kind is { } faded && Annotation.UsesOpacity(faded);
        ThicknessSection.IsVisible = kind is not (null or EditorTool.Text or EditorTool.Spotlight or EditorTool.Highlight or EditorTool.Stamp)
                                     && !(kind == EditorTool.Pixelate && AnnotCanvas.CurrentStyle.Redact == RedactMode.Solid);
        ThicknessLabel.Text = kind switch
        {
            EditorTool.Pixelate => Loc.T(AnnotCanvas.CurrentStyle.Redact == RedactMode.Blur ? "Editor.BlurStrength" : "Editor.PixelSize"),
            EditorTool.Step => Loc.T("Editor.Size"),
            _ => Loc.T("Editor.Thickness"),
        };
        FontSection.IsVisible = kind == EditorTool.Text;
        LensZoomSection.IsVisible = kind == EditorTool.Magnifier;
        AutoRedactSection.IsVisible = tool == EditorTool.Pixelate && selected == null;
        FillSection.IsVisible = kind is EditorTool.Rectangle or EditorTool.Ellipse or EditorTool.Text or EditorTool.Step or EditorTool.Magnifier;
        FillBox.Content = kind switch
        {
            EditorTool.Step => Loc.T("Editor.Letters"),
            EditorTool.Text => Loc.T("Editor.WhiteBackground"),
            EditorTool.Magnifier => Loc.T("Editor.Connector"),
            _ => Loc.T("Editor.Fill"),
        };
        VariantSection.IsVisible = kind is EditorTool.Arrow or EditorTool.Step or EditorTool.Magnifier or EditorTool.Pixelate;
        if (kind != _variantKind && kind is EditorTool.Arrow or EditorTool.Step or EditorTool.Magnifier or EditorTool.Pixelate)
        {
            _syncingUi = true;
            try
            {
                _variantKind = kind;
                VariantLabel.Text = kind switch
                {
                    EditorTool.Arrow => Loc.T("Editor.ArrowHeads"),
                    EditorTool.Pixelate => Loc.T("Editor.RedactMode"),
                    _ => Loc.T("Editor.Shape"),
                };
                VariantBox.ItemsSource = kind switch
                {
                    EditorTool.Arrow => ArrowHeadNames,
                    EditorTool.Magnifier => LensShapeNames,
                    EditorTool.Pixelate => RedactModeNames,
                    _ => StepShapeNames,
                };
            }
            finally
            {
                _syncingUi = false;
            }
        }
        ShowStyle();
        StampSection.IsVisible = kind == EditorTool.Stamp && selected == null;
        CropSection.IsVisible = tool == EditorTool.Crop;
        DeleteSection.IsVisible = selected != null;
        if (AnnotCanvas.HasFloatingImage)
        {
            ToolName.Text = Loc.T("Editor.Insert.Floating");
            ToolHint.Text = Loc.T("Editor.Insert.FloatingHint");
        }
    }

    /// <summary>Shows the current style (the selection's when there is one) in the properties bar.</summary>
    private void ShowStyle()
    {
        var style = AnnotCanvas.CurrentStyle;
        _syncingUi = true;
        try
        {
            CurrentColorSwatch.Background = new ImmutableSolidColorBrush(style.Color);
            ThicknessBox.SelectedIndex = Array.IndexOf(Thicknesses, style.Thickness);
            FontSizeBox.SelectedIndex = Array.IndexOf(FontSizes, style.FontSize);
            FillBox.IsChecked = _contextKind == EditorTool.Step ? style.Letters : style.Fill;
            if (_contextKind == EditorTool.Arrow) VariantBox.SelectedIndex = (int)style.Heads;
            else if (_contextKind == EditorTool.Step) VariantBox.SelectedIndex = (int)style.Shape;
            else if (_contextKind == EditorTool.Magnifier) VariantBox.SelectedIndex = (int)style.Lens;
            else if (_contextKind == EditorTool.Pixelate) VariantBox.SelectedIndex = (int)style.Redact;
            LensZoomBox.SelectedIndex = Array.IndexOf(LensZooms, style.Zoom);
            OpacityBox.SelectedIndex = NearestIndex(Opacities, style.Opacity);
            if (_contextKind == EditorTool.Text)
            {
                ShowFontNames(style.FontName);
                BoldToggle.IsChecked = style.Bold;
                ItalicToggle.IsChecked = style.Italic;
                TextAlignBox.SelectedIndex = (int)style.Align;
                bool custom = OutlineIndex(style.Outline) == CustomOutlineIndex;
                _customOutlineItem.IsVisible = custom;
                if (custom) _customOutlineSwatch.Background = new SolidColorBrush(style.Outline!.Value);
                OutlineBox.SelectedIndex = OutlineIndex(style.Outline);
                BubbleToggle.IsChecked = style.Bubble;
                // The outline is around the letters, not around the white box.
                OutlineBox.IsEnabled = !style.Fill && !style.Bubble;
            }
        }
        finally
        {
            _syncingUi = false;
        }
    }

    private static string SelectionName(Annotation annotation) => annotation switch
    {
        PixelateAnnotation => Loc.T("Editor.Selection.Pixelate"),
        StepAnnotation => Loc.T("Editor.Selection.Step"),
        StampAnnotation stamp => StampLibrary.Find(stamp.StampId)?.Name ?? ToolInfo[EditorTool.Stamp].Name,
        _ => ToolInfo[annotation.Kind].Name,
    };

    /// <summary>
    /// Changes the style of the next annotations and of the text being typed, or else of the
    /// selection (one undo step, only when the selection actually changes).
    /// </summary>
    private void ChangeStyle(Func<DrawingStyle, DrawingStyle> change)
    {
        AnnotCanvas.CurrentStyle = change(AnnotCanvas.CurrentStyle);
        var target = (Annotation?)_editingText ?? AnnotCanvas.Selected;
        if (_editingText == null && AnnotCanvas.IsMultiSelection)
        {
            // Several: each keeps its own style, only what was changed applies (as one undo step).
            var current = AnnotCanvas.CurrentStyle;
            var area = AnnotCanvas.ImageArea;
            if (!AnnotCanvas.Selection.Any(a => DrawingStyle.From(a, current) is { } s && change(s) != s)) return;
            AnnotCanvas.ApplyToSelection(a =>
            {
                if (DrawingStyle.From(a, current) is { } style && change(style) is var changed && changed != style)
                    changed.ApplyTo(a, area);
            });
            return;
        }
        if (target == null || DrawingStyle.From(target, AnnotCanvas.CurrentStyle) is not { } own) return;
        var updated = change(own);
        if (updated == own) return;
        if (_editingText != null && _textEditor != null)
        {
            // Recorded with the text itself when the edit ends.
            updated.ApplyTo(_editingText);
            StyleTextEditor(_textEditor, _editingText);
        }
        else
        {
            AnnotCanvas.ApplyToSelection(a => updated.ApplyTo(a, AnnotCanvas.ImageArea));
        }
    }

    private void SetCurrentColor(Color color, bool applyToSelection)
    {
        _toolColors[AnnotCanvas.Tool] = color;
        if (applyToSelection) ChangeStyle(s => s with { Color = color });
        else AnnotCanvas.CurrentStyle = AnnotCanvas.CurrentStyle with { Color = color };
        CurrentColorSwatch.Background = new ImmutableSolidColorBrush(color);
    }

    private void OnThicknessChanged()
    {
        if (!_ready || _syncingUi || ThicknessBox.SelectedIndex < 0) return;
        double thickness = Thicknesses[ThicknessBox.SelectedIndex];
        ChangeStyle(s => s with { Thickness = thickness });
        AnnotCanvas.Focus();
    }

    /// <summary>Pins the image as it is now (with its annotations and effects) above the other windows.</summary>
    private void PinImage()
    {
        EndTextEdit();
        try
        {
            Pin.PinWindow.Open(_document.FilePath, _document.Flatten());
        }
        catch (Exception ex)
        {
            ErrorLog.Write("Épingler depuis l'éditeur", ex);
            App.Instance.Tray?.ShowError(Loc.T("Pin.Failed"), ex.Message);
        }
    }

    /// <summary>
    /// The eyedropper of the color dialog: the next click on the image gives the color seen there. The hint says how;
    /// the dialog comes back once done.
    /// </summary>
    private async Task<Color?> PickColorFromImageAsync()
    {
        var hint = ToolHint.Text;
        ToolHint.Text = Loc.T("Editor.EyedropperHint");
        AnnotCanvas.Focus();
        try
        {
            if (await AnnotCanvas.PickPointAsync() is not Point p) return null;
            return _document.ColorAt((int)Math.Floor(p.X), (int)Math.Floor(p.Y));
        }
        finally
        {
            ToolHint.Text = hint;
        }
    }

    /// <summary>Outlines offered for texts: automatic, none, black, white (the order of <see cref="OutlineBox"/>), then any other color.</summary>
    private static readonly Color?[] Outlines = { null, Colors.Transparent, Colors.Black, Colors.White };

    /// <summary>Index of the entry showing the custom color in use; the one after it opens the color dialog.</summary>
    private const int CustomOutlineIndex = 4;

    private ComboBoxItem _customOutlineItem = null!;
    private Border _customOutlineSwatch = null!;

    private static int OutlineIndex(Color? outline) => outline switch
    {
        { A: 0 } => 1,
        _ when Array.IndexOf(Outlines, outline) is var index and >= 0 => index,
        _ => CustomOutlineIndex,
    };

    private async Task OnOutlineChangedAsync()
    {
        if (!_ready || _syncingUi || OutlineBox.SelectedIndex < 0) return;
        int index = OutlineBox.SelectedIndex;
        if (index < Outlines.Length)
        {
            ChangeTextStyle(s => s with { Outline = Outlines[index] });
            return;
        }
        // The custom color already in use: nothing to change.
        if (index == CustomOutlineIndex) return;
        var current = AnnotCanvas.CurrentStyle.Outline is { A: > 0 } chosen ? chosen : Colors.Black;
        if (await ColorPickerDialog.PickAsync(this, current, PickColorFromImageAsync) is Color color) ChangeTextStyle(s => s with { Outline = color });
        // Cancelled: the list shows the outline again.
        ShowStyle();
    }

    private void ChangeTextStyle(Func<DrawingStyle, DrawingStyle> change)
    {
        ChangeStyle(change);
        if (_textEditor != null) _textEditor.Focus();
        else AnnotCanvas.Focus();
    }

    /// <summary>
    /// Fonts of the system, read the first time the text options are shown (there can be hundreds). The first entry is
    /// the default font; a font missing here but used by a text is added, so that the text still shows its name.
    /// </summary>
    private void ShowFontNames(string current)
    {
        _fontNames ??= SystemFontNames();
        var names = _fontNames;
        if (current.Length > 0 && !names.Contains(current, StringComparer.Ordinal)) names = names.Append(current).Order(StringComparer.CurrentCultureIgnoreCase).ToList();
        var items = new List<string> { Loc.T("Editor.Font.Default") };
        items.AddRange(names);
        if (FontNameBox.ItemsSource is not List<string> shown || !shown.SequenceEqual(items)) FontNameBox.ItemsSource = items;
        FontNameBox.SelectedIndex = current.Length == 0 ? 0 : items.IndexOf(current, 1);
    }

    private List<string>? _fontNames;

    private static List<string> SystemFontNames()
    {
        try
        {
            return FontManager.Current.SystemFonts.Select(f => f.Name).Where(TextAnnotation.IsValidFontName)
                .Where(n => n.Length > 0).Distinct(StringComparer.Ordinal).Order(StringComparer.CurrentCultureIgnoreCase).ToList();
        }
        catch (Exception ex)
        {
            ErrorLog.Write("Liste des polices", ex);
            return new List<string>();
        }
    }

    private void OnFontSizeChanged()
    {
        if (!_ready || _syncingUi || FontSizeBox.SelectedIndex < 0) return;
        double size = FontSizes[FontSizeBox.SelectedIndex];
        ChangeStyle(s => s with { FontSize = size });
        if (_textEditor != null) _textEditor.Focus();
        else AnnotCanvas.Focus();
    }

    private void OnVariantChanged()
    {
        if (!_ready || _syncingUi || VariantBox.SelectedIndex < 0) return;
        int index = VariantBox.SelectedIndex;
        if (_contextKind == EditorTool.Arrow) ChangeStyle(s => s with { Heads = (ArrowHeads)index });
        else if (_contextKind == EditorTool.Step) ChangeStyle(s => s with { Shape = (StepShape)index });
        else if (_contextKind == EditorTool.Magnifier) ChangeStyle(s => s with { Lens = (MagnifierShape)index });
        else if (_contextKind == EditorTool.Pixelate)
        {
            ChangeStyle(s => s with { Redact = (RedactMode)index });
            // The color (solid box) or the strength (blur, pixels) is shown instead.
            UpdateContext();
        }
        AnnotCanvas.Focus();
    }

    /// <summary>The toolbars take the keyboard focus (F6): their buttons are reached with Tab until the image has it again.</summary>
    private bool _toolbarsFocusable;

    private IEnumerable<Control> ToolbarControls() =>
        new Control[] { ActionsBar, ToolButtons, PropertiesScroller }
            .SelectMany(bar => bar.GetLogicalDescendants().OfType<Control>().Prepend(bar))
            .Where(c => c is Button or ToggleButton or ComboBox or CheckBox or Slider);

    /// <summary>F6: to the first button of the toolbars, made focusable; again, back to the image.</summary>
    private void ToggleToolbarFocus()
    {
        bool inToolbars = FocusManager?.GetFocusedElement() is Control focused && focused != AnnotCanvas
                          && ToolbarControls().Contains(focused);
        if (inToolbars)
        {
            SetToolbarsFocusable(false);
            AnnotCanvas.Focus(NavigationMethod.Tab);
            return;
        }
        SetToolbarsFocusable(true);
        ToolbarControls().FirstOrDefault(c => c.IsEffectivelyVisible && c.IsEffectivelyEnabled)?.Focus(NavigationMethod.Tab);
    }

    /// <summary>The controls made focusable by F6, and whether each had a value of its own (set back afterwards).</summary>
    private readonly List<(Control Control, bool? Own)> _madeFocusable = new();

    private void SetToolbarsFocusable(bool focusable)
    {
        if (_toolbarsFocusable == focusable) return;
        _toolbarsFocusable = focusable;
        if (focusable)
        {
            foreach (var control in ToolbarControls().Where(c => !c.Focusable))
            {
                _madeFocusable.Add((control, control.IsSet(FocusableProperty) ? control.Focusable : null));
                control.Focusable = true;
            }
            return;
        }
        // Back as they were: a click on a toolbar leaves the focus on the image.
        foreach (var (control, own) in _madeFocusable)
        {
            if (own is { } value) control.Focusable = value;
            else control.ClearValue(FocusableProperty);
        }
        _madeFocusable.Clear();
    }

    private void OnCropRatioChanged()
    {
        if (!_ready || CropRatioBox.SelectedIndex < 0) return;
        string name = CropRatios.All[CropRatioBox.SelectedIndex].Name;
        AnnotCanvas.CropRatio = name;
        var settings = AppServices.Settings;
        if (settings.CropRatio != name)
        {
            settings.CropRatio = name;
            settings.TrySave();
        }
        AnnotCanvas.Focus();
    }

    /// <summary>
    /// Removes the margins of one plain color around the image (<see cref="AutoTrim"/>), as one crop: one undo step,
    /// the annotations follow.
    /// </summary>
    private async Task TrimEdgesAsync()
    {
        if (_busy || !EndPendingEdits() || !TryBeginCommand()) return;
        AnnotCanvas.CancelOperation();
        try
        {
            var image = _document.BaseImage;
            var pixels = image.Pixels;
            var bounds = await Task.Run(() => AutoTrim.Bounds(pixels));
            // The image changed meanwhile (undo...): the margins found are no longer its own.
            if (!ReferenceEquals(image, _document.BaseImage)) return;
            if (bounds is not { } b)
            {
                InfoText.Text = Loc.T("Editor.TrimEdgesNothing");
                return;
            }
            _document.Crop(new PixelRect(b.X, b.Y, b.Width, b.Height));
            ZoomToFit(onlyShrink: true);
            InfoText.Text = $"{Loc.T("Editor.TrimEdges")} — {_document.BaseImage.Width} × {_document.BaseImage.Height} px";
        }
        catch (Exception ex)
        {
            ErrorLog.Write("Rognage des bords", ex);
            await Dialogs.ShowAsync(this, Loc.T("Editor.ChangeError", ex.Message), "Snaplume", DialogButtons.Ok, DialogIcon.Error);
        }
        finally
        {
            EndCommand();
        }
    }

    private void OnOpacityChanged()
    {
        if (!_ready || _syncingUi || OpacityBox.SelectedIndex < 0) return;
        double opacity = Opacities[OpacityBox.SelectedIndex];
        ChangeStyle(s => s with { Opacity = opacity });
        AnnotCanvas.Focus();
    }

    /// <summary>The entry closest to <paramref name="value"/> (a value typed in a file may not be in the list).</summary>
    private static int NearestIndex(double[] values, double value)
    {
        int best = 0;
        for (int i = 1; i < values.Length; i++)
        {
            if (Math.Abs(values[i] - value) < Math.Abs(values[best] - value)) best = i;
        }
        return best;
    }

    private void OnLensZoomChanged()
    {
        if (!_ready || _syncingUi || LensZoomBox.SelectedIndex < 0) return;
        double zoom = LensZooms[LensZoomBox.SelectedIndex];
        ChangeStyle(s => s with { Zoom = zoom });
        AnnotCanvas.Focus();
    }

    private void OnFillChanged()
    {
        if (!_ready || _syncingUi) return;
        bool fill = FillBox.IsChecked == true;
        // Letters for the bullets; fill for the shapes, white background for the texts (also the one being typed).
        if (_contextKind == EditorTool.Step) ChangeStyle(s => s with { Letters = fill });
        else ChangeStyle(s => s with { Fill = fill });
        if (_contextKind == EditorTool.Text) OutlineBox.IsEnabled = !fill;
    }

    // ---- Stamps ----

    private void BuildStampCatalog()
    {
        StampCatalog.Children.Clear();
        foreach (var category in StampLibrary.Categories)
        {
            StampCatalog.Children.Add(new TextBlock
            {
                Text = StampLibrary.CategoryName(category),
                FontWeight = FontWeight.SemiBold,
                FontSize = 13,
                Margin = new Thickness(2, StampCatalog.Children.Count == 0 ? 4 : 14, 0, 6),
            });
            var panel = new WrapPanel();
            foreach (var stamp in StampLibrary.All.Where(s => s.Category == category))
            {
                double height = stamp.Category == StampLibrary.TextStamps ? 30 : 40;
                var button = new Button
                {
                    Padding = new Thickness(5),
                    Margin = new Thickness(1),
                    Content = DrawingPreview.ForStamp(stamp, height),
                };
                button.Classes.Add("flat");
                ToolTip.SetTip(button, stamp.Name);
                AutomationProperties.SetName(button, stamp.Name);
                var id = stamp.Id;
                button.Click += (_, _) =>
                {
                    SetCurrentStamp(id);
                    StampPopup.IsOpen = false;
                    AnnotCanvas.Focus();
                };
                panel.Children.Add(button);
            }
            StampCatalog.Children.Add(panel);
        }
        AddUserStamps();
    }

    /// <summary>« My stamps »: the user's own images, with Import and, on each (right click), Remove.</summary>
    private void AddUserStamps()
    {
        StampCatalog.Children.Add(new TextBlock
        {
            Text = StampLibrary.CategoryName(UserStamps.Category),
            FontWeight = FontWeight.SemiBold,
            FontSize = 13,
            Margin = new Thickness(2, 14, 0, 6),
        });
        var panel = new WrapPanel { Name = "UserStampsPanel" };
        foreach (var stamp in UserStamps.All)
        {
            var button = new Button { Padding = new Thickness(5), Margin = new Thickness(1), Content = DrawingPreview.ForStamp(stamp, 40) };
            button.Classes.Add("flat");
            var id = stamp.Id;
            string name = Loc.T("Editor.Stamps.Mine", panel.Children.Count + 1);
            ToolTip.SetTip(button, name + " · " + Loc.T("Editor.Stamps.RemoveTip"));
            AutomationProperties.SetName(button, name);
            button.Click += (_, _) =>
            {
                SetCurrentStamp(id);
                StampPopup.IsOpen = false;
                AnnotCanvas.Focus();
            };
            var remove = new MenuItem { Header = Loc.T("Editor.Stamps.Remove") };
            remove.Click += (_, _) => RemoveUserStamp(id);
            button.ContextMenu = new ContextMenu { ItemsSource = new[] { remove } };
            panel.Children.Add(button);
        }
        var import = new Button { Content = Loc.T("Editor.Stamps.Import"), Margin = new Thickness(1), VerticalAlignment = VerticalAlignment.Center };
        import.Click += (_, _) => _ = ImportUserStampAsync();
        panel.Children.Add(import);
        StampCatalog.Children.Add(panel);
    }

    private async Task ImportUserStampAsync()
    {
        StampPopup.IsOpen = false;
        if (!TryBeginCommand()) return;
        string? path;
        try
        {
            var files = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
            {
                Title = Loc.T("Editor.Stamps.ImportTitle"),
                AllowMultiple = false,
                FileTypeFilter = new[]
                {
                    new FilePickerFileType(Loc.T("Editor.Stamps.ImportFilter")) { Patterns = ["*.png", "*.jpg", "*.jpeg", "*.webp"] },
                },
            });
            path = files.Count > 0 ? files[0].TryGetLocalPath() : null;
        }
        catch (Exception ex)
        {
            ErrorLog.Write("Choix de l'image d'un tampon", ex);
            path = null;
        }
        finally
        {
            EndCommand();
        }
        if (path == null) return;
        var stamp = await Task.Run(() => UserStamps.Import(path));
        if (stamp == null)
        {
            await Dialogs.ShowAsync(this, Loc.T("Editor.Stamps.ImportFailed"), Loc.T("Editor.Tool.Stamp"), DialogButtons.Ok, DialogIcon.Error);
            return;
        }
        BuildStampCatalog();
        SelectTool(EditorTool.Stamp);
        SetCurrentStamp(stamp.Id);
        StampPickerButton.IsChecked = false;
    }

    /// <summary>Takes a personal stamp out of the list; the ones already placed stay (they carry their image).</summary>
    public void RemoveUserStamp(string id)
    {
        if (!UserStamps.Remove(id)) return;
        if (AnnotCanvas.CurrentStampId == id) SetCurrentStamp(StampLibrary.All[0].Id);
        BuildStampCatalog();
    }

    private void SetCurrentStamp(string id)
    {
        AnnotCanvas.CurrentStampId = id;
        CurrentStampImage.SetStamp(StampLibrary.Find(id));
    }

    // ---- Presets ----

    /// <summary>A mouse click on a tool button shows its presets (keyboard shortcuts do not).</summary>
    private void OnToolClicked(object? sender, RoutedEventArgs e)
    {
        if (sender is not RadioButton { Tag: string tag } button) return;
        var tool = Enum.Parse<EditorTool>(tag);
        if (!ToolPresets.Supports(tool) || (PresetPopup.IsOpen && _presetTool == tool))
        {
            PresetPopup.IsOpen = false;
            return;
        }
        _presetTool = tool;
        PresetPopup.IsOpen = false;
        PresetPopup.PlacementTarget = button;
        BuildPresetPanel();
        PresetPopup.IsOpen = true;
    }

    private void BuildPresetPanel()
    {
        PresetTitle.Text = PresetTitles[_presetTool];
        PresetPanel.Children.Clear();
        var presets = ToolPresets.For(_presetTool);
        for (int i = 0; i < presets.Count; i++)
            PresetPanel.Children.Add(CreatePresetTile(presets[i], i + 1));
        if (presets.Count == 0)
        {
            var empty = new TextBlock { Text = Loc.T("Preset.Empty"), Margin = new Thickness(2, 4, 0, 4) };
            empty.Classes.Add("muted");
            PresetPanel.Children.Add(empty);
        }
    }

    private Control CreatePresetTile(ToolPreset preset, int number)
    {
        var numberText = new TextBlock
        {
            Text = number.ToString(Loc.Culture),
            FontSize = 10.5,
            HorizontalAlignment = HorizontalAlignment.Right,
            VerticalAlignment = VerticalAlignment.Bottom,
            Margin = new Thickness(0, 0, 6, 3),
        };
        numberText.Classes.Add("muted");
        var sample = new DrawingPreview { Width = 105, Height = 42 };
        sample.SetDrawing(preset.RenderPreview, new Size(ToolPreset.PreviewWidth, ToolPreset.PreviewHeight));
        var apply = new Button
        {
            Width = 124,
            Height = 58,
            Padding = default,
            HorizontalContentAlignment = HorizontalAlignment.Stretch,
            VerticalContentAlignment = VerticalAlignment.Stretch,
            Content = new Grid { Children = { sample, numberText } },
        };
        apply.Classes.Add("flat");
        apply.Classes.Add("tile");
        apply[!BackgroundProperty] = new DynamicResourceExtension("TileBrush");
        ToolTip.SetTip(apply, preset.Description);
        AutomationProperties.SetName(apply, preset.Description);
        apply.Click += (_, _) => ApplyPreset(preset);

        var remove = new Button
        {
            Padding = new Thickness(3),
            HorizontalAlignment = HorizontalAlignment.Right,
            VerticalAlignment = VerticalAlignment.Top,
            Margin = new Thickness(0, 2, 2, 0),
            Content = new IconPath { Width = 8, Height = 8, Stretch = Stretch.Uniform, StrokeThickness = 2, Classes = { "icon" } },
        };
        ((IconPath)remove.Content)[!IconPath.DataProperty] = new DynamicResourceExtension("IconClose");
        remove.Classes.Add("flat");
        ToolTip.SetTip(remove, Loc.T("Preset.RemoveTip"));
        AutomationProperties.SetName(remove, Loc.T("Preset.RemoveTip"));
        remove.Click += (_, _) =>
        {
            ToolPresets.Remove(preset);
            BuildPresetPanel();
        };

        return new Grid { Margin = new Thickness(0, 0, 6, 6), Children = { apply, remove } };
    }

    /// <summary>Selects the preset's tool with its style, and restyles the selection if it is of that kind.</summary>
    private void ApplyPreset(ToolPreset preset)
    {
        PresetPopup.IsOpen = false;
        SelectTool(preset.Tool);
        _toolColors[preset.Tool] = preset.Style.Color;
        AnnotCanvas.CurrentStyle = AnnotCanvas.CurrentStyle.Merge(preset.Tool, preset.Style);

        if (AnnotCanvas.Selected is { } selected && selected.Kind == preset.Tool)
        {
            if (DrawingStyle.From(selected, preset.Style) != preset.Style)
                AnnotCanvas.ApplyToSelection(a => preset.Style.ApplyTo(a, AnnotCanvas.ImageArea));
            OnSelectionChanged();
        }
        else
        {
            AnnotCanvas.Select(null);
            UpdateContext();
        }
        AnnotCanvas.Focus();
    }

    private void OnPresetAdd()
    {
        // Only the settings of this tool, so that identical presets compare equal.
        var preset = new ToolPreset(_presetTool, DrawingStyle.Default.Merge(_presetTool, AnnotCanvas.CurrentStyle));
        if (!ToolPresets.Add(preset)) InfoText.Text = Loc.T("Preset.AlreadyExists");
        BuildPresetPanel();
    }

    /// <summary>Shows the style of the selected annotation in the toolbar.</summary>
    private void OnSelectionChanged()
    {
        if (AnnotCanvas.Selected is { } selected && DrawingStyle.From(selected, AnnotCanvas.CurrentStyle) is { } style)
            AnnotCanvas.CurrentStyle = style;
        UpdateUi();
        UpdateContext();
    }

    private void UpdateUi()
    {
        UndoButton.IsEnabled = _document.CanUndo;
        RedoButton.IsEnabled = _document.CanRedo;
        bool hasSelection = AnnotCanvas.Selected != null;
        DeleteButton.IsEnabled = hasSelection;
        var image = _document.BaseImage;
        int count = _document.Annotations.Count;
        var annotations = count switch
        {
            0 => Loc.T("Editor.Info.NoAnnotations"),
            1 => Loc.T("Editor.Info.OneAnnotation"),
            _ => Loc.T("Editor.Info.Annotations", count),
        };
        InfoText.Text = Loc.T("Editor.Info.Size", image.Width, image.Height) + "   •   " + annotations
                        + (_document.IsDirty ? "   •   " + Loc.T("Editor.Info.Modified") : "")
                        + (_document.PreviewShadowFailed ? "   •   " + Loc.T("Effects.ShadowUnavailable") : "");
        Title = (_document.IsDirty ? "• " : "") + Loc.T("Editor.WindowTitle", Path.GetFileName(_document.FilePath));
        // The image keeps its coordinates; the effects add margins around it.
        var margin = Backdrop.ImageMargin;
        if (ImageLayer.Margin != margin) ImageLayer.Margin = margin;
        // The shadow of the effects replaces the decorative one of the page; transparent corners must not show the page.
        ImagePage.IsVisible = _document.PreviewLayout is not { } layout
                              || !layout.Effects.Shadow && (layout.OutlineGeometry == null || layout.Effects.Background.A == 255);
        if (EffectsPopup.IsOpen) ShowEffects();
        if (BordersPopup.IsOpen) RefreshBorders();
        if (DeleteSection.IsVisible != hasSelection) UpdateContext();
    }

    // ---- Text editing ----

    private void BeginTextEdit(TextAnnotation text, bool isNew)
    {
        EndTextEdit();
        _editingText = text;
        _textCheckpoint = _document.BeginChange();
        _textBefore = (text.Text, DrawingStyle.From(text));
        AnnotCanvas.SetEditingText(text);

        var box = new TextBox
        {
            Text = text.Text,
            AcceptsReturn = true,
            TextWrapping = TextWrapping.NoWrap,
            // Arabic or Hebrew text is typed right to left, as it will be drawn (see TextAnnotation.DirectionOf).
            FlowDirection = TextAnnotation.DirectionOf(text.Text),
        };
        box.Classes.Add("annotation-text");
        StyleTextEditor(box, text);
        box.TextChanged += (_, _) =>
        {
            var direction = TextAnnotation.DirectionOf(box.Text);
            if (box.FlowDirection != direction) box.FlowDirection = direction;
        };
        Canvas.SetLeft(box, text.Position.X + TextAnnotation.Pad - 3);
        Canvas.SetTop(box, text.Position.Y + TextAnnotation.Pad - 1);
        box.LostFocus += (_, _) => EndTextEdit();
        // Seen before the text box, which would take Ctrl+Enter as a new line.
        box.AddHandler(KeyDownEvent, (_, e) =>
        {
            if (e.Key == Key.Escape || (e.Key == Key.Enter && e.KeyModifiers == KeyModifiers.Control))
            {
                e.Handled = true;
                // Esc gives up what was typed (a new text goes); Ctrl+Enter, or clicking elsewhere, keeps it.
                if (e.Key == Key.Escape) CancelTextEdit();
                else EndTextEdit();
                AnnotCanvas.Focus();
            }
        }, RoutingStrategies.Tunnel);
        TextLayer.Children.Add(box);
        _textEditor = box;
        Dispatcher.UIThread.Post(() =>
        {
            if (_textEditor != box) return;
            box.Focus();
            box.CaretIndex = box.Text?.Length ?? 0;
        }, DispatcherPriority.Input);
    }

    /// <summary>Gives the box where a text is typed the look the text will have.</summary>
    private static void StyleTextEditor(TextBox box, TextAnnotation text)
    {
        box.FontFamily = TextAnnotation.FamilyOf(text.FontName);
        box.FontWeight = text.Bold ? FontWeight.Bold : FontWeight.SemiBold;
        box.FontStyle = text.Italic ? FontStyle.Italic : FontStyle.Normal;
        box.TextAlignment = text.Align switch
        {
            TextAlign.Center => TextAlignment.Center,
            TextAlign.End => TextAlignment.End,
            _ => TextAlignment.Start,
        };
        box.FontSize = text.FontSize;
        box.Foreground = new ImmutableSolidColorBrush(text.Color);
    }

    /// <summary>Gives up the text being typed: as it was before (style included), or gone if it was new.</summary>
    private void CancelTextEdit()
    {
        if (_textEditor is not { } box || _textCheckpoint is not { } checkpoint) return;
        _textEditor = null;
        _editingText = null;
        _textCheckpoint = null;
        TextLayer.Children.Remove(box);
        AnnotCanvas.SetEditingText(null);
        AnnotCanvas.Select(null);
        _document.RevertChange(checkpoint);
    }

    private void EndTextEdit()
    {
        if (_textEditor is not { } box || _editingText is not { } text || _textCheckpoint is not { } checkpoint) return;
        _textEditor = null;
        _editingText = null;
        _textCheckpoint = null;
        TextLayer.Children.Remove(box);
        AnnotCanvas.SetEditingText(null);

        var value = (box.Text ?? "").TrimEnd();
        bool exists = _document.Annotations.Contains(text);
        bool changed;
        if (string.IsNullOrWhiteSpace(value))
        {
            changed = exists;
            if (exists) _document.Annotations.Remove(text);
        }
        else if (!exists)
        {
            changed = true;
            text.Text = value;
            // The tail of a new bubble was placed under an empty line: under the text now.
            text.FitTail(wasDefault: true, AnnotCanvas.ImageArea);
            _document.Annotations.Add(text);
            AnnotCanvas.Select(text);
        }
        else
        {
            text.Text = value;
            text.FitTail(wasDefault: false, AnnotCanvas.ImageArea);
            // The color, size, font or background may have been changed while typing.
            changed = (text.Text, DrawingStyle.From(text)) != _textBefore;
        }
        if (changed) _document.CommitChange(checkpoint);
        else _document.NotifyChanged();
    }

    // ---- Image effects ----

    private void BuildEffectSwatches()
    {
        foreach (var (color, name) in Palette.Append((Color.FromRgb(0x9C, 0xA3, 0xAF), Loc.T("Effects.Gray"))))
            BorderColors.Children.Add(Swatch(color, name, () => ChangeEffects(null, e => e with { Border = true, BorderColor = color })));
        BorderColors.Children.Add(CreateCustomColorButton(EffectColor.Border));
        foreach (var (color, name) in EffectBackgrounds)
            BackgroundColors.Children.Add(Swatch(color, name, () => ChangeEffects(null, e => e with { Background = color })));
        BackgroundColors.Children.Add(CreateCustomColorButton(EffectColor.Background));
        foreach (var (color, name) in GradientEnds)
            GradientColors.Children.Add(Swatch(color, name, () => ChangeEffects(null, e => WithBackdrop(e) with { FrameEnd = color })));
        GradientColors.Children.Add(CreateCustomColorButton(EffectColor.GradientEnd));
    }

    /// <summary>
    /// The effects with a backdrop that shows: a margin when there is none, and a color to start a gradient from when
    /// the background is transparent.
    /// </summary>
    private static ImageEffects WithBackdrop(ImageEffects effects) => effects with
    {
        Frame = effects.Frame > 0 ? effects.Frame : DefaultFrame,
        Background = effects.Background.A == 0 ? GradientStart : effects.Background,
    };

    /// <summary>Round button showing the current color of the border or of the background; it opens the color dialog.</summary>
    private Button CreateCustomColorButton(EffectColor kind)
    {
        var dot = new Border { Width = 20, Height = 20, CornerRadius = new CornerRadius(10), BorderThickness = new Thickness(1.5) };
        dot[!Border.BorderBrushProperty] = new DynamicResourceExtension("MutedTextBrush");
        _effectColorDots.Add((dot, kind));
        var button = new Button { Padding = new Thickness(2), Margin = new Thickness(4, 0, 0, 0), Focusable = false, Content = dot };
        button.Classes.Add("flat");
        ToolTip.SetTip(button, Loc.T("Effects.CustomColorTip"));
        AutomationProperties.SetName(button, Loc.T("Effects.CustomColorTip"));
        button.Click += async (_, _) =>
        {
            var current = ColorOf(_document.Effects, kind);
            // The dialog closes the panel: it is shown again with the new color.
            if (await ColorPickerDialog.PickAsync(this, current, PickColorFromImageAsync) is Color color)
                ChangeEffects(null, e => kind switch
                {
                    EffectColor.Border => e with { Border = true, BorderColor = color },
                    EffectColor.GradientEnd => WithBackdrop(e) with { FrameEnd = color },
                    _ => e with { Background = color },
                });
            EffectsButton.IsChecked = true;
        };
        return button;
    }

    private static Color ColorOf(ImageEffects effects, EffectColor kind) => kind switch
    {
        EffectColor.Border => effects.BorderColor,
        EffectColor.GradientEnd => effects.FrameEnd ?? GradientEnds[0].Color,
        _ => effects.Background,
    };

    private void OpenEffects()
    {
        EndPendingEdits();
        AnnotCanvas.CancelOperation();
        PresetPopup.IsOpen = false;
        BordersPopup.IsOpen = false;
        ShowEffects();
        EffectsPopup.IsOpen = true;
    }

    private void OnEffectsClosed()
    {
        ApplyPendingSlider();
        EffectsButton.IsChecked = false;
        _effectsKey = null;
    }

    /// <summary>Shows the effects of the document in the panel (also after an undo); nothing to do when they are already shown.</summary>
    private void ShowEffects()
    {
        var effects = _document.Effects;
        if (effects == _shownEffects) return;
        var shown = _shownEffects;
        _shownEffects = effects;
        _syncingEffects = true;
        try
        {
            ShadowCheck.IsChecked = effects.Shadow;
            ShadowBlurSlider.Value = effects.ShadowBlur;
            ShadowOpacitySlider.Value = effects.ShadowOpacity * 100;
            ShadowOffsetSlider.Value = (effects.ShadowOffsetX + effects.ShadowOffsetY) / 2;
            BorderCheck.IsChecked = effects.Border;
            BorderWidthSlider.Value = effects.BorderWidth;
            CornerSlider.Value = effects.CornerRadius;
            TornTopCheck.IsChecked = effects.TornEdges.HasFlag(TornEdges.Top);
            TornBottomCheck.IsChecked = effects.TornEdges.HasFlag(TornEdges.Bottom);
            TornLeftCheck.IsChecked = effects.TornEdges.HasFlag(TornEdges.Left);
            TornRightCheck.IsChecked = effects.TornEdges.HasFlag(TornEdges.Right);
            TornSizeSlider.Value = effects.TornSize;
            FrameSlider.Value = effects.Frame;
            GradientCheck.IsChecked = effects.FrameEnd != null;
            FrameAngleSlider.Value = effects.FrameAngle;
            FrameRatioBox.SelectedIndex = (int)effects.FrameRatio;

            ShadowBlurText.Text = Pixels(effects.ShadowBlur);
            ShadowOpacityText.Text = effects.ShadowOpacity.ToString("P0", Loc.Culture);
            ShadowOffsetText.Text = Pixels((effects.ShadowOffsetX + effects.ShadowOffsetY) / 2);
            BorderWidthText.Text = Pixels(effects.BorderWidth);
            CornerText.Text = Pixels(effects.CornerRadius);
            TornSizeText.Text = Pixels(effects.TornSize);
            FrameText.Text = Pixels(effects.Frame);
            FrameAngleText.Text = Loc.T("Effects.Degrees", Math.Round(effects.FrameAngle));
            if (shown == null || shown.BorderColor != effects.BorderColor || shown.Background != effects.Background || shown.FrameEnd != effects.FrameEnd)
            {
                foreach (var (dot, kind) in _effectColorDots)
                    dot.Background = ColorBrush(ColorOf(effects, kind));
            }
        }
        finally
        {
            _syncingEffects = false;
        }
    }

    private static string Pixels(double value) => Loc.T("Effects.Pixels", Math.Round(value));

    /// <summary>
    /// Applies a change of the effects to the document, shown at once. One undo step per change; the moves of
    /// the same slider during one drag (<paramref name="sliderKey"/>) amend the same step.
    /// </summary>
    private void ChangeEffects(string? sliderKey, Func<ImageEffects, ImageEffects> change)
    {
        if (!_ready || _syncingEffects) return;
        // A slider move still waiting comes first: changes are applied in the order they were made.
        if (sliderKey == null) ApplyPendingSlider();
        EndTextEdit();
        AnnotCanvas.CancelOperation();
        var current = _document.Effects;
        var updated = change(current);
        if (updated == current) return;
        // A shape such as 16:9 around a very long capture would be too big to save.
        if (!EditorDocument.FitsWith(_document.BaseImage.Width, _document.BaseImage.Height, updated))
        {
            _ = Dialogs.ShowAsync(this, Loc.T("Effects.TooLarge"), "Snaplume", DialogButtons.Ok, DialogIcon.Warning);
            _shownEffects = null;
            ShowEffects();
            return;
        }
        bool amend = sliderKey != null && sliderKey == _effectsKey && _document.Version == _effectsVersion;
        _document.SetEffects(updated, amend);
        _effectsKey = sliderKey;
        _effectsVersion = _document.Version;
    }

    private void OnEffectsSlider(Slider slider, double value)
    {
        if (!_ready || _syncingEffects) return;
        double v = Math.Round(value);
        Func<ImageEffects, ImageEffects>? change = slider.Name switch
        {
            nameof(ShadowBlurSlider) => fx => fx with { Shadow = true, ShadowBlur = v },
            nameof(ShadowOpacitySlider) => fx => fx with { Shadow = true, ShadowOpacity = v / 100 },
            nameof(ShadowOffsetSlider) => fx => fx with { Shadow = true, ShadowOffsetX = v, ShadowOffsetY = v },
            nameof(BorderWidthSlider) => fx => fx with { Border = true, BorderWidth = v },
            nameof(CornerSlider) => fx => fx with { CornerRadius = v },
            nameof(TornSizeSlider) => fx => fx with { TornSize = v },
            nameof(FrameSlider) => fx => fx with { Frame = v },
            nameof(FrameAngleSlider) => fx => fx with { FrameAngle = v },
            _ => null,
        };
        if (change == null || slider.Name == null) return;
        // A drag sends many ticks: only the last one waiting is applied, once the window has drawn the previous one.
        if (_pendingSlider is { } pending && pending.Slider != slider.Name) ApplyPendingSlider();
        bool scheduled = _pendingSlider != null;
        _pendingSlider = (slider.Name, change);
        if (!scheduled) Dispatcher.UIThread.Post(ApplyPendingSlider, DispatcherPriority.Background);
    }

    private void ApplyPendingSlider()
    {
        if (_pendingSlider is not { } pending) return;
        _pendingSlider = null;
        ChangeEffects(pending.Slider, pending.Change);
    }

    private void OnEffectsCheck()
    {
        if (!_ready || _syncingEffects) return;
        var torn = (TornTopCheck.IsChecked == true ? TornEdges.Top : TornEdges.None)
                   | (TornBottomCheck.IsChecked == true ? TornEdges.Bottom : TornEdges.None)
                   | (TornLeftCheck.IsChecked == true ? TornEdges.Left : TornEdges.None)
                   | (TornRightCheck.IsChecked == true ? TornEdges.Right : TornEdges.None);
        bool shadow = ShadowCheck.IsChecked == true, border = BorderCheck.IsChecked == true;
        ChangeEffects(null, fx => fx with { Shadow = shadow, Border = border, TornEdges = torn });
    }

    // ---- Border presets ----

    private void OpenBorders()
    {
        EndPendingEdits();
        AnnotCanvas.CancelOperation();
        PresetPopup.IsOpen = false;
        EffectsPopup.IsOpen = false;
        BuildBordersPanel();
        BordersPopup.IsOpen = true;
    }

    private void OnBordersClosed()
    {
        BordersButton.IsChecked = false;
        // The samples hold a reduced copy of the capture and their shadows: made again at the next opening.
        ClearBorderTiles();
        _bordersShown = null;
    }

    /// <summary>Removes the samples of the gallery and frees what they hold (the reduced capture, their outlines and shadows).</summary>
    private void ClearBorderTiles()
    {
        BordersPanel.Children.Clear();
        _borderTiles.Clear();
        foreach (var layout in _borderLayouts) layout.Dispose();
        _borderLayouts.Clear();
        _borderSample?.Dispose();
        _borderSample = null;
    }

    /// <summary>One sample per preset: the capture (annotations included) reduced once, with the effects of the preset.</summary>
    private void BuildBordersPanel()
    {
        ClearBorderTiles();
        var effects = _document.Effects;
        _bordersShown = (_document.Version, BorderPresets.Kept(effects));
        try
        {
            _borderSample = AvaloniaImages.ToBitmap(_document.Thumbnail((int)(2 * BorderSampleWidth), (int)(2 * BorderSampleHeight)));
        }
        catch (Exception ex)
        {
            // The presets stay usable, shown by their names only.
            ErrorLog.Write("Aperçu des bordures", ex);
        }
        foreach (var preset in BorderPresets.All)
        {
            var tile = CreateBorderTile(preset, preset.ApplyTo(effects));
            _borderTiles.Add((tile, preset));
            BordersPanel.Children.Add(tile);
        }
        ShowBorderSelection();
    }

    private Button CreateBorderTile(BorderPreset preset, ImageEffects effects)
    {
        var sample = new DrawingPreview { Width = BorderSampleWidth, Height = BorderSampleHeight };
        RenderOptions.SetBitmapInterpolationMode(sample, BitmapInterpolationMode.HighQuality);
        if (_borderSample is { } image)
        {
            try
            {
                var bounds = new Rect(0, 0, image.PixelSize.Width, image.PixelSize.Height);
                if (EffectsRenderer.Sample(effects, image.PixelSize.Width, image.PixelSize.Height) is { } layout)
                {
                    _borderLayouts.Add(layout);
                    sample.SetDrawing(dc => layout.Render(dc, d => d.DrawImage(image, bounds)), new Size(layout.OutputWidth, layout.OutputHeight));
                }
                else
                    sample.SetDrawing(dc => dc.DrawImage(image, bounds), bounds.Size);
            }
            catch (Exception ex)
            {
                ErrorLog.Write("Aperçu d'une bordure", ex);
            }
        }
        var name = new TextBlock
        {
            Text = BorderPresetNames[preset.Id],
            FontSize = 11.5,
            // Room for two lines, so that the tiles of a row have the same height.
            LineHeight = 15,
            Height = 30,
            Margin = new Thickness(0, 5, 0, 0),
            TextAlignment = TextAlignment.Center,
            TextWrapping = TextWrapping.Wrap,
            TextTrimming = TextTrimming.CharacterEllipsis,
            MaxLines = 2,
        };
        var tile = new Button { Content = new StackPanel { Children = { sample, name } } };
        tile.Classes.Add("flat");
        tile.Classes.Add("border-preset");
        AutomationProperties.SetName(tile, name.Text);
        tile.Click += (_, _) => ApplyBorderPreset(preset);
        return tile;
    }

    /// <summary>Outlines the preset that the effects of the image look like, if any.</summary>
    private void ShowBorderSelection()
    {
        var selected = BorderPresets.Find(_document.Effects);
        foreach (var (tile, preset) in _borderTiles) tile.Classes.Set("selected", preset == selected);
    }

    /// <summary>After a change of the document, gallery open: the samples are drawn again only when what they show changed.</summary>
    private void RefreshBorders()
    {
        var effects = _document.Effects;
        if (_bordersShown is not { } shown) return;
        bool sameLook = shown.Kept == BorderPresets.Kept(effects);
        if (sameLook && (_document.IsEffectsChange || shown.Version == _document.Version))
        {
            _bordersShown = (_document.Version, BorderPresets.Kept(effects));
            ShowBorderSelection();
        }
        else
        {
            BuildBordersPanel();
        }
    }

    /// <summary>Replaces the effects of the image by the preset, as one undo step; the gallery stays open to try another.</summary>
    private void ApplyBorderPreset(BorderPreset preset)
    {
        if (preset.Matches(_document.Effects)) return;
        ChangeEffects(null, preset.ApplyTo);
    }

    // ---- Inserting an image ----

    /// <summary>
    /// Validates what is in progress before a command: the text being typed, the image being inserted.
    /// Returns false when the inserted image could not be burnt in (it is still floating).
    /// </summary>
    private bool EndPendingEdits()
    {
        EndTextEdit();
        AnnotCanvas.CommitFloatingImage();
        return !AnnotCanvas.HasFloatingImage;
    }

    private async Task InsertFromFileAsync()
    {
        if (!TryBeginCommand()) return;
        string? path;
        try
        {
            var folder = await StorageProvider.TryGetFolderFromPathAsync(new Uri(Path.GetDirectoryName(Path.GetFullPath(_document.FilePath))!));
            var files = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
            {
                Title = Loc.T("Editor.Insert.FileTitle"),
                AllowMultiple = false,
                SuggestedStartLocation = folder,
                FileTypeFilter = new[]
                {
                    new FilePickerFileType(Loc.T("Editor.Insert.FileFilter")) { Patterns = ImageIO.Extensions.Select(x => "*" + x).ToArray() },
                },
            });
            path = files.Count > 0 ? files[0].TryGetLocalPath() : null;
        }
        catch (Exception ex)
        {
            // The system's file dialog could not open.
            ErrorLog.Write("Choix de l'image à insérer", ex);
            await Dialogs.ShowAsync(this, Loc.T("Editor.Insert.Error", ex.Message), Loc.T("Editor.Insert.Title"), DialogButtons.Ok, DialogIcon.Error);
            return;
        }
        finally
        {
            EndCommand();
        }
        if (path != null) await InsertFileAsync(path);
    }

    /// <summary>A new capture of an area of the screen, this window hidden meanwhile.</summary>
    private async Task InsertCaptureAsync()
    {
        if (_busy || !EndPendingEdits()) return;
        AnnotCanvas.CancelOperation();
        var pick = await App.Instance.Captures.PickImageAsync(this);
        Activate();
        if (pick.Busy)
        {
            // Another capture, or a video choosing its area, holds the screen.
            await Dialogs.ShowAsync(this, Loc.T("Editor.Insert.CaptureBusy"), Loc.T("Editor.Insert.Title"), DialogButtons.Ok, DialogIcon.Information);
            return;
        }
        if (pick.Image != null) await InsertImageAsync(pick.Image);
    }

    private void OnImageDragOver(object? sender, DragEventArgs e)
    {
        e.DragEffects = DroppedImage(e) != null ? DragDropEffects.Copy : DragDropEffects.None;
        e.Handled = true;
    }

    private void OnImageDrop(object? sender, DragEventArgs e)
    {
        if (DroppedImage(e) is not { } file) return;
        e.Handled = true;
        Activate();
        _ = InsertFileAsync(file);
    }

    /// <summary>First image file dragged from the file manager or from the workspace, if any.</summary>
    private static string? DroppedImage(DragEventArgs e) =>
        e.DataTransfer.TryGetFiles()?.Select(f => f.TryGetLocalPath()).FirstOrDefault(p => p != null && ImageIO.IsImage(p));

    /// <summary>Reads the image file in the background (a big photo takes a while to decode), then inserts it.</summary>
    private async Task InsertFileAsync(string path)
    {
        if (!TryBeginCommand()) return;
        PixelBuffer image;
        try
        {
            image = await Task.Run(() => ImageIO.Load(path));
        }
        catch (Exception ex)
        {
            ErrorLog.Write("Lecture de l'image à insérer", ex);
            await Dialogs.ShowAsync(this, Loc.T("Editor.Insert.ReadError", ex.Message), Loc.T("Editor.Insert.Title"), DialogButtons.Ok, DialogIcon.Error);
            return;
        }
        finally
        {
            EndCommand();
        }
        await InsertImageAsync(image);
    }

    /// <summary>Ctrl+V: the image of the clipboard, or the first image file copied in the file manager.</summary>
    private async Task PasteImageAsync()
    {
        PixelBuffer? image;
        try
        {
            image = await App.Instance.Platform.Clipboard.GetImageAsync();
        }
        catch (Exception ex)
        {
            // Clipboard held by another application, unreadable or too big image...
            ErrorLog.Write("Collage d'une image", ex);
            await Dialogs.ShowAsync(this, Loc.T("Editor.Insert.ReadError", ex.Message), Loc.T("Editor.Insert.Title"), DialogButtons.Ok, DialogIcon.Error);
            return;
        }
        if (image == null)
        {
            InfoText.Text = Loc.T("Editor.Insert.NoImage");
            return;
        }
        await InsertImageAsync(image);
    }

    /// <summary>
    /// Shows <paramref name="image"/> floating over the capture, in the middle of what is visible, to be moved
    /// and resized before it is burnt in (see <see cref="AnnotationCanvas.FloatImage"/>); the capture grows when the
    /// image is placed past its edges. An image bigger than the capture is kept whole at its top left corner (the
    /// capture grows) or shrunk to fit, as the user chooses.
    /// </summary>
    internal async Task InsertImageAsync(PixelBuffer image)
    {
        if (!EndPendingEdits()) return;
        AnnotCanvas.CancelOperation();
        var area = AnnotCanvas.ImageArea;
        double width = image.Width, height = image.Height;
        if (width > area.Width || height > area.Height)
        {
            var answer = await Dialogs.ShowAsync(this, Loc.T("Editor.Insert.Larger", image.Width, image.Height, (int)area.Width, (int)area.Height),
                Loc.T("Editor.Insert.Title"), DialogButtons.YesNoCancel, DialogIcon.Question, DialogResult.Yes);
            if (answer == DialogResult.Cancel) return;
            if (answer == DialogResult.No)
            {
                double scale = Math.Min(area.Width / width, area.Height / height);
                width = Math.Max(1, width * scale);
                height = Math.Max(1, height * scale);
            }
            // The document may have changed while the question was asked (a second paste...).
            if (!EndPendingEdits()) return;
            area = AnnotCanvas.ImageArea;
        }

        _sizeBeforeInsert = (_document.BaseImage.Width, _document.BaseImage.Height);
        UpdateLayout();
        var viewport = Scroller.Viewport;
        var center = Scroller.TranslatePoint(new Point(viewport.Width / 2, viewport.Height / 2), AnnotCanvas) ?? area.Center;
        double x = Math.Clamp(center.X - width / 2, 0, Math.Max(0, area.Width - width));
        double y = Math.Clamp(center.Y - height / 2, 0, Math.Max(0, area.Height - height));
        AnnotCanvas.FloatImage(image, new Rect(Math.Round(x), Math.Round(y), width, height));
        AnnotCanvas.Focus();
    }

    private void OnFloatingImageChanged()
    {
        UpdateContext();
        if (!AnnotCanvas.HasFloatingImage && _sizeBeforeInsert != (_document.BaseImage.Width, _document.BaseImage.Height))
            ZoomToFit(onlyShrink: true);
    }

    private Task ShowInsertErrorAsync(Exception ex)
    {
        ErrorLog.Write("Insertion d'une image", ex);
        return Dialogs.ShowAsync(this, Loc.T("Editor.Insert.Error", ex.Message), Loc.T("Editor.Insert.Title"), DialogButtons.Ok, DialogIcon.Error);
    }

    // ---- Commands ----

    /// <summary>
    /// Starts a command that must run alone (saving, copying, exporting, printing...): the command buttons are disabled
    /// until <see cref="EndCommand"/>. False, nothing done, when another one is running.
    /// </summary>
    private bool TryBeginCommand()
    {
        if (_busy) return false;
        SetBusy(true);
        return true;
    }

    /// <summary>The command is over; a close asked meanwhile happens now.</summary>
    private void EndCommand()
    {
        SetBusy(false);
        if (!_closePending) return;
        _closePending = false;
        Dispatcher.UIThread.Post(Close);
    }

    private void SetBusy(bool busy)
    {
        _busy = busy;
        foreach (var button in new Button[] { SaveButton, CopyButton, ExportButton, PrintButton, EmailButton, ReadTextButton, AutoRedactButton, ResizeButton, RotateButton, AdjustButton, InsertButton, DragOutButton })
            button.IsEnabled = !busy;
    }

    /// <summary>Saves the capture and its annotations (encoded and written in the background); the error, if any, is shown.</summary>
    /// <returns>True when saved.</returns>
    private async Task<bool> SaveAsync()
    {
        if (_busy) return false;
        ApplyPendingSlider();
        if (!EndPendingEdits() || !TryBeginCommand()) return false;
        try
        {
            return await WriteDocumentAsync();
        }
        finally
        {
            EndCommand();
        }
    }

    /// <summary>
    /// Saves for a command already running (<see cref="SaveAsync"/>, before an e-mail or a close): what is saved is read
    /// now; the images are encoded and the files written in the background, the editing may go on meanwhile.
    /// </summary>
    private async Task<bool> WriteDocumentAsync()
    {
        try
        {
            var settings = AppServices.Settings;
            var job = _document.PrepareSave(settings.JpegQuality, settings.WebpQuality);
            await Task.Run(job.Write);
            _document.CompleteSave(job);
            InfoText.Text = Loc.T("Editor.Saved");
            // Its text was forgotten with the earlier version: read again (none in tests, where there is no App).
            if (Avalonia.Application.Current is App app) app.Texts?.Add(FilePath);
            return true;
        }
        catch (Exception ex)
        {
            ErrorLog.Write("Enregistrement", ex);
            await Dialogs.ShowAsync(this, Loc.T("Editor.SaveError", ex.Message), "Snaplume", DialogButtons.Ok, DialogIcon.Error);
            return false;
        }
    }

    private async Task CopyAsync()
    {
        if (_busy || !EndPendingEdits() || !TryBeginCommand()) return;
        try
        {
            var image = _document.Flatten();
            if (Capturing.ClipboardCopy.IsTooLarge(image))
            {
                ErrorLog.Write("Copie dans le presse-papiers", $"{image.Width} x {image.Height} px : trop grande, non copiée");
                await Dialogs.ShowAsync(this, Loc.T("Editor.CopyTooLarge", image.Width, image.Height), "Snaplume", DialogButtons.Ok, DialogIcon.Warning);
                return;
            }
            if (!await Capturing.ClipboardCopy.CopyAsync(App.Instance.Platform.Clipboard, image))
            {
                // The clipboard stayed locked by another application.
                ErrorLog.Write("Copie dans le presse-papiers", "Presse-papiers occupé");
                await Dialogs.ShowAsync(this, Loc.T("Editor.CopyError"), "Snaplume", DialogButtons.Ok, DialogIcon.Warning);
                return;
            }
            InfoText.Text = Loc.T("Editor.Copied");
        }
        catch (Exception ex)
        {
            // Image too big with its margins, not enough memory...
            ErrorLog.Write("Copie dans le presse-papiers", ex);
            await Dialogs.ShowAsync(this, Loc.T("Editor.CopyFailed", ex.Message), "Snaplume", DialogButtons.Ok, DialogIcon.Error);
        }
        finally
        {
            EndCommand();
        }
    }

    /// <summary>Width the actions take with every label, and that of the labels on each side, measured while they are shown.</summary>
    private (double Full, double LeftLabels, double RightLabels) _actionsWidth;

    /// <summary>
    /// When the actions do not all fit, the labels on the right are hidden first, then those on the left but "Save";
    /// they come back once there is room.
    /// </summary>
    private void UpdateCompactActions()
    {
        // A horizontal stack measures its buttons at their natural width.
        static double Natural(Panel panel) => panel.Children.Where(c => c.IsVisible).Sum(c => c.DesiredSize.Width);
        static double Labels(Panel panel) => panel.GetVisualDescendants().OfType<TextBlock>()
            .Where(t => t.Classes.Contains("button-label") && !t.Classes.Contains("keep") && t.IsVisible).Sum(t => t.DesiredSize.Width);
        bool compactRight = ActionsBar.Classes.Contains("compact-right"), compact = ActionsBar.Classes.Contains("compact");
        if (!compactRight && !compact)
            _actionsWidth = (Natural(ActionsLeft) + Natural(ActionsRight) + 24, Labels(ActionsLeft), Labels(ActionsRight));
        double available = ActionsBar.Bounds.Width - ActionsBar.Padding.Left - ActionsBar.Padding.Right;
        var (full, left, right) = _actionsWidth;
        if (available <= 0 || full <= 0) return;
        bool hideRight = full > available, hideAll = full - right > available;
        ActionsBar.Classes.Set("compact-right", hideRight && !hideAll);
        ActionsBar.Classes.Set("compact", hideAll);
    }

    /// <summary>Pixels the pointer moves, button down, before the image is dragged out.</summary>
    private const double DragDistance = 4;
    /// <summary>The press on the drag handle, until the pointer moves (drag) or is released (click).</summary>
    private PointerPressedEventArgs? _dragPress;
    private Point _dragStart;
    /// <summary>The button was released since the press: a drag started from it would drop at once.</summary>
    private bool _dragReleased;
    /// <summary>The temporary file of the image for a version of the document: written once, dragged or copied as a file.</summary>
    private (long Version, Task<string> File)? _exportFile;

    /// <summary>The temporary file of the image as it is now: the one already written for this version, else a new one.</summary>
    private Task<string> ExportFileAsync()
    {
        if (_exportFile is { } written && written.Version == _document.Version && !written.File.IsFaulted && !written.File.IsCanceled
            && (!written.File.IsCompleted || File.Exists(written.File.Result)))
            return written.File;
        var file = WriteTempFileAsync();
        _exportFile = (_document.Version, file);
        return file;
    }

    /// <summary>Starts writing the file ahead of a drag; a failure is said when it is used.</summary>
    private void PrepareExportFile()
    {
        try
        {
            _ = ExportFileAsync().ContinueWith(t => ErrorLog.Write("Préparation du glisser", t.Exception!.GetBaseException()),
                TaskContinuationOptions.OnlyOnFaulted);
        }
        catch (Exception ex)
        {
            ErrorLog.Write("Préparation du glisser", ex);
        }
    }

    /// <summary>The image as it leaves the editor, written to a temporary file named like the capture (see <see cref="TempExports"/>).</summary>
    private async Task<string> WriteTempFileAsync()
    {
        var image = _document.Flatten();
        var name = Path.GetFileName(_document.FilePath);
        var settings = AppServices.Settings;
        int jpegQuality = settings.JpegQuality, webpQuality = settings.WebpQuality;
        return await Task.Run(() => TempExports.Write(image, name, jpegQuality, webpQuality));
    }

    /// <summary>Drags the image, annotations included, onto another application as a file.</summary>
    private async Task DragOutAsync(PointerPressedEventArgs press)
    {
        _dragPress = null;
        if (_busy || !TryBeginCommand()) return;
        try
        {
            var writing = ExportFileAsync();
            if (!writing.IsCompleted)
            {
                InfoText.Text = Loc.T("Editor.DragOutPreparing");
                await writing;
                if (_dragReleased)
                {
                    InfoText.Text = Loc.T("Editor.DragOutReady");
                    return;
                }
            }
            var path = await writing;
            if (await StorageProvider.TryGetFileFromPathAsync(path) is not { } file) return;
            var data = new DataTransfer();
            data.Add(DataTransferItem.CreateFile(file));
            // Copy only: the file stays where it is for the other application to read.
            await DragDrop.DoDragDropAsync(press, data, DragDropEffects.Copy);
        }
        catch (Exception ex)
        {
            ErrorLog.Write("Glisser l'image vers une autre application", ex);
            await Dialogs.ShowAsync(this, Loc.T("Editor.CopyFailed", ex.Message), "Snaplume", DialogButtons.Ok, DialogIcon.Error);
        }
        finally
        {
            EndCommand();
        }
    }

    /// <summary>Copies the image as a file (Ctrl+Shift+C): pasted in a file manager or a mail as an attachment.</summary>
    private async Task CopyAsFileAsync()
    {
        if (_busy || !EndPendingEdits() || !TryBeginCommand()) return;
        try
        {
            var path = await ExportFileAsync();
            if (!await App.Instance.Platform.Clipboard.SetFilesAsync(new[] { path }))
            {
                await Dialogs.ShowAsync(this, Loc.T("Editor.CopyError"), "Snaplume", DialogButtons.Ok, DialogIcon.Warning);
                return;
            }
            InfoText.Text = Loc.T("Editor.CopiedAsFile");
        }
        catch (Exception ex)
        {
            ErrorLog.Write("Copie comme fichier", ex);
            await Dialogs.ShowAsync(this, Loc.T("Editor.CopyFailed", ex.Message), "Snaplume", DialogButtons.Ok, DialogIcon.Error);
        }
        finally
        {
            EndCommand();
        }
    }

    private async Task ExportAsync()
    {
        if (_busy || !EndPendingEdits() || !TryBeginCommand()) return;
        try
        {
            var choices = new[]
            {
                new FilePickerFileType(Loc.T("Editor.ImageFormat", "PNG")) { Patterns = new[] { "*.png" } },
                new FilePickerFileType(Loc.T("Editor.ImageFormat", "JPEG")) { Patterns = new[] { "*.jpg", "*.jpeg" } },
                new FilePickerFileType(Loc.T("Editor.ImageFormat", "WebP")) { Patterns = new[] { "*.webp" } },
                new FilePickerFileType(Loc.T("Editor.ImageFormat", "BMP")) { Patterns = new[] { "*.bmp" } },
            };
            var result = await StorageProvider.SaveFilePickerWithResultAsync(new FilePickerSaveOptions
            {
                Title = Loc.T("Editor.ExportTitle"),
                SuggestedFileName = Path.GetFileNameWithoutExtension(_document.FilePath),
                FileTypeChoices = choices,
                DefaultExtension = "png",
                ShowOverwritePrompt = true,
            });
            if (result.File?.TryGetLocalPath() is not { } path) return;

            var extension = Path.GetExtension(path).ToLowerInvariant();
            if (!ExportExtensions.Contains(extension) && extension != ".jpeg")
            {
                // Unsupported extension typed by hand: the format chosen in the list is added.
                int index = Math.Max(0, Array.FindIndex(choices, c => c.Name == result.SelectedFileType?.Name));
                path += ExportExtensions[Math.Clamp(index, 0, ExportExtensions.Length - 1)];
                if (File.Exists(path) && await Dialogs.ShowAsync(this, Loc.T("Editor.ExportOverwrite", Path.GetFileName(path)), "Snaplume",
                        DialogButtons.YesNo, DialogIcon.Warning, DialogResult.No) != DialogResult.Yes)
                    return;
            }
            if (string.Equals(Path.GetFullPath(path), Path.GetFullPath(_document.FilePath), OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal))
            {
                // Overwriting the capture would bypass its editable annotations: that is what Save is for.
                await Dialogs.ShowAsync(this, Loc.T("Editor.ExportSameFile"), "Snaplume", DialogButtons.Ok, DialogIcon.Warning);
                return;
            }
            await ExportToAsync(path);
        }
        catch (Exception ex)
        {
            ErrorLog.Write("Export", ex);
            await Dialogs.ShowAsync(this, Loc.T("Editor.ExportError", ex.Message), "Snaplume", DialogButtons.Ok, DialogIcon.Error);
        }
        finally
        {
            EndCommand();
        }
    }

    /// <summary>
    /// Writes the image as it is now (annotations and effects included) to a file whose extension gives the format:
    /// rendered here, encoded and written in the background.
    /// </summary>
    private async Task ExportToAsync(string path)
    {
        var settings = AppServices.Settings;
        int jpegQuality = settings.JpegQuality, webpQuality = settings.WebpQuality;
        var image = _document.Flatten();
        await Task.Run(() => ImageIO.Save(image, path, jpegQuality, webpQuality));
        InfoText.Text = Loc.T("Editor.Exported", Path.GetFileName(path));
    }

    /// <summary>Prints the image as it is now, annotations and effects included (see <see cref="ShareService.PrintAsync(Window, PixelBuffer, string)"/>).</summary>
    private async Task PrintAsync()
    {
        if (_busy || !EndPendingEdits() || !TryBeginCommand()) return;
        AnnotCanvas.CancelOperation();
        try
        {
            PixelBuffer image;
            try
            {
                // Rendered before the print dialog, even if it is cancelled: the orientation of the page comes from the image.
                image = _document.Flatten();
            }
            catch (Exception ex)
            {
                ErrorLog.Write("Impression", ex);
                await Dialogs.ShowAsync(this, Loc.T("Editor.PrintError", ex.Message), "Snaplume", DialogButtons.Ok, DialogIcon.Error);
                return;
            }
            await ShareService.PrintAsync(this, image, Path.GetFileName(_document.FilePath));
        }
        finally
        {
            EndCommand();
        }
    }

    /// <summary>Sends the capture file by e-mail (see <see cref="ShareService.Email"/>), saved first if the user wants the changes in it.</summary>
    private async Task EmailAsync()
    {
        if (_busy || !EndPendingEdits() || !TryBeginCommand()) return;
        AnnotCanvas.CancelOperation();
        try
        {
            if (_document.IsDirty)
            {
                var answer = await Dialogs.ShowAsync(this, Loc.T("Editor.SaveBeforeEmailQuestion"), "Snaplume",
                    DialogButtons.YesNoCancel, DialogIcon.Question, DialogResult.Yes);
                if (answer == DialogResult.Cancel || (answer == DialogResult.Yes && !await WriteDocumentAsync())) return;
            }
            ShareService.Email(this, new[] { _document.FilePath });
        }
        catch (Exception ex)
        {
            ErrorLog.Write("Envoi par e-mail", ex);
            await Dialogs.ShowAsync(this, Loc.T("Editor.EmailError", ex.Message), "Snaplume", DialogButtons.Ok, DialogIcon.Error);
        }
        finally
        {
            EndCommand();
        }
    }

    /// <summary>Text of the image as it is now, annotations included (recognized in the background by the text window).</summary>
    private void ReadText()
    {
        if (_busy || !EndPendingEdits()) return;
        try
        {
            App.Instance.ShowOcr(_document.Flatten(watermark: false));
        }
        catch (Exception ex)
        {
            ErrorLog.Write("OCR de l'image modifiée", ex);
            _ = Dialogs.ShowAsync(this, Loc.T("Editor.ReadTextError", ex.Message), "Snaplume", DialogButtons.Ok, DialogIcon.Error);
        }
    }

    /// <summary>
    /// Reads the text of the image (OCR) and hides the e-mail addresses, card numbers, IBANs and phone numbers found,
    /// in the current hiding style, as one undoable step. Only a suggestion: the OCR can miss some, the user checks.
    /// </summary>
    private async Task HideSensitiveDataAsync()
    {
        if (_busy || !EndPendingEdits()) return;
        var ocr = AppServices.Platform.Ocr;
        if (ocr.Languages.Count == 0)
        {
            bool windows = AppServices.Platform.Id == "windows";
            await Dialogs.ShowAsync(this, Loc.T(windows ? "Ocr.NoLanguage" : "Ocr.NoLanguageTesseract"), Loc.T("Redact.Title"),
                DialogButtons.Ok, DialogIcon.Information);
            return;
        }
        if (!TryBeginCommand()) return;
        var label = Loc.T("Redact.Auto");
        SetAutoRedactLabel(Loc.T("Redact.Searching"));
        try
        {
            var image = _document.BaseImage;
            var words = await ocr.RecognizeWordsAsync(image.Pixels, AppServices.Settings.OcrLanguage);
            SetAutoRedactLabel(label);
            // The image may have changed meanwhile (undo is still possible during the reading).
            if (!ReferenceEquals(image, _document.BaseImage))
            {
                await Dialogs.ShowAsync(this, Loc.T("Redact.ImageChanged"), Loc.T("Redact.Title"), DialogButtons.Ok, DialogIcon.Information);
                return;
            }
            var matches = SensitiveDataDetector.Find(words);
            var areas = SensitiveDataDetector.Suggest(matches, image.Width, image.Height, _document.Annotations, AnnotCanvas.CurrentStyle);
            if (areas.Count == 0)
            {
                await Dialogs.ShowAsync(this, Loc.T(matches.Count == 0 ? "Redact.NothingFound" : "Redact.AlreadyHidden"), Loc.T("Redact.Title"),
                    DialogButtons.Ok, DialogIcon.Information);
                return;
            }
            var before = _document.BeginChange();
            _document.Annotations.AddRange(areas);
            _document.CommitChange(before);
            AnnotCanvas.Select(null);
            await Dialogs.ShowAsync(this, Loc.Plural(areas.Count, "Redact.Found.One", "Redact.Found.Many"), Loc.T("Redact.Title"), DialogButtons.Ok, DialogIcon.Information);
        }
        catch (InvalidOperationException ex)
        {
            // OCR not available, with a message ready to show.
            ErrorLog.Write("Masquage automatique", ex);
            await Dialogs.ShowAsync(this, ex.Message, Loc.T("Redact.Title"), DialogButtons.Ok, DialogIcon.Error);
        }
        catch (Exception ex)
        {
            ErrorLog.Write("Masquage automatique", ex);
            await Dialogs.ShowAsync(this, Loc.T("Ocr.Failed") + "\n" + ex.Message, Loc.T("Redact.Title"), DialogButtons.Ok, DialogIcon.Error);
        }
        finally
        {
            SetAutoRedactLabel(label);
            EndCommand();
        }
    }

    private void SetAutoRedactLabel(string text)
    {
        if (AutoRedactButton.Content is StackPanel { Children: [_, TextBlock label] }) label.Text = text;
    }

    /// <summary>
    /// Asks the new size, then resizes (the resampling in the background, see <see cref="EditorDocument.ResizeAsync"/>),
    /// or changes the size of the canvas around the image (see <see cref="EditorDocument.ExtendCanvas"/>).
    /// </summary>
    private async Task ResizeAsync()
    {
        if (_busy || !EndPendingEdits() || !TryBeginCommand()) return;
        AnnotCanvas.CancelOperation();
        try
        {
            var dialog = new ResizeDialog(_document);
            if (!await dialog.ShowAsync(this)) return;
            if (dialog.ExtendsCanvas)
            {
                // The background chosen is also the one of the handles of the canvas from now on.
                AnnotCanvas.CanvasBackground = dialog.CanvasBackground;
                var image = _document.BaseImage;
                var (left, top, right, bottom) = CanvasSize.Margins(image.Width, image.Height, dialog.NewWidth, dialog.NewHeight, dialog.Anchor);
                try
                {
                    _document.ExtendCanvas(left, top, right, bottom, dialog.CanvasBackground);
                }
                catch (Exception ex)
                {
                    await ShowCanvasErrorAsync(ex);
                    return;
                }
                OnCanvasResized();
                return;
            }
            try
            {
                // False when the size is the same, or when the image changed meanwhile (undo...): nothing to say.
                if (!await _document.ResizeAsync(dialog.NewWidth, dialog.NewHeight)) return;
            }
            catch (Exception ex)
            {
                // Mostly not enough memory for a huge image; the document is left as it was.
                ErrorLog.Write("Redimensionnement", ex);
                await Dialogs.ShowAsync(this, Loc.T("Editor.ResizeError", ex.Message), "Snaplume", DialogButtons.Ok, DialogIcon.Error);
                return;
            }
            ZoomToFit(onlyShrink: true);
            InfoText.Text = Loc.T("Editor.Resized", dialog.NewWidth, dialog.NewHeight);
        }
        finally
        {
            EndCommand();
        }
    }

    /// <summary>
    /// Brightness, contrast, black and white or negative of the image, or of an area dragged first: asked in
    /// <see cref="AdjustDialog"/>, then applied as one undo step.
    /// </summary>
    private async Task AdjustAsync(bool pickArea)
    {
        if (_busy || !EndPendingEdits()) return;
        AnnotCanvas.CancelOperation();
        PixelRect? area = null;
        if (pickArea)
        {
            var hint = ToolHint.Text;
            ToolHint.Text = Loc.T("Adjust.AreaHint");
            AnnotCanvas.Focus();
            try
            {
                area = await AnnotCanvas.PickAreaAsync();
            }
            finally
            {
                ToolHint.Text = hint;
            }
            if (area == null) return;
        }
        if (!TryBeginCommand()) return;
        ImageAdjustment? adjustment;
        try
        {
            adjustment = await new AdjustDialog(_document, area).ShowAsync(this);
        }
        finally
        {
            EndCommand();
        }
        if (adjustment != null) await ApplyAdjustmentAsync(adjustment, area, null);
    }

    /// <summary>Applies an adjustment of the colors (in the background), as one undo step.</summary>
    private async Task ApplyAdjustmentAsync(ImageAdjustment adjustment, PixelRect? area, MenuItem? item)
    {
        if (_busy || !EndPendingEdits() || !TryBeginCommand()) return;
        AnnotCanvas.CancelOperation();
        try
        {
            // False when the image changed meanwhile (undo...): nothing to say.
            if (await _document.AdjustAsync(adjustment, area))
                InfoText.Text = item?.Header as string ?? Loc.T("Adjust.Done");
        }
        catch (Exception ex)
        {
            // Mostly not enough memory for a huge image; the document is left as it was.
            ErrorLog.Write("Réglages de l'image", ex);
            await Dialogs.ShowAsync(this, Loc.T("Editor.ChangeError", ex.Message), "Snaplume", DialogButtons.Ok, DialogIcon.Error);
        }
        finally
        {
            EndCommand();
        }
    }

    /// <summary>Turns or mirrors the image (one undo step, see <see cref="EditorDocument.Rotate"/>).</summary>
    private void Transform(Action change, MenuItem item)
    {
        if (_busy || !EndPendingEdits() || !TryBeginCommand()) return;
        AnnotCanvas.CancelOperation();
        try
        {
            change();
            ZoomToFit(onlyShrink: true);
            InfoText.Text = $"{item.Header} — {_document.BaseImage.Width} × {_document.BaseImage.Height} px";
        }
        catch (Exception ex)
        {
            // Mostly not enough memory for a huge image; the document is left as it was.
            ErrorLog.Write("Rotation de l'image", ex);
            _ = Dialogs.ShowAsync(this, Loc.T("Editor.ChangeError", ex.Message), "Snaplume", DialogButtons.Ok, DialogIcon.Error);
        }
        finally
        {
            EndCommand();
        }
    }

    /// <summary>The canvas got a new size (handles or dialog): all of it shown again if it no longer fits.</summary>
    private void OnCanvasResized()
    {
        ZoomToFit(onlyShrink: true);
        InfoText.Text = Loc.T("Canvas.Resized", _document.BaseImage.Width, _document.BaseImage.Height);
    }

    private Task ShowCanvasErrorAsync(Exception ex)
    {
        ErrorLog.Write("Taille de la zone de dessin", ex);
        return Dialogs.ShowAsync(this, Loc.T("Canvas.Error", ex.Message), "Snaplume", DialogButtons.Ok, DialogIcon.Error);
    }

    private void Undo()
    {
        ApplyPendingSlider();
        EndTextEdit();
        // During a drawing or a drag, undo only cancels it; an image being inserted goes away, like in Paint.
        if (AnnotCanvas.CancelOperation()) return;
        if (AnnotCanvas.HasFloatingImage)
        {
            AnnotCanvas.CancelFloatingImage();
            return;
        }
        _document.Undo();
    }

    private void Redo()
    {
        ApplyPendingSlider();
        EndTextEdit();
        AnnotCanvas.CancelOperation();
        // Placing the image would end the history that can be redone.
        if (AnnotCanvas.HasFloatingImage) return;
        _document.Redo();
    }

    private void DeleteSelected()
    {
        EndTextEdit();
        if (AnnotCanvas.HasFloatingImage && !AnnotCanvas.IsDragging)
        {
            AnnotCanvas.CancelFloatingImage();
            return;
        }
        if (AnnotCanvas.IsDragging || AnnotCanvas.Selection is not { Count: > 0 } selection) return;
        var removed = selection.ToList();
        var before = _document.BeginChange();
        foreach (var annotation in removed) _document.Annotations.Remove(annotation);
        // The later steps move down (1, 2, 4 would be left): the same undo step.
        StepNumbering.CloseGaps(_document.Annotations, removed);
        _document.CommitChange(before);
    }

    /// <summary>Ctrl+X: the selection copied, then deleted.</summary>
    private async Task CutAnnotationsAsync()
    {
        if (AnnotCanvas.IsDragging || AnnotCanvas.HasFloatingImage || AnnotCanvas.Selection.Count == 0) return;
        await CopyAnnotationAsync();
        DeleteSelected();
    }

    /// <summary>Numbers the steps 1, 2, 3… again in their order, as one undo step.</summary>
    private void RenumberSteps()
    {
        EndTextEdit();
        if (AnnotCanvas.IsDragging) return;
        var before = _document.BeginChange();
        if (StepNumbering.Renumber(_document.Annotations)) _document.CommitChange(before);
    }

    /// <summary>
    /// Annotations copied with Ctrl+C, for Ctrl+V in this editor or another one (clones, never drawn). The system
    /// clipboard gets their JSON as text at the same time, so an image copied afterwards anywhere wins on Ctrl+V.
    /// </summary>
    private static List<Annotation>? s_copiedAnnotations;
    /// <summary>How many times the copied annotations were pasted: each paste is a bit further away.</summary>
    private static int s_pasteCount;
    /// <summary>Offset of a duplicate or a paste from its original, in image pixels.</summary>
    private const double CopyOffset = 16;

    /// <summary>The style taken with Copy style (Ctrl+Alt+C), for the session, and the kind it came from.</summary>
    private static (DrawingStyle Style, EditorTool Kind)? s_copiedStyle;

    /// <summary>Takes the style of the annotation clicked last (for Paste style).</summary>
    public void CopyStyle()
    {
        EndTextEdit();
        if (AnnotCanvas.Selected is not { } source || DrawingStyle.From(source, AnnotCanvas.CurrentStyle) is not { } style) return;
        s_copiedStyle = (style, source.Kind);
        InfoText.Text = Loc.T("Editor.StyleCopied");
    }

    /// <summary>Gives the selected annotations the copied style, what makes sense for each (one undo step).</summary>
    public void PasteStyle()
    {
        EndTextEdit();
        if (s_copiedStyle is not { } copied || AnnotCanvas.Selection.Count == 0 || AnnotCanvas.IsDragging) return;
        var current = AnnotCanvas.CurrentStyle;
        var area = AnnotCanvas.ImageArea;
        DrawingStyle? Pasted(Annotation a) => DrawingStyle.From(a, current) is { } own
            && DrawingStyle.Transfer(own, a.Kind, copied.Style, copied.Kind) is var pasted && pasted != own ? pasted : null;
        if (!AnnotCanvas.Selection.Any(a => Pasted(a) != null)) return;
        AnnotCanvas.ApplyToSelection(a => Pasted(a)?.ApplyTo(a, area));
        UpdateContext();
    }

    private async Task CopyAnnotationAsync()
    {
        EndTextEdit();
        if (AnnotCanvas.Selection is not { Count: > 0 } selection) return;
        s_copiedAnnotations = selection.Select(a => a.Clone()).ToList();
        s_pasteCount = 0;
        InfoText.Text = selection.Count == 1 ? Loc.T("Editor.AnnotationCopied") : Loc.T("Editor.AnnotationsCopied", selection.Count);
        try
        {
            if (AppServices.HasPlatform)
                await AppServices.Platform.Clipboard.SetTextAsync(selection.Count == 1
                    ? JsonSerializer.Serialize<Annotation>(selection[0], AnnotationJson.Options)
                    : JsonSerializer.Serialize<List<Annotation>>(selection.ToList(), AnnotationJson.Options));
        }
        catch (Exception ex)
        {
            // Pasting in Snaplume works without it; only an image copied before could win on Ctrl+V.
            ErrorLog.Write("Copie d'une annotation", ex);
        }
    }

    /// <summary>Ctrl+V: an image of the clipboard when there is one, else the annotations copied in Snaplume.</summary>
    private async Task PasteAsync()
    {
        if (s_copiedAnnotations == null)
        {
            await PasteImageAsync();
            return;
        }
        PixelBuffer? image = null;
        try
        {
            if (AppServices.HasPlatform) image = await AppServices.Platform.Clipboard.GetImageAsync();
        }
        catch (Exception ex)
        {
            ErrorLog.Write("Collage d'une image", ex);
        }
        if (image != null)
        {
            await InsertImageAsync(image);
            return;
        }
        PasteAnnotations();
    }

    private void PasteAnnotations()
    {
        if (s_copiedAnnotations is not { Count: > 0 } copied || !EndPendingEdits()) return;
        AnnotCanvas.CancelOperation();
        s_pasteCount++;
        var before = _document.BeginChange();
        var pasted = Offset(copied.Select(a => a.Clone()).ToList(), s_pasteCount);
        _document.Annotations.AddRange(pasted);
        _document.CommitChange(before);
        AnnotCanvas.SelectMany(pasted);
        InfoText.Text = Loc.T("Editor.AnnotationPasted");
    }

    /// <summary>Ctrl+D: a copy of the selected annotation, a bit further, selected.</summary>
    private void DuplicateSelected()
    {
        EndTextEdit();
        if (AnnotCanvas.IsDragging || AnnotCanvas.HasFloatingImage || AnnotCanvas.Selection is not { Count: > 0 } selection) return;
        var copies = Offset(selection.Select(a => a.Clone()).ToList(), 1);
        var before = _document.BeginChange();
        _document.Annotations.AddRange(copies);
        _document.CommitChange(before);
        AnnotCanvas.SelectMany(copies);
    }

    /// <summary>
    /// Moves a copy <paramref name="times"/> × <see cref="CopyOffset"/> down and right, or up and left when that would
    /// take it out of the image, so it is seen next to its original.
    /// </summary>
    private List<Annotation> Offset(List<Annotation> annotations, int times)
    {
        if (annotations.Count == 0) return annotations;
        // Together: the copies keep their places relative to each other.
        var offset = new Vector(CopyOffset, CopyOffset) * times;
        var bounds = annotations.Select(a => a.GetBounds()).Aggregate((a, b) => Rects.Union(a, b));
        var image = new Rect(0, 0, _document.BaseImage.Width, _document.BaseImage.Height);
        if (!image.Contains(bounds.BottomRight + offset)) offset = -offset;
        if (!image.Contains(bounds.TopLeft + offset)) offset = default;
        foreach (var annotation in annotations) annotation.Translate(offset);
        return annotations;
    }

    /// <summary>Ctrl+Shift+Up / Down: the selected annotation drawn above all the others, or below them.</summary>
    private void MoveSelectedToEdge(bool front)
    {
        EndTextEdit();
        if (AnnotCanvas.IsDragging || AnnotCanvas.Selection is not { Count: > 0 } selection) return;
        var annotations = _document.Annotations;
        var moved = selection.ToList();
        // Already there: nothing to record.
        var rest = annotations.Where(a => !moved.Contains(a)).ToList();
        var reordered = front ? rest.Concat(moved).ToList() : moved.Concat(rest).ToList();
        if (reordered.SequenceEqual(annotations)) return;
        var primary = AnnotCanvas.Selected;
        var before = _document.BeginChange();
        annotations.Clear();
        annotations.AddRange(reordered);
        _document.CommitChange(before);
        AnnotCanvas.SelectMany(moved.Where(a => !ReferenceEquals(a, primary)).Concat(primary is null ? [] : [primary]));
    }

    /// <summary>
    /// Right click on an annotation: selects it and offers what the shortcuts do; anywhere on the image: "Copy as" and
    /// "Open with".
    /// </summary>
    private void OnCanvasContextRequested(object? sender, ContextRequestedEventArgs e)
    {
        if (_busy || _textEditor != null || AnnotCanvas.IsDragging || AnnotCanvas.HasFloatingImage) return;
        // A right click on one of several selected keeps them all.
        if (e.TryGetPosition(AnnotCanvas, out var p) && AnnotCanvas.AnnotationAt(p) is { } hit && !AnnotCanvas.IsSelected(hit)) AnnotCanvas.Select(hit);
        // Steps out of sequence: they can be numbered again from anywhere on the image.
        bool renumber = StepNumbering.NeedsRenumber(_document.Annotations);
        e.Handled = true;
        MenuItem Item(string key, string? gesture, Action action, bool enabled = true)
        {
            var item = new MenuItem { Header = Loc.T(key), InputGesture = gesture == null ? null : KeyGesture.Parse(gesture), IsEnabled = enabled };
            item.Click += (_, _) => action();
            return item;
        }
        var items = new List<Control>();
        if (AnnotCanvas.Selected is { } selected)
        {
            items.AddRange(
            [
                Item("Editor.Duplicate", "Ctrl+D", DuplicateSelected),
                Item("Editor.CopyAnnotation", "Ctrl+C", () => _ = CopyAnnotationAsync()),
                Item("Editor.CutAnnotation", "Ctrl+X", () => _ = CutAnnotationsAsync()),
                new Separator(),
                Item("Editor.CopyStyle", "Ctrl+Alt+C", CopyStyle),
                Item("Editor.PasteStyle", "Ctrl+Alt+V", PasteStyle, enabled: s_copiedStyle != null),
                new Separator(),
                Item("Editor.BringToFront", "Ctrl+Shift+Up", () => MoveSelectedToEdge(front: true)),
                Item("Editor.SendToBack", "Ctrl+Shift+Down", () => MoveSelectedToEdge(front: false)),
            ]);
            if (AnnotCanvas.IsMultiSelection)
            {
                var align = new MenuItem { Header = Loc.T("Editor.Arrange.Align") };
                align.ItemsSource = new[]
                {
                    (AlignKind.Left, "Editor.Arrange.Align.Left"), (AlignKind.Center, "Editor.Arrange.Align.Center"), (AlignKind.Right, "Editor.Arrange.Align.Right"),
                    (AlignKind.Top, "Editor.Arrange.Align.Top"), (AlignKind.Middle, "Editor.Arrange.Align.Middle"), (AlignKind.Bottom, "Editor.Arrange.Align.Bottom"),
                }.Select(a => Item(a.Item2, null, () => AnnotCanvas.AlignSelection(a.Item1))).ToList();
                items.Add(new Separator());
                items.Add(align);
                if (AnnotCanvas.Selection.Count >= 3)
                {
                    items.Add(new MenuItem
                    {
                        Header = Loc.T("Editor.Arrange.Distribute"),
                        ItemsSource = new[]
                        {
                            Item("Editor.Arrange.Distribute.Horizontally", null, () => AnnotCanvas.DistributeSelection(horizontally: true)),
                            Item("Editor.Arrange.Distribute.Vertically", null, () => AnnotCanvas.DistributeSelection(horizontally: false)),
                        },
                    });
                }
            }
            if (selected is LineAnnotation { Control: not null } && !AnnotCanvas.IsMultiSelection)
                items.Add(Item("Editor.Straighten", null, () => AnnotCanvas.ApplyToSelection(a => ((LineAnnotation)a).Control = null)));
            items.Add(new Separator());
            items.Add(Item("Editor.Delete", "Delete", DeleteSelected));
        }
        if (renumber)
        {
            if (items.Count > 0) items.Add(new Separator());
            items.Add(Item("Editor.RenumberSteps", null, RenumberSteps));
        }
        // The capture itself: copied as a text, opened in another program.
        if (items.Count > 0) items.Add(new Separator());
        items.AddRange(ShareItems());
        var menu = new ContextMenu { ItemsSource = items };
        menu.Open(AnnotCanvas);
    }

    private void Nudge(Vector offset)
    {
        EndTextEdit();
        if (AnnotCanvas.HasFloatingImage)
        {
            AnnotCanvas.NudgeFloatingImage(offset);
            return;
        }
        if (AnnotCanvas.IsDragging || AnnotCanvas.Selected is not { } selected) return;
        bool sameStep = ReferenceEquals(selected, _nudged) && _document.Version == _nudgeVersion;
        var before = sameStep ? null : _document.BeginChange();
        foreach (var annotation in AnnotCanvas.Selection) annotation.Translate(offset);
        if (before == null) _document.AmendLastChange();
        else _document.CommitChange(before);
        _nudged = selected;
        _nudgeVersion = _document.Version;
    }

    /// <summary>The keyboard shortcuts of the editor, seen before the focused control (tunnel).</summary>
    private void OnPreviewKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Handled) return;
        // Taking a color from the image: Escape cancels, the other keys wait.
        if (AnnotCanvas.IsPicking)
        {
            e.Handled = true;
            if (e.Key == Key.Escape) AnnotCanvas.CancelPointPick();
            return;
        }
        var key = e.Key;
        var modifiers = e.KeyModifiers & ~KeyModifiers.Meta;

        // Saving works even while a text is being typed (the edit is validated first).
        if (key == Key.S && (modifiers == KeyModifiers.Control || modifiers == (KeyModifiers.Control | KeyModifiers.Shift)))
        {
            e.Handled = true;
            bool typing = _textEditor != null;
            if (modifiers == KeyModifiers.Control) _ = SaveAsync();
            else _ = ExportAsync();
            if (typing) AnnotCanvas.Focus();
            return;
        }
        if (_textEditor != null) return;
        // F6: from the image to the toolbars and back (the toolbar buttons take the focus from the keyboard only).
        if (key == Key.F6 && modifiers is KeyModifiers.None or KeyModifiers.Shift)
        {
            e.Handled = true;
            ToggleToolbarFocus();
            return;
        }
        if (e.Source is TextBox) return;
        // Tab on the image: the next annotation (Shift+Tab, the previous one), not the next control.
        if (key == Key.Tab && modifiers is KeyModifiers.None or KeyModifiers.Shift && e.Source == AnnotCanvas)
        {
            EndPendingEdits();
            if (AnnotCanvas.SelectNext(backwards: modifiers == KeyModifiers.Shift))
            {
                if (AnnotCanvas.Tool != EditorTool.Select) SelectTool(EditorTool.Select);
                e.Handled = true;
            }
            return;
        }

        if (modifiers == KeyModifiers.Control)
        {
            switch (key)
            {
                case Key.Z: Undo(); break;
                case Key.Y: Redo(); break;
                case Key.C when AnnotCanvas.Selected != null && !AnnotCanvas.HasFloatingImage: _ = CopyAnnotationAsync(); break;
                case Key.X when AnnotCanvas.Selected != null && !AnnotCanvas.HasFloatingImage: _ = CutAnnotationsAsync(); break;
                case Key.A when !AnnotCanvas.HasFloatingImage && _document.Annotations.Count > 0:
                    if (AnnotCanvas.Tool != EditorTool.Select) SelectTool(EditorTool.Select);
                    AnnotCanvas.SelectAll();
                    break;
                case Key.C: _ = CopyAsync(); break;
                case Key.V: _ = PasteAsync(); break;
                case Key.D: DuplicateSelected(); break;
                case Key.R: _ = ResizeAsync(); break;
                case Key.P: _ = PrintAsync(); break;
                case Key.D0 or Key.NumPad0: SetZoom(1); break;
                case Key.OemPlus or Key.Add: SetZoom(_zoom * 1.25); break;
                case Key.OemMinus or Key.Subtract: SetZoom(_zoom / 1.25); break;
                default: return;
            }
            e.Handled = true;
            return;
        }
        if (modifiers == (KeyModifiers.Control | KeyModifiers.Alt) && key is Key.C or Key.V && !AnnotCanvas.HasFloatingImage
            && AnnotCanvas.Selected != null)
        {
            if (key == Key.C) CopyStyle();
            else PasteStyle();
            e.Handled = true;
            return;
        }
        if (modifiers == (KeyModifiers.Control | KeyModifiers.Shift))
        {
            switch (key)
            {
                case Key.Z: Redo(); break;
                case Key.C: _ = CopyAsFileAsync(); break;
                case Key.X: _ = TrimEdgesAsync(); break;
                case Key.Up or Key.PageUp: MoveSelectedToEdge(front: true); break;
                case Key.Down or Key.PageDown: MoveSelectedToEdge(front: false); break;
                default: return;
            }
            e.Handled = true;
            return;
        }
        if (modifiers != KeyModifiers.None && modifiers != KeyModifiers.Shift) return;

        double step = modifiers == KeyModifiers.Shift ? 10 : 1;
        bool inCombo = e.Source is ComboBox or ComboBoxItem || (e.Source as Visual)?.FindAncestorOfType<ComboBox>() != null;
        bool canNudge = !inCombo && (AnnotCanvas.Selected != null || AnnotCanvas.HasFloatingImage);
        switch (key)
        {
            case Key.Delete or Key.Back: DeleteSelected(); break;
            case Key.Enter when AnnotCanvas.HasFloatingImage && !inCombo: AnnotCanvas.CommitFloatingImage(); break;
            case Key.Escape:
                if (PresetPopup.IsOpen)
                {
                    PresetPopup.IsOpen = false;
                    break;
                }
                if (EffectsPopup.IsOpen)
                {
                    EffectsPopup.IsOpen = false;
                    break;
                }
                if (BordersPopup.IsOpen)
                {
                    BordersPopup.IsOpen = false;
                    break;
                }
                if (AnnotCanvas.CancelOperation()) break;
                if (AnnotCanvas.HasFloatingImage) AnnotCanvas.CancelFloatingImage();
                else if (AnnotCanvas.Selected != null) AnnotCanvas.Select(null);
                else SelectTool(EditorTool.Select);
                break;
            case Key.Left when canNudge: Nudge(new Vector(-step, 0)); break;
            case Key.Right when canNudge: Nudge(new Vector(step, 0)); break;
            case Key.Up when canNudge: Nudge(new Vector(0, -step)); break;
            case Key.Down when canNudge: Nudge(new Vector(0, step)); break;
            default:
                if (modifiers != KeyModifiers.None || inCombo || !ToolKeys.TryGetValue(key, out var tool)) return;
                SelectTool(tool);
                break;
        }
        e.Handled = true;
    }

    // ---- Zoom ----

    private void ApplyZoom()
    {
        double dpi = RenderScaling > 0 ? RenderScaling : 1;
        double scale = _zoom / dpi; // 100 % = one image pixel per physical pixel
        ZoomHost.LayoutTransform = new ScaleTransform(scale, scale);
        AnnotCanvas.ViewScale = scale;
        AnnotCanvas.Interpolation = _zoom >= 2 ? BitmapInterpolationMode.None : BitmapInterpolationMode.HighQuality;
        ZoomText.Text = _zoom.ToString("P0", Loc.Culture);
    }

    private void SetZoom(double zoom)
    {
        _zoom = Math.Clamp(zoom, 0.05, 16);
        ApplyZoom();
    }

    private void ZoomToFit(bool onlyShrink)
    {
        double dpi = RenderScaling > 0 ? RenderScaling : 1;
        // The whole result, margins of the effects included.
        var size = _document.OutputSize;
        double availableWidth = Math.Max(50, Scroller.Bounds.Width - 72);
        double availableHeight = Math.Max(50, Scroller.Bounds.Height - 72);
        double fit = Math.Min(availableWidth * dpi / size.Width, availableHeight * dpi / size.Height);
        SetZoom(onlyShrink ? Math.Min(1, fit) : fit);
    }

    private void OnScrollerWheel(object? sender, PointerWheelEventArgs e)
    {
        if ((e.KeyModifiers & ~KeyModifiers.Meta) != KeyModifiers.Control || e.Delta.Y == 0) return;
        SetZoom(_zoom * (e.Delta.Y > 0 ? 1.25 : 0.8));
        e.Handled = true;
    }

    // ---- Closing ----

    /// <summary>
    /// Message boxes cannot block here as in WPF: when there are unsaved changes, the close is cancelled, the question
    /// asked, then the window closed again (or left open).
    /// </summary>
    protected override void OnClosing(WindowClosingEventArgs e)
    {
        if (_closeConfirmed)
        {
            base.OnClosing(e);
            return;
        }
        // An image still being placed becomes a change to save (or to discard) like the others.
        if (_closeAsking || !EndPendingEdits())
        {
            e.Cancel = true;
            return;
        }
        if (_busy)
        {
            // A save (or another command) is running: the window closes once it is over, asking first if needed.
            _closePending = true;
            e.Cancel = true;
            return;
        }
        if (!_document.IsDirty)
        {
            base.OnClosing(e);
            return;
        }
        e.Cancel = true;
        _ = AskThenCloseAsync();
    }

    /// <summary>The user kept the window open when asked about the unsaved changes (or saving them failed).</summary>
    public event Action? CloseCancelled;

    private async Task AskThenCloseAsync()
    {
        bool cancelled = false;
        _closeAsking = true;
        // No other command meanwhile: the save below must be the last one.
        SetBusy(true);
        try
        {
            var answer = await Dialogs.ShowAsync(this, Loc.T("Editor.SaveChangesQuestion"), "Snaplume",
                DialogButtons.YesNoCancel, DialogIcon.Question, DialogResult.Yes);
            cancelled = answer == DialogResult.Cancel || (answer == DialogResult.Yes && !await WriteDocumentAsync());
        }
        finally
        {
            _closeAsking = false;
            SetBusy(false);
        }
        if (cancelled)
        {
            CloseCancelled?.Invoke();
            return;
        }
        _closeConfirmed = true;
        Close();
    }

    protected override void OnClosed(EventArgs e)
    {
        base.OnClosed(e);
        ClearBorderTiles();
    }
}
