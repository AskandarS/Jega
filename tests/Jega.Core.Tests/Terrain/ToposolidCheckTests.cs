using Jega.Core;
using static Jega.Core.ToposolidCheck;

namespace Jega.Core.Tests;

// Where a Toposolid lies against its terrain (ToposolidVertices asks it with the vertices read in Revit).
public class ToposolidCheckTests
{
    private static PlanIndex Index(params PointMm3[] points) => new(points, 1);

    [Fact]
    public void TheNearestWithinTheRadiusOnThePlan()
    {
        var index = Index(new(0.2, 0.2, 5), new(1.5, 0.2, 6));
        Assert.Equal(new PointMm3(1.5, 0.2, 6), index.Nearest(1.0, 0.2, 0.6));
        Assert.Null(index.Nearest(1.0, 0.2, 0.4));
        // On the radius counts; across a cell's edge, and below 0, too.
        Assert.Equal(new PointMm3(0.2, 0.2, 5), Index(new PointMm3(0.2, 0.2, 5)).Nearest(0.7, 0.2, 0.5));
        Assert.Equal(new PointMm3(-0.1, -0.1, 1), Index(new PointMm3(-0.1, -0.1, 1)).Nearest(0.1, 0.1, 0.3));
    }

    // The cell only says where to look: any size finds the same, so ToposolidVertices may pick it freely.
    [Fact]
    public void The_cell_size_never_changes_what_is_found()
    {
        PointMm3[] vertices = [new(120_004, -35_002, 1), new(120_009, -35_000, 2), new(120_300, -35_300, 3), new(119_999.5, -34_995, 4)];
        (double X, double Y)[] asked = [(120_000, -35_000), (120_305, -35_296), (120_150, -35_150), (119_990, -34_990), (120_008.5, -35_000.3)];
        foreach (var radius in new[] { 1.0, 10 })
        {
            var found = asked.Select(a => new PlanIndex(vertices, 304.8).Nearest(a.X, a.Y, radius)).ToList();
            foreach (var cell in new[] { 1.0, 7, 300, 5000 })
            {
                Assert.Equal(found, asked.Select(a => new PlanIndex(vertices, cell).Nearest(a.X, a.Y, radius)).ToList());
            }
        }
    }

    [Fact]
    public void InPlaceIsAtLeastThreeAndHalf()
    {
        Assert.True(ToposolidCheck.InPlace(3, 6));
        Assert.True(ToposolidCheck.InPlace(4, 8));
        Assert.False(ToposolidCheck.InPlace(3, 7));
        Assert.False(ToposolidCheck.InPlace(2, 2));
    }

    [Fact]
    public void OnVertexCountsTheEdgePointsWithAVertexNear()
    {
        var index = Index(new(0, 0, 0), new(5, 0, 0));
        Assert.Equal(2, ToposolidCheck.OnVertex(index, [new(0.01, 0, 9), new(5, 0.02, 9), new(2.5, 0, 9)], 0.05));
    }

    [Fact]
    public void OnVertex_without_a_radius_uses_its_tolerance()
    {
        var index = Index(new(0, 0, 0), new(1000, 0, 0));
        Assert.Equal(1, ToposolidCheck.OnVertex(index, [new(9.9, 0, 5), new(1010.1, 0, 5)]));
    }

    // A 4 m square, an edge point every metre round it (16), on a plane: z = 1000 + x/10 + y/20.
    private static PointMm3 Terrain(double x, double y) => new(x, y, 1000 + x / 10 + y / 20);

    private static readonly PointMm3[] Ring =
    [
        .. Enumerable.Range(0, 4).Select(i => Terrain(i * 1000, 0)), .. Enumerable.Range(0, 4).Select(i => Terrain(4000, i * 1000)),
        .. Enumerable.Range(0, 4).Select(i => Terrain(4000 - i * 1000, 4000)), .. Enumerable.Range(0, 4).Select(i => Terrain(0, 4000 - i * 1000)),
    ];

    private static readonly EdgeLine Line = new(Ring, [16]);

    [Fact]
    public void A_Toposolid_on_its_edge_points_is_measured_at_all_of_them()
    {
        var check = ToposolidCheck.Check(Ring, Line);
        Assert.Equal((16, 0.0, 16, 0.0), (check.Measured, check.Worst, check.Boundary, check.VertexWorst));
        Assert.Empty(check.Unmeasured);
    }

    // Revit leaves edge points out: the boundary runs straight between the vertices it kept, and is measured there.
    [Fact]
    public void Edge_points_left_out_are_measured_on_the_boundary_between_the_vertices_kept()
    {
        // Every third, and the corners: the boundary turns there.
        var check = ToposolidCheck.Check(Ring.Where((_, i) => i % 3 == 0 || i % 4 == 0).ToList(), Line);
        Assert.Equal(16, check.Measured);
        Assert.Equal(0, check.Worst, 9);
        Assert.Empty(check.Unmeasured);
    }

    // The notch Revit leaves: a vertex of its own a few mm from an edge point, at the sketch's height (0 here). Each
    // edge point lies on a vertex, so only the boundary's vertices show it.
    [Fact]
    public void A_notch_between_the_edge_points_is_found_with_where()
    {
        List<PointMm3> vertices = [.. Ring, new(2003, 0, 0)];
        var check = ToposolidCheck.Check(vertices, Line);
        Assert.Equal((17, 2), (check.Boundary, check.VertexWorstAfter));
        Assert.Equal(-1200.3, check.VertexWorst, 9);
        Assert.Equal(new PointMm3(2003, 0, 0), check.VertexWorstAt);
        Assert.Equal(0, check.Worst, 9);
    }

    // A Toposolid moved off its edge (a site moved since) has no vertex on it: nothing to measure, not "all right".
    [Fact]
    public void Off_its_edge_nothing_is_measured()
    {
        var check = ToposolidCheck.Check(Ring.Select(p => p with { X = p.X + 37, Y = p.Y + 53 }).ToList(), Line);
        Assert.Equal((0, -1, 0), (check.Measured, check.WorstAt, check.Boundary));
        // Every vertex is counted, also those off the edge.
        Assert.Equal(Ring.Count(), check.Vertices);
        Assert.Equal(16, check.Unmeasured.Count);
        Assert.Null(check.VertexWorstAt);
        // A vertex 9.9 mm off the edge is on it; 10.1 mm isn't (Tolerances.OnVertexMm).
        Assert.Equal(1, ToposolidCheck.Check([new(500, 9.9, 0), new(500, 10.1, 0)], Line).Boundary);
    }

    // Each ring is measured along itself: a hole without vertices is unmeasured, the lot's ring is not.
    [Fact]
    public void A_ring_without_vertices_is_unmeasured()
    {
        PointMm3[] hole = [Terrain(1000, 1000), Terrain(2000, 1000), Terrain(2000, 2000)];
        var check = ToposolidCheck.Check(Ring, new EdgeLine([.. Ring, .. hole], [16, 3]));
        Assert.Equal([16, 17, 18], check.Unmeasured);
        Assert.Equal(16, check.Measured);
    }

    // The log's numbers sit beside the receipt's: the worst by its number, with its sign.
    [Fact]
    public void Check_numbers_the_worst_with_its_sign()
    {
        var vertices = Ring.Select((p, i) => p with { Z = p.Z + i switch { 0 => 0.3, 1 => -0.4, 2 => 0.2, _ => 0 } }).ToList();
        var check = ToposolidCheck.Check(vertices, Line);
        Assert.Equal((1, -0.4, 0.0, 16), (check.WorstAt, Math.Round(check.Worst, 9), Math.Round(check.Median, 9), check.Measured));
        Assert.Equal((0.0, 0), ToposolidCheck.Shift([], Ring));
    }

    // Revit left out three in four edge points and put a notch at the sketch's height (0) 3 mm past each: the edge
    // between them sags to 0, but the Toposolid isn't off as a whole, so it must not be built again shifted.
    [Fact]
    public void Many_notches_give_no_shift()
    {
        List<PointMm3> vertices = [.. Ring.Where((_, i) => i % 4 == 0)];
        for (var i = 0; i < Ring.Length; i++)
        {
            if (i % 4 != 0)
            {
                var (a, b) = (Ring[i], Ring[(i + 1) % Ring.Length]);
                vertices.Add(new(a.X + (b.X - a.X) * 0.003, a.Y + (b.Y - a.Y) * 0.003, 0));
            }
        }
        Assert.True(ToposolidCheck.Check(vertices, Line).Median < -1000);
        var (median, count) = ToposolidCheck.Shift(vertices, Ring);
        Assert.False(Shifted(median), $"{median} mm");
        Assert.Equal(4, count);
    }

    // A level lot made with its four corners and the inside: Revit left three corners at the sketch's height (0), the
    // inside is right. The corners alone would say the whole is a metre low; the points inside say it isn't.
    [Fact]
    public void Notched_corners_give_no_shift_when_the_inside_is_right()
    {
        PointMm3[] corners = [new(0, 0, 1000), new(4000, 0, 1000), new(4000, 4000, 1000), new(0, 4000, 1000)];
        var inside = Enumerable.Range(1, 3).SelectMany(i => Enumerable.Range(1, 3).Select(j => new PointMm3(i * 1000, j * 1000, 1000))).ToList();
        List<PointMm3> vertices = [corners[0], .. corners.Skip(1).Select(c => c with { Z = 0 }), .. inside];
        var (median, count) = ToposolidCheck.Shift(vertices, [.. corners, .. inside]);
        Assert.False(Shifted(median), $"{median} mm");
        Assert.Equal(13, count);
    }

    // Two vertices of their own, both 50 mm low, among 16 points the Toposolid was made with: too few to move it all by.
    [Fact]
    public void Too_few_own_vertices_give_no_shift()
    {
        var (median, count) = ToposolidCheck.Shift([Ring[0] with { Z = Ring[0].Z - 50 }, Ring[5] with { Z = Ring[5].Z - 50 }], Ring);
        Assert.Equal((0.0, 2), (median, count));
    }

    // Revit's top at the nodes left out: one off by 40 mm is over the inside's tolerance (25 mm), one off by 20 isn't,
    // one outside every triangle unmeasured.
    [Fact]
    public void Between_measures_the_top_at_the_points_left_out()
    {
        // One square, 0 to 1000 mm, split in two triangles at z 0, 0, 100, 100 (rising to the north).
        PointMm3 a = new(0, 0, 0), b = new(1000, 0, 0), c = new(1000, 1000, 100), d = new(0, 1000, 100);
        (PointMm3, PointMm3, PointMm3)[] top = [(a, b, c), (a, c, d)];
        var (median, worst, measured, over) = ToposolidCheck.Between(top,
            [new(500, 500, 30), new(250, 750, 75), new(900, 100, 10), new(100, 900, 50), new(5000, 5000, 0)]);
        Assert.Equal((4, 1), (measured, over));
        Assert.Equal(40, worst, 6);
        Assert.Equal(20, median, 6);
        Assert.Equal((0d, 0d, 0, 0), ToposolidCheck.Between(top, []));
    }

    // A point Tin left at 25 mm reads back from Revit's feet a few hundredths farther off: not over until 25.1 mm.
    [Theory]
    [InlineData(25.04, 0)]
    [InlineData(-25.1, 0)]
    [InlineData(25.11, 1)]
    [InlineData(-25.2, 1)]
    public void Between_counts_over_only_past_the_tolerance_and_the_read_back(double offMm, int over)
    {
        PointMm3 a = new(0, 0, 0), b = new(1000, 0, 0), c = new(1000, 1000, 0), d = new(0, 1000, 0);
        (PointMm3, PointMm3, PointMm3)[] top = [(a, b, c), (a, c, d)];
        var r = ToposolidCheck.Between(top, [new(500, 400, -offMm)]);
        Assert.Equal((1, over), (r.Measured, r.Over));
        Assert.Equal(offMm, r.Worst, 6);
    }

    [Fact]
    public void Ranges_join_runs_of_numbers()
    {
        Assert.Equal("12-19,40", ToposolidCheck.Ranges([12, 13, 14, 15, 16, 17, 18, 19, 40]));
        Assert.Equal("0,2-3,5", ToposolidCheck.Ranges([0, 2, 3, 5]));
        Assert.Equal("", ToposolidCheck.Ranges([]));
    }

    // Skagens Museum's lot on its real terrain: a Toposolid on the points Jega gives it (as Revit made it there, 860 of
    // 860, 0 mm) is measured whole.
    [Fact]
    public void Skagens_Museum_on_its_points_is_measured_whole()
    {
        // In mm from the address point, as the terrain CSV and the model have it.
        var site = SurroundingsJson.Read(Fixtures.DataText("skagens-museum-surroundings.json"));
        var lot = site.Lot!.Select(p => ProjectOrigin.ToMm(new PointM(site.X, site.Y), p)).ToList();
        var terrain = LotTerrain.Compute(TerrainGrid.Load(Fixtures.DataPath("skagens-museum-terrain.csv")), lot);
        var line = new EdgeLine(terrain.Edge, terrain.Rings);
        List<PointMm3> vertices = [.. terrain.AllPoints];
        var check = ToposolidCheck.Check(vertices, line);
        Assert.Equal((860, 860, 860), (terrain.Edge.Count, check.Measured, check.Boundary));
        Assert.Equal((0.0, 0.0), (Math.Round(check.Worst, 6), Math.Round(check.VertexWorst, 6)));
    }

    // Skagens Museum made only with the edge points it needs: fewer of them, and every edge point still within the
    // tolerance of the boundary they make.
    [Fact]
    public void Skagens_Museum_with_the_edge_points_sent_is_within_the_tolerance_everywhere()
    {
        var site = SurroundingsJson.Read(Fixtures.DataText("skagens-museum-surroundings.json"));
        var lot = site.Lot!.Select(p => ProjectOrigin.ToMm(new PointM(site.X, site.Y), p)).ToList();
        var terrain = LotTerrain.Compute(TerrainGrid.Load(Fixtures.DataPath("skagens-museum-terrain.csv")), lot);
        var check = ToposolidCheck.Check(terrain.Sent, new EdgeLine(terrain.Edge, terrain.Rings));
        Assert.True(terrain.SentEdge.Count < terrain.Edge.Count, $"{terrain.SentEdge.Count} sent");
        Assert.Equal((860, terrain.SentEdge.Count), (check.Measured, check.Boundary));
        Assert.True(Math.Abs(check.Worst) <= Tolerances.ToposolidEdgeMm, $"{check.Worst} mm");
    }

    // Skagens Museum made with the edge points sent, or before with all of them and thinned by Revit to every third
    // and the corners: in place where it was made, not once moved 50 mm or turned 0.1° about the site's 0,0.
    [Fact]
    public void In_place_is_told_by_the_corners_whatever_the_Toposolid_was_made_with()
    {
        var site = SurroundingsJson.Read(Fixtures.DataText("skagens-museum-surroundings.json"));
        var lot = site.Lot!.Select(p => ProjectOrigin.ToMm(new PointM(site.X, site.Y), p)).ToList();
        var terrain = LotTerrain.Compute(TerrainGrid.Load(Fixtures.DataPath("skagens-museum-terrain.csv")), lot);
        var corners = terrain.EdgeCorners!.ToHashSet();
        List<PointMm3> sent = [.. terrain.Sent];
        List<PointMm3> thinned = [.. terrain.Edge.Where((_, i) => i % 3 == 0 || corners.Contains(i)), .. terrain.Inside];
        var (cos, sin) = (Math.Cos(0.1 * Math.PI / 180), Math.Sin(0.1 * Math.PI / 180));
        foreach (var made in new[] { sent, thinned })
        {
            Assert.True(InPlace(made, terrain.Corners));
            Assert.False(InPlace(made.Select(p => p with { X = p.X + 50 }).ToList(), terrain.Corners));
            Assert.False(InPlace(made.Select(p => p with { X = p.X * cos - p.Y * sin, Y = p.X * sin + p.Y * cos }).ToList(), terrain.Corners));
        }
    }

    // The site moved 5 mm: not there yet, so Follow moves it; once moved, the place recorded rounded to a millimetre and
    // 0.001° (ToposolidInputs.Place) still lets it count as followed.
    [Fact]
    public void A_site_moved_a_few_mm_is_not_in_place_until_followed()
    {
        var site = SurroundingsJson.Read(Fixtures.DataText("skagens-museum-surroundings.json"));
        var lot = site.Lot!.Select(p => ProjectOrigin.ToMm(new PointM(site.X, site.Y), p)).ToList();
        var terrain = LotTerrain.Compute(TerrainGrid.Load(Fixtures.DataPath("skagens-museum-terrain.csv")), lot);
        List<PointMm3> made = [.. terrain.Sent];
        var moved = made.Select(p => p with { X = p.X + 5 }).ToList();
        Assert.False(InPlace(moved, terrain.Corners));
        Assert.True(InPlace(made.Select(p => p with { X = p.X + 0.5, Y = p.Y - 0.3 }).ToList(), terrain.Corners));
        Assert.True(Followed(moved, terrain.Corners));
        Assert.False(Followed(made.Select(p => p with { X = p.X + 50 }).ToList(), terrain.Corners));
    }

    // Skagens Museum with its boundary thinned out by Revit, every vertex on the terrain: moved up or down it is still
    // the terrain, though the edge between the vertices sags more than 20 mm, so Keep doesn't make it again.
    [Fact]
    public void A_thinned_Toposolid_moved_is_still_the_terrain()
    {
        var site = SurroundingsJson.Read(Fixtures.DataText("skagens-museum-surroundings.json"));
        var lot = site.Lot!.Select(p => ProjectOrigin.ToMm(new PointM(site.X, site.Y), p)).ToList();
        var terrain = LotTerrain.Compute(TerrainGrid.Load(Fixtures.DataPath("skagens-museum-terrain.csv")), lot);
        var line = new EdgeLine(terrain.Edge, terrain.Rings);
        var check = ToposolidCheck.Check([.. terrain.Edge.Where((_, i) => i % 40 == 0), .. terrain.Inside], line);
        Assert.True(Math.Abs(check.Worst) > Tolerances.ToposolidOffMm, $"{check.Worst} mm");
        Assert.True(StillTheTerrain(check));
        // Said so beside the edge's largest deviation; not on one whose edge is within 20 mm.
        Assert.True(SagsBetween(check));
        Assert.False(SagsBetween(check with { Worst = 20 }));
        // A notch left in it is not.
        Assert.False(StillTheTerrain(check with { VertexWorst = -21 }));
        Assert.False(SagsBetween(check with { VertexWorst = -21 }));
    }

    // A large lot in the country: thousands of edge points and vertices are measured in a few seconds at most (an index
    // on the plan, no search of every vertex against every edge point).
    [Fact]
    public void A_large_lot_is_checked_quickly()
    {
        const int n = 18000;
        var edge = Enumerable.Range(0, n).Select(i => i * 2 * Math.PI / n)
            .Select(t => new PointMm3(600_000 * Math.Cos(t), 800_000 * Math.Sin(t), 10_000 * Math.Sin(3 * t))).ToList();
        var line = new EdgeLine(edge, [n]);
        var inside = Enumerable.Range(0, 300 * 300).Select(i => new PointMm3(-500_000 + i % 300 * 3200, -650_000 + i / 300 * 4400, 0));
        List<PointMm3> vertices = [.. edge.Where((_, i) => i % 7 == 0).Select(p => p with { Z = 0 }), .. inside];
        var clock = System.Diagnostics.Stopwatch.StartNew();
        var check = ToposolidCheck.Check(vertices, line);
        clock.Stop();
        Assert.Equal(n, check.Measured);
        Assert.True(clock.ElapsedMilliseconds < 5000, $"{clock.ElapsedMilliseconds} ms");
    }

    // The upper of the middle two (+ = the Toposolid above the terrain), only where a point it was made with has a
    // vertex of its own within 1 mm: one 1.1 mm off is not counted.
    [Fact]
    public void TheShiftIsTheUpperMedianAtThePointsOnTheirOwnVertex()
    {
        var up = Ring.Select((p, i) => p with { Z = p.Z + (i < 8 ? 0.2 : 0.5) + (i == 15 ? 0.3 : 0) }).ToList();
        Assert.Equal((0.5, 16), Round(ToposolidCheck.Shift(up, Ring)));
        var down = Ring.Select((p, i) => p with { Z = p.Z - (i == 4 ? 2 : 0.1) }).ToList();
        Assert.Equal((-0.1, 16), Round(ToposolidCheck.Shift(down, Ring)));
        var off = Ring.Select((p, i) => i < 7 ? p with { X = p.X + 1.1, Z = p.Z - 50 } : p with { X = p.X + 0.9, Z = p.Z + 3 }).ToList();
        Assert.Equal((3.0, 9), Round(ToposolidCheck.Shift(off, Ring)));
    }

    // Create's 4 points read 500 mm high, the 12 added after it right: measured at Create's alone the shift is Create's,
    // which over all 16 the added ones would outvote; at the added alone, none.
    [Fact]
    public void The_shift_at_Creates_points_is_not_outvoted_by_the_points_added()
    {
        var (created, added) = (Ring.Take(4).ToList(), Ring.Skip(4).ToList());
        List<PointMm3> vertices = [.. created.Select(p => p with { Z = p.Z + 500 }), .. added];
        Assert.Equal((500.0, 4), Round(ToposolidCheck.Shift(vertices, created)));
        Assert.Equal((0.0, 12), Round(ToposolidCheck.Shift(vertices, added)));
        Assert.Equal((0.0, 16), Round(ToposolidCheck.Shift(vertices, Ring)));
    }

    private static (double, int) Round((double Median, int Count) d) => (Math.Round(d.Median, 9), d.Count);

    // Keep's, LevelTo's and ToposolidMaker's tolerances on Revit's measures, in mm: kept as it is under 0.5 mm, Revit
    // 0's move and the level's alike; moved, still the terrain if no vertex on the edge is off by more than 20 mm, and
    // none measured is not; moved back once more than 1 mm off.
    [Fact]
    public void Keep_leaves_it_under_half_a_mm_trusts_it_to_20_mm_and_puts_it_back_over_1_mm()
    {
        Assert.Equal((true, true, true, false, false), (Unmoved(0), Unmoved(0.49), Unmoved(-0.49), Unmoved(0.5), Unmoved(-0.5)));
        static bool Still(int measured, double vertexWorst) => StillTheTerrain(new EdgeCheck(0, 0, measured, [], -1, VertexWorst: vertexWorst));
        Assert.Equal((false, true, true, false), (Still(0, 0), Still(1, 0), Still(40, 20), Still(40, 20.01)));
        Assert.Equal((true, false), (Still(40, -20), Still(40, -20.01)));
        Assert.Equal((false, false, true, true), (Shifted(1), Shifted(-1), Shifted(1.01), Shifted(-1.01)));
    }

    // The receipt of a Toposolid made warns when its edge wasn't measured, something on the old one was lost, or Revit
    // refused the points added after Create; a made one measured whole is no warning.
    [Fact]
    public void The_receipt_warns_on_an_edge_unmeasured_things_lost_or_points_refused()
    {
        Assert.False(MadeWarns(860, 0, addRefused: false));
        Assert.Equal((true, true, true), (MadeWarns(0, 0, false), MadeWarns(860, 2, false), MadeWarns(860, 0, addRefused: true)));
    }

    // "Within 25 mm" only when every point needed for it went in: not at the budget, not with AddPoints refused.
    [Fact]
    public void The_receipt_says_within_the_tolerance_only_with_every_point_needed_in()
    {
        Assert.True(MadeWithin(budgetHit: false, addRefused: false));
        Assert.Equal((false, false, false), (MadeWithin(true, false), MadeWithin(false, true), MadeWithin(true, true)));
    }
}
