using Autodesk.Revit.DB;

namespace Jega.Revit;

// What every command that brings a new terrain draws after it (Load from Address, Load Terrain, Refresh), so a fourth
// can't forget a step: the elevation cross and the terrain line labels.
internal static class TerrainMarks
{
    // Before the transaction: a family document can't be made inside one.
    public static void Prepare(Document doc, Core.ModelState state, List<string> problems)
    {
        if (CrossSymbol.Prepare(doc, state) is { } problem)
        {
            problems.Add(problem);
        }
    }

    // Inside the transaction, after Prepare.
    public static void Draw(Document doc, Core.ModelState state, List<string> problems)
    {
        if (CrossSymbol.Load(doc, state) is { } crossLoad)
        {
            problems.Add(crossLoad);
        }
        // The updater's earlier problem is dropped: every view's labels are made again here, so only this update's
        // problems still hold.
        TerrainLineUpdater.TakeProblem(doc);
        if (TerrainLines.Update(doc, state) is { } labelProblem)
        {
            problems.Add(labelProblem);
        }
    }
}
