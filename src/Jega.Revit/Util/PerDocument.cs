using Autodesk.Revit.DB;
using Jega.Core;

namespace Jega.Revit;

// What a command or the updater keeps for an open model this session; the same model by Revit's Equals, as
// StoredTerrain, and a reopened model is a new one. A closed one (no longer IsValidObject) is held until the next
// DocumentClosed (App) prunes them all; a close that was cancelled leaves the model valid, and kept.
internal static class PerDocument
{
    private static readonly List<Action> Prunes = [];

    public static WhileOpen<Document, T> Map<T>()
    {
        var kept = new WhileOpen<Document, T>(Valid, Same);
        Prunes.Add(kept.Prune);
        return kept;
    }

    private static bool Valid(Document doc) => doc.IsValidObject;

    private static bool Same(Document a, Document b) => a.Equals(b);

    // After a model closed: drops it from every one, without asking it anything but IsValidObject.
    public static void Closed()
    {
        foreach (var prune in Prunes)
        {
            prune();
        }
    }
}
