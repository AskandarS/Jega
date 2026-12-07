using System.Text.RegularExpressions;

namespace Jega.Core.Tests;

// A Revit Document in a static field outlives its model: closed, it is held for the session and can't answer Equals or
// a hash. Kept per model only through PerDocument (WhileOpen, pruned at DocumentClosed), or weakly.
public class HeldDocumentTests
{
    // A static field (not a method) whose type names Document: a tuple, a generic or Document itself, then its name.
    private static readonly Regex StaticDocumentField =
        new(@"\bstatic\s+(readonly\s+)?(\([^)]*\bDocument\b[^)]*\)\??|[\w.]+<[^()=;]*\bDocument\b[^()=;]*>\??|Document\??)\s+\w+\s*(=(?!>)|;)");

    private static bool Allowed(string line) => line.Contains("WhileOpen", StringComparison.Ordinal)
        || line.Contains("WeakReference<Document>", StringComparison.Ordinal);

    [Fact]
    public void No_Document_is_held_in_a_static_field_outside_PerDocument()
    {
        Assert.Matches(StaticDocumentField, "private static readonly HashSet<Document> _declinedRedraw = [];");
        Assert.Matches(StaticDocumentField, "private static (Document Doc, double North)? _armed;");
        Assert.Matches(StaticDocumentField, "private static readonly Dictionary<Document, string> Problems = [];");
        Assert.DoesNotMatch(StaticDocumentField, "private static void Arm(UIApplication app, Document doc)");
        Assert.Matches(StaticDocumentField, "private static Document? _last;");
        Assert.DoesNotMatch(StaticDocumentField, "public static bool Possible(Document doc) => Placement.Siteplan(doc) is not null;");
        Assert.DoesNotMatch(StaticDocumentField, "public static string? Georeference(Document doc, bool fresh = false, bool force = false)");
        var revit = $"{Path.DirectorySeparatorChar}Jega.Revit{Path.DirectorySeparatorChar}";
        var perDocument = Path.Combine("src", "Jega.Revit", "Util", "PerDocument.cs");
        var found = LogTests.SourceFiles()
            .Where(f => f.Contains(revit, StringComparison.Ordinal) && !f.EndsWith(perDocument, StringComparison.Ordinal))
            .SelectMany(f => File.ReadLines(f).Where(l => StaticDocumentField.IsMatch(l) && !Allowed(l)).Select(l => $"{Path.GetFileName(f)}: {l.Trim()}"))
            .ToList();
        Assert.Empty(found);
    }
}
