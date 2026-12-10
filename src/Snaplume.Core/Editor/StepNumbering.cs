namespace Snaplume.Editor;

/// <summary>
/// Keeps numbered steps in sequence: deleting step 2 of 1, 2, 3, 4 gives 1, 2, 3 (the later ones move down), and
/// <see cref="Renumber"/> numbers them all again 1, 2, 3… in their current order. Numbers and letters are one series,
/// as when they are added (<see cref="EditorDocument.NextStepNumber"/>).
/// </summary>
public static class StepNumbering
{
    /// <summary>
    /// After <paramref name="removed"/> left the document: each number no longer used closes its gap, the higher
    /// steps moving down by one. A number still held by another step (two steps "3") moves nothing.
    /// </summary>
    /// <returns>True if a step was renumbered.</returns>
    public static bool CloseGaps(IEnumerable<Annotation> remaining, IEnumerable<Annotation> removed)
    {
        var steps = remaining.OfType<StepAnnotation>().ToList();
        bool changed = false;
        // From the highest: each gap is then measured on numbers not shifted yet.
        foreach (int number in removed.OfType<StepAnnotation>().Select(s => s.Number).Distinct().OrderDescending())
        {
            if (steps.Any(s => s.Number == number)) continue;
            foreach (var step in steps.Where(s => s.Number > number))
            {
                step.Number--;
                changed = true;
            }
        }
        return changed;
    }

    /// <summary>Numbers the steps 1, 2, 3… by their current number (and their order for equal numbers).</summary>
    /// <returns>True if a number changed.</returns>
    public static bool Renumber(IReadOnlyList<Annotation> annotations)
    {
        var steps = annotations.OfType<StepAnnotation>().Select((step, order) => (step, order))
            .OrderBy(x => x.step.Number).ThenBy(x => x.order).Select(x => x.step).ToList();
        bool changed = false;
        for (int i = 0; i < steps.Count; i++)
        {
            int number = Math.Min(i + 1, StepAnnotation.MaxNumber);
            if (steps[i].Number == number) continue;
            steps[i].Number = number;
            changed = true;
        }
        return changed;
    }

    /// <summary>Steps out of sequence (a gap, a double, not starting at 1): <see cref="Renumber"/> would change them.</summary>
    public static bool NeedsRenumber(IReadOnlyList<Annotation> annotations)
    {
        var numbers = annotations.OfType<StepAnnotation>().Select(s => s.Number).Order().ToList();
        for (int i = 0; i < numbers.Count; i++)
            if (numbers[i] != Math.Min(i + 1, StepAnnotation.MaxNumber)) return true;
        return false;
    }
}
