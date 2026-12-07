using Jega.Core;

namespace Jega.Core.Tests;

public class LotTerrainTests
{
    // z = 10000 + x / 10 over a 4 × 4 m grid from (-1000, -1000): nodes at -1000, -600, -200, 200, ... 3000; each of
    // $bumps raises one node by Up mm.
    private static TerrainGrid Slope(params (int X, int Y, int Up)[] bumps)
    {
        var lines = new List<string>();
        for (var y = -1000; y <= 3000; y += 400)
        for (var x = -1000; x <= 3000; x += 400)
            lines.Add($"{x},{y},{10000 + x / 10.0 + bumps.Where(b => b.X == x && b.Y == y).Sum(b => b.Up)}");
        return TerrainGrid.Parse(string.Join('\n', lines));
    }

    private static readonly PointMm[] Square = [new(0, 0), new(2400, 0), new(2400, 2400), new(0, 2400)];

    // A ring on GRUND inside the lot is a hole, also with corners on the lot's boundary; the lot itself (either way
    // round), a ring outside it and a line of two points are not.
    [Fact]
    public void A_hole_is_a_smaller_ring_with_its_middle_on_the_lot()
    {
        Assert.True(LotTerrain.IsHole(Square, [new(500, 500), new(1000, 500), new(1000, 1000), new(500, 1000)]));
        Assert.True(LotTerrain.IsHole(Square, [new(0, 0), new(1000, 500), new(500, 1000)]));
        Assert.False(LotTerrain.IsHole(Square, Square));
        Assert.False(LotTerrain.IsHole(Square, [.. Square.Reverse()]));
        Assert.False(LotTerrain.IsHole(Square, [new(3000, 0), new(4000, 0), new(4000, 1000), new(3000, 1000)]));
        Assert.False(LotTerrain.IsHole(Square, [new(500, 500), new(1000, 1000)]));
    }

    // Smaller than the lot by no more than Tolerances.LotItselfMm2 (float noise on the lot drawn again): not a hole.
    [Fact]
    public void A_ring_the_lot_s_size_within_the_tolerance_is_the_lot_itself()
    {
        var shy = 0.5 * Tolerances.LotItselfMm2 / 2400;
        Assert.False(LotTerrain.IsHole(Square, [new(0, 0), new(2400 - shy, 0), new(2400 - shy, 2400), new(0, 2400)]));
        var less = 2 * Tolerances.LotItselfMm2 / 2400;
        Assert.True(LotTerrain.IsHole(Square, [new(0, 0), new(2400 - less, 0), new(2400 - less, 2400), new(0, 2400)]));
    }

    // A hole with a corner in the lot's own corner: Revit refuses loops that touch, so that corner goes into the hole.
    [Fact]
    public void A_hole_touching_the_lot_in_a_corner_is_moved_off_it()
    {
        IReadOnlyList<PointMm> hole = [new(0, 0), new(1000, 500), new(500, 1000)];
        var moved = LotTerrain.HolesOffLot(Square, [hole]).Single();
        Assert.Equal(hole.Skip(1), moved.Skip(1));
        var corner = moved[0];
        Assert.True(Geometry.Inside(hole.ToList(), corner));
        Assert.InRange(Geometry.DistanceToEdges(Square.ToList(), corner), Tolerances.HoleOffLotMm, 2 * Tolerances.HoleOffLotMm);
    }

    // A thin wedge along the lot's side: 1 mm along its bisector is far less than 1 mm off the side, so on until it is.
    [Fact]
    public void A_hole_s_sharp_corner_on_the_side_is_moved_a_whole_mm_off_it()
    {
        IReadOnlyList<PointMm> wedge = [new(500, 0), new(1500, 100), new(1500, 300)];
        var corner = LotTerrain.HolesOffLot(Square, [wedge]).Single()[0];
        Assert.True(Geometry.Inside(wedge.ToList(), corner));
        Assert.True(Geometry.DistanceToEdges(Square.ToList(), corner) >= Tolerances.HoleOffLotMm);
    }

    // An L-shaped lot round an L-shaped hole, their inward corners on each other: the lot has more than 180° there, so
    // the hole's corner is moved into the hole, away from the lot's notch.
    [Fact]
    public void A_hole_s_inward_corner_in_the_lot_s_inward_corner_is_moved_off_it()
    {
        IReadOnlyList<PointMm> lot = [new(0, 0), new(2000, 0), new(2000, 1000), new(1000, 1000), new(1000, 2000), new(0, 2000)];
        IReadOnlyList<PointMm> hole = [new(500, 500), new(1500, 500), new(1500, 1000), new(1000, 1000), new(1000, 1500), new(500, 1500)];
        var moved = LotTerrain.HolesOffLot(lot, [hole]).Single();
        Assert.DoesNotContain(new PointMm(1000, 1000), moved);
        Assert.All(moved.Except(hole), p => Assert.True(Geometry.Inside(hole.ToList(), p)));
        Assert.All(moved, p => Assert.True(Geometry.DistanceToEdges(lot.ToList(), p) >= Tolerances.HoleOffLotMm));
        // The corners are moved each on its own, so a side between two of them would pass the lot's corner nearer
        // than they do; it gets a corner put by it.
        Assert.True(Gap(lot, moved) >= ShortestCurveMm);
    }

    // An L-shaped lot whose inward corner lies on a side of a rectangle, none of whose corners is near: a corner is put
    // there and moved off, and the log counts it.
    [Fact]
    public void A_hole_s_side_on_the_lot_s_inward_corner_is_moved_off_it()
    {
        IReadOnlyList<PointMm> lot = [new(0, 0), new(2000, 0), new(2000, 1000), new(1000, 1000), new(1000, 2000), new(0, 2000)];
        IReadOnlyList<PointMm> hole = [new(1400, 600), new(600, 1400), new(200, 1000), new(1000, 200)];
        var heard = new List<string>();
        IReadOnlyList<PointMm> moved;
        using (Log.Capture(heard.Add))
        {
            moved = LotTerrain.HolesOffLot(lot, [hole]).Single();
        }
        Assert.Equal(5, moved.Count);
        Assert.Equal(hole, moved.Where((_, i) => i != 1));
        Assert.True(Geometry.Inside(hole.ToList(), moved[1]));
        Assert.InRange(Geometry.DistanceToEdges(moved.ToList(), new PointMm(1000, 1000)), 0.99 * Tolerances.HoleOffLotMm,
            2 * Tolerances.HoleOffLotMm);
        Assert.Contains(heard, l => l.Contains("step=holes_off_lot") && l.Contains("lot_corners_on_sides=1"));
        // A side along the lot's side up to the inward corner: moving only its corner on the lot would leave it 0.5 mm off.
        IReadOnlyList<PointMm> along = [new(500, 500), new(1500, 500), new(1500, 1000), new(500, 1000)];
        Assert.True(Gap(lot, LotTerrain.HolesOffLot(lot, [along]).Single()) >= 0.99 * Tolerances.HoleOffLotMm);
    }

    // Lots with corners near a hole's side, by its corners or between them: the corners put there come after the hole's
    // own are moved, so no two sides cross, none is short, and the outlines stay apart.
    [Fact]
    public void A_hole_with_lot_corners_near_its_sides_stays_sound_and_off_the_lot()
    {
        IReadOnlyList<PointMm> lShape = [new(0, 0), new(2000, 0), new(2000, 1000), new(1000, 1000), new(1000, 2000), new(0, 2000)];
        PointMm inward = new(1000, 1000);
        IReadOnlyList<PointMm> bent3 = [new(-1000, 0), new(3, 0), new(1000, -50), new(1100, -50), new(1100, 2000), new(-1000, 2000)];
        IReadOnlyList<PointMm> twin = [new(0, 0), new(2000, 0), new(2000, 2000), new(1000.3, 1000.5), new(1000, 1000.5), new(0, 2000)];
        IReadOnlyList<PointMm> bent1 = [new(-1000, 0), new(0, 0), new(1, -0.5), new(1000, -100), new(1100, -100), new(1100, 2000), new(-1000, 2000)];
        IReadOnlyList<PointMm> bent12 = [new(-1000, 0), new(0, 0), new(1.2, -0.3), new(1000, -400), new(1100, -400), new(1100, 2000), new(-1000, 2000)];
        IReadOnlyList<PointMm> box = [new(0, 0), new(1000, 0), new(1000, 1000), new(0, 1000)];
        IReadOnlyList<PointMm> notch = [new(-1000, -1000), new(0.7, -0.75), new(1000, -1000), new(1000, 2000), new(-1000, 2000)];
        IReadOnlyList<PointMm> spike = [new(-1000, -1000), new(0.92, -1000), new(0.92, -0.42), new(2000, -1000), new(2000, 2000), new(-1000, 2000)];
        (string What, IReadOnlyList<PointMm> Lot, IReadOnlyList<PointMm> Hole)[] cases =
        [
            ("an 11° wedge on the side, the lot bent 3 mm along", bent3, [new(0, 0), new(1000, 100), new(1000, 300)]),
            ("two lot corners 0.3 mm apart 0.5 mm off a side", twin, [new(500, 1000), new(500, 500), new(1500, 500), new(1500, 1000)]),
            ("a lot corner 1 mm along a side and 0.5 mm off", bent1, box),
            ("a lot corner 1.2 mm along a side and 0.3 mm off", bent12, box),
            ("a 20° wedge, the lot corner 1.2 mm along", bent12, [new(0, 0), new(1000, 0), At(new(0, 0), 20, 1000)]),
            ("a corner on the side 1.2 mm from the inward corner", lShape, [new(1001.2, 500), new(1001.2, 1000), new(500, 1000), new(500, 500)]),
            ("a side across the inward corner at 60°, its corner 1.2 mm on", lShape, [At(inward, 150, 1.2), At(inward, -30, 500), new(900, 600)]),
            ("a lot corner 0.7 mm along a side, by a corner just over 1 mm off", notch, box),
            ("a lot corner 0.92 mm along a side, by a corner not moved", spike, box),
            ("an L in an L, sharing the lot's sides", lShape,
                [new(500, 500), new(1500, 500), new(1500, 1000), new(1000, 1000), new(1000, 1500), new(500, 1500)]),
            ("a 90° corner on the inward corner", lShape, [inward, At(inward, 180, 500), At(inward, 270, 500)]),
            ("a 60° corner on the inward corner", lShape, [inward, At(inward, 195, 500), At(inward, 255, 500)]),
            ("a 30° corner on the inward corner", lShape, [inward, At(inward, 210, 500), At(inward, 240, 500)]),
            ("a side across the inward corner, the hole's own 0.9 mm side far off", lShape,
                [new(1400, 600), new(600, 1400), new(200, 1000), At(new(200, 1000), -45, 0.9), new(1000, 200)]),
        ];
        foreach (var (what, lot, hole) in cases)
        {
            AssertSoundAndApart(what, lot, hole);
        }
    }

    // A side from a corner moved clear can still pass a lot's corner under 1 mm: by a second lot corner merged with the
    // first, or by a hole's corner just over 1 mm from the lot's corner, not moved. The log counts it.
    [Fact]
    public void A_side_passing_a_lot_s_corner_under_1_mm_is_logged()
    {
        IReadOnlyList<PointMm> box = [new(0, 0), new(1000, 0), new(1000, 1000), new(0, 1000)];
        IReadOnlyList<PointMm> kinked = [new(-1000, -1000), new(2000, -1000), new(2000, 1050), new(301.9, 1000.9), new(300, 1000), new(-1000, 1050)];
        IReadOnlyList<PointMm> lShape = [new(0, 0), new(2000, 0), new(2000, 1000), new(1000, 1000), new(1000, 2000), new(0, 2000)];
        PointMm inward = new(1000, 1000);
        IReadOnlyList<PointMm> across = [At(inward, 255, 300), At(inward, -15, 500), At(inward, 165, 1.2)];
        (IReadOnlyList<PointMm> Lot, IReadOnlyList<PointMm> Hole, double From, double To)[] cases =
            [(kinked, box, 0.2, 0.3), (lShape, across, 0.7, ShortestCurveMm)];
        foreach (var (lot, hole, from, to) in cases)
        {
            var (moved, notClear, _) = OffLot(lot, hole);
            Assert.InRange(Gap(lot, moved), from, to);
            Assert.True(notClear > 0);
        }
    }

    // A lot's corner by a hole's corner lies near both of its sides: lot_corners_on_sides counts it once.
    [Fact]
    public void A_lot_s_corner_near_two_sides_is_counted_once()
    {
        IReadOnlyList<PointMm> lShape = [new(0, 0), new(2000, 0), new(2000, 1000), new(1000, 1000), new(1000, 2000), new(0, 2000)];
        PointMm inward = new(1000, 1000);
        IReadOnlyList<PointMm> hole = [At(inward, 225, 300), At(inward, -45, 500), At(inward, 135, 1)];
        Assert.Equal(1, OffLot(lShape, hole).OnSides);
    }

    // A hole's corner 0.3 mm from the inward corner, which lies near both of its sides: each gets a corner put HoleOffLotMm
    // along from it, a side just that long, and the hole comes further off than without them.
    [Fact]
    public void Corners_put_HoleOffLotMm_from_a_corner_stuck_by_the_lot_s_corner_stay()
    {
        IReadOnlyList<PointMm> lot = [new(0, 0), new(2000, 0), new(2000, 1000), new(1000, 1000), new(1000, 2000), new(0, 2000)];
        var foot = At(new(1000, 1000), 261.4, 0.05);
        var (a, b) = (At(foot, 171.4, 0.3), At(foot, -8.6, 600));
        IReadOnlyList<PointMm> hole = [At(a, 261.4, 400), At(b, 261.4, 400), b, a];
        var (moved, notClear, onSides) = OffLot(lot, hole);
        Assert.Equal(hole.Count + 2, moved.Count);
        Assert.InRange(Gap(lot, moved), 0.2, Tolerances.HoleOffLotMm);
        Assert.True(notClear > 0);
        Assert.Equal(1, onSides);
    }

    // A hole crossing itself, with the inward corner on a side: with a corner put it would still cross, so it is left
    // without, as it came, and the log says so.
    [Fact]
    public void A_hole_that_would_cross_itself_with_a_corner_put_is_left_without_and_logged()
    {
        IReadOnlyList<PointMm> lot = [new(0, 0), new(2000, 0), new(2000, 1000), new(1000, 1000), new(1000, 2000), new(0, 2000)];
        IReadOnlyList<PointMm> hole = [new(1400, 600), new(600, 1400), new(1000, 200), new(200, 1000)];
        var (moved, notClear, onSides) = OffLot(lot, hole);
        Assert.Equal(hole, moved);
        Assert.Equal(1, notClear);
        Assert.Equal(1, onSides);
    }

    private static PointMm At(PointMm from, double degrees, double mm) =>
        new(from.X + mm * Math.Cos(degrees * Math.PI / 180), from.Y + mm * Math.Sin(degrees * Math.PI / 180));

    // Revit's shortest curve (ShortCurveTolerance, about 0.78 mm): a side shorter is dropped from the loop.
    private const double ShortestCurveMm = 0.78;

    // HolesOffLot on one hole, and its log's corners_not_clear and lot_corners_on_sides (0 when left out).
    private static (IReadOnlyList<PointMm> Hole, int NotClear, int OnSides) OffLot(IReadOnlyList<PointMm> lot, IReadOnlyList<PointMm> hole)
    {
        var heard = new List<string>();
        IReadOnlyList<PointMm> moved;
        using (Log.Capture(heard.Add))
        {
            moved = LotTerrain.HolesOffLot(lot, [hole]).Single();
        }
        var line = heard.First(l => l.Contains("step=holes_off_lot"));
        int Field(string name) => System.Text.RegularExpressions.Regex.Match(line, $@"\b{name}=(\d+)") is { Success: true } m
            ? int.Parse(m.Groups[1].Value) : 0;
        return (moved, Field("corners_not_clear"), Field("lot_corners_on_sides"));
    }

    // The hole as HolesOffLot sends it, sound for Revit, on the lot and apart from it, or the log says it isn't apart.
    private static void AssertSoundAndApart(string what, IReadOnlyList<PointMm> lot, IReadOnlyList<PointMm> input)
    {
        var (hole, notClear, _) = OffLot(lot, input);
        Assert.All(hole, p => Assert.True(Geometry.Inside(lot.ToList(), p), what));
        Assert.True(Gap(lot, hole) >= Tolerances.HoleOffLotMm || notClear > 0, what);
        var n = hole.Count;
        var sides = Enumerable.Range(0, n).Select(k => (A: hole[k], B: hole[(k + 1) % n])).ToList();
        Assert.True(sides.All(s => Math.Sqrt((s.B.X - s.A.X) * (s.B.X - s.A.X) + (s.B.Y - s.A.Y) * (s.B.Y - s.A.Y)) >= ShortestCurveMm), what);
        Assert.True(Gap(lot, hole) >= ShortestCurveMm, what);
        static double Turn(PointMm a, PointMm b, PointMm c) => (b.X - a.X) * (c.Y - a.Y) - (b.Y - a.Y) * (c.X - a.X);
        for (var i = 0; i < n; i++)
        {
            for (var j = i + 2; j < n - (i == 0 ? 1 : 0); j++)
            {
                var ((a, b), (c, d)) = (sides[i], sides[j]);
                Assert.False(Turn(a, b, c) * Turn(a, b, d) < 0 && Turn(c, d, a) * Turn(c, d, b) < 0, what);
            }
        }
    }

    // How near the hole's outline comes to the lot's: the nearest of either's corners to the other's sides.
    private static double Gap(IReadOnlyList<PointMm> lot, IReadOnlyList<PointMm> hole) =>
        Math.Min(hole.Min(p => Geometry.DistanceToEdges(lot.ToList(), p)), lot.Min(p => Geometry.DistanceToEdges(hole.ToList(), p)));

    // A sliver within 1 mm of the side: its bisector runs towards the side, so the corner stays rather than come nearer,
    // and the log's "moved" counts only the corners that did move.
    [Fact]
    public void A_corner_is_never_moved_nearer_the_lot_s_boundary()
    {
        IReadOnlyList<PointMm> sliver = [new(500, 0.9), new(501, 0), new(1500, 0.5)];
        var heard = new List<string>();
        IReadOnlyList<PointMm> moved;
        using (Log.Capture(heard.Add))
        {
            moved = LotTerrain.HolesOffLot(Square, [sliver]).Single();
        }
        Assert.All(moved.Zip(sliver), m => Assert.True(Geometry.DistanceToEdges(Square.ToList(), m.First)
            >= Geometry.DistanceToEdges(Square.ToList(), m.Second)));
        Assert.Equal(sliver[0], moved[0]);
        var count = moved.Zip(sliver).Count(m => m.First != m.Second);
        Assert.Contains(heard, l => l.Contains("step=holes_off_lot")
            && System.Text.RegularExpressions.Regex.IsMatch(l, $@"\bmoved={count}\b"));
    }

    // A corner 0.2 mm outside the lot's side (two sources rounding apart): its first step comes nearer the side as it
    // crosses it, and it goes on until it is 1 mm inside.
    [Fact]
    public void A_corner_just_outside_the_lot_is_moved_inside_it()
    {
        PointMm v = new(500, -0.2);
        IReadOnlyList<PointMm> hole = [v, new(v.X + 1000 * Math.Cos(Math.PI / 6), v.Y + 1000 * Math.Sin(Math.PI / 6)),
            new(v.X + 1000 * Math.Cos(Math.PI / 3), v.Y + 1000 * Math.Sin(Math.PI / 3))];
        var corner = LotTerrain.HolesOffLot(Square, [hole]).Single()[0];
        Assert.True(Geometry.Inside(Square.ToList(), corner));
        Assert.True(Geometry.Inside(hole.ToList(), corner));
        Assert.True(Geometry.DistanceToEdges(Square.ToList(), corner) >= Tolerances.HoleOffLotMm);
    }

    // Sides 1° and 3° off the lot's side: 10 mm along the bisector (Tolerances.HoleOffLotMaxMm) is about 0.35 mm across,
    // so it stops there, and the log says a corner didn't clear.
    [Fact]
    public void A_wedge_too_flat_to_clear_goes_as_far_as_the_cap_and_is_logged()
    {
        IReadOnlyList<PointMm> wedge = [new(500, 0), new(1500, 1000 * Math.Tan(Math.PI / 180)), new(1500, 1000 * Math.Tan(3 * Math.PI / 180))];
        var heard = new List<string>();
        IReadOnlyList<PointMm> moved;
        using (Log.Capture(heard.Add))
        {
            moved = LotTerrain.HolesOffLot(Square, [wedge]).Single();
        }
        Assert.Equal(500 + Tolerances.HoleOffLotMaxMm * Math.Cos(2 * Math.PI / 180), moved[0].X, 6);
        Assert.InRange(Geometry.DistanceToEdges(Square.ToList(), moved[0]), 0.3, Tolerances.HoleOffLotMm);
        Assert.Contains(heard, l => l.Contains("step=holes_off_lot") && l.Contains("corners_not_clear=1"));
    }

    // On the lot's side, not at its corner, and a closing point: the same, and the ring comes back open.
    [Fact]
    public void A_hole_touching_a_side_is_moved_off_it_and_one_inside_is_left()
    {
        IReadOnlyList<PointMm> touching = [new(1200, 0), new(1600, 800), new(800, 800), new(1200, 0)];
        IReadOnlyList<PointMm> inside = [new(500, 1500), new(900, 1500), new(900, 1900)];
        var moved = LotTerrain.HolesOffLot(Square, [touching, inside]);
        Assert.Equal(3, moved[0].Count);
        Assert.Equal(1200, moved[0][0].X, 6);
        Assert.Equal(Tolerances.HoleOffLotMm, moved[0][0].Y, 6);
        Assert.Equal(inside, moved[1]);
    }

    [Fact]
    public void InsideIsEveryNodeByDefault()
    {
        var r = LotTerrain.Compute(Slope(), Square, thin: false);
        // Every node half a step or more from the edge: 200 to 2200 in both directions.
        Assert.Equal(36, r.Inside.Count);
        Assert.Equal(new double[] { 200, 600, 1000, 1400, 1800, 2200 }, r.Inside.Select(p => p.X).Distinct().Order());
        Assert.All(r.Inside, p => Assert.Equal(10000 + p.X / 10, p.Z, 6));
        Assert.Null(r.LeftOut);
    }

    // On a plane the edge's corners carry the whole surface: every node is left out, and none is off.
    [Fact]
    public void A_plane_needs_no_node_inside()
    {
        var r = LotTerrain.Compute(Slope(), Square);
        Assert.Empty(r.Inside);
        Assert.Equal(36, r.LeftOut!.Count);
        Assert.Equal(36, r.NodeCount);
        Assert.Equal((0.0, false), (Math.Round(r.WorstMm, 6), r.BudgetHit));
        static List<PointMm3> Sorted(LotTerrainResult t) => [.. t.AllPoints.OrderBy(p => p.X).ThenBy(p => p.Y)];
        Assert.Equal(Sorted(LotTerrain.Compute(Slope(), Square, thin: false)), Sorted(r));
    }

    // Inside 25 mm: a node 20 mm off the plane is left out, 30 mm off it is sent. The edge 10 mm: a node outside the lot
    // 60 mm up lifts the two edge points beside it 15 mm, and one is sent.
    [Fact]
    public void The_inside_keeps_within_25_mm_and_the_edge_within_10()
    {
        Assert.Equal((10.0, 25.0), (Tolerances.ToposolidEdgeMm, Tolerances.ToposolidInsideMm));
        var within = LotTerrain.Compute(Slope((1400, 1400, 20)), Square);
        Assert.Empty(within.Inside);
        Assert.Equal(20, within.WorstMm, 6);
        Assert.Equal([new PointMm3(1400, 1400, 10140 + 30)], LotTerrain.Compute(Slope((1400, 1400, 30)), Square).Inside);
        var edge = LotTerrain.Compute(Slope((1000, -200, 60)), Square);
        var lifted = Assert.Single(edge.EdgeSent!.Except(edge.EdgeCorners!));
        Assert.Equal(15, edge.Edge[lifted].Z - (10000 + edge.Edge[lifted].X / 10), 6);
    }

    [Fact]
    public void AHoleGetsItsOwnEdgeAndNoNodeInsideIt()
    {
        // A parcel inside the lot that isn't part of it: 0.8 × 0.8 m around the middle node.
        PointMm[] hole = [new(1000, 1000), new(1800, 1000), new(1800, 1800), new(1000, 1800)];
        var r = LotTerrain.Compute(Slope(), Square, holes: [hole], thin: false);
        Assert.Equal(27, r.Inside.Count);  // the 36 of the lot less the 9 in the hole or on its edge, 1000 to 1800
        Assert.DoesNotContain(r.Inside, p => p.X is >= 1000 and <= 1800 && p.Y is >= 1000 and <= 1800);
        Assert.Equal(24 + 8, r.Edge.Count);  // the lot's 9600 mm and the hole's 3200 mm, in 400 mm steps
        Assert.Contains(r.Edge, p => p.X == 1000 && p.Y == 1000);
        // Each its own ring, the lot's first, so the Toposolid's boundary is measured along each (EdgeLine).
        Assert.Equal([24, 8], r.Rings);
        Assert.Equal([24], LotTerrain.Compute(Slope(), Square).Rings);
        Assert.Equal([3], new LotTerrainResult([new(0, 0, 0), new(1, 0, 0), new(0, 1, 0)], []).Rings);
    }

    // On a plane each side is straight in height too: the Toposolid gets only the corners, the lot's and the hole's.
    // The edge stays whole, for the check and the levels.
    [Fact]
    public void The_Toposolid_is_made_with_the_edge_points_it_needs()
    {
        PointMm[] hole = [new(1000, 1000), new(1800, 1000), new(1800, 1800), new(1000, 1800)];
        var r = LotTerrain.Compute(Slope(), Square, holes: [hole]);
        Assert.Equal([0, 6, 12, 18, 24, 26, 28, 30], r.EdgeSent!);
        Assert.Equal(new PointMm3(2400, 0, 10240), r.SentEdge[1]);
        Assert.Equal(32, r.Edge.Count);
        var lines = new List<string>();
        using (Log.Capture(lines.Add))
        {
            LotTerrain.Compute(Slope(), Square);
        }
        Assert.Contains(lines, l => l.Contains("step=compute") && l.Contains("edge=24") && l.Contains("edge_sent=4"));
        Assert.Equal(r.Edge, new LotTerrainResult(r.Edge, []).SentEdge);
    }

    // Made with only the corners (8 of 32 edge points), the Toposolid is in place where it was made, and told by the
    // corners, the lot's and the hole's; 20 mm off it isn't.
    [Fact]
    public void A_Toposolid_made_with_the_corners_alone_is_in_place()
    {
        PointMm[] hole = [new(1000, 1000), new(1800, 1000), new(1800, 1800), new(1000, 1800)];
        var r = LotTerrain.Compute(Slope(), Square, holes: [hole]);
        Assert.Equal([0, 6, 12, 18, 24, 26, 28, 30], r.EdgeCorners!);
        Assert.Equal(r.SentEdge, r.Corners);
        List<PointMm3> made = [.. r.Sent];
        Assert.True(ToposolidCheck.InPlace(made, r.Corners));
        Assert.False(ToposolidCheck.InPlace(made.Select(p => p with { Y = p.Y - 20 }).ToList(), r.Corners));
        Assert.Equal(r.SentEdge, new LotTerrainResult(r.Edge, [], EdgeSent: r.EdgeSent).Corners);
    }

    [Fact]
    public void TheAverageLeavesTheHolesOut()
    {
        // The hole over the lot's high (east) side: without it the average is lower.
        PointMm[] hole = [new(1500, 100), new(2300, 100), new(2300, 2300), new(1500, 2300)];
        var grid = Slope();
        var with = LotTerrain.LevelAt(ProjectOptions.LevelAverage, LotTerrain.Compute(grid, Square, holes: [hole]), grid, Square, null, [hole]);
        var without = LotTerrain.LevelAt(ProjectOptions.LevelAverage, LotTerrain.Compute(grid, Square), grid, Square, null);
        Assert.True(with < without);
    }

    [Fact]
    public void TheEdgeIsSampledLikeTheLevels()
    {
        var r = LotTerrain.Compute(Slope(), Square);
        Assert.Equal(EdgeLevels.Compute(Slope(), Square).Points.Select(p => new PointMm3(p.X, p.Y, p.Terrain)), r.Edge);
        Assert.Equal(24, r.Edge.Count);  // 9600 mm in 400 mm steps
        Assert.Equal(r.Edge.Count + r.NodeCount, r.AllPoints.Count());
    }

    [Fact]
    public void NodesOnOrNearTheEdgeAreLeftOut()
    {
        // The outline runs through the nodes at 200 and 2200: those are on the edge, so only 600 to 1800 remain.
        PointMm[] onNodes = [new(200, 200), new(2200, 200), new(2200, 2200), new(200, 2200)];
        var r = LotTerrain.Compute(Slope(), onNodes, interiorStep: 400, thin: false);
        Assert.Equal(16, r.Inside.Count);
        Assert.Equal(600, r.Inside.Min(p => p.X));
        Assert.Equal(1800, r.Inside.Max(p => p.X));
    }

    [Fact]
    public void FollowsALotThatIsNotConvex()
    {
        // An L: the square without its north-east quarter.
        PointMm[] l = [new(0, 0), new(2400, 0), new(2400, 1200), new(1200, 1200), new(1200, 2400), new(0, 2400)];
        var r = LotTerrain.Compute(Slope(), l, interiorStep: 400, thin: false);
        Assert.Equal(36 - 9, r.Inside.Count);
        Assert.DoesNotContain(r.Inside, p => p.X > 1200 && p.Y > 1200);
    }

    [Fact]
    public void AClosedRingIsTheSameAsAnOpenOne() =>
        Assert.Equal(LotTerrain.Compute(Slope(), Square).AllPoints, LotTerrain.Compute(Slope(), [.. Square, Square[0]]).AllPoints);

    [Fact]
    public void StopsWhenTheLotLeavesTheGrid() =>
        Assert.Throws<TerrainGridException>(() =>
            LotTerrain.Compute(Slope(), [new(0, 0), new(5000, 0), new(5000, 1000), new(0, 1000)]));

    [Theory]
    [InlineData(ProjectOptions.LevelLowest, 10000)]    // the west edge, x = 0
    [InlineData(ProjectOptions.LevelHighest, 10240)]   // the east edge, x = 2400
    [InlineData(ProjectOptions.LevelAverage, 10120)]   // the nodes inside, x = 200 to 2200, average 1200
    [InlineData(ProjectOptions.LevelAddress, 10000)]   // the address point, 0,0
    [InlineData(ProjectOptions.LevelHouse, 10180.5)]   // as Load from Address found it
    public void TheTerrainLevelIsWhereTheSettingsSay(string at, double expected)
    {
        var r = LotTerrain.Compute(Slope(), Square);
        Assert.Equal(expected, LotTerrain.LevelAt(at, r, Slope(), Square, 10180.5)!.Value, 6);
    }

    // The site's 0,0 is the project's origin; the address point lies off it (here 0.5 m east, up the slope).
    [Fact]
    public void TheAddressLevelIsAtTheAddressPointNotTheOrigin()
    {
        var r = LotTerrain.Compute(Slope(), Square);
        Assert.Equal(10050, LotTerrain.LevelAt(ProjectOptions.LevelAddress, r, Slope(), Square, null, addressMm: new PointMm(500, 0))!.Value, 6);
    }

    [Fact]
    public void NoHouseOrAnAddressOffTheGridGivesNoLevel()
    {
        var r = LotTerrain.Compute(Slope(), Square);
        Assert.Null(LotTerrain.LevelAt(ProjectOptions.LevelHouse, r, Slope(), Square, null));
        // A grid that doesn't reach 0,0.
        var lines = new List<string>();
        for (var y = 400; y <= 2800; y += 400)
        for (var x = 400; x <= 2800; x += 400)
            lines.Add($"{x},{y},10000");
        var off = TerrainGrid.Parse(string.Join('\n', lines));
        PointMm[] lot = [new(800, 800), new(2000, 800), new(2000, 2000), new(800, 2000)];
        Assert.Null(LotTerrain.LevelAt(ProjectOptions.LevelAddress, LotTerrain.Compute(off, lot), off, lot, null));
    }

    [Fact]
    public void RefusesASpacingOfZero() =>
        Assert.Throws<ArgumentOutOfRangeException>(() => LotTerrain.Compute(Slope(), Square, interiorStep: 0));

    // Off Revit's thread with Cancel: a cancel stops it between rows, and the progress runs up to 1.
    [Fact]
    public void ACancelStopsIt()
    {
        using var cancelled = new CancellationTokenSource();
        cancelled.Cancel();
        Assert.ThrowsAny<OperationCanceledException>(() => LotTerrain.Compute(Slope(), Square, ct: cancelled.Token));
    }

    [Fact]
    public void ItSaysHowFarItHasCome()
    {
        var heard = new Fractions();
        LotTerrain.Compute(Slope(), Square, progress: heard);
        Assert.NotEmpty(heard.Values);
        Assert.Equal(heard.Values.Order(), heard.Values);
        Assert.Equal(1, heard.Values[^1]);
    }

    // The time and the size to the log, as one step, so a slow Toposolid can be told by its points.
    [Fact]
    public void ItIsLoggedAsAComputeStepWithItsPoints()
    {
        var lines = new List<string>();
        using (Log.Capture(lines.Add))
        {
            LotTerrain.Compute(Slope(), Square);
        }
        Assert.Contains(lines, l => l.Contains("step=compute") && l.Contains("what=toposolid") && l.Contains("edge=24") && !l.Contains("points=")
            && l.Contains("sent=4") && l.Contains("tin_mm=25") && l.Contains("tin_nodes_all=36") && l.Contains("tin_kept=0"));
    }

    // Gentle hills on a 0.4 m grid: z = 10 m ± 0.4 m over some 20 m.
    private static TerrainGrid Hills(int n = 60) =>
        TerrainGrid.FromNodes(0, 0, 400, Nodes(n, (x, y) => 10_000 + 400 * Math.Sin(x / 5_000.0) * Math.Cos(y / 4_000.0)));

    private static double[,] Nodes(int n, Func<double, double, double> z)
    {
        var nodes = new double[n, n];
        for (var i = 0; i < n; i++)
        {
            for (var j = 0; j < n; j++)
            {
                nodes[i, j] = z(i * 400, j * 400);
            }
        }
        return nodes;
    }

    private static readonly PointMm[] HillLot = [new(1000, 1000), new(22000, 1500), new(21000, 22000), new(1500, 21000)];

    // Within the budget every node left out is within the tolerance of the surface sent, measured afresh with the
    // points sent fixed and room for none more.
    [Fact]
    public void The_nodes_left_out_lie_within_the_tolerance()
    {
        var r = LotTerrain.Compute(Hills(), HillLot);
        Assert.False(r.BudgetHit);
        Assert.InRange(r.WorstMm, 0, Tolerances.ToposolidInsideMm);
        Assert.True(r.Inside.Count > 0 && r.LeftOut!.Count > r.Inside.Count, $"{r.Inside.Count} sent, {r.LeftOut?.Count} left out");
        var again = Tin.Thin(r.Sent, r.LeftOut!, Tolerances.ToposolidInsideMm, r.Sent.Count);
        Assert.Empty(again.Added);
        Assert.InRange(again.WorstMm, 0, Tolerances.ToposolidInsideMm);
        // The edge is never a candidate: none of it left out, none of it among the nodes sent.
        var edge = r.Edge.ToHashSet();
        Assert.DoesNotContain(r.LeftOut!, edge.Contains);
        Assert.DoesNotContain(r.Inside, edge.Contains);
    }

    // The fingerprint is of the points sent: the same lot and terrain must give the same, or every Refresh would make
    // the Toposolid again and lose what was done to it by hand.
    [Fact]
    public void The_same_lot_gives_the_same_points_and_fingerprint()
    {
        var (a, b) = (LotTerrain.Compute(Hills(), HillLot), LotTerrain.Compute(Hills(), HillLot));
        Assert.Equal(a.Sent, b.Sent);
        Assert.Equal(ToposolidInputs.SiteInputs(HillLot, a, 200), ToposolidInputs.SiteInputs(HillLot, b, 200));
    }

    // At the budget: no more sent than it, the deviation reached said and logged, larger than the tolerance.
    [Fact]
    public void The_budget_holds_and_says_how_far_off()
    {
        var free = LotTerrain.Compute(Hills(), HillLot);
        var budget = free.SentEdge.Count + free.Inside.Count / 3;
        var lines = new List<string>();
        LotTerrainResult r;
        using (Log.Capture(lines.Add))
        {
            r = LotTerrain.Compute(Hills(), HillLot, budget: budget);
        }
        Assert.True(r.BudgetHit);
        Assert.True(r.Sent.Count <= budget, $"{r.Sent.Count} sent");
        Assert.True(r.WorstMm > Tolerances.ToposolidInsideMm, $"{r.WorstMm} mm");
        Assert.Equal(free.NodeCount, r.NodeCount);
        Assert.Equal(Tin.Thin(r.Sent, r.LeftOut!, Tolerances.ToposolidInsideMm, r.Sent.Count).WorstMm, r.WorstMm, 6);
        Assert.Contains(lines, l => l.Contains("step=compute") && l.Contains("budget_hit=true") && l.Contains($"budget={budget}"));
        Assert.False(free.BudgetHit);
    }

    // A budget under the edge alone: the edge is sent whole, nothing inside, and the budget said hit.
    [Fact]
    public void The_edge_is_sent_whole_over_the_budget()
    {
        var r = LotTerrain.Compute(Hills(), HillLot, budget: 2);
        Assert.True(r.BudgetHit);
        Assert.Empty(r.Inside);
        Assert.Equal(r.SentEdge, r.Sent);
    }

    // A hole's corner on the lot's boundary is an edge point of both rings, sent twice: never a node left out, and
    // counted twice in the budget, as Revit gets it twice.
    [Fact]
    public void An_edge_point_twice_is_sent_and_never_left_out()
    {
        PointMm[] lot = [new(1000, 1000), new(20000, 1000), new(20000, 20000), new(1000, 20000)];
        PointMm[] hole = [new(1000, 1000), new(5000, 2000), new(2000, 5000)];
        var grid = Hills();
        var (thinned, all) = (LotTerrain.Compute(grid, lot, holes: [hole]), LotTerrain.Compute(grid, lot, holes: [hole], thin: false));
        Assert.Equal(2, thinned.SentEdge.Count(p => p.X == 1000 && p.Y == 1000));
        var edge = thinned.Edge.ToHashSet();
        Assert.DoesNotContain(thinned.LeftOut!, edge.Contains);
        Assert.DoesNotContain(thinned.Inside, edge.Contains);
        Assert.Equal(all.Inside.Count, thinned.NodeCount);
        var then = LotTerrain.Compute(grid, lot, interiorStep: 800, holes: [hole], thin: false);
        Assert.Equal(ToposolidInputs.SiteInputs(lot, then with { EdgeSent = null }, 200), ToposolidInputs.EarlierSiteInputs(lot, thinned, 200, grid));
        var budget = thinned.SentEdge.Count + 50;
        var capped = LotTerrain.Compute(grid, lot, holes: [hole], budget: budget);
        Assert.True(capped.BudgetHit);
        Assert.InRange(capped.Sent.Count, budget - 50, budget);
    }

    // The Terrain level's lowest and highest are the lot's, sent or not, so Settings (unthinned) shows where it lands.
    [Fact]
    public void Thinning_leaves_the_levels_as_they_are()
    {
        var grid = Hills();
        var (thinned, all) = (LotTerrain.Compute(grid, HillLot), LotTerrain.Compute(grid, HillLot, thin: false));
        Assert.True(thinned.Inside.Count < all.Inside.Count);
        foreach (var at in ProjectOptions.TerrainLevels)
        {
            Assert.Equal(LotTerrain.LevelAt(at, all, grid, HillLot, 10_500), LotTerrain.LevelAt(at, thinned, grid, HillLot, 10_500));
        }
    }

    [Fact]
    public void The_spacing_is_the_one_asked()
    {
        Assert.Equal(400, LotTerrain.Compute(Slope(), Square).InteriorStepMm);
        Assert.Equal(800, LotTerrain.Compute(Slope(), Square, interiorStep: 800).InteriorStepMm);
    }

    private sealed class Fractions : IProgress<double>
    {
        public List<double> Values { get; } = [];

        public void Report(double value) => Values.Add(value);
    }
}
