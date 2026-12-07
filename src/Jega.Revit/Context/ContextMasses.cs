using Autodesk.Revit.DB;
using Jega.Core;
using Jega.Revit.Resources;
using static Jega.Revit.Ui;

namespace Jega.Revit;

// The buildings around the lot as DirectShapes in Generic Models (visible in every view, unlike the Mass category),
// from the triangles Core computed (BuildingMesh.All). The lot's own ones are commented apart, so the one being
// replaced can be found.
internal static class ContextMasses
{
    public const string Role = "Context";

    public static bool Shown(Document doc) => ProjectStore.Marked(doc, Role, typeof(DirectShape)).Count > 0;

    // The buildings the model keeps, or why they can't be read; both null when none are kept, so the caller fetches.
    // Read with swallows: true, as every caller goes on without them, so ModelSite does the logging.
    public static (IReadOnlyList<ContextBuilding>? Buildings, string? Unreadable) Stored(Document doc, ModelState state)
    {
        var site = ModelSite.Read(doc, state, SiteParts.Buildings | SiteParts.Surface, swallows: true);
        var why = site.Missing.GetValueOrDefault(StoredBytes.ContextName);
        return (site.ContextBuildings, why == SiteContext.NotKept ? null : why);
    }

    // Run before the transaction and off Revit's thread, as a dense block's roofs take seconds. Null when cancelled or
    // failed ($end says which; the window already showed why), and the model is then untouched.
    public static IReadOnlyList<BuildingTriangles>? Compute(IReadOnlyList<ContextBuilding> buildings, bool withLot, out WorkEnd end, string? failed = null) =>
        WorkWindow.Run(Strings.Context_WindowTitle, Fill(Strings.Context_Computing, 0), (steps, ct) =>
            Task.FromResult(BuildingMesh.All(buildings, withLot, WorkWindow.Percent(steps, Strings.Context_Computing), ct)), out end, failed);

    // Inside a transaction, only drawing what Compute gave. How many masses were made, and how many outlines Revit refused.
    public static (int Made, int Refused) Build(Document doc, IReadOnlyList<BuildingTriangles> buildings, Placement placement, double dvr90Mm) =>
        Core.Log.Step("draw", step =>
        {
            var (made, refused) = Draw(doc, buildings, placement, dvr90Mm);
            step.Add("made", made);
            step.Add("refused", refused);
            return (made, refused);
        }, ("what", "buildings"));

    private static (int Made, int Refused) Draw(Document doc, IReadOnlyList<BuildingTriangles> buildings, Placement placement, double dvr90Mm)
    {
        // The workset and demolished phase of each mass before, by where it stood: a new one takes over those of the one
        // on its building, so a building set apart by hand (the house on the lot demolished) stays so and the others don't follow.
        var before = ProjectStore.Marked(doc, Role, typeof(DirectShape))
            .Select(e => (At: e.get_BoundingBox(null) is { } box ? (box.Min + box.Max) / 2 : null, Kept: Inherited.Standing(doc, e))).ToList();
        Remove(doc);
        var (made, refused, meshes, refusedByRevit) = (0, 0, 0, 0);
        var standing = Inherited.Standing(doc);
        foreach (var (b, triangles, _) in buildings)
        {
            DirectShape? shape = null;
            try
            {
                if (Shape(triangles, placement, dvr90Mm, ref meshes) is not { } geometry)
                {
                    refused++;
                    continue;
                }
                shape = DirectShape.CreateElement(doc, new ElementId(BuiltInCategory.OST_GenericModel));
                shape.SetShape(geometry);
                shape.get_Parameter(BuiltInParameter.ALL_MODEL_INSTANCE_COMMENTS)?.Set(
                    Fill(b.Own ? Strings.Context_CommentOnLot : Strings.Context_Comment, Core.Shown.Level(b.Top - b.Base)));
                ProjectStore.Mark(shape, Role, own: true);
                // The old mass whose middle lies inside the new outline hands on what it kept; both in mm from Revit's
                // internal origin.
                var outline = b.Ring.Select(p => Units.MmOf(placement.Point(p.X, p.Y, 0))).ToList();
                (before.FirstOrDefault(m => m.At is { } at && Geometry.Inside(outline, Units.MmOf(at))).Kept ?? standing).To(shape);
                made++;
            }
            catch (Autodesk.Revit.Exceptions.ApplicationException e)
            {
                // Geometry Revit can't build (argument errors included): the first to the log as Revit said it, the
                // rest only counted, as a dense block can have hundreds.
                if (refusedByRevit++ == 0)
                {
                    JegaLog.Caught(nameof(ContextMasses), e);
                }
                refused++;
                if (shape is not null)
                {
                    doc.Delete(shape.Id);  // unmarked it would stay for good
                }
            }
        }
        Core.Log.Info($"Context: {made} made, {meshes} of them meshes, not solids; {refused} refused, {refusedByRevit} of them by Revit");
        return (made, refused);
    }

    // Always a mesh, never a solid: a closed solid shows every triangle's edge, so its roof would read as a web beside
    // the meshes that show only outlines. Null when there are no triangles (an outline crossing itself) or Revit refuses.
    private static IList<GeometryObject>? Shape(IReadOnlyList<Triangle3> triangles, Placement placement, double dvr90Mm, ref int meshes)
    {
        if (triangles.Count == 0)
        {
            return null;
        }
        XYZ At(PointMm3 p) => placement.Point(p.X, p.Y, Units.FeetFromMm(p.Z - dvr90Mm));
        var builder = new TessellatedShapeBuilder { Target = TessellatedShapeBuilderTarget.Mesh, Fallback = TessellatedShapeBuilderFallback.Salvage };
        builder.OpenConnectedFaceSet(true);
        foreach (var t in triangles)
        {
            builder.AddFace(new TessellatedFace([At(t.A), At(t.B), At(t.C)], ElementId.InvalidElementId));
        }
        builder.CloseConnectedFaceSet();
        builder.Build();
        var result = builder.GetBuildResult();
        if (result.Outcome == TessellatedShapeBuilderOutcome.Nothing)
        {
            return null;
        }
        meshes += result.Outcome == TessellatedShapeBuilderOutcome.Solid ? 0 : 1;
        return result.GetGeometricalObjects();
    }

    // Inside a transaction: the masses go; the stored context stays, so on and off need no network.
    public static void Remove(Document doc)
    {
        var old = ProjectStore.Marked(doc, Role, typeof(DirectShape));
        if (old.Count > 0)
        {
            doc.Delete(old.Select(e => e.Id).ToList());
        }
    }
}
