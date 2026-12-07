using Jega.Core;

namespace Jega.Core.Tests;

// The thinning keeps its promise against triangles it didn't make: a slow Bowyer-Watson over the points sent,
// shaken a little so each run splits the points on one circle its own way, as Revit may.
public class TinTests
{
    private const double StepMm = 800;

    // A slope, a hill, cm noise as in DHM, and a 150 mm curb across it. $shakeMm moves the inner nodes off the
    // exact grid, so points lie near one circle rather than on it.
    private static List<PointMm3> Terrain(int nx, int ny, int seed = 1, double shakeMm = 0)
    {
        var random = new Random(seed);
        var points = new List<PointMm3>();
        for (var i = 0; i < nx; i++)
        {
            for (var j = 0; j < ny; j++)
            {
                var inner = shakeMm > 0 && i > 0 && j > 0 && i < nx - 1 && j < ny - 1;
                var (dx, dy) = inner ? ((random.NextDouble() - 0.5) * 2 * shakeMm, (random.NextDouble() - 0.5) * 2 * shakeMm) : (0, 0);
                var (x, y) = (1_000_000.4 + i * StepMm + dx, -2_000_000.7 + j * StepMm + dy);
                var z = 12_000 + 0.02 * i * StepMm + 2_000 * Math.Sin(i / 9.0) * Math.Cos(j / 13.0)
                    + random.Next(-30, 31) + (i + 0.3 * j > nx / 2.0 ? 150 : 0);
                points.Add(new(x, y, z));
            }
        }
        return points;
    }

    [Fact]
    public void Every_point_left_out_lies_within_the_tolerance_whichever_way_Revit_splits()
    {
        var points = Terrain(60, 45);
        foreach (var tolerance in new[] { 25.0, 10 })
        {
            var result = Tin.Thin(points, tolerance);
            Assert.False(result.BudgetHit);
            Assert.InRange(result.WorstMm, 0, tolerance);
            Assert.Equal(0, result.OverTolerance);
            Assert.True(result.Points.Count < points.Count);
            Assert.Equal(points.Count, result.Points.Count + result.LeftOut.Count);
            for (var seed = 0; seed < 4; seed++)
            {
                var (worst, missed) = SlowWorst(result.Points, result.LeftOut, seed, 1e-3);
                Assert.True(worst <= tolerance + 1e-6, $"{tolerance} mm, seed {seed}: {worst:0.0} mm");
                Assert.Equal(0, missed);
            }
        }
    }

    // Off the exact grid the circles are only near: Revit, rounding its own way, may split them either way still.
    [Fact]
    public void Points_near_one_circle_are_measured_both_ways_too()
    {
        var points = Terrain(60, 45, 2, shakeMm: 0.3);
        foreach (var tolerance in new[] { 25.0, 10 })
        {
            var result = Tin.Thin(points, tolerance);
            for (var seed = 0; seed < 8; seed++)
            {
                var (worst, missed) = SlowWorst(result.Points, result.LeftOut, seed, 0.4);
                Assert.True(worst <= tolerance + 1e-6, $"{tolerance} mm, seed {seed}: {worst:0.0} mm");
                Assert.Equal(0, missed);
            }
        }
    }

    // Four points 0.5 mm off one circle: from the thin triangle they look far apart, from the other near.
    [Fact]
    public void A_thin_triangle_does_not_hide_the_other_diagonal()
    {
        PointMm3 On(double degrees, double r, double z) =>
            new(r * Math.Cos(degrees * Math.PI / 180), r * Math.Sin(degrees * Math.PI / 180), z);
        PointMm3[] corners = [On(0, 10_000, 0), On(3, 10_000.5, 1000), On(6, 10_000, 0), On(183, 10_000, 0)];
        var candidate = new PointMm3(5000, 500, 0);
        var result = Tin.Thin(corners, [candidate], 25);
        Assert.Contains(candidate, result.Points);
    }

    [Fact]
    public void A_plane_keeps_only_the_hull_corners()
    {
        var plane = Terrain(30, 20).Select(p => p with { Z = 0.01 * p.X - 0.03 * p.Y }).ToList();
        var result = Tin.Thin(plane, 1);
        Assert.Equal(4, result.Points.Count);
        Assert.True(result.WorstMm < 1e-3);
    }

    [Fact]
    public void Fixed_points_are_always_sent_and_never_counted_as_added()
    {
        var points = Terrain(25, 25);
        var edge = points.Where(p => p.X < 1_000_001 || p.Y < -1_999_999).ToList();
        var inner = points.Except(edge).ToList();
        var result = Tin.Thin(edge, inner, 25);
        Assert.All(edge, p => Assert.Contains(p, result.Points));
        Assert.DoesNotContain(result.Added, edge.Contains);
        Assert.Equal(edge.Count + result.Added.Count, result.Points.Count);
        Assert.InRange(result.WorstMm, 0, 25);
    }

    // The worst first: a budget is spent where the terrain is furthest off, not spread over every triangle.
    [Fact]
    public void The_budget_goes_to_the_worst_first()
    {
        var points = Terrain(60, 45);
        var free = Tin.Thin(points, 10);
        foreach (var (share, within) in new[] { (2, 80.0), (4, 100), (10, 160) })
        {
            var capped = Tin.Thin(points, 10, free.Points.Count / share);
            Assert.True(capped.BudgetHit);
            Assert.InRange(capped.Points.Count, free.Points.Count / share * 0.95, free.Points.Count / share);
            Assert.InRange(capped.WorstMm, 10, within);
            Assert.True(capped.OverTolerance > 0);
        }
    }

    // One point more can put its neighbours far off; budget by budget, these jumped 2.5× and 190× uncorrected.
    [Theory]
    [InlineData(false, 1900, 1930)]
    [InlineData(true, 2280, 2300)]
    public void A_larger_budget_is_no_worse(bool spikes, int from, int to)
    {
        var points = spikes ? Spikes() : Terrain(60, 45, 5);
        var best = double.PositiveInfinity;
        for (var b = from; b <= to; b++)
        {
            var result = Tin.Thin(points, 10, b);
            Assert.True(result.Points.Count <= b);
            Assert.True(result.WorstMm <= 1.5 * best, $"{b}: {result.WorstMm:0} mm, {best:0} mm with fewer");
            best = Math.Min(best, result.WorstMm);
        }
    }

    // As Jega calls it: the edge fixed, the nodes inside the only candidates. Tin's own worst is what a fresh run
    // measures with the points sent fixed and room for none more, and within the budget a slow Delaunay agrees.
    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(3)]
    public void With_the_edge_fixed_its_own_worst_is_measured_rightly(int seed)
    {
        var (edge, inside) = Lot(seed);
        foreach (var budget in new[] { int.MaxValue, 800 })
        {
            var result = Tin.Thin(edge, inside, 10, budget);
            var fresh = Tin.Thin(result.Points, result.LeftOut, 10, result.Points.Count);
            Assert.Empty(fresh.Added);
            Assert.Equal(result.WorstMm, fresh.WorstMm, 6);
            if (!result.BudgetHit)
            {
                Assert.InRange(SlowWorst(result.Points, result.LeftOut, 0, 0).Worst, 0, 10 + 1e-6);
            }
        }
    }

    // Cancel stops it between rounds, so a large lot's thinning doesn't run on after Cancel.
    [Fact]
    public void A_cancel_stops_it()
    {
        var (edge, inside) = Lot(0);
        using var cancelled = new CancellationTokenSource();
        cancelled.Cancel();
        Assert.ThrowsAny<OperationCanceledException>(() => Tin.Thin(edge, inside, 10, ct: cancelled.Token));
    }

    // The known fault: with the edge as candidates, those on the hull's sides (one line with other points) are
    // measured otherwise by Tin as it goes and by a fresh run, by up to 0.75 m here.
    [Theory(Skip = "Tin measures candidates on the hull's sides wrongly; Jega sends the edge fixed (open, not fixed)")]
    [InlineData(0)]
    [InlineData(6)]
    public void With_the_edge_as_candidates_its_own_worst_is_measured_rightly(int seed)
    {
        var (edge, inside) = Lot(seed);
        var result = Tin.Thin([.. edge, .. inside], 10);
        var fresh = Tin.Thin(result.Points, result.LeftOut, 10, result.Points.Count);
        Assert.Equal(result.WorstMm, fresh.WorstMm, 6);
    }

    // A lot like Jega's: a turned quadrilateral, its sides sampled every 400 mm, nodes inside every 800 mm.
    private static (List<PointMm3> Edge, List<PointMm3> Inside) Lot(int seed)
    {
        var random = new Random(seed);
        double Z(double x, double y) => 10_000 + 0.03 * x + 800 * Math.Sin(x / 4000) * Math.Cos(y / 3000) + random.Next(-20, 21);
        var a = random.NextDouble();
        (double, double) Turn(double x, double y) => (x * Math.Cos(a) - y * Math.Sin(a), x * Math.Sin(a) + y * Math.Cos(a));
        var corners = new[] { (0.0, 0.0), (30_000 + random.Next(5000), random.Next(3000)), (28_000.0, 25_000 + random.Next(5000)), (random.Next(3000), 22_000.0) }
            .Select(c => Turn(c.Item1, c.Item2)).ToArray();
        var edge = new List<PointMm3>();
        for (var k = 0; k < 4; k++)
        {
            var (p, q) = (corners[k], corners[(k + 1) % 4]);
            var length = Math.Sqrt((q.Item1 - p.Item1) * (q.Item1 - p.Item1) + (q.Item2 - p.Item2) * (q.Item2 - p.Item2));
            var n = (int)Math.Ceiling(length / 400);
            for (var i = 0; i < n; i++)
            {
                var (x, y) = (p.Item1 + (q.Item1 - p.Item1) * i / n, p.Item2 + (q.Item2 - p.Item2) * i / n);
                edge.Add(new(x, y, Z(x, y)));
            }
        }
        var ring = corners.Select(c => new PointMm(c.Item1, c.Item2)).ToList();
        var inside = new List<PointMm3>();
        for (var x = -40_000.0; x < 40_000; x += 800)
        {
            for (var y = -40_000.0; y < 40_000; y += 800)
            {
                if (Geometry.Inside(ring, new PointMm(x, y)) && Geometry.DistanceToEdges(ring, new PointMm(x, y)) >= 200)
                {
                    inside.Add(new(x, y, Z(x, y)));
                }
            }
        }
        return (edge, inside);
    }

    // Every 20th point a 4 m spike on ±30 mm.
    private static List<PointMm3> Spikes()
    {
        var random = new Random(11);
        var points = new List<PointMm3>();
        for (var i = 0; i < 60; i++)
        {
            for (var j = 0; j < 45; j++)
            {
                points.Add(new(i * StepMm, j * StepMm, random.Next(0, 20) == 0 ? 4000 : random.Next(-30, 31)));
            }
        }
        return points;
    }

    [Fact]
    public void The_hull_is_sent_over_the_budget_and_says_so()
    {
        var result = Tin.Thin(Terrain(10, 10), 25, 0);
        Assert.Equal(4, result.Points.Count);
        Assert.True(result.BudgetHit);
    }

    [Fact]
    public void The_same_points_give_the_same_answer()
    {
        var points = Terrain(40, 30, 7);
        Assert.Equal(Tin.Thin(points, 25).Points, Tin.Thin(points, 25).Points);
    }

    [Fact]
    public void Points_at_one_place_are_sent_once_and_measured()
    {
        // A closed ring gives its first point again: sent once, nothing off.
        PointMm3[] ring = [new(0, 0, 1), new(1000, 0, 1), new(0, 1000, 1), new(0, 0, 1)];
        var closed = Tin.Thin(ring, [], 25);
        Assert.Equal(3, closed.Points.Count);
        Assert.Equal((1, 0.0), (closed.SamePlace, closed.WorstMm));
        Assert.Equal(4, closed.Points.Count + closed.LeftOut.Count);

        // A candidate on a fixed point at another height can't be sent; it counts as off by the difference.
        var other = Tin.Thin(ring[..3], [new(0, 0, 900)], 25);
        Assert.Equal(3, other.Points.Count);
        Assert.Contains(new PointMm3(0, 0, 900), other.LeftOut);
        Assert.Equal(899, other.WorstMm, 6);
        Assert.Equal(1, other.OverTolerance);
    }

    [Fact]
    public void Points_on_one_line_are_sent_once_each()
    {
        PointMm3[] line = [new(0, 0, 1), new(1000, 0, 5), new(2000, 0, 2), new(1000, 0, 5)];
        var result = Tin.Thin(line, 25);
        Assert.Equal(line[..3], result.Points);
        Assert.Equal(1, result.SamePlace);
        Assert.Empty(Tin.Thin([], 25).Points);
    }

    [Fact]
    public void Not_a_number_is_refused()
    {
        Assert.Throws<ArgumentException>(() => Tin.Thin([new(0, 0, 0), new(1, 0, 0), new(0, double.NaN, 0)], 25));
        Assert.Throws<ArgumentException>(() => Tin.Thin([new(0, 0, 0), new(1, 0, 0), new(0, 1, double.PositiveInfinity)], 25));
        Assert.Throws<ArgumentOutOfRangeException>(() => Tin.Thin([new(0, 0, 0)], double.NaN));
    }

    // 36 and 180 grid points on one circle: every split measured, or bounded by the corners' heights; never infinite.
    [Fact]
    public void Many_points_on_one_circle()
    {
        foreach (var r in new[] { 65, 5525 })
        {
            var random = new Random(r);
            var ring = new List<PointMm3>();
            for (var x = -r; x <= r; x++)
            {
                var y2 = (long)r * r - (long)x * x;
                var y = (long)Math.Round(Math.Sqrt(y2));
                if (y * y == y2)
                {
                    ring.Add(new(x * 100.0, y * 100.0, random.Next(-500, 500)));
                    if (y != 0)
                    {
                        ring.Add(new(x * 100.0, -y * 100.0, random.Next(-500, 500)));
                    }
                }
            }
            var inside = Enumerable.Range(0, 30).Select(_ => new PointMm3(random.Next(-r * 50, r * 50), random.Next(-r * 50, r * 50), 0)).ToList();
            var result = Tin.Thin(ring, inside, 25);
            Assert.True(double.IsFinite(result.WorstMm));
            Assert.InRange(result.WorstMm, 0, 25);
        }
    }

    [Fact]
    public void The_triangulation_is_Delaunay_and_fills_the_hull_on_a_grid()
    {
        // A grid is the worst case: every square's corners lie on one circle, its sides on lines.
        var corners = new (long, long, double)[] { (0, 0, 0), (2000, 0, 0), (2000, 1500, 0), (0, 1500, 0) };
        var dt = new Delaunay(corners);
        var random = new Random(3);
        var cells = Enumerable.Range(0, 21).SelectMany(i => Enumerable.Range(0, 16).Select(j => (X: i * 100L, Y: j * 100L)))
            .OrderBy(_ => random.Next()).ToList();
        foreach (var (x, y) in cells)
        {
            dt.Insert(x, y, 0);
        }
        Assert.Equal(21 * 16, dt.Vertices);
        long area = 0;
        for (var t = 0; t < dt.Triangles; t++)
        {
            var (a, b, c) = dt.Triangle(t);
            var (pa, pb, pc) = (dt.Vertex(a), dt.Vertex(b), dt.Vertex(c));
            var twice = Delaunay.Orient(pa.X, pa.Y, pb.X, pb.Y, pc.X, pc.Y);
            Assert.True(twice > 0);
            area += twice;
            int[] v = [a, b, c];
            for (var k = 0; k < 3; k++)
            {
                // Across side k the neighbour has the same two corners, the other way round.
                var u = dt.Neighbour(t, k);
                if (u < 0)
                {
                    continue;
                }
                var (ua, ub, uc) = dt.Triangle(u);
                int[] w = [ua, ub, uc];
                var j = dt.Back(u, t);
                Assert.Equal(t, dt.Neighbour(u, j));
                Assert.Equal((v[(k + 1) % 3], v[(k + 2) % 3]), (w[(j + 2) % 3], w[(j + 1) % 3]));
            }
            for (var p = 0; p < dt.Vertices; p++)
            {
                Assert.False(Inside(pa, pb, pc, dt.Vertex(p)), $"vertex {p} inside triangle {t}'s circle");
            }
        }
        Assert.Equal(2 * 2000L * 1500, area);
    }

    [Fact]
    public void Near_one_circle_is_asked_from_both_sides()
    {
        var square = new Delaunay(new (long, long, double)[] { (0, 0, 0), (1000, 0, 0), (1000, 1000, 0), (0, 1000, 0) });
        Assert.True(Side(square, 0));
        var off = new Delaunay(new (long, long, double)[] { (0, 0, 0), (1000, 0, 0), (1050, 1050, 0), (0, 1000, 0) });
        Assert.False(Side(off, 10));
        Assert.True(Side(off, 100));

        // The thin quad (0.5 mm = 50 units off): near from the wide triangle, 722 mm from the thin one; either says so.
        (long, long, double) On(double degrees, double r) =>
            ((long)Math.Round(r * Math.Cos(degrees * Math.PI / 180)), (long)Math.Round(r * Math.Sin(degrees * Math.PI / 180)), 0);
        var thin = new Delaunay([On(0, 1_000_000), On(3, 1_000_050), On(6, 1_000_000), On(183, 1_000_000)]);
        Assert.Equal(2, thin.Triangles);
        Assert.True(Side(thin, 100));
        Assert.True(Enumerable.Range(0, 3).Where(k => thin.Neighbour(1, k) >= 0).Select(k => thin.OnOneCircle(1, k, 100)).Single());
    }

    private static bool Side(Delaunay dt, double units) =>
        Enumerable.Range(0, 3).Where(k => dt.Neighbour(0, k) >= 0).Select(k => dt.OnOneCircle(0, k, units)).Single();

    private static bool Inside((long X, long Y, double) a, (long X, long Y, double) b, (long X, long Y, double) c,
        (long X, long Y, double) d)
    {
        Int128 adx = a.X - d.X, ady = a.Y - d.Y, bdx = b.X - d.X, bdy = b.Y - d.Y, cdx = c.X - d.X, cdy = c.Y - d.Y;
        var det = (adx * adx + ady * ady) * (bdx * cdy - cdx * bdy) + (bdx * bdx + bdy * bdy) * (cdx * ady - adx * cdy)
            + (cdx * cdx + cdy * cdy) * (adx * bdy - bdx * ady);
        return det > 0;
    }

    // The worst left-out point against a slow Delaunay of the points sent, and how many fell outside its triangles.
    private static (double Worst, int Missed) SlowWorst(IReadOnlyList<PointMm3> sent, IReadOnlyList<PointMm3> leftOut,
        int seed, double shakeMm)
    {
        // The hull stays put, or the points left out on its straight sides would fall just outside.
        var random = new Random(seed);
        var (minX, maxX, minY, maxY) = (sent.Min(p => p.X), sent.Max(p => p.X), sent.Min(p => p.Y), sent.Max(p => p.Y));
        var shaken = sent.Select(p => p.X == minX || p.X == maxX || p.Y == minY || p.Y == maxY ? p
            : p with { X = p.X + (random.NextDouble() - 0.5) * shakeMm, Y = p.Y + (random.NextDouble() - 0.5) * shakeMm }).ToList();
        var triangles = SlowDelaunay(shaken);
        var (worst, missed) = (0.0, 0);
        foreach (var p in leftOut)
        {
            var z = triangles.Select(t => At(t, p.X, p.Y)).FirstOrDefault(h => h is not null);
            if (z is null)
            {
                missed++;
                continue;
            }
            worst = Math.Max(worst, Math.Abs(z.Value - p.Z));
        }
        return (worst, missed);
    }

    private static double? At((PointMm3 A, PointMm3 B, PointMm3 C) t, double x, double y)
    {
        var (a, b, c) = t;
        var d = (b.Y - c.Y) * (a.X - c.X) + (c.X - b.X) * (a.Y - c.Y);
        if (Math.Abs(d) < 1e-9)
        {
            return null;
        }
        var u = ((b.Y - c.Y) * (x - c.X) + (c.X - b.X) * (y - c.Y)) / d;
        var v = ((c.Y - a.Y) * (x - c.X) + (a.X - c.X) * (y - c.Y)) / d;
        var w = 1 - u - v;
        return u >= -1e-7 && v >= -1e-7 && w >= -1e-7 ? u * a.Z + v * b.Z + w * c.Z : null;
    }

    // Bowyer-Watson from scratch, in doubles, with a super triangle.
    private static List<(PointMm3 A, PointMm3 B, PointMm3 C)> SlowDelaunay(List<PointMm3> pts)
    {
        var (minX, maxX, minY, maxY) = (pts.Min(p => p.X), pts.Max(p => p.X), pts.Min(p => p.Y), pts.Max(p => p.Y));
        var (mx, my, span) = ((minX + maxX) / 2, (minY + maxY) / 2, Math.Max(maxX - minX, maxY - minY) + 1);
        var all = pts.Select(p => (p.X - mx, p.Y - my)).ToList();
        var n = all.Count;
        all.Add((-20 * span, -span));
        all.Add((0, 20 * span));
        all.Add((20 * span, -span));
        var tris = new List<(int A, int B, int C)> { (n, n + 1, n + 2) };
        bool InCircle((int A, int B, int C) t, int i)
        {
            var (ax, ay) = all[t.A];
            var (bx, by) = all[t.B];
            var (cx, cy) = all[t.C];
            var (px, py) = all[i];
            var d = 2 * (ax * (by - cy) + bx * (cy - ay) + cx * (ay - by));
            var (a2, b2, c2) = (ax * ax + ay * ay, bx * bx + by * by, cx * cx + cy * cy);
            var ux = (a2 * (by - cy) + b2 * (cy - ay) + c2 * (ay - by)) / d;
            var uy = (a2 * (cx - bx) + b2 * (ax - cx) + c2 * (bx - ax)) / d;
            return (px - ux) * (px - ux) + (py - uy) * (py - uy) < (ax - ux) * (ax - ux) + (ay - uy) * (ay - uy);
        }
        for (var i = 0; i < n; i++)
        {
            var bad = tris.Where(t => InCircle(t, i)).ToList();
            var edges = bad.SelectMany(t => new[] { (t.A, t.B), (t.B, t.C), (t.C, t.A) })
                .Select(e => e.Item1 < e.Item2 ? e : (e.Item2, e.Item1)).GroupBy(e => e).Where(g => g.Count() == 1)
                .Select(g => g.Key).ToList();
            tris.RemoveAll(bad.Contains);
            tris.AddRange(edges.Select(e => (e.Item1, e.Item2, i)));
        }
        return [.. tris.Where(t => t.A < n && t.B < n && t.C < n).Select(t => (pts[t.A], pts[t.B], pts[t.C]))];
    }
}
