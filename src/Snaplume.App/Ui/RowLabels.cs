using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.LogicalTree;

namespace Snaplume.Ui;

/// <summary>
/// Gives each input of a settings page the title of its row as its name (and the row's description as its help), for
/// screen readers: a switch or a list announced as "on" or "PNG" alone says nothing of what it sets.
/// </summary>
public static class RowLabels
{
    /// <summary>The inputs a screen reader stops on.</summary>
    public static bool IsInput(Control control) => control is ComboBox or TextBox or ToggleSwitch or NumericUpDown or Slider
        or CheckBox { Content: null } or RadioButton { Content: null };

    /// <summary>Names the inputs under <paramref name="root"/> that have no name yet, from their row.</summary>
    public static void Apply(ILogical root)
    {
        foreach (var control in root.GetLogicalDescendants().OfType<Control>().Where(IsInput))
        {
            if (!string.IsNullOrWhiteSpace(AutomationProperties.GetName(control)) || AutomationProperties.GetLabeledBy(control) != null) continue;
            if (Row(control) is not { } row) continue;
            var texts = row.GetLogicalDescendants().OfType<TextBlock>().ToList();
            if (texts.FirstOrDefault(t => t.Classes.Contains("row-title")) is { Text: { Length: > 0 } title })
                AutomationProperties.SetName(control, title);
            if (texts.FirstOrDefault(t => t.Classes.Contains("row-description")) is { Text: { Length: > 0 } help }
                && string.IsNullOrEmpty(AutomationProperties.GetHelpText(control)))
                AutomationProperties.SetHelpText(control, help);
        }
    }

    /// <summary>The row (a border of class "row") the control is in.</summary>
    private static Border? Row(Control control)
    {
        for (var parent = control.GetLogicalParent(); parent != null; parent = parent.GetLogicalParent())
            if (parent is Border border && border.Classes.Contains("row")) return border;
        return null;
    }
}
