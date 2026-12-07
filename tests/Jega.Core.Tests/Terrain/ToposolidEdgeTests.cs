using Jega.Core;

namespace Jega.Core.Tests;

// The edge points a Toposolid is made with: Revit leaves points out on its own when given every 400 mm, so it is given
// only those the edge needs, and every one left out still lies within the tolerance (10 mm) of the edge made.
public class ToposolidEdgeTests
{
    // A 2.4 m square, a point every 400 mm round it (24), the corners at 0, 6, 12 and 18; $z the height at each.
    private static PointMm3[] Square(Func<double, double, double> z) =>
    [
        .. Enumerable.Range(0, 6).Select(i => new PointMm3(i * 400, 0, z(i * 400, 0))),
        .. Enumerable.Range(0, 6).Select(i => new PointMm3(2400, i * 400, z(2400, i * 400))),
        .. Enumerable.Range(0, 6).Select(i => new PointMm3(2400 - i * 400, 2400, z(2400 - i * 400, 2400))),
        .. Enumerable.Range(0, 6).Select(i => new PointMm3(0, 2400 - i * 400, z(0, 2400 - i * 400))),
    ];

    private static readonly int[] Corners = [0, 6, 12, 18];

    [Fact]
    public void An_even_slope_needs_only_the_corners()
    {
        Assert.Equal(Corners, ToposolidEdge.Kept(Square((x, y) => 10_000 + x / 10 + y / 20), Corners));
        Assert.Equal(Corners, ToposolidEdge.Kept(Square((_, _) => 10_000), Corners));
    }

    // A knee at x = 1200, on the south and the north side: the line from corner to corner would be 120 mm off there.
    [Fact]
    public void A_knee_is_kept()
    {
        var ring = Square((x, _) => 10_000 + Math.Min(x, 1200) / 5);
        Assert.Equal([0, 3, 6, 12, 15, 18], ToposolidEdge.Kept(ring, Corners));
    }

    // Up to the tolerance in height a bend is left out; past it, kept.
    [Fact]
    public void A_bend_within_the_tolerance_is_left_out()
    {
        double Bump(double x, double y, double mm) => y == 0 && x == 1200 ? 10_000 + mm : 10_000;
        Assert.Equal(Corners, ToposolidEdge.Kept(Square((x, y) => Bump(x, y, 9.9)), Corners));
        Assert.Equal([0, 3, 6, 12, 18], ToposolidEdge.Kept(Square((x, y) => Bump(x, y, 10.1)), Corners));
        Assert.Equal([0, 3, 6, 12, 18], ToposolidEdge.Kept(Square((x, y) => Bump(x, y, -10.1)), Corners));
        Assert.Equal([0, 3, 6, 12, 18], ToposolidEdge.Kept(Square((x, y) => Bump(x, y, 1.1)), Corners, 1));
    }

    // Every corner is kept, also one on a straight side, flat (the lot's outline turns there, so Revit's does too).
    [Fact]
    public void The_corners_are_always_kept()
    {
        var flat = Square((_, _) => 0);
        Assert.Equal([0, 3, 6, 12, 18], ToposolidEdge.Kept(flat, [0, 3, 6, 12, 18]));
        Assert.Equal([0], ToposolidEdge.Kept(flat, []));
        Assert.Empty(ToposolidEdge.Kept([], []));
    }

    // Hilly: the edge made from the points kept, as Revit's boundary runs between them, is within the tolerance at
    // every edge point (ToposolidCheck measures it so), and the side over the ring's first point is no exception.
    [Fact]
    public void No_point_left_out_is_off_the_edge_made_by_more_than_the_tolerance()
    {
        var ring = Square((x, y) => 10_000 + 1000 * Math.Sin(x / 7000) * Math.Cos(y / 5000) + (x == 0 && y == 400 ? 50 : 0));
        var kept = ToposolidEdge.Kept(ring, Corners);
        Assert.Contains(23, kept);
        Assert.True(kept.Count > Corners.Length + 1 && kept.Count < ring.Length, $"{kept.Count} kept");
        var check = ToposolidCheck.Check([.. kept.Select(i => ring[i])], new EdgeLine(ring, [ring.Length]));
        Assert.Equal(ring.Length, check.Measured);
        Assert.True(Math.Abs(check.Worst) <= Tolerances.ToposolidEdgeMm, $"{check.Worst} mm");
        Assert.Equal(0, check.VertexWorst, 9);
    }
}
