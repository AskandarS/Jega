namespace Jega.Core;

public static class ReceiptOrder
{
    /// <summary>A receipt's shown lines: what happened, then the steps that must be done, then what can be done next
    /// (the floor line last). A lone step has no number. Empty lines are left out.</summary>
    public static List<string> Shown(IEnumerable<string?> lines, IReadOnlyList<string> steps, IEnumerable<string?> next)
    {
        var numbered = steps.Count > 1 ? steps.Select((s, i) => $"{i + 1}. {s}") : steps;
        return [.. lines.Concat(numbered).Concat(next).Where(l => !string.IsNullOrWhiteSpace(l)).Select(l => l!)];
    }
}
