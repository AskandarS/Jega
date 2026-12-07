using Autodesk.Revit.DB;
using Jega.Core;

namespace Jega.Revit;

// Where a Toposolid lies against the terrain it was made from (ToposolidCheck), in mm from Revit's internal origin.
// Each call reads the vertices afresh.
internal static class ToposolidVertices
{
    // Any size finds the same (PlanIndex); this one keeps the cells few on a large lot and small for the radii.
    private const double CellMm = 300;

    private static List<PointMm3> Of(Toposolid solid) =>
        solid.GetSlabShapeEditor().SlabShapeVertices.Cast<SlabShapeVertex>().Select(v => Units.Mm3Of(v.Position)).ToList();

    private static List<PointMm3> Mm(List<XYZ> edge) => edge.Select(Units.Mm3Of).ToList();

    // The edge in the model ($edge, feet) as Core measures along it, ring by ring ($rings: LotTerrainResult.Rings).
    public static EdgeLine Line(List<XYZ> edge, IReadOnlyList<int> rings) => new(Mm(edge), rings);

    // Only on the plan, by the lot's $corners (LotTerrainResult.Corners): whether its height is right is checked and put
    // right in ExistingToposolid.Keep.
    public static bool InPlace(Toposolid solid, List<XYZ> corners) => ToposolidCheck.InPlace(Of(solid), Mm(corners));

    public static bool Followed(Toposolid solid, List<XYZ> corners) => ToposolidCheck.Followed(Of(solid), Mm(corners));

    public static int OnVertex(Toposolid solid, List<XYZ> points) => ToposolidCheck.OnVertex(new PlanIndex(Of(solid), CellMm), Mm(points));

    // $made: the points it was made with (the edge points sent and those inside), feet.
    public static (double Median, int Count) Shift(Toposolid solid, List<XYZ> made) => ToposolidCheck.Shift(Of(solid), Mm(made));

    public static EdgeCheck Check(Toposolid solid, EdgeLine edge) => ToposolidCheck.Check(Of(solid), edge);

    // The top as Revit made it against the terrain at the nodes left out ($leftOut, feet), logged.
    // Outside the transactions: a fault here is never taken for Revit refusing the Toposolid.
    public static void LogBetween(Toposolid solid, List<XYZ> leftOut)
    {
        var clock = System.Diagnostics.Stopwatch.StartNew();
        var (median, worst, measured, over) = ToposolidCheck.Between(Top(solid), Mm(leftOut));
        Core.Log.Info("Toposolid checked", ("what", "between"), ("left_out", leftOut.Count), ("measured", measured),
            ("median_mm", Core.Log.Number(median, "0")), ("worst_mm", Core.Log.Number(worst, "0.#")),
            ("tolerance_mm", Tolerances.ToposolidInsideMm), ("over", over), ("ms", clock.ElapsedMilliseconds));
    }

    // The triangles of the faces that look up; the sides and the bottom lie under or beside them.
    private static List<(PointMm3 A, PointMm3 B, PointMm3 C)> Top(Toposolid solid)
    {
        var triangles = new List<(PointMm3, PointMm3, PointMm3)>();
        if (solid.get_Geometry(new Options { DetailLevel = ViewDetailLevel.Fine }) is not { } geometry)
        {
            return triangles;
        }
        foreach (var body in geometry.OfType<Solid>())
        {
            foreach (Face face in body.Faces)
            {
                var mesh = face.Triangulate();
                if (mesh is null || mesh.NumTriangles == 0 || face.Project(mesh.get_Triangle(0).get_Vertex(0)) is not { } on
                    || face.ComputeNormal(on.UVPoint).Z <= 0.1)
                {
                    continue;
                }
                for (var t = 0; t < mesh.NumTriangles; t++)
                {
                    var tri = mesh.get_Triangle(t);
                    triangles.Add((Units.Mm3Of(tri.get_Vertex(0)), Units.Mm3Of(tri.get_Vertex(1)), Units.Mm3Of(tri.get_Vertex(2))));
                }
            }
        }
        return triangles;
    }

    // Every time it is measured, by Core's edge point numbers, so the worst can be looked up against the terrain.
    // Outside the transaction's try, so a fault here is never taken for Revit refusing the Toposolid.
    // $edgeSent beside the boundary: fewer vertices on it than edge points sent is Revit leaving some out.
    public static void Log(string what, int edgeCount, EdgeCheck check, (double Median, int Count)? shift = null, int? edgeSent = null) =>
        Core.Log.Info("Toposolid checked", ("what", what), ("edge", edgeCount), ("edge_sent", edgeSent), ("measured", check.Measured),
            ("median_mm", shift is { } s ? Core.Log.Number(s.Median, "0.#") : null), ("median_of", shift?.Count),
            ("worst_mm", check.WorstAt < 0 ? null : Core.Log.Number(check.Worst, "0")),
            ("worst_at", check.WorstAt < 0 ? null : (object)check.WorstAt),
            ("unmeasured", check.Unmeasured.Count == 0 ? null : ToposolidCheck.Ranges(check.Unmeasured)),
            // Every vertex on the boundary too, so a notch between edge points can't hide: the worst by the edge point
            // it follows and its place in the model (mm from the internal origin).
            ("boundary", check.Boundary),
            // All its vertices beside the points it was made with (draw's points=): Revit dropping points inside shows.
            ("vertices", check.Vertices),
            ("vertex_worst_mm", check.VertexWorstAt is null ? null : Core.Log.Number(check.VertexWorst, "0")),
            ("vertex_worst_after", check.VertexWorstAt is null ? null : (object)check.VertexWorstAfter),
            ("vertex_worst_xy", check.VertexWorstAt is { } at ? $"{Core.Log.Number(at.X, "0")};{Core.Log.Number(at.Y, "0")}" : null));
}
