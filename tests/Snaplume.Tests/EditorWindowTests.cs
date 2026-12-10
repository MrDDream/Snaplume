using System.Reflection;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.LogicalTree;
using Avalonia.Markup.Xaml.Styling;
using Avalonia.Media;
using Avalonia.Styling;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Snaplume.Core;
using Snaplume.Editor;
using Snaplume.Imaging;
using static Snaplume.Tests.TestImages;

namespace Snaplume.Tests;

/// <summary>
/// The editor window opened without a screen (Avalonia headless, Skia): layout, drawing with the mouse, keyboard
/// shortcuts, insertion and the close confirmation. The input goes to the headless window, never to the desktop.
/// </summary>
[Collection(ApplicationState.Name)]
public class EditorWindowTests
{
    private static (EditorWindow Window, AnnotationCanvas Canvas, TempFolder Folder) Open(int width = 400, int height = 260)
    {
        var folder = new TempFolder();
        var path = folder.File("capture.png");
        ImageIO.Save(Solid(width, height, Color.FromRgb(0xDD, 0xE6, 0xF0)), path);
        var window = new EditorWindow(path) { Width = 1240, Height = 820 };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        var canvas = window.FindControl<AnnotationCanvas>("AnnotCanvas")!;
        return (window, canvas, folder);
    }

    /// <summary>A point of the image, in the coordinates of the window.</summary>
    private static Point OnWindow(EditorWindow window, AnnotationCanvas canvas, double x, double y) =>
        canvas.TranslatePoint(new Point(x, y), window) ?? throw new InvalidOperationException("Canvas not laid out");

    [AvaloniaFact]
    public void Rotate_menu_turns_the_image_and_its_annotations()
    {
        var (window, canvas, folder) = Open(400, 260);
        using (folder)
        {
            var document = canvas.Document!;
            document.Annotations.Add(new RectangleAnnotation { Start = new(20, 30), End = new(120, 90) });
            var button = window.FindControl<Button>("RotateButton")!;
            button.Flyout!.ShowAt(button);
            Dispatcher.UIThread.RunJobs();
            // Kept with the test results to look at the layout; never committed.
            ImageIO.Save(AvaloniaImages.ToPixelBuffer(window.CaptureRenderedFrame()!), Path.Combine(AppContext.BaseDirectory, "editor-rotate-menu.png"));
            button.Flyout.Hide();

            window.FindControl<MenuItem>("RotateRightItem")!.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
            Dispatcher.UIThread.RunJobs();
            Assert.Equal((260, 400), (document.BaseImage.Width, document.BaseImage.Height));
            Assert.Equal(260, canvas.Bounds.Width);
            Assert.Equal(new Point(230, 20), ((RectangleAnnotation)document.Annotations[0]).Start);
            window.UpdateLayout();
            Dispatcher.UIThread.RunJobs();
            // The backdrop (and the white page under it) follows the new size, without effects too.
            Assert.Equal(new Size(260, 400), window.FindControl<EffectsBackdrop>("Backdrop")!.Bounds.Size);
            ImageIO.Save(AvaloniaImages.ToPixelBuffer(window.CaptureRenderedFrame()!), Path.Combine(AppContext.BaseDirectory, "editor-rotated.png"));

            window.FindControl<MenuItem>("FlipVerticalItem")!.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
            Dispatcher.UIThread.RunJobs();
            Assert.Equal(new Point(230, 380), ((RectangleAnnotation)document.Annotations[0]).Start);
            window.Close();
        }
    }

    [AvaloniaFact]
    public void Annotations_are_duplicated_copied_pasted_and_reordered()
    {
        var (window, canvas, folder) = Open(400, 260);
        using (folder)
        {
            var document = canvas.Document!;
            var box = new RectangleAnnotation { Start = new(20, 30), End = new(120, 90) };
            var line = new LineAnnotation { Start = new(200, 20), End = new(300, 80) };
            document.Annotations.Add(box);
            document.Annotations.Add(line);
            canvas.Select(box);

            // Ctrl+D: a copy a bit further, selected, one undo step.
            window.KeyPress(Key.D, RawInputModifiers.Control, PhysicalKey.D, "d");
            Dispatcher.UIThread.RunJobs();
            Assert.Equal(3, document.Annotations.Count);
            var copy = Assert.IsType<RectangleAnnotation>(document.Annotations[2]);
            Assert.NotSame(box, copy);
            Assert.Equal(new Point(36, 46), copy.Start);
            Assert.Same(copy, canvas.Selected);
            window.KeyPress(Key.Z, RawInputModifiers.Control, PhysicalKey.Z, "z");
            Dispatcher.UIThread.RunJobs();
            Assert.Equal(2, document.Annotations.Count);

            // Ctrl+Shift+Down / Up: below all the others, then above.
            var first = document.Annotations[0];
            canvas.Select(document.Annotations[1]);
            window.KeyPress(Key.Down, RawInputModifiers.Control | RawInputModifiers.Shift, PhysicalKey.ArrowDown, null);
            Dispatcher.UIThread.RunJobs();
            Assert.IsType<LineAnnotation>(document.Annotations[0]);
            Assert.Same(first, document.Annotations[1]);
            window.KeyPress(Key.Up, RawInputModifiers.Control | RawInputModifiers.Shift, PhysicalKey.ArrowUp, null);
            Dispatcher.UIThread.RunJobs();
            Assert.IsType<LineAnnotation>(document.Annotations[1]);

            // Ctrl+C on a selected annotation, Ctrl+V without an image: the annotation, twice further.
            canvas.Select(document.Annotations[1]);
            window.KeyPress(Key.C, RawInputModifiers.Control, PhysicalKey.C, "c");
            Dispatcher.UIThread.RunJobs();
            window.KeyPress(Key.V, RawInputModifiers.Control, PhysicalKey.V, "v");
            Dispatcher.UIThread.RunJobs();
            window.KeyPress(Key.V, RawInputModifiers.Control, PhysicalKey.V, "v");
            Dispatcher.UIThread.RunJobs();
            Assert.Equal(4, document.Annotations.Count);
            Assert.Equal(new Point(216, 36), ((LineAnnotation)document.Annotations[2]).Start);
            Assert.Equal(new Point(232, 52), ((LineAnnotation)document.Annotations[3]).Start);
            window.Close();
        }
    }

    [AvaloniaFact]
    public void Several_annotations_are_selected_moved_and_changed_together()
    {
        var (window, canvas, folder) = Open(400, 260);
        using (folder)
        {
            var document = canvas.Document!;
            var box = new RectangleAnnotation { Start = new(20, 30), End = new(80, 70), Thickness = 2 };
            var line = new LineAnnotation { Start = new(120, 40), End = new(180, 60), Thickness = 2 };
            var far = new RectangleAnnotation { Start = new(300, 180), End = new(360, 230), Thickness = 2 };
            document.Annotations.AddRange([box, line, far]);
            canvas.Tool = EditorTool.Select;
            Dispatcher.UIThread.RunJobs();

            // A frame dragged over the empty image takes what it touches.
            window.MouseDown(OnWindow(window, canvas, 10, 10), MouseButton.Left);
            window.MouseMove(OnWindow(window, canvas, 100, 50));
            window.MouseMove(OnWindow(window, canvas, 200, 90));
            window.MouseUp(OnWindow(window, canvas, 200, 90), MouseButton.Left);
            Dispatcher.UIThread.RunJobs();
            Assert.Equal([box, line], canvas.Selection);
            Assert.True(canvas.IsMultiSelection);

            // Shift+click adds or removes one.
            window.MouseDown(OnWindow(window, canvas, 300, 205), MouseButton.Left, RawInputModifiers.Shift);
            window.MouseUp(OnWindow(window, canvas, 300, 205), MouseButton.Left, RawInputModifiers.Shift);
            Assert.Equal([box, line, far], canvas.Selection);
            window.MouseDown(OnWindow(window, canvas, 300, 205), MouseButton.Left, RawInputModifiers.Shift);
            window.MouseUp(OnWindow(window, canvas, 300, 205), MouseButton.Left, RawInputModifiers.Shift);
            Assert.Equal([box, line], canvas.Selection);

            // Dragged together, then one undo puts both back.
            int undo = document.UndoCount;
            window.MouseDown(OnWindow(window, canvas, 20, 50), MouseButton.Left);
            window.MouseMove(OnWindow(window, canvas, 40, 60));
            window.MouseMove(OnWindow(window, canvas, 60, 70));
            window.MouseUp(OnWindow(window, canvas, 60, 70), MouseButton.Left);
            Dispatcher.UIThread.RunJobs();
            Assert.Equal(undo + 1, document.UndoCount);
            Assert.Equal(new Point(60, 50), ((RectangleAnnotation)document.Annotations[0]).Start);
            Assert.Equal(new Point(160, 60), ((LineAnnotation)document.Annotations[1]).Start);
            Assert.Equal(2, canvas.Selection.Count);
            window.KeyPress(Key.Z, RawInputModifiers.Control, PhysicalKey.Z, "z");
            Dispatcher.UIThread.RunJobs();
            Assert.Equal(new Point(20, 30), ((RectangleAnnotation)document.Annotations[0]).Start);
            Assert.Equal(new Point(120, 40), ((LineAnnotation)document.Annotations[1]).Start);

            // The thickness chosen applies to each, in one step.
            canvas.SelectMany([document.Annotations[0], document.Annotations[1]]);
            Dispatcher.UIThread.RunJobs();
            undo = document.UndoCount;
            window.FindControl<ComboBox>("ThicknessBox")!.SelectedIndex = 5;
            Dispatcher.UIThread.RunJobs();
            Assert.Equal(undo + 1, document.UndoCount);
            Assert.Equal(8, ((RectangleAnnotation)document.Annotations[0]).Thickness);
            Assert.Equal(8, ((LineAnnotation)document.Annotations[1]).Thickness);
            Assert.Equal(2, ((RectangleAnnotation)document.Annotations[2]).Thickness);

            // Arrows move all of them; Delete removes all of them.
            window.KeyPress(Key.Right, RawInputModifiers.None, PhysicalKey.ArrowRight, null);
            Dispatcher.UIThread.RunJobs();
            Assert.Equal(21, ((RectangleAnnotation)document.Annotations[0]).Start.X);
            Assert.Equal(121, ((LineAnnotation)document.Annotations[1]).Start.X);
            window.KeyPress(Key.Delete, RawInputModifiers.None, PhysicalKey.Delete, null);
            Dispatcher.UIThread.RunJobs();
            Assert.Single(document.Annotations);
            Assert.Empty(canvas.Selection);
            ForceClose(window);
        }
    }

    [AvaloniaFact]
    public void A_moved_annotation_sticks_to_another_and_a_group_is_lined_up()
    {
        var (window, canvas, folder) = Open(400, 260);
        using (folder)
        {
            var document = canvas.Document!;
            var fixedBox = new RectangleAnnotation { Start = new(240, 40), End = new(300, 100), Thickness = 2 };
            var moving = new RectangleAnnotation { Start = new(40, 160), End = new(80, 200), Thickness = 2 };
            document.Annotations.AddRange([fixedBox, moving]);
            canvas.Tool = EditorTool.Select;
            Dispatcher.UIThread.RunJobs();
            double scale = canvas.ViewScale;

            // Dragged so that its left edge lands 3 screen pixels from the other one's: it sticks.
            var start = OnWindow(window, canvas, 40, 170);
            double dx = fixedBox.GetBounds().Left - moving.GetBounds().Left + 3 / scale;
            window.MouseDown(start, MouseButton.Left);
            window.MouseMove(OnWindow(window, canvas, 40 + dx / 2, 170));
            window.MouseMove(OnWindow(window, canvas, 40 + dx, 170));
            window.MouseUp(OnWindow(window, canvas, 40 + dx, 170), MouseButton.Left);
            Dispatcher.UIThread.RunJobs();
            Assert.Equal(fixedBox.GetBounds().Left, moving.GetBounds().Left, 3);

            // With Alt, it goes exactly where it is dropped.
            double left = moving.GetBounds().Left;
            var from = OnWindow(window, canvas, left + 1, 170);
            window.MouseDown(from, MouseButton.Left);
            window.MouseMove(from + new Vector(3, 0), RawInputModifiers.Alt);
            window.MouseUp(from + new Vector(3, 0), MouseButton.Left, RawInputModifiers.Alt);
            Dispatcher.UIThread.RunJobs();
            Assert.Equal(left + 3 / scale, moving.GetBounds().Left, 3);

            // Lined up on the bottom edge, then spaced out: one undo step each.
            var third = new RectangleAnnotation { Start = new(330, 10), End = new(350, 30), Thickness = 2 };
            document.Annotations.Add(third);
            canvas.SelectMany([fixedBox, moving, third]);
            int undo = document.UndoCount;
            canvas.AlignSelection(AlignKind.Bottom);
            Assert.Equal(undo + 1, document.UndoCount);
            Assert.All(new[] { fixedBox, moving, third }, a => Assert.Equal(200, a.GetBounds().Bottom, 3));
            canvas.DistributeSelection(horizontally: true);
            var sorted = new[] { fixedBox, moving, third }.Select(a => a.GetBounds()).OrderBy(r => r.Left).ToArray();
            Assert.Equal(sorted[1].Left - sorted[0].Right, sorted[2].Left - sorted[1].Right, 3);
            window.KeyPress(Key.Z, RawInputModifiers.Control, PhysicalKey.Z, "z");
            window.KeyPress(Key.Z, RawInputModifiers.Control, PhysicalKey.Z, "z");
            Dispatcher.UIThread.RunJobs();
            Assert.Equal(new Point(330, 10), ((RectangleAnnotation)document.Annotations[2]).Start);
            ForceClose(window);
        }
    }

    [AvaloniaFact]
    public void A_style_is_copied_from_one_annotation_and_pasted_on_others()
    {
        var (window, canvas, folder) = Open(400, 260);
        using (folder)
        {
            var document = canvas.Document!;
            var arrow = new ArrowAnnotation { Start = new(20, 20), End = new(120, 60), Color = Colors.Blue, Thickness = 8 };
            var box = new RectangleAnnotation { Start = new(200, 40), End = new(260, 100), Color = Colors.Red, Thickness = 2, Filled = true };
            var line = new LineAnnotation { Start = new(40, 180), End = new(160, 200), Color = Colors.Red, Thickness = 2 };
            document.Annotations.AddRange([arrow, box, line]);
            canvas.Select(arrow);
            window.KeyPress(Key.C, RawInputModifiers.Control | RawInputModifiers.Alt, PhysicalKey.C, "c");

            canvas.SelectMany([box, line]);
            int undo = document.UndoCount;
            window.KeyPress(Key.V, RawInputModifiers.Control | RawInputModifiers.Alt, PhysicalKey.V, "v");
            Dispatcher.UIThread.RunJobs();
            Assert.Equal(undo + 1, document.UndoCount);
            Assert.Equal((Colors.Blue, 8.0, true), (box.Color, box.Thickness, box.Filled));
            Assert.Equal((Colors.Blue, 8.0), (line.Color, line.Thickness));
            ForceClose(window);
        }
    }

    [AvaloniaFact]
    public void Ctrl_A_selects_all_and_a_cut_group_is_pasted_back()
    {
        var (window, canvas, folder) = Open(400, 260);
        using (folder)
        {
            var document = canvas.Document!;
            document.Annotations.Add(new RectangleAnnotation { Start = new(20, 30), End = new(80, 70) });
            document.Annotations.Add(new LineAnnotation { Start = new(120, 40), End = new(180, 60) });
            window.KeyPress(Key.R, RawInputModifiers.None, PhysicalKey.R, "r");
            Assert.Equal(EditorTool.Rectangle, canvas.Tool);

            window.KeyPress(Key.A, RawInputModifiers.Control, PhysicalKey.A, "a");
            Dispatcher.UIThread.RunJobs();
            Assert.Equal(EditorTool.Select, canvas.Tool);
            Assert.Equal(2, canvas.Selection.Count);

            window.KeyPress(Key.X, RawInputModifiers.Control, PhysicalKey.X, "x");
            Dispatcher.UIThread.RunJobs();
            Assert.Empty(document.Annotations);

            // Pasted as a group, a bit further, both selected.
            window.KeyPress(Key.V, RawInputModifiers.Control, PhysicalKey.V, "v");
            Dispatcher.UIThread.RunJobs();
            Assert.Equal(2, document.Annotations.Count);
            Assert.Equal(new Point(36, 46), ((RectangleAnnotation)document.Annotations[0]).Start);
            Assert.Equal(new Point(136, 56), ((LineAnnotation)document.Annotations[1]).Start);
            Assert.Equal(2, canvas.Selection.Count);

            // Ctrl+D duplicates the group; Escape empties the selection.
            window.KeyPress(Key.D, RawInputModifiers.Control, PhysicalKey.D, "d");
            Dispatcher.UIThread.RunJobs();
            Assert.Equal(4, document.Annotations.Count);
            Assert.Equal([document.Annotations[2], document.Annotations[3]], canvas.Selection);
            window.KeyPress(Key.Escape, RawInputModifiers.None, PhysicalKey.Escape, null);
            Dispatcher.UIThread.RunJobs();
            Assert.Empty(canvas.Selection);
            ForceClose(window);
        }
    }

    [AvaloniaFact]
    public void Window_lays_out_and_shows_the_capture()
    {
        var (window, canvas, folder) = Open();
        using (folder)
        {
            Assert.Equal(400, canvas.Bounds.Width);
            Assert.Equal(260, canvas.Bounds.Height);
            Assert.EndsWith("capture.png", window.FilePath);
            Assert.Contains("capture.png", window.Title);

            var frame = window.CaptureRenderedFrame();
            Assert.NotNull(frame);
            var pixels = AvaloniaImages.ToPixelBuffer(frame!);
            // Kept with the test results to look at the layout; never committed.
            ImageIO.Save(pixels, Path.Combine(AppContext.BaseDirectory, "editor-window.png"));
            var center = OnWindow(window, canvas, 200, 130) * window.RenderScaling;
            Assert.True(Near(At(pixels, (int)center.X, (int)center.Y), Color.FromRgb(0xDD, 0xE6, 0xF0)));
            window.Close();
        }
    }

    [AvaloniaFact]
    public void Annotations_and_effects_are_drawn_in_the_window()
    {
        var (window, canvas, folder) = Open();
        using (folder)
        {
            var document = canvas.Document!;
            document.PushUndo();
            document.Annotations.Add(new RectangleAnnotation { Start = new(20, 20), End = new(180, 120), Color = Colors.Red, Filled = true });
            document.Annotations.Add(new StepAnnotation { Center = new(300, 60), Shape = StepShape.Leader, Target = new(240, 100) });
            document.Annotations.Add(new TextAnnotation { Position = new(220, 150), Text = "Snaplume", HasBackground = true });
            document.Annotations.Add(new MagnifierAnnotation { Start = new(160, 100), End = new(200, 140), LensCenter = new(90, 200), Color = Colors.Black });
            document.SetEffects(ImageEffects.None with { Shadow = true, CornerRadius = 16, Border = true });
            Dispatcher.UIThread.RunJobs();

            var pixels = AvaloniaImages.ToPixelBuffer(window.CaptureRenderedFrame()!);
            // Kept with the test results to look at the drawing; never committed.
            ImageIO.Save(pixels, Path.Combine(AppContext.BaseDirectory, "editor-window-annotations.png"));
            var inRectangle = OnWindow(window, canvas, 100, 70) * window.RenderScaling;
            Assert.True(Near(At(pixels, (int)inRectangle.X, (int)inRectangle.Y), Colors.Red));
            // The rounded corner cuts the image: the background (and the edge of the shadow) shows there.
            var corner = OnWindow(window, canvas, 1, 1) * window.RenderScaling;
            Assert.False(Near(At(pixels, (int)corner.X, (int)corner.Y), Color.FromRgb(0xDD, 0xE6, 0xF0), 16));
            Assert.True(At(pixels, (int)corner.X, (int)corner.Y).R > 200);
            ForceClose(window);
        }
    }

    [AvaloniaFact]
    public void Arrow_drawn_with_the_mouse_is_undone_with_ctrl_z()
    {
        var (window, canvas, folder) = Open();
        using (folder)
        {
            window.KeyPress(Key.A, RawInputModifiers.None, PhysicalKey.A, "a");
            Assert.Equal(EditorTool.Arrow, canvas.Tool);

            window.MouseDown(OnWindow(window, canvas, 50, 60), MouseButton.Left);
            window.MouseMove(OnWindow(window, canvas, 120, 90));
            window.MouseMove(OnWindow(window, canvas, 200, 120));
            window.MouseUp(OnWindow(window, canvas, 200, 120), MouseButton.Left);
            var arrow = Assert.IsType<ArrowAnnotation>(Assert.Single(canvas.Document!.Annotations));
            Assert.Equal(50, arrow.Start.X, 1);
            Assert.Equal(200, arrow.End.X, 1);
            Assert.Same(arrow, canvas.Selected);
            Assert.True(canvas.Document.IsDirty);

            // Arrow keys move the selection, as one undo step with the other moves.
            window.KeyPress(Key.Right, RawInputModifiers.Shift, PhysicalKey.ArrowRight, null);
            window.KeyPress(Key.Right, RawInputModifiers.None, PhysicalKey.ArrowRight, null);
            Assert.Equal(61, arrow.Start.X, 1);

            window.KeyPress(Key.Z, RawInputModifiers.Control, PhysicalKey.Z, "z");
            Assert.Equal(50, ((ArrowAnnotation)canvas.Document.Annotations[0]).Start.X, 1);
            window.KeyPress(Key.Z, RawInputModifiers.Control, PhysicalKey.Z, "z");
            Assert.Empty(canvas.Document.Annotations);
            window.KeyPress(Key.Y, RawInputModifiers.Control, PhysicalKey.Y, "y");
            Assert.Single(canvas.Document.Annotations);

            // Delete removes the selection.
            canvas.Select(canvas.Document.Annotations[0]);
            window.KeyPress(Key.Delete, RawInputModifiers.None, PhysicalKey.Delete, null);
            Assert.Empty(canvas.Document.Annotations);
            ForceClose(window);
        }
    }

    [AvaloniaFact]
    public void Inserted_image_floats_then_grows_the_capture_on_enter()
    {
        var (window, canvas, folder) = Open(200, 120);
        using (folder)
        {
            var insert = typeof(EditorWindow).GetMethod("InsertImageAsync", BindingFlags.Instance | BindingFlags.NonPublic)!;
            var task = (Task)insert.Invoke(window, new object[] { Solid(60, 40, Colors.Red) })!;
            Dispatcher.UIThread.RunJobs();
            Assert.True(task.IsCompletedSuccessfully);
            Assert.True(canvas.HasFloatingImage);
            Assert.Empty(canvas.Document!.Annotations);

            // Dragged past the right edge: the capture grows when the image is placed (Enter).
            var start = canvas.FloatingRect.Center;
            window.MouseDown(OnWindow(window, canvas, start.X, start.Y), MouseButton.Left);
            window.MouseMove(OnWindow(window, canvas, start.X + 150, start.Y));
            window.MouseUp(OnWindow(window, canvas, start.X + 150, start.Y), MouseButton.Left);
            Assert.True(canvas.FloatingRect.Right > 200);
            // Still grabbed where it is outside the capture; Alt moves it without sticking to the edges.
            var outside = new Point(canvas.FloatingRect.Right - 5, canvas.FloatingRect.Center.Y);
            Assert.True(outside.X > 200);
            double left = canvas.FloatingRect.Left;
            window.MouseDown(OnWindow(window, canvas, outside.X, outside.Y), MouseButton.Left);
            window.MouseMove(OnWindow(window, canvas, outside.X + 7, outside.Y), RawInputModifiers.Alt);
            window.MouseUp(OnWindow(window, canvas, outside.X + 7, outside.Y), MouseButton.Left, RawInputModifiers.Alt);
            Assert.Equal(left + 7, canvas.FloatingRect.Left, 1);
            window.KeyPress(Key.Enter, RawInputModifiers.None, PhysicalKey.Enter, null);
            Assert.False(canvas.HasFloatingImage);
            Assert.True(canvas.Document.BaseImage.Width > 200);
            Assert.Equal(120, canvas.Document.BaseImage.Height);

            // One undo step puts the capture back.
            window.KeyPress(Key.Z, RawInputModifiers.Control, PhysicalKey.Z, "z");
            Assert.Equal(200, canvas.Document.BaseImage.Width);
            ForceClose(window);
        }
    }

    [AvaloniaFact]
    public void Esc_gives_up_the_text_typed_and_Ctrl_Enter_keeps_it()
    {
        var (window, canvas, folder) = Open();
        using (folder)
        {
            var document = canvas.Document!;
            var begin = typeof(EditorWindow).GetMethod("BeginTextEdit", BindingFlags.Instance | BindingFlags.NonPublic)!;
            var layer = window.FindControl<Canvas>("TextLayer")!;
            TextBox Type(TextAnnotation text, bool isNew, string typed)
            {
                begin.Invoke(window, new object[] { text, isNew });
                Dispatcher.UIThread.RunJobs();
                var box = Assert.IsType<TextBox>(Assert.Single(layer.Children));
                box.Text = typed;
                box.Focus();
                return box;
            }

            // An existing text edited, then Esc: as it was.
            var hello = new TextAnnotation { Position = new(20, 20), Text = "Hello" };
            document.Annotations.Add(hello);
            Type(hello, false, "Changed");
            window.KeyPress(Key.Escape, RawInputModifiers.None, PhysicalKey.Escape, null);
            Dispatcher.UIThread.RunJobs();
            Assert.Empty(layer.Children);
            Assert.Equal("Hello", Assert.IsType<TextAnnotation>(Assert.Single(document.Annotations)).Text);
            Assert.False(document.CanUndo);

            // A new text, then Esc: nothing added.
            Type(new TextAnnotation { Position = new(60, 60) }, true, "New");
            window.KeyPress(Key.Escape, RawInputModifiers.None, PhysicalKey.Escape, null);
            Dispatcher.UIThread.RunJobs();
            Assert.Single(document.Annotations);

            // Ctrl+Enter keeps it.
            Type(new TextAnnotation { Position = new(60, 60) }, true, "Kept");
            window.KeyPress(Key.Enter, RawInputModifiers.Control, PhysicalKey.Enter, null);
            Dispatcher.UIThread.RunJobs();
            Assert.Equal(2, document.Annotations.Count);
            Assert.Equal("Kept", ((TextAnnotation)document.Annotations[1]).Text);
            ForceClose(window);
        }
    }

    [AvaloniaFact]
    public void Closing_with_changes_asks_first_and_closes_after_the_answer()
    {
        var (window, canvas, folder) = Open();
        using (folder)
        {
            canvas.Document!.PushUndo();
            canvas.Document.Annotations.Add(new LineAnnotation { Start = new(1, 1), End = new(50, 50) });
            canvas.Document.NotifyChanged();
            bool closed = false;
            window.Closed += (_, _) => closed = true;

            window.Close();
            Dispatcher.UIThread.RunJobs();
            Assert.False(closed);
            var question = Assert.Single(window.OwnedWindows);
            // "No": the changes are dropped and the window closes.
            var no = question.GetLogicalDescendants().OfType<Button>().Single(b => (string?)b.Content == Loc.T("Dialog.No"));
            no.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Dispatcher.UIThread.RunJobs();
            Assert.True(closed);
        }
    }

    [AvaloniaFact]
    public void Tool_shortcuts_and_properties_bar_follow_the_tool()
    {
        var (window, canvas, folder) = Open();
        using (folder)
        {
            var thickness = window.FindControl<StackPanel>("ThicknessSection")!;
            var font = window.FindControl<StackPanel>("FontSection")!;
            window.KeyPress(Key.T, RawInputModifiers.None, PhysicalKey.T, "t");
            Assert.Equal(EditorTool.Text, canvas.Tool);
            Assert.True(font.IsVisible);
            Assert.False(thickness.IsVisible);
            window.KeyPress(Key.B, RawInputModifiers.None, PhysicalKey.B, "b");
            Assert.Equal(EditorTool.Pixelate, canvas.Tool);
            Assert.True(thickness.IsVisible);
            Assert.False(font.IsVisible);
            window.KeyPress(Key.Escape, RawInputModifiers.None, PhysicalKey.Escape, null);
            Assert.Equal(EditorTool.Select, canvas.Tool);

            // A text typed in the editing box: Escape gives it up, clicking elsewhere keeps it.
            window.KeyPress(Key.T, RawInputModifiers.None, PhysicalKey.T, "t");
            window.MouseDown(OnWindow(window, canvas, 40, 40), MouseButton.Left);
            window.MouseUp(OnWindow(window, canvas, 40, 40), MouseButton.Left);
            Dispatcher.UIThread.RunJobs();
            window.KeyTextInput("Oublié");
            window.KeyPress(Key.Escape, RawInputModifiers.None, PhysicalKey.Escape, null);
            Assert.Empty(canvas.Document!.Annotations);
            window.MouseDown(OnWindow(window, canvas, 40, 40), MouseButton.Left);
            window.MouseUp(OnWindow(window, canvas, 40, 40), MouseButton.Left);
            Dispatcher.UIThread.RunJobs();
            window.KeyTextInput("Bonjour");
            window.MouseDown(OnWindow(window, canvas, 300, 220), MouseButton.Left);
            window.MouseUp(OnWindow(window, canvas, 300, 220), MouseButton.Left);
            Dispatcher.UIThread.RunJobs();
            var text = Assert.IsType<TextAnnotation>(Assert.Single(canvas.Document!.Annotations, a => a is TextAnnotation { Text.Length: > 0 }));
            Assert.Equal("Bonjour", text.Text);

            // Ctrl+Enter also ends the edit (the text box would take it as a new line).
            window.MouseDown(OnWindow(window, canvas, 40, 150), MouseButton.Left);
            window.MouseUp(OnWindow(window, canvas, 40, 150), MouseButton.Left);
            Dispatcher.UIThread.RunJobs();
            window.KeyTextInput("Ligne");
            window.KeyPress(Key.Enter, RawInputModifiers.Control, PhysicalKey.Enter, null);
            Assert.Equal(2, canvas.Document.Annotations.Count);
            Assert.Equal("Ligne", ((TextAnnotation)canvas.Document.Annotations[1]).Text);
            ForceClose(window);
        }
    }

    [AvaloniaFact]
    public void Border_preset_applies_in_one_undo_step_and_shows_as_selected()
    {
        // The application's themes, so that the gallery is drawn as in the application.
        var app = Application.Current!;
        var colors = new ResourceInclude(new Uri("avares://Snaplume/")) { Source = new Uri("avares://Snaplume/Themes/Colors.axaml") };
        var icons = new ResourceInclude(new Uri("avares://Snaplume/")) { Source = new Uri("avares://Snaplume/Themes/Icons.axaml") };
        var styles = new StyleInclude(new Uri("avares://Snaplume/")) { Source = new Uri("avares://Snaplume/Themes/Styles.axaml") };
        app.Resources.MergedDictionaries.Add(colors);
        app.Resources.MergedDictionaries.Add(icons);
        app.Styles.Add(styles);
        var (window, canvas, folder) = Open();
        try
        {
            using (folder)
            {
                var document = canvas.Document!;
                document.Annotations.Add(new ArrowAnnotation { Start = new(40, 200), End = new(300, 60), Color = Colors.Red, Thickness = 6 });
                var before = ImageEffects.None with { Background = Color.FromRgb(0x1F, 0x29, 0x37), Shadow = true, ShadowBlur = 30 };
                document.SetEffects(before);
                Dispatcher.UIThread.RunJobs();

                var button = window.FindControl<ToggleButton>("BordersButton")!;
                var popup = window.FindControl<Popup>("BordersPopup")!;
                var center = button.TranslatePoint(new Point(button.Bounds.Width / 2, button.Bounds.Height / 2), window)!.Value;
                window.MouseDown(center, MouseButton.Left);
                window.MouseUp(center, MouseButton.Left);
                Dispatcher.UIThread.RunJobs();
                Assert.True(popup.IsOpen);
                Assert.True(button.IsChecked);

                var tiles = window.FindControl<WrapPanel>("BordersPanel")!.Children.OfType<Button>().ToList();
                Assert.Equal(BorderPresets.All.Count, tiles.Count);
                // Custom effects: no preset is outlined; every sample is drawn.
                Assert.DoesNotContain(tiles, t => t.Classes.Contains("selected"));
                Assert.All(tiles, t => Assert.True(t.GetVisualDescendants().OfType<DrawingPreview>().Single().Bounds.Width > 0));
                SaveRendering(popup, "editor-borders.png");

                // One click: the effects of the preset, the background of the image kept, as one undo step.
                int index = BorderPresets.All.ToList().FindIndex(p => p.Id == "WhiteFrame");
                var preset = BorderPresets.All[index];
                tiles[index].RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                Dispatcher.UIThread.RunJobs();
                Assert.Equal(preset.Effects with { Background = before.Background }, document.Effects);
                Assert.Same(preset, BorderPresets.Find(document.Effects));
                Assert.True(popup.IsOpen);
                Assert.Equal(new[] { index }, tiles.Select((t, i) => (t, i)).Where(x => x.t.Classes.Contains("selected")).Select(x => x.i));
                SaveRendering(popup, "editor-borders-selected.png");

                // Clicked again: nothing changes, no new undo step.
                long version = document.Version;
                tiles[index].RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                Assert.Equal(version, document.Version);

                window.KeyPress(Key.Z, RawInputModifiers.Control, PhysicalKey.Z, "z");
                Dispatcher.UIThread.RunJobs();
                Assert.Equal(before, document.Effects);
                tiles = window.FindControl<WrapPanel>("BordersPanel")!.Children.OfType<Button>().ToList();
                Assert.DoesNotContain(tiles, t => t.Classes.Contains("selected"));

                // "None", then the advanced settings open the effects panel in place of the gallery.
                tiles[0].RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                Assert.True(document.Effects.IsEmpty);
                Assert.Contains("selected", tiles[0].Classes);
                window.FindControl<Button>("BordersAdvancedButton")!.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                Dispatcher.UIThread.RunJobs();
                Assert.False(popup.IsOpen);
                Assert.False(button.IsChecked);
                Assert.True(window.FindControl<Popup>("EffectsPopup")!.IsOpen);
                window.FindControl<ToggleButton>("EffectsButton")!.IsChecked = false;

                // Kept with the test results to look at the gallery in dark mode and right to left; never committed.
                app.RequestedThemeVariant = ThemeVariant.Dark;
                window.FlowDirection = FlowDirection.RightToLeft;
                document.SetEffects(preset.Effects);
                button.IsChecked = true;
                Dispatcher.UIThread.RunJobs();
                SaveRendering(popup, "editor-borders-dark-rtl.png");
                SaveRendering(window, "editor-window-dark-rtl.png");
                button.IsChecked = false;
                Dispatcher.UIThread.RunJobs();
                ForceClose(window);
            }
        }
        finally
        {
            app.RequestedThemeVariant = ThemeVariant.Default;
            app.Styles.Remove(styles);
            app.Resources.MergedDictionaries.Remove(icons);
            app.Resources.MergedDictionaries.Remove(colors);
        }
    }

    [AvaloniaFact]
    public async Task Save_runs_in_the_background_and_a_close_meanwhile_waits_for_it()
    {
        var (window, canvas, folder) = Open();
        using (folder)
        {
            var document = canvas.Document!;
            var before = document.BeginChange();
            document.Annotations.Add(new RectangleAnnotation { Start = new(20, 20), End = new(120, 80), Color = Colors.Red, Filled = true });
            document.CommitChange(before);
            bool closed = false;
            window.Closed += (_, _) => closed = true;
            var saveMethod = typeof(EditorWindow).GetMethod("SaveAsync", BindingFlags.Instance | BindingFlags.NonPublic)!;

            var save = (Task<bool>)saveMethod.Invoke(window, null)!;
            // While the files are written: the commands are disabled, a second save does nothing, a close waits.
            var saveButton = window.FindControl<Button>("SaveButton")!;
            Assert.False(save.IsCompleted);
            Assert.False(saveButton.IsEnabled);
            var second = (Task<bool>)saveMethod.Invoke(window, null)!;
            Assert.True(second.IsCompleted);
            Assert.False(second.Result);
            window.Close();
            Assert.False(closed);

            Assert.True(await save);
            Assert.False(document.IsDirty);
            Assert.True(saveButton.IsEnabled);
            Dispatcher.UIThread.RunJobs();
            Assert.True(closed);
            Assert.True(Near(At(ImageIO.Load(window.FilePath), 70, 50), Colors.Red));
        }
    }

    [AvaloniaFact]
    public void Changes_are_told_once_and_once_done()
    {
        var (window, canvas, folder) = Open();
        using (folder)
        {
            var document = canvas.Document!;
            var counts = new List<int>();
            document.Changed += () => counts.Add(document.Annotations.Count);

            // A bullet is added in one click: the window is told with the bullet there.
            window.KeyPress(Key.N, RawInputModifiers.None, PhysicalKey.N, "n");
            window.MouseDown(OnWindow(window, canvas, 100, 100), MouseButton.Left);
            window.MouseUp(OnWindow(window, canvas, 100, 100), MouseButton.Left);
            var step = Assert.IsType<StepAnnotation>(Assert.Single(document.Annotations));
            Assert.NotEmpty(counts);
            Assert.All(counts, count => Assert.Equal(1, count));

            // A style applied to the selection: told once, with the new style.
            var colors = new List<Color>();
            document.Changed += () => colors.Add(step.Color);
            canvas.Select(step);
            canvas.ApplyToSelection(a => a.Color = Colors.Blue);
            Assert.Equal(new[] { Colors.Blue }, colors);

            // Deleted: told once, without it.
            counts.Clear();
            window.KeyPress(Key.Delete, RawInputModifiers.None, PhysicalKey.Delete, null);
            Assert.Equal(new[] { 0 }, counts);
            window.KeyPress(Key.Z, RawInputModifiers.Control, PhysicalKey.Z, "z");
            Assert.Single(document.Annotations);
            ForceClose(window);
        }
    }

    [AvaloniaFact]
    public void Escape_closes_the_border_gallery_and_frees_its_samples()
    {
        var (window, canvas, folder) = Open();
        using (folder)
        {
            canvas.Document!.SetEffects(ImageEffects.None with { Shadow = true });
            window.KeyPress(Key.A, RawInputModifiers.None, PhysicalKey.A, "a");
            Dispatcher.UIThread.RunJobs();
            var popup = window.FindControl<Popup>("BordersPopup")!;
            window.FindControl<ToggleButton>("BordersButton")!.IsChecked = true;
            Dispatcher.UIThread.RunJobs();
            Assert.True(popup.IsOpen);
            var layouts = (List<EffectsLayout>)typeof(EditorWindow).GetField("_borderLayouts", BindingFlags.Instance | BindingFlags.NonPublic)!
                .GetValue(window)!;
            Assert.NotEmpty(layouts);

            window.KeyPress(Key.Escape, RawInputModifiers.None, PhysicalKey.Escape, null);
            Dispatcher.UIThread.RunJobs();
            Assert.False(popup.IsOpen);
            Assert.Empty(layouts);
            // That Escape only closed the gallery: the tool is kept.
            Assert.Equal(EditorTool.Arrow, canvas.Tool);
            ForceClose(window);
        }
    }

    [AvaloniaFact]
    public void Canvas_handles_grow_the_canvas_in_one_undo_step_and_escape_cancels()
    {
        using var look = new AppLook(new AppSettings());
        var (window, canvas, folder) = Open(200, 120);
        using (folder)
        {
            var document = canvas.Document!;
            var arrow = new ArrowAnnotation { Start = new(20, 20), End = new(150, 90), Color = Colors.Red, Thickness = 4 };
            document.Annotations.Add(arrow);
            document.NotifyChanged();
            Dispatcher.UIThread.RunJobs();
            Assert.Equal(1, canvas.ViewScale, 3);

            // The corner handle, just outside the image, dragged by 100 × 60 pixels: the size follows the mouse.
            window.MouseMove(OnWindow(window, canvas, 205, 125));
            Assert.Same(CanvasCursor(2), canvas.Cursor);
            window.MouseDown(OnWindow(window, canvas, 205, 125), MouseButton.Left);
            window.MouseMove(OnWindow(window, canvas, 260, 160));
            window.MouseMove(OnWindow(window, canvas, 305, 185));
            Assert.Equal(new PixelSize(300, 180), canvas.CanvasDragSize);
            Assert.Equal((200, 120), (document.BaseImage.Width, document.BaseImage.Height));
            SaveRendering(window, "editor-canvas-drag.png", Around(window, canvas, 340, 230));
            window.MouseUp(OnWindow(window, canvas, 305, 185), MouseButton.Left);
            Assert.Null(canvas.CanvasDragSize);
            Assert.Equal((300, 180), (document.BaseImage.Width, document.BaseImage.Height));
            Assert.Equal(Colors.White, At(document.BaseImage.Pixels, 250, 150));
            Assert.Equal(Color.FromRgb(0xDD, 0xE6, 0xF0), At(document.BaseImage.Pixels, 199, 119));
            Assert.Equal(new Point(20, 20), arrow.Start);
            Assert.Single(document.Annotations);
            Dispatcher.UIThread.RunJobs();
            SaveRendering(window, "editor-canvas-handles.png", Around(window, canvas, 340, 230));

            // One undo step.
            window.KeyPress(Key.Z, RawInputModifiers.Control, PhysicalKey.Z, "z");
            Assert.Equal((200, 120), (document.BaseImage.Width, document.BaseImage.Height));
            Assert.False(document.CanUndo);

            // Escape during a drag: nothing changes, no undo step.
            long version = document.Version;
            window.MouseDown(OnWindow(window, canvas, 205, 60), MouseButton.Left);
            window.MouseMove(OnWindow(window, canvas, 260, 60));
            Assert.Equal(new PixelSize(255, 120), canvas.CanvasDragSize);
            window.KeyPress(Key.Escape, RawInputModifiers.None, PhysicalKey.Escape, null);
            Assert.Null(canvas.CanvasDragSize);
            window.MouseUp(OnWindow(window, canvas, 260, 60), MouseButton.Left);
            Assert.Equal((200, 120), (document.BaseImage.Width, document.BaseImage.Height));
            Assert.Equal(version, document.Version);
            Assert.Equal(EditorTool.Select, canvas.Tool);

            // With another tool and zoomed in: the bottom handle (2.5 image pixels below at 200 %) adds whole pixels, nothing is drawn.
            typeof(EditorWindow).GetMethod("SetZoom", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(window, new object[] { 2.0 });
            window.KeyPress(Key.A, RawInputModifiers.None, PhysicalKey.A, "a");
            Dispatcher.UIThread.RunJobs();
            Assert.Equal(2, canvas.ViewScale, 3);
            window.MouseDown(OnWindow(window, canvas, 100, 122.5), MouseButton.Left);
            window.MouseMove(OnWindow(window, canvas, 130, 152.75));
            Assert.Equal(new PixelSize(200, 150), canvas.CanvasDragSize);
            window.MouseUp(OnWindow(window, canvas, 130, 152.75), MouseButton.Left);
            Assert.Equal((200, 150), (document.BaseImage.Width, document.BaseImage.Height));
            Assert.Single(document.Annotations);

            // Cropping: no handles, the drag crops as before.
            window.KeyPress(Key.C, RawInputModifiers.None, PhysicalKey.C, "c");
            window.MouseDown(OnWindow(window, canvas, 205, 77.5), MouseButton.Left);
            window.MouseMove(OnWindow(window, canvas, 240, 77.5));
            Assert.Null(canvas.CanvasDragSize);
            window.KeyPress(Key.Escape, RawInputModifiers.None, PhysicalKey.Escape, null);
            window.MouseUp(OnWindow(window, canvas, 240, 77.5), MouseButton.Left);
            Assert.Equal((200, 150), (document.BaseImage.Width, document.BaseImage.Height));

            // Dark and right to left: the image and its handles are never mirrored.
            window.KeyPress(Key.V, RawInputModifiers.None, PhysicalKey.V, "v");
            typeof(EditorWindow).GetMethod("SetZoom", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(window, new object[] { 1.0 });
            Application.Current!.RequestedThemeVariant = ThemeVariant.Dark;
            window.FlowDirection = FlowDirection.RightToLeft;
            Dispatcher.UIThread.RunJobs();
            window.MouseDown(OnWindow(window, canvas, 205, 155), MouseButton.Left);
            window.MouseMove(OnWindow(window, canvas, 285, 215));
            Assert.Equal(new PixelSize(280, 210), canvas.CanvasDragSize);
            SaveRendering(window, "editor-canvas-drag-dark-rtl.png", Around(window, canvas, 340, 260));
            window.MouseUp(OnWindow(window, canvas, 285, 215), MouseButton.Left);
            Assert.Equal((280, 210), (document.BaseImage.Width, document.BaseImage.Height));
            Dispatcher.UIThread.RunJobs();
            SaveRendering(window, "editor-canvas-handles-dark-rtl.png", Around(window, canvas, 340, 260));
            ForceClose(window);
        }
    }

    [AvaloniaFact]
    public async Task Resize_dialog_in_canvas_mode_adds_space_evenly_around_the_image()
    {
        using var look = new AppLook(new AppSettings());
        var (window, canvas, folder) = Open(400, 260);
        using (folder)
        {
            var document = canvas.Document!;
            document.Annotations.Add(new RectangleAnnotation { Start = new(10, 10), End = new(60, 40), Color = Colors.Red });
            var resize = (Task)typeof(EditorWindow).GetMethod("ResizeAsync", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(window, null)!;
            Dispatcher.UIThread.RunJobs();
            var dialog = Assert.IsType<ResizeDialog>(Assert.Single(window.OwnedWindows));
            dialog.FindControl<RadioButton>("CanvasModeButton")!.IsChecked = true;
            Dispatcher.UIThread.RunJobs();
            Assert.True(dialog.FindControl<StackPanel>("CanvasPanel")!.IsVisible);
            Assert.False(dialog.FindControl<StackPanel>("StretchPanel")!.IsVisible);
            // Centred, on white, by default.
            Assert.Equal(CanvasAnchor.Center, dialog.Anchor);
            Assert.Equal(Colors.White, dialog.CanvasBackground);
            dialog.FindControl<TextBox>("CanvasWidthBox")!.Text = "600";
            dialog.FindControl<TextBox>("CanvasHeightBox")!.Text = "400";
            Dispatcher.UIThread.RunJobs();
            SaveRendering(dialog, "editor-canvas-dialog.png");

            dialog.FindControl<Button>("OkButton")!.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Dispatcher.UIThread.RunJobs();
            await resize;
            Assert.Equal((600, 400), (document.BaseImage.Width, document.BaseImage.Height));
            var pixels = document.BaseImage.Pixels;
            // 100 pixels on the left and on the right, 70 above and below.
            Assert.Equal(Color.FromRgb(0xDD, 0xE6, 0xF0), At(pixels, 100, 70));
            Assert.Equal(Color.FromRgb(0xDD, 0xE6, 0xF0), At(pixels, 499, 329));
            Assert.Equal(Colors.White, At(pixels, 99, 69));
            Assert.Equal(Colors.White, At(pixels, 500, 330));
            Assert.Equal(new Point(110, 80), ((RectangleAnnotation)document.Annotations[0]).Start);
            Assert.Equal("#FFFFFFFF", AppServices.Settings.EditorCanvasBackground);
            window.KeyPress(Key.Z, RawInputModifiers.Control, PhysicalKey.Z, "z");
            Assert.Equal((400, 260), (document.BaseImage.Width, document.BaseImage.Height));
            ForceClose(window);
        }
    }

    [AvaloniaFact]
    public void Resize_dialog_remembers_the_background_and_keeps_the_anchor_grid_unmirrored()
    {
        using var look = new AppLook(new AppSettings { EditorCanvasBackground = "#00FFFFFF" });
        using var folder = new TempFolder();
        var path = folder.File("capture.png");
        ImageIO.Save(Solid(320, 200, Colors.SteelBlue), path);
        var dialog = new ResizeDialog(EditorDocument.Load(path));
        dialog.Show();
        Dispatcher.UIThread.RunJobs();
        try
        {
            // The last background comes back.
            Assert.Equal(Colors.Transparent, dialog.CanvasBackground);
            dialog.FindControl<RadioButton>("CanvasModeButton")!.IsChecked = true;
            var anchors = dialog.FindControl<Grid>("AnchorGrid")!.Children.OfType<ToggleButton>().ToList();
            Assert.Equal(9, anchors.Count);
            anchors.Single(b => (CanvasAnchor)b.Tag! == CanvasAnchor.TopLeft).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Assert.Equal(CanvasAnchor.TopLeft, dialog.Anchor);
            Assert.Equal(new[] { true }, anchors.Where(b => b.IsChecked == true).Select(b => (CanvasAnchor)b.Tag! == CanvasAnchor.TopLeft));
            Dispatcher.UIThread.RunJobs();
            SaveRendering(dialog, "editor-canvas-dialog-transparent.png");

            // Right to left: the grid is laid out as the image, its top left button still on the left.
            Application.Current!.RequestedThemeVariant = ThemeVariant.Dark;
            dialog.FlowDirection = FlowDirection.RightToLeft;
            Dispatcher.UIThread.RunJobs();
            var topLeft = anchors.Single(b => (CanvasAnchor)b.Tag! == CanvasAnchor.TopLeft).TranslatePoint(default, dialog)!.Value;
            var topRight = anchors.Single(b => (CanvasAnchor)b.Tag! == CanvasAnchor.TopRight).TranslatePoint(default, dialog)!.Value;
            Assert.True(topLeft.X < topRight.X);
            SaveRendering(dialog, "editor-canvas-dialog-dark-rtl.png");

            // Black, remembered on OK.
            var black = dialog.FindControl<StackPanel>("BackgroundSwatches")!.Children.OfType<Button>().ElementAt(2);
            black.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Assert.Equal(Colors.Black, dialog.CanvasBackground);
            Assert.Contains("selected", black.Classes);
            dialog.FindControl<TextBox>("CanvasWidthBox")!.Text = "400";
            dialog.FindControl<Button>("OkButton")!.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Assert.True(dialog.ExtendsCanvas);
            Assert.Equal((400, 200), (dialog.NewWidth, dialog.NewHeight));
            Assert.Equal("#FF000000", AppServices.Settings.EditorCanvasBackground);
        }
        finally
        {
            dialog.Close();
        }
    }

    /// <summary>The cursor of the canvas over its handle <paramref name="index"/> (right, bottom, corner).</summary>
    private static Cursor CanvasCursor(int index) =>
        ((Cursor[])typeof(AnnotationCanvas).GetField("CanvasCursors", BindingFlags.Static | BindingFlags.NonPublic)!.GetValue(null)!)[index];

    /// <summary>The part of the window showing the image from its top left corner (in image pixels), for a closer look.</summary>
    private static PixelRect Around(EditorWindow window, AnnotationCanvas canvas, double width, double height)
    {
        var topLeft = OnWindow(window, canvas, -20, -20) * window.RenderScaling;
        var bottomRight = OnWindow(window, canvas, width, height) * window.RenderScaling;
        return new PixelRect((int)Math.Min(topLeft.X, bottomRight.X), (int)topLeft.Y, (int)Math.Abs(bottomRight.X - topLeft.X), (int)(bottomRight.Y - topLeft.Y));
    }

    /// <summary>The application's themes and other settings while a test runs, so that it is drawn as in the application.</summary>
    private sealed class AppLook : IDisposable
    {
        private readonly Application _app = Application.Current!;
        private readonly ResourceInclude _colors = new(new Uri("avares://Snaplume/")) { Source = new Uri("avares://Snaplume/Themes/Colors.axaml") };
        private readonly ResourceInclude _icons = new(new Uri("avares://Snaplume/")) { Source = new Uri("avares://Snaplume/Themes/Icons.axaml") };
        private readonly StyleInclude _styles = new(new Uri("avares://Snaplume/")) { Source = new Uri("avares://Snaplume/Themes/Styles.axaml") };
        private readonly AppSettings _settings = AppServices.Settings;

        public AppLook(AppSettings settings)
        {
            _app.Resources.MergedDictionaries.Add(_colors);
            _app.Resources.MergedDictionaries.Add(_icons);
            _app.Styles.Add(_styles);
            AppServices.Settings = settings;
        }

        public void Dispose()
        {
            AppServices.Settings = _settings;
            _app.RequestedThemeVariant = ThemeVariant.Default;
            _app.Styles.Remove(_styles);
            _app.Resources.MergedDictionaries.Remove(_icons);
            _app.Resources.MergedDictionaries.Remove(_colors);
        }
    }

    /// <summary>The window, or what a popup shows, saved with the test results to look at it.</summary>
    /// <param name="closeUp">Also saved alone, as "name-zoom.png", for a closer look.</param>
    [AvaloniaFact]
    public void A_custom_text_outline_shows_its_own_entry_and_other_colors_stay_choosable()
    {
        var (window, _, folder) = Open();
        using (folder)
        {
            const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
            typeof(EditorWindow).GetMethod("SelectTool", flags)!.Invoke(window, [EditorTool.Text]);
            Func<DrawingStyle, DrawingStyle> red = style => style with { Outline = Colors.Red };
            typeof(EditorWindow).GetMethod("ChangeStyle", flags)!.Invoke(window, [red]);
            typeof(EditorWindow).GetMethod("ShowStyle", flags)!.Invoke(window, null);
            var box = window.FindControl<ComboBox>("OutlineBox")!;
            var items = box.ItemsSource!.Cast<object>().ToList();
            // The color in use has its entry; "Other outline…" is never the selection, so choosing it always opens the dialog.
            Assert.Equal(4, box.SelectedIndex);
            Assert.True(Assert.IsType<ComboBoxItem>(items[4]).IsVisible);
            Assert.Equal(Loc.T("Editor.Outline.Custom"), items[5]);

            Func<DrawingStyle, DrawingStyle> black = style => style with { Outline = Colors.Black };
            typeof(EditorWindow).GetMethod("ChangeStyle", flags)!.Invoke(window, [black]);
            typeof(EditorWindow).GetMethod("ShowStyle", flags)!.Invoke(window, null);
            Assert.Equal(2, box.SelectedIndex);
            Assert.False(((ComboBoxItem)items[4]).IsVisible);
            ForceClose(window);
        }
    }

    private static void SaveRendering(object shown, string name, PixelRect? closeUp = null)
    {
        var topLevel = shown is Popup popup ? TopLevel.GetTopLevel(popup.Child) : shown as TopLevel;
        Assert.NotNull(topLevel);
        var frame = topLevel!.CaptureRenderedFrame();
        Assert.NotNull(frame);
        var pixels = AvaloniaImages.ToPixelBuffer(frame!);
        ImageIO.Save(pixels, Path.Combine(AppContext.BaseDirectory, name));
        if (closeUp is { } area)
            ImageIO.Save(pixels.Crop(area.X, area.Y, area.Width, area.Height), Path.Combine(AppContext.BaseDirectory, Path.GetFileNameWithoutExtension(name) + "-zoom.png"));
    }

    /// <summary>Closes without the save question (the document is left unsaved on purpose).</summary>
    [AvaloniaFact]
    public void Action_labels_are_hidden_when_the_window_is_too_narrow_and_come_back()
    {
        var (window, canvas, folder) = Open();
        using (folder)
        {
            var bar = window.FindControl<Border>("ActionsBar")!;
            var save = window.FindControl<Button>("SaveButton")!.GetVisualDescendants().OfType<TextBlock>().Single();
            var insert = window.FindControl<Button>("InsertButton")!.GetVisualDescendants().OfType<TextBlock>().Single();
            var copy = window.FindControl<Button>("CopyButton")!.GetVisualDescendants().OfType<TextBlock>().Single();
            void Resize(double width)
            {
                window.Width = width;
                Dispatcher.UIThread.RunJobs();
                window.UpdateLayout();
                Dispatcher.UIThread.RunJobs();
            }

            Resize(2400);
            Assert.True(insert.IsEffectivelyVisible && copy.IsEffectivelyVisible);
            // The narrowest the window goes: the labels on the right go first, those on the left still fit.
            Resize(640);
            Assert.Contains("compact-right", bar.Classes);
            Assert.False(insert.IsEffectivelyVisible);
            Assert.True(copy.IsEffectivelyVisible);
            // "Save" keeps its name.
            Assert.True(save.IsEffectivelyVisible);
            Resize(2400);
            Assert.DoesNotContain("compact-right", bar.Classes);
            Assert.DoesNotContain("compact", bar.Classes);
            Assert.True(insert.IsEffectivelyVisible);
            ForceClose(window);
        }
    }

    private static void ForceClose(EditorWindow window)
    {
        typeof(EditorWindow).GetField("_closeConfirmed", BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(window, true);
        window.Close();
    }
}
