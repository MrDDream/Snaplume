using Avalonia.Automation;
using Avalonia.Automation.Peers;
using Snaplume.Core;

namespace Snaplume.Editor;

/// <summary>
/// What a screen reader says of the editor's image: its size, or the annotation selected (what it is, its text, its
/// place among the others); said again when the selection changes.
/// </summary>
internal sealed class AnnotationCanvasPeer(AnnotationCanvas owner) : ControlAutomationPeer(owner)
{
    private string _name = "";

    protected override AutomationControlType GetAutomationControlTypeCore() => AutomationControlType.Image;

    protected override bool IsContentElementCore() => true;

    protected override bool IsControlElementCore() => true;

    protected override string GetNameCore() => _name = Describe((AnnotationCanvas)Owner);

    /// <summary>The selection changed: the name is said again.</summary>
    public void SelectionChanged()
    {
        var old = _name;
        var name = Describe((AnnotationCanvas)Owner);
        if (name == old) return;
        _name = name;
        RaisePropertyChangedEvent(AutomationElementIdentifiers.NameProperty, old, name);
    }

    internal static string Describe(AnnotationCanvas canvas)
    {
        if (canvas.Document is not { } document) return Loc.T("Editor.Tool.Select");
        if (canvas.IsMultiSelection) return Loc.T("Editor.A11y.SelectedMany", canvas.Selection.Count, document.Annotations.Count);
        if (canvas.Selected is not { } selected)
            return Loc.T("Editor.A11y.Image", document.BaseImage.Width, document.BaseImage.Height, document.Annotations.Count);
        var kind = canvas.DescribeAnnotation?.Invoke(selected) ?? selected.Kind.ToString();
        if (selected is TextAnnotation { Text: { Length: > 0 } text })
            kind += " « " + (text.Length > 200 ? text[..200] + "…" : text) + " »";
        int index = document.Annotations.IndexOf(selected) + 1;
        return Loc.T("Editor.A11y.Selected", kind, index, document.Annotations.Count);
    }
}
