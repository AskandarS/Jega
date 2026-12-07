using Autodesk.Revit.DB;

namespace Jega.Revit;

// The lot as Load from Address kept it, else from an imported site plan (SiteplanDxf draws the lot alone on GRUND,
// so a DXF imported by hand still gives it).
internal static class LotOutline
{
    public const string Layer = Core.SiteplanLayers.Lot;

    // Model coordinates, Z dropped. Always placed by the site's anchor, not the import's, so it sits where the terrain
    // does even after the DXF was moved; of several imports the marked site plan, else the largest lot.
    public static List<XYZ>? Find(Document doc, Core.ModelState state)
    {
        var placement = Placement.Get(doc, state);
        if (state.Site is { Lot.Count: >= 3 } site)
        {
            return site.Lot.Select(p => placement.Point(p.X, p.Y, 0)).ToList();
        }
        return ImportedRings(doc, placement).MaxBy(r => Math.Abs(Jega.Core.Geometry.Area(Mm(r))));
    }

    // Every ring on GRUND of the marked site plan import, else of every import; each back in the DXF's own coordinates
    // (feet from its 0,0, the site's, north up), then placed. Find and Holes both take theirs from here.
    private static IEnumerable<List<XYZ>> ImportedRings(Document doc, Placement placement)
    {
        var imports = SiteplanMark.Find(doc) is { } marked
            ? [marked]
            : new FilteredElementCollector(doc).OfClass(typeof(ImportInstance)).Cast<ImportInstance>().ToList();
        var options = new Options { ComputeReferences = false, IncludeNonVisibleObjects = true };
        foreach (var import in imports)
        {
            if (import.get_Geometry(options) is not { } geometry)
            {
                continue;
            }
            var toDxf = import.GetTotalTransform().Inverse;
            foreach (var ring in Rings(doc, geometry))
            {
                yield return ring.Select(p => Units.MmOf(toDxf.OfPoint(p))).Select(mm => placement.Point(mm.X, mm.Y, 0)).ToList();
            }
        }
    }

    // Parcels inside the lot that aren't part of it, placed as Find's outline so the two agree; empty for most lots.
    public static List<List<XYZ>> Holes(Document doc, Core.ModelState state)
    {
        var placement = Placement.Get(doc, state);
        if (state.Site is { Lot.Count: >= 3 })
        {
            // Surroundings not kept, or that can't be read (damaged, or from another Jega): the lot without its holes,
            // rather than Settings, Generate Terrain or Draw Lot Boundary not opening at all. Export and a redraw say why.
            var s = ModelSite.Read(doc, state, Core.SiteParts.Layers, swallows: true);
            // Measured from the project's origin (ModelState.Origin), as the outline is, not from the address point:
            // the two can lie apart, and the holes would sit off the lot.
            var lot = s.OwnLot;
            var zero = state.Origin ?? new Core.PointM(s.X, s.Y);
            return lot is null ? [] : lot.Rings.Skip(1).Where(r => r.Count >= 3)
                .Select(r => Open(r.Select(p =>
                {
                    var mm = Core.ProjectOrigin.ToMm(zero, p);
                    return placement.Point(mm.X, mm.Y, 0);
                }).ToList()))
                .ToList();
        }
        // From an import: the rings on GRUND inside the largest (only the lot itself is drawn on GRUND).
        if (Find(doc, state) is not { } outer)
        {
            return [];
        }
        var outerMm = Mm(outer);
        return [.. ImportedRings(doc, placement).Where(placed => Core.LotTerrain.IsHole(outerMm, Mm(placed)))];
    }

    // Holes in site mm moved off the outline as Revit gets it ($corners, Find's), so Generate Terrain and Draw Lot
    // Boundary cut the same holes and neither touches the outline, which Revit refuses. Loop drops a side under Revit's
    // short-curve tolerance (about 0.8 mm), so by such a side a hole's corner can lie nearer Revit's loop than 1 mm.
    public static List<IReadOnlyList<Core.PointMm>> HolesOffLot(Document doc, Core.ModelState state, List<XYZ> corners, Placement placement) =>
        Core.LotTerrain.HolesOffLot(corners.Select(placement.ToCsv).ToList(),
            Holes(doc, state).Select(h => (IReadOnlyList<Core.PointMm>)h.Select(placement.ToCsv).ToList()).ToList());

    // A ring without its closing point (the first again at the end).
    private static List<XYZ> Open(List<XYZ> ring)
    {
        if (ring.Count > 1 && ring[0].IsAlmostEqualTo(ring[^1]))
        {
            ring.RemoveAt(ring.Count - 1);
        }
        return ring;
    }

    // An exploded plan has no import, only curves on GRUND and RAMME; a redraw would draw over it, so Refresh leaves it
    // alone. Both layers, as an office's own "GRUND" line style alone isn't a Jega plan.
    public static bool Exploded(Document doc)
    {
        var layers = new FilteredElementCollector(doc).OfCategory(BuiltInCategory.OST_Lines).WhereElementIsNotElementType()
            .OfType<CurveElement>().Select(c => c.LineStyle?.Id).OfType<ElementId>().Distinct()
            .Select(id => (doc.GetElement(id) as GraphicsStyle)?.GraphicsStyleCategory?.Name).ToList();
        return new[] { Layer, Core.SiteplanLayers.Frame }.All(l => layers.Contains(l, StringComparer.OrdinalIgnoreCase));
    }

    // Imported, not linked (a link is a surveyor's or a colleague's DWG), named as Jega names it and with a lot on GRUND,
    // so another office's drawing with a GRUND layer isn't taken for Jega's.
    public static List<ImportInstance> SiteplanImports(Document doc)
    {
        var options = new Options { ComputeReferences = false, IncludeNonVisibleObjects = true };
        return new FilteredElementCollector(doc).OfClass(typeof(ImportInstance)).Cast<ImportInstance>()
            .Where(i => !i.IsLinked && doc.GetElement(i.GetTypeId())?.Name is { } name
                && name.Contains("siteplan", StringComparison.OrdinalIgnoreCase))
            .Where(i => i.get_Geometry(options) is { } g && Rings(doc, g).Any())
            .ToList();
    }

    // $z in feet. Sides shorter than Revit's short-curve tolerance are dropped, as Revit refuses them.
    public static CurveLoop Loop(Document doc, List<XYZ> corners, double z)
    {
        var loop = new CurveLoop();
        for (var k = 0; k < corners.Count; k++)
        {
            var (a, b) = (corners[k], corners[(k + 1) % corners.Count]);
            if (a.DistanceTo(b) > doc.Application.ShortCurveTolerance)
            {
                loop.Append(Line.CreateBound(new XYZ(a.X, a.Y, z), new XYZ(b.X, b.Y, z)));
            }
        }
        return loop;
    }

    // Every polyline on the GRUND layer, in model coordinates: the instance geometry is already transformed.
    private static IEnumerable<List<XYZ>> Rings(Document doc, GeometryElement geometry)
    {
        foreach (var obj in geometry)
        {
            if (obj is GeometryInstance gi)
            {
                foreach (var ring in Rings(doc, gi.GetInstanceGeometry()))
                {
                    yield return ring;
                }
            }
            else if (obj is PolyLine pl && IsLayer(doc, pl.GraphicsStyleId))
            {
                var pts = pl.GetCoordinates().Select(p => new XYZ(p.X, p.Y, 0)).ToList();
                if (pts.Count > 1 && pts[0].IsAlmostEqualTo(pts[^1]))
                {
                    pts.RemoveAt(pts.Count - 1);
                }
                if (pts.Count >= 3)
                {
                    yield return pts;
                }
            }
        }
    }

    private static bool IsLayer(Document doc, ElementId styleId) =>
        doc.GetElement(styleId) is GraphicsStyle style && string.Equals(style.GraphicsStyleCategory?.Name, Layer, StringComparison.OrdinalIgnoreCase);

    // mm from Revit's internal origin.
    private static List<Core.PointMm> Mm(List<XYZ> ring) => [.. ring.Select(Units.MmOf)];
}
