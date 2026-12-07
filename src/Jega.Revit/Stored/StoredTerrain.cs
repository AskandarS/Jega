using System.Diagnostics.CodeAnalysis;
using Autodesk.Revit.DB;
using Jega.Core;
using Jega.Revit.Resources;

namespace Jega.Revit;

// The terrain stored in the model, read as a grid, with one message for every command when it's missing.
internal static class StoredTerrain
{
    public static string Missing => Strings.StoredTerrain_Missing;

    // The last terrain read, so the terrain lines' updater doesn't unpack it again on every edit. Keyed by the document
    // (weakly) and its settings' DataStorage and ImportedUtc, which changes with every terrain loaded and Undo puts back.
    private static (WeakReference<Document> Doc, ElementId Storage, string ImportedUtc, TerrainGrid Grid)? _cache;

    // False with $problem (what to do) when there is none or it can't be read.
    public static bool TryGet(Document doc, [NotNullWhen(true)] out ProjectSettings? stored, [NotNullWhen(true)] out TerrainGrid? grid, out string problem)
    {
        (stored, grid, problem) = (null, null, Missing);
        if (ProjectStore.ReadWithStorage(doc) is not var (settings, storage))
        {
            return false;
        }
        // The same document by Revit's Equals, not only the same .NET object, which Revit needn't hand out every time.
        if (_cache is { } c && c.Doc.TryGetTarget(out var cached) && cached.IsValidObject && cached.Equals(doc) && c.Storage == storage
            && c.ImportedUtc == settings.ImportedUtc)
        {
            (stored, grid, problem) = (settings, c.Grid, "");
            return true;
        }
        try
        {
            grid = ProjectStore.ReadTerrain(doc);
        }
        catch (TerrainGridException e)
        {
            // Logged once per stored terrain, not at every call: every caller goes on without it, and the terrain
            // lines' updater asks at every edit.
            if (Core.Log.Once($"terrain unreadable {storage} {settings.ImportedUtc}"))
            {
                Core.Log.Warn("stored part unreadable", ("part", StoredBytes.TerrainName), ("why", e.Message));
            }
            // $stored stays: a terrain that can't be read is not none (TerrainLines.Update says so instead of removing).
            stored = settings;
            problem = $"{Strings.StoredTerrain_Unreadable}\n\n{e.Message}";
            return false;
        }
        if (grid is null)
        {
            return false;
        }
        (stored, problem) = (settings, "");
        _cache = (new WeakReference<Document>(doc), storage, settings.ImportedUtc, grid);
        return true;
    }
}
