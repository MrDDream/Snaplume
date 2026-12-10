using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Snaplume.Core;

namespace Snaplume.Workspace;

/// <summary>
/// "Tags and note" of the selected captures (gallery, T): the tags typed separated by commas, the tags already used in
/// the folder a click away, and a note. With several captures, the tags they all have are shown; a note is changed
/// only when they all had the same one, or when one is typed.
/// </summary>
public sealed class TagsDialog : Window
{
    private readonly bool _notesDiffer;

    /// <summary>The tags typed (separated by commas).</summary>
    public TextBox TagsBox { get; }
    public TextBox NoteBox { get; }
    /// <summary>The tags of the folder, as buttons that add them.</summary>
    public WrapPanel KnownTags { get; }

    /// <summary>What was chosen; null when cancelled.</summary>
    public (List<string> Tags, string? Note)? Result { get; private set; }

    /// <param name="common">The tags every selected capture has.</param>
    /// <param name="note">Their note when they all have the same one; null when they differ.</param>
    /// <param name="known">The tags used in the folder.</param>
    public TagsDialog(IReadOnlyList<string> common, string? note, IReadOnlyList<string> known, int count)
    {
        _notesDiffer = note == null;
        Title = Loc.Plural(count, "Tags.Title", "Tags.TitleMany");
        Width = 460;
        SizeToContent = SizeToContent.Height;
        CanResize = false;
        ShowInTaskbar = false;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;

        TagsBox = new TextBox { Text = string.Join(", ", common), Margin = new Thickness(0, 6, 0, 6), MaxLength = 1000 };
        TagsBox.PlaceholderText = Loc.T("Tags.TagsHint");
        Avalonia.Automation.AutomationProperties.SetName(TagsBox, Loc.T("Tags.Tags"));
        KnownTags = new WrapPanel { Margin = new Thickness(0, 0, 0, 12) };
        foreach (var tag in known)
        {
            var button = new Button { Content = "#" + tag, Margin = new Thickness(0, 0, 6, 6), Padding = new Thickness(8, 2), FontSize = 12 };
            ToolTip.SetTip(button, Loc.T("Tags.AddTip", tag));
            button.Click += (_, _) => AddTag(tag);
            KnownTags.Children.Add(button);
        }
        NoteBox = new TextBox
        {
            Text = note ?? "",
            AcceptsReturn = true,
            TextWrapping = TextWrapping.Wrap,
            Height = 110,
            MaxLength = CaptureTags.MaxNoteLength,
            Margin = new Thickness(0, 6, 0, 14),
            PlaceholderText = _notesDiffer ? Loc.T("Tags.NotesDiffer") : "",
        };
        Avalonia.Automation.AutomationProperties.SetName(NoteBox, Loc.T("Tags.Note"));

        var ok = new Button { Content = Loc.T("Workspace.Dialog.Ok"), IsDefault = true, MinWidth = 90, HorizontalContentAlignment = HorizontalAlignment.Center };
        ok.Classes.Add("accent");
        ok.Click += (_, _) => Accept();
        var cancel = new Button
        {
            Content = Loc.T("Workspace.Dialog.Cancel"),
            IsCancel = true,
            MinWidth = 90,
            Margin = new Thickness(8, 0, 0, 0),
            HorizontalContentAlignment = HorizontalAlignment.Center,
        };
        cancel.Click += (_, _) => Close();
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
        buttons.Children.Add(ok);
        buttons.Children.Add(cancel);

        var root = new StackPanel { Margin = new Thickness(16) };
        root.Children.Add(new TextBlock { Text = Loc.T("Tags.Tags"), FontWeight = FontWeight.SemiBold });
        root.Children.Add(TagsBox);
        if (known.Count > 0) root.Children.Add(KnownTags);
        root.Children.Add(new TextBlock { Text = Loc.T("Tags.Note"), FontWeight = FontWeight.SemiBold });
        root.Children.Add(NoteBox);
        root.Children.Add(buttons);
        Content = root;
        Opened += (_, _) =>
        {
            TagsBox.Focus();
            TagsBox.CaretIndex = TagsBox.Text?.Length ?? 0;
        };
    }

    /// <summary>Adds a tag to those typed, unless it is there.</summary>
    public void AddTag(string tag)
    {
        var tags = CaptureTags.ParseTags(TagsBox.Text);
        if (tags.Contains(tag, StringComparer.CurrentCultureIgnoreCase)) return;
        tags.Add(tag);
        TagsBox.Text = string.Join(", ", tags);
        TagsBox.CaretIndex = TagsBox.Text.Length;
    }

    /// <summary>OK: keeps what was typed and closes.</summary>
    public void Accept()
    {
        var note = NoteBox.Text ?? "";
        // Notes that differ are left as they are unless one is typed.
        Result = (CaptureTags.ParseTags(TagsBox.Text), _notesDiffer && note.Trim().Length == 0 ? null : note);
        Close();
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (e.Key == Key.Escape && !e.Handled)
        {
            e.Handled = true;
            Close();
        }
    }
}
