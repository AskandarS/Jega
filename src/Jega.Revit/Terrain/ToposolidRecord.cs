using Autodesk.Revit.DB;
using Jega.Core;

namespace Jega.Revit;

// What Generate Terrain made a Toposolid from, recorded on it, and its shape now: so a new run can keep it, move it
// along, or tell why it is made again (ToposolidInputs compares them).
internal static class ToposolidRecord
{
    // Records the inputs and, after a "#", the shape. Keep and Follow, which only move or turn it, pass the shape
    // recorded before as $shape, so a hand edit made since is still noticed at the next run.
    public static void Record(Toposolid solid, string inputs, double dvr90, string? shape = null) =>
        ProjectStore.WriteBuilt(solid, ToposolidInputs.Record(inputs, shape ?? Shape(solid)), dvr90);

    // The Toposolid's shape now (ToposolidInputs.Shape), from its points' heights.
    public static string Shape(Toposolid solid) =>
        ToposolidInputs.Shape(solid.GetSlabShapeEditor().SlabShapeVertices.Cast<SlabShapeVertex>().Select(v => Units.MmFromFeet(v.Position.Z)).ToList());
}
