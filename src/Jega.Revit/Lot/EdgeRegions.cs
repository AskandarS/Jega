using Autodesk.Revit.DB;
using Jega.Core;

namespace Jega.Revit;

// The ring in the CSV's terms (mm, true north), so it meets the terrain without Revit's placement.
internal sealed record DrawnEdge(ElementId Region, string ViewName, IReadOnlyList<PointMm> Ring);

// Draw Lot Boundary's filled regions, in any view: each region is one edge, and only its outer outline counts, as a
// hole in an edge means nothing.
internal static class EdgeRegions
{
    public static string LotTypeName => Config.Current.Revit.LotEdgeType;

    public static FilledRegionType? FindType(Document doc, string name) =>
        new FilteredElementCollector(doc).OfClass(typeof(FilledRegionType)).Cast<FilledRegionType>()
            .FirstOrDefault(t => t.Name == name);

    // Inside a transaction. No fill and not masking, so nothing under an edge is hidden.
    public static FilledRegionType CreateType(Document doc, string name)
    {
        var source = new FilteredElementCollector(doc).OfClass(typeof(FilledRegionType)).Cast<FilledRegionType>().First();
        var type = (FilledRegionType)source.Duplicate(name);
        type.ForegroundPatternId = ElementId.InvalidElementId;
        type.BackgroundPatternId = ElementId.InvalidElementId;
        type.IsMasking = false;
        return type;
    }

    public static List<DrawnEdge> Find(Document doc, FilledRegionType type, Placement placement) =>
        new FilteredElementCollector(doc).OfClass(typeof(FilledRegion)).Cast<FilledRegion>()
            .Where(r => r.GetTypeId() == type.Id)
            .Select(r => new DrawnEdge(r.Id, (doc.GetElement(r.OwnerViewId) as View)?.Name ?? "", Outline(r, placement)))
            .Where(e => e.Ring.Count >= 3)
            .ToList();

    // The outer loop (the largest), as a polygon: straight sides give their corners, arcs and splines are
    // split into Revit's own short pieces. Each point is turned into the CSV's terms.
    private static List<PointMm> Outline(FilledRegion region, Placement placement)
    {
        var rings = region.GetBoundaries().Select(loop =>
            loop.SelectMany(curve => curve.Tessellate().SkipLast(1)).Select(placement.ToCsv).ToList()).ToList();
        return rings.MaxBy(r => Math.Abs(Geometry.Area(r))) ?? [];
    }
}
