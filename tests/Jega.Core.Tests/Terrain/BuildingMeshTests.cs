using Jega.Core;

namespace Jega.Core.Tests;

public class BuildingMeshTests
{
    private const float Ground = 10000;

    // 100 × 100 cells of 400 mm, the first cell's middle at (200, 200): the ground at 10 m, $roof's height in m (null: ground).
    private static SiteSurface Site(Func<double, double, double?> roof, params IReadOnlyList<PointMm>[] rings)
    {
        const int n = 100;
        var (ground, top) = (new float[n * n], new float[n * n]);
        for (var j = 0; j < n; j++)
        {
            for (var i = 0; i < n; i++)
            {
                ground[j * n + i] = Ground;
                top[j * n + i] = (float)(roof((200 + i * 400) / 1000.0, (200 + j * 400) / 1000.0) * 1000 ?? Ground);
            }
        }
        return SiteSurface.Make(200, 200, 400, n, n, ground, top, rings);
    }

    private static List<PointMm> Rectangle(double x1, double y1, double x2, double y2) => [new(x1 * 1000, y1 * 1000), new(x2 * 1000, y1 * 1000), new(x2 * 1000, y2 * 1000), new(x1 * 1000, y2 * 1000)];

    private static ContextBuilding Building(IReadOnlyList<PointMm> ring, RoofGrid? roof, double top = 16000) => new(false, null, Ground, top, ring, roof);

    private static RoofGrid Roof(IReadOnlyList<PointMm> ring, SiteSurface site) => BuildingMesh.Read(ring, site, Ground)!;

    // A closed shell: every edge of a triangle is an edge of another, the other way.
    private static int Open(List<Triangle3> triangles)
    {
        var edges = new Dictionary<(PointMm3, PointMm3), int>();
        foreach (var t in triangles)
        {
            foreach (var edge in new[] { (t.A, t.B), (t.B, t.C), (t.C, t.A) })
            {
                edges[edge] = edges.GetValueOrDefault(edge) + 1;
            }
        }
        return edges.Count(e => edges.GetValueOrDefault((e.Key.Item2, e.Key.Item1)) != e.Value);
    }

    // The volume inside a closed shell, m³ (the divergence theorem); positive when its triangles face out.
    private static double Volume(List<Triangle3> triangles) => triangles.Sum(t =>
        ((t.A.X * (t.B.Y * t.C.Z - t.B.Z * t.C.Y)) - (t.A.Y * (t.B.X * t.C.Z - t.B.Z * t.C.X)) + (t.A.Z * (t.B.X * t.C.Y - t.B.Y * t.C.X))) / 6) / 1e9;

    private static double Gable(double y) => 14 + 4 * (1 - Math.Abs(y - 15) / 5);

    [Fact]
    public void A_flat_roof_is_read_without_the_ground_at_its_edge()
    {
        var site = Site((x, y) => x > 5 && x < 15 && y > 5 && y < 13 ? 16 : null);
        Assert.All(Roof(Rectangle(5, 5, 15, 13), site).Z, z => Assert.Equal(16000, z));
    }

    [Fact]
    public void A_cell_down_to_the_ground_doesn_t_pull_the_roof_down()
    {
        var site = Site((x, y) => x > 9 && x < 10 && y > 8 && y < 9 ? 10 : 16);
        Assert.Equal(11500, Roof(Rectangle(5, 5, 15, 13), site).Z.Min());
    }

    // The site is 40 × 40 m: a building over its edge is read from the cells it has, one beyond it not at all.
    [Fact]
    public void A_building_over_the_site_s_edge_is_read_from_the_cells_inside_it()
    {
        var ring = Rectangle(35, 35, 45, 45);
        var site = Site((_, _) => 16, ring);
        var roof = Roof(ring, site);
        Assert.Equal((35000, 35000, 13, 13), (roof.X0, roof.Y0, roof.Nx, roof.Ny));
        Assert.All(roof.Z, z => Assert.Equal(16000, z));
        Assert.True(site.Indoors(39800, 39800));
        Assert.False(site.Indoors(34000, 34000));
    }

    [Fact]
    public void A_building_beyond_the_site_has_no_roof_and_no_cells_indoors()
    {
        var ring = Rectangle(50, 50, 60, 60);
        var site = Site((_, _) => 16, ring);
        Assert.Null(BuildingMesh.Read(ring, site, Ground));
        Assert.False(site.Indoors(39800, 39800));
    }

    [Fact]
    public void A_narrow_building_has_no_roof_and_is_flat_at_its_top()
    {
        var ring = Rectangle(5, 5, 6, 20);
        Assert.Null(BuildingMesh.Read(ring, Site((_, _) => 16), Ground));

        var triangles = BuildingMesh.Triangles(Building(ring, null));
        Assert.Equal(0, Open(triangles));
        Assert.Equal(1 * 15 * 6, Volume(triangles), 3);
        Assert.Equal(16000, triangles.Max(t => t.A.Z));
    }

    [Fact]
    public void A_flat_roof_makes_the_box_it_was()
    {
        var ring = Rectangle(5, 5, 15, 13);
        var triangles = BuildingMesh.Triangles(Building(ring, Roof(ring, Site((_, _) => 16))));
        Assert.Equal(0, Open(triangles));
        Assert.Equal(10 * 8 * 6, Volume(triangles), 3);
    }

    [Fact]
    public void A_gable_keeps_its_peak_where_it_is_on_the_end_wall()
    {
        var ring = Rectangle(5, 10, 15, 20);
        var triangles = BuildingMesh.Triangles(Building(ring, Roof(ring, Site((_, y) => Gable(y)))));
        Assert.Equal(0, Open(triangles));
        var endWall = triangles.SelectMany(t => new[] { t.A, t.B, t.C }).Where(p => p.X == 5000).ToList();
        var peak = endWall.MaxBy(p => p.Z);
        Assert.InRange(peak.Z, 17500, 18100);
        Assert.InRange(peak.Y, 14600, 15400);
        // The eaves are read 0.5 m in: lower than the ridge, not down at the ground.
        Assert.InRange(endWall.Where(p => p.Y == 10000 && p.Z > Ground).Min(p => p.Z), 14000, 15000);
        // A box to the eaves (100 m² × 4 m) and the roof above it (100 m² × 2 m on average), and a little more where the
        // edge takes the height read 0.5 m in.
        Assert.InRange(Volume(triangles), 600, 615);
    }

    [Fact]
    public void Any_outline_turned_and_moved_any_way_is_one_closed_shell()
    {
        // Shapes with notches and courtyards, at many turns and offsets over a sloping, bumpy roof.
        (double X, double Y)[][] shapes =
        [
            [(-6, -4), (6, -4), (6, 4), (-6, 4)],
            [(-6, -6), (6, -6), (6, 0), (0, 0), (0, 6), (-6, 6)],
            [(-7, -6), (-3, -6), (-3, -1), (3, -1), (3, -6), (7, -6), (7, 6), (3, 6), (3, 1), (-3, 1), (-3, 6), (-7, 6)],
            [(-8, -5), (8, -5), (8, 5), (5, 5), (5, -1), (2, -1), (2, 5), (-2, 5), (-2, -1), (-5, -1), (-5, 5), (-8, 5)],
        ];
        var random = new Random(7);
        var site = Site((x, y) => 15 + 0.1 * x + 0.2 * y + Math.Sin(x * 1.3) * 0.4 + Math.Cos(y * 0.9) * 0.3);
        var (open, runs) = (0, 0);
        foreach (var shape in shapes)
        {
            for (var run = 0; run < 150; run++)
            {
                var (a, cx, cy) = (random.NextDouble() * 2 * Math.PI, 18 + random.NextDouble() * 4, 18 + random.NextDouble() * 4);
                List<PointMm> ring = [.. shape.Select(p => new PointMm(
                    Math.Round((cx + p.X * Math.Cos(a) - p.Y * Math.Sin(a)) * 1000), Math.Round((cy + p.X * Math.Sin(a) + p.Y * Math.Cos(a)) * 1000)))];
                var triangles = BuildingMesh.Triangles(Building(ring, Roof(ring, site)));
                Assert.NotEmpty(triangles);
                Assert.True(Volume(triangles) > 0);
                open += Open(triangles) > 0 ? 1 : 0;
                runs++;
            }
        }
        Assert.True(open == 0, $"{open} of {runs} shells are open");
    }

    // GeoDanmark gives outlines either way round; the mesh turns them by the sign of the area.
    [Fact]
    public void A_clockwise_outline_gives_the_same_shell_as_counter_clockwise()
    {
        var site = Site((x, y) => 15 + 0.1 * x + 0.2 * y);
        List<PointMm> ring = [new(14000, 16000), new(26000, 16000), new(26000, 24000), new(14000, 24000)];
        List<PointMm> clockwise = [.. Enumerable.Reverse(ring)];
        var ccw = BuildingMesh.Triangles(Building(ring, Roof(ring, site)));
        var cw = BuildingMesh.Triangles(Building(clockwise, Roof(clockwise, site)));
        Assert.True(Volume(ccw) > 0);
        Assert.Equal(Volume(ccw), Volume(cw), 6);
        Assert.Equal(0, Open(cw));
    }

    [Fact]
    public void An_outline_that_crosses_itself_has_no_triangles()
    {
        List<PointMm> ring = [new(5000, 5000), new(15000, 15000), new(15000, 5000), new(5000, 15000)];
        Assert.Empty(BuildingMesh.Triangles(Building(ring, null)));
    }

    private static string File(string surface) => $$"""{"version":1,"units":"mm","buildings":[{"own":false,"base":0,"top":6000,"ring":[[0,0],[4000,0],[4000,4000],[0,4000]]}]{{surface}}}""";

    [Fact]
    public void The_site_goes_through_the_file_and_back_and_gives_the_roofs()
    {
        List<PointM> ring = [new(1002, 2002), new(1006, 2002), new(1006, 2006), new(1002, 2006), new(1002, 2002)];
        const int n = 40;
        var ground = Enumerable.Repeat(10f, n * n).ToArray();
        var surface = (float[])ground.Clone();
        for (var j = 0; j < n; j++)
        {
            for (var i = 0; i < n; i++)
            {
                var (x, y) = (1000 + (i + 0.5) * 0.4, 2016 - (j + 0.5) * 0.4);
                surface[j * n + i] = x > 1002 && x < 1006 && y > 2002 && y < 2006 ? 13 + (float)(y - 2002) : 10;
            }
        }
        var dtm = new Dtm(1000, 2016, 0.4, 0.4, n, n, ground);
        var dsm = new Dtm(1000, 2016, 0.4, 0.4, n, n, surface);
        var json = Context.Write([new Feature([ring], [])], dtm, dsm, [new(1000, 2000), new(1001, 2000), new(1001, 2001)], (1000, 2000, 1016, 2016), 1000, 2000);

        var roof = Context.Parse(json)[0].Roof!;
        Assert.Equal(400, roof.Step);
        // South to north as the surface: rows from the south.
        Assert.InRange(roof.At(4000, 3000), 13800, 14200);
        Assert.InRange(roof.At(4000, 5000), 15800, 16200);
        var site = Context.Surface(json)!;
        Assert.True(site.Indoors(4000, 4000));
        Assert.False(site.Indoors(8000, 8000));
        Assert.Equal(10000, site.GroundAt(4000, 4000));
    }

    [Fact]
    public void The_file_keeps_the_fields_a_later_jega_reads()
    {
        const int n = 4;
        var heights = Enumerable.Repeat(10f, n * n).ToArray();
        var dtm = new Dtm(1000, 2016, 0.4, 0.4, n, n, heights);
        var json = Context.Write([], dtm, dtm, [new(1000, 2000), new(1001, 2000), new(1001, 2001)], (1000, 2000, 1016, 2016), 1000, 2000);

        using var doc = System.Text.Json.JsonDocument.Parse(json);
        Assert.Equal(1, doc.RootElement.GetProperty("version").GetInt32());
        var surface = doc.RootElement.GetProperty("surface");
        Assert.False(surface.GetProperty("buffered").GetBoolean());
        Assert.Equal(0, surface.GetProperty("beyond").GetArrayLength());
    }

    [Fact]
    public void A_file_from_before_the_site_is_read_and_flat()
    {
        Assert.Null(Context.Parse(File(""))[0].Roof);
        Assert.Null(Context.Surface(File("")));
    }

    [Fact]
    public void A_site_that_doesn_t_add_up_is_a_damaged_file()
    {
        var heights = SiteSurface.Pack([1000, 2000, 3000], [1000, 2000, 3000]);
        Assert.Throws<ContextException>(() => Context.Parse(File($$""","surface":{"x0":0,"y0":0,"step":400,"nx":2,"ny":2,"heights":"{{heights}}","beyond":[]}""")));
        Assert.Throws<ContextException>(() => Context.Parse(File(""","surface":{"x0":0,"y0":0,"step":400,"nx":2,"ny":2,"heights":"AAAA","beyond":[]}""")));
    }

    [Fact]
    public void No_data_is_read_past()
    {
        var heights = SiteSurface.Pack([float.NaN, 0, 0, 0], [float.NaN, 0, 0, 0]);
        var json = File($$""","surface":{"x0":200,"y0":200,"step":400,"nx":2,"ny":2,"heights":"{{heights}}","beyond":[]}""");
        Assert.Null(Context.Surface(json)!.GroundAt(200, 200));
    }

    [Fact]
    public void The_heights_come_back_to_their_rounding()
    {
        float[] ground = [12340, 12344, float.NaN, -2500, 170000];
        float[] surface = [12340, 25001, 9000, float.NaN, 170000];
        var (g, s) = SiteSurface.Unpack(SiteSurface.Pack(ground, surface), 5);
        Assert.Equal([12340, 12340, float.NaN, -2500, 170000], g);
        Assert.Equal([12340, 25000, 9000, float.NaN, 170000], s);
    }

    [Fact]
    public void Buildings_beyond_the_drawn_ones_are_indoors_but_not_masses()
    {
        const int n = 40;
        var ground = Enumerable.Repeat(10f, n * n).ToArray();
        var dtm = new Dtm(1000, 2016, 0.4, 0.4, n, n, ground);
        var surface = Enumerable.Repeat(10f, n * n).ToArray();
        for (var j = 0; j < n; j++)
        {
            for (var i = 0; i < n; i++)
            {
                var (x, y) = (1000 + (i + 0.5) * 0.4, 2016 - (j + 0.5) * 0.4);
                surface[j * n + i] = x > 1012 && x < 1015 && y > 2012 && y < 2015 ? 16 : 10;
            }
        }
        var dsm = new Dtm(1000, 2016, 0.4, 0.4, n, n, surface);
        List<PointM> ring = [new(1012, 2012), new(1015, 2012), new(1015, 2015), new(1012, 2015)];
        var json = Context.Write([new Feature([ring], [])], dtm, dsm, [new(1000, 2000), new(1001, 2000), new(1001, 2001)],
            (1000, 2000, 1016, 2016), 1000, 2000, null, (1000, 2000, 1005, 2005));

        Assert.Empty(Context.Parse(json));
        Assert.True(Context.Surface(json)!.Indoors(13500, 13500));
    }

    // A roof measured every 0.4 m over the ring's box, a gable along x: its ridge 4 m over its eaves at 14 m.
    private static RoofGrid Measured(double width, double depth)
    {
        var (nx, ny) = ((int)(width * 1000 / 400) + 1, (int)(depth * 1000 / 400) + 1);
        var z = new double[nx * ny];
        for (var j = 0; j < ny; j++)
        {
            for (var i = 0; i < nx; i++)
            {
                z[j * nx + i] = 14000 + 4000 * (1 - Math.Abs(j * 400 - depth * 500) / (depth * 500));
            }
        }
        return new RoofGrid(0, 0, 400, nx, ny, z);
    }

    private static (double, double, double, double) Plan(IReadOnlyList<Triangle3> triangles)
    {
        var corners = triangles.SelectMany(t => new[] { t.A, t.B, t.C }).ToList();
        return (corners.Min(p => p.X), corners.Min(p => p.Y), corners.Max(p => p.X), corners.Max(p => p.Y));
    }

    // A hall of 100 × 200 m measured every 0.4 m would be about 250,000 triangles in one mesh: its roof is read on a
    // coarser grid, so it stays under the cap, a closed shell of the same plan and nearly the same ridge.
    [Fact]
    public void A_large_hall_gets_a_coarser_roof_under_the_cap()
    {
        var hall = Building(Rectangle(0, 0, 100, 200), Measured(100, 200), 18000);
        var mesh = Assert.Single(BuildingMesh.All([hall], withLot: true));
        Assert.InRange(mesh.Triangles.Count, 1000, Config.Current.Context.MaxTrianglesPerBuilding);
        Assert.Equal(0, Open([.. mesh.Triangles]));
        Assert.Equal((0, 0, 100000, 200000), Plan(mesh.Triangles));
        Assert.InRange(mesh.Triangles.Max(t => Math.Max(t.A.Z, Math.Max(t.B.Z, t.C.Z))), 17500, 18000);
        Assert.Equal(BuildingShape.Coarser, mesh.Shape);
    }

    [Fact]
    public void A_house_is_as_it_was()
    {
        var ring = Rectangle(5, 5, 15, 13);
        var house = Building(ring, Roof(ring, Site((x, y) => Gable(y))));
        var mesh = Assert.Single(BuildingMesh.All([house], withLot: true));
        Assert.Equal(BuildingMesh.Triangles(house), mesh.Triangles);
        Assert.Equal(BuildingShape.Full, mesh.Shape);
        Assert.Same(house, mesh.Building);
    }

    // A roof that can't get under the cap (here a cap of 20) becomes a flat box at the height most of the roof is under.
    [Fact]
    public void A_roof_over_the_cap_however_coarse_is_a_flat_box()
    {
        var hall = Building(Rectangle(0, 0, 10, 20), Measured(10, 20), 18000);
        var mesh = Assert.Single(BuildingMesh.All([hall], withLot: true, perBuilding: 20, total: 1000));
        Assert.Equal(BuildingShape.Flat, mesh.Shape);
        Assert.Equal(0, Open([.. mesh.Triangles]));
        var tops = mesh.Triangles.SelectMany(t => new[] { t.A.Z, t.B.Z, t.C.Z }).Where(z => z > Ground).Distinct().ToList();
        var roof = hall.Roof!.Z.Order().ToList();
        Assert.Equal(Math.Round(roof[(int)Math.Ceiling(0.9 * roof.Count) - 1]), Assert.Single(tops));
    }

    // Over the cap for all of them, the largest go flat first.
    [Fact]
    public void Over_the_total_the_largest_are_flat_first()
    {
        var small = Building(Rectangle(0, 0, 10, 8), Measured(10, 8), 18000);
        var large = Building(Rectangle(0, 0, 20, 16), Measured(20, 16), 18000);
        var alone = BuildingMesh.All([small, large], withLot: true);
        var total = alone.Sum(m => m.Triangles.Count) - 1;
        var meshes = BuildingMesh.All([small, large], withLot: true, perBuilding: 20_000, total: total);
        Assert.Equal([BuildingShape.Full, BuildingShape.Flat], meshes.Select(m => m.Shape));
        Assert.Same(small, meshes[0].Building);
        Assert.True(meshes.Sum(m => m.Triangles.Count) <= total);
    }

    [Fact]
    public void The_lot_s_own_buildings_only_when_asked()
    {
        var ring = Rectangle(5, 5, 15, 13);
        var own = new ContextBuilding(true, null, Ground, 16000, ring);
        var neighbour = Building(Rectangle(20, 5, 30, 13), null);
        Assert.Equal([neighbour], BuildingMesh.All([own, neighbour], withLot: false).Select(m => m.Building));
        Assert.Equal(2, BuildingMesh.All([own, neighbour], withLot: true).Count);
    }

    [Fact]
    public void A_cancel_stops_it()
    {
        using var cancelled = new CancellationTokenSource();
        cancelled.Cancel();
        Assert.ThrowsAny<OperationCanceledException>(() =>
            BuildingMesh.All([Building(Rectangle(5, 5, 15, 13), null)], withLot: true, ct: cancelled.Token));
    }

    // A building that fails is that fault, as one on a single thread would be, not the parallel loop's AggregateException.
    [Fact]
    public void A_building_that_fails_gives_its_own_fault()
    {
        var broken = Building(Rectangle(5, 5, 15, 13), new RoofGrid(5000, 5000, 400, 26, 21, []));
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            BuildingMesh.All([Building(Rectangle(20, 5, 30, 13), null), broken], withLot: true));
    }

    // Buildings finish on several threads at once; the window's per cent must still only go up.
    [Fact]
    public void The_progress_never_goes_back()
    {
        var buildings = Enumerable.Range(0, 64).Select(i => Building(Rectangle(i * 20, 0, i * 20 + 10, 8), null)).ToList();
        var said = new Said();
        BuildingMesh.All(buildings, withLot: true, progress: said);
        Assert.Equal(64, said.Values.Count);
        Assert.Equal(said.Values.Order(), said.Values);
        Assert.Equal(1, said.Values[^1]);
    }

    // The first report is held a moment, so one said out of order behind it would be heard after it.
    private sealed class Said : IProgress<double>
    {
        private readonly System.Collections.Concurrent.ConcurrentQueue<double> _values = new();
        private int _calls;

        public List<double> Values => [.. _values];

        public void Report(double value)
        {
            if (Interlocked.Increment(ref _calls) == 1)
            {
                Thread.Sleep(50);
            }
            _values.Enqueue(value);
        }
    }

    // One step in the log with how many buildings and triangles, and how many the cap changed.
    [Fact]
    public void It_is_logged_as_a_compute_step_with_its_triangles()
    {
        var hall = Building(Rectangle(0, 0, 100, 200), Measured(100, 200), 18000);
        var lines = new List<string>();
        using (Log.Capture(lines.Add))
        {
            BuildingMesh.All([hall, Building(Rectangle(5, 5, 15, 13), null)], withLot: true);
        }
        Assert.Contains(lines, l => l.Contains("step=compute") && l.Contains("what=buildings") && l.Contains("buildings=2")
            && l.Contains("triangles=") && l.Contains("coarser=1") && l.Contains("capped=true"));
    }
}
