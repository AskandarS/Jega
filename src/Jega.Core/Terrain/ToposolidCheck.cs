namespace Jega.Core;

/// <summary>A Toposolid measured along its edge (ToposolidCheck.Check), mm, + = above: edge points and edge vertices
/// ($Boundary), the worst of each and where; $Vertices: how many points Revit kept.</summary>
public sealed record EdgeCheck(double Median, double Worst, int Measured, IReadOnlyList<int> Unmeasured, int WorstAt,
    int Boundary = 0, double VertexWorst = 0, PointMm3? VertexWorstAt = null, int VertexWorstAfter = -1, int Vertices = 0);

/// <summary>Where a Toposolid lies against the terrain it was made from: its vertices against the edge points, and its
/// top against the nodes left out (Between). All in mm, the radii and the deviation too.</summary>
public static class ToposolidCheck
{
    /// <summary>On the plan where the terrain says: most of the points counted on a vertex (at least 3, and half). Not
    /// Check: it measures heights only, and a site moved off its vertices leaves it none to measure.</summary>
    public static bool InPlace(int onVertex, int edgePoints) => onVertex >= 3 && onVertex * 2 >= edgePoints;

    /// <summary>On the plan where the terrain says: the $vertices on most of its $corners (LotTerrainResult.Corners),
    /// within Tolerances.OwnVertexMm, so a site moved a few mm is followed.</summary>
    // Not OnVertexMm: Revit puts the outline's own end points where it was given them, float noise apart.
    public static bool InPlace(IReadOnlyList<PointMm3> vertices, IReadOnlyList<PointMm3> corners) =>
        InPlace(OnVertex(new PlanIndex(vertices, 300), corners, Tolerances.OwnVertexMm), corners.Count);

    /// <summary>InPlace once moved along with the site (Follow), which moves it from the place recorded, rounded
    /// (ToposolidInputs.Place): within Tolerances.OnVertexMm.</summary>
    public static bool Followed(IReadOnlyList<PointMm3> vertices, IReadOnlyList<PointMm3> corners) =>
        InPlace(OnVertex(new PlanIndex(vertices, 300), corners, Tolerances.OnVertexMm), corners.Count);

    /// <summary>How many of the $edge points have a vertex within $radius on the plan (Tolerances.OnVertexMm).</summary>
    public static int OnVertex(PlanIndex vertices, IReadOnlyList<PointMm3> edge, double radius = Tolerances.OnVertexMm) =>
        edge.Count(p => vertices.Nearest(p.X, p.Y, radius) is not null);

    /// <summary>The Toposolid off its terrain as a whole: the median (the upper of the middle two) of vertex less point
    /// where a point it was made with ($made) has a vertex within $radius, and how many.</summary>
    // Not Check's median, nor the edge points' alone: the boundary sags to Revit's notches, and a corner can be one, so
    // the points inside, which Revit keeps, carry it. Fewer than 3 or than half of $made give median 0: a shift taken
    // from a few would lift all of the inside.
    public static (double Median, int Count) Shift(IReadOnlyList<PointMm3> vertices, IReadOnlyList<PointMm3> made, double radius = Tolerances.OwnVertexMm)
    {
        var index = new PlanIndex(vertices, 300);
        var d = made.Select(p => (Made: p, Own: index.Nearest(p.X, p.Y, radius)))
            .Where(x => x.Own is not null)
            .Select(x => x.Own!.Value.Z - x.Made.Z).Order().ToList();
        return InPlace(d.Count, made.Count) ? (d[d.Count / 2], d.Count) : (0, d.Count);
    }

    /// <summary>The boundary ($vertices within $near of the edge) against the terrain there, and each edge point against
    /// the boundary between the two of its vertices it lies between along its ring (fewer than two: unmeasured).</summary>
    // Revit makes boundary vertices of its own and leaves edge points out, so an edge point's own vertex can't be
    // relied on; but the boundary runs straight from one vertex to the next, so its height at any point is known.
    public static EdgeCheck Check(IReadOnlyList<PointMm3> vertices, EdgeLine edge, double near = Tolerances.OnVertexMm)
    {
        var boundary = Boundary(vertices, edge, near);
        var rings = Enumerable.Range(0, edge.Rings).Select(_ => new List<(double Along, double Z)>()).ToList();
        foreach (var (n, spot, _) in boundary)
        {
            rings[spot.Ring].Add((spot.Along, vertices[n].Z));
        }
        foreach (var ring in rings)
        {
            ring.Sort();
        }
        var unmeasured = new List<int>();
        var measured = new List<(int At, double D)>();
        for (var i = 0; i < edge.Count; i++)
        {
            var r = edge.RingOf(i);
            if (rings[r].Count < 2)
            {
                unmeasured.Add(i);
                continue;
            }
            measured.Add((i, Between(rings[r], edge.Along(i), edge.Length(r)) - edge[i].Z));
        }
        var none = new EdgeCheck(0, 0, 0, unmeasured, -1, boundary.Count, Vertices: vertices.Count);
        if (boundary.Count > 0)
        {
            var (n, spot, off) = boundary.MaxBy(b => Math.Abs(b.Off));
            none = none with { VertexWorst = off, VertexWorstAt = vertices[n], VertexWorstAfter = spot.After };
        }
        if (measured.Count == 0)
        {
            return none;
        }
        // Sorted, so of two worst alike either way the lower is picked every time.
        var sorted = measured.OrderBy(m => m.D).ToList();
        var worst = sorted.MaxBy(m => Math.Abs(m.D));
        return none with { Median = sorted[sorted.Count / 2].D, Worst = worst.D, Measured = sorted.Count, WorstAt = worst.At };
    }

    // The vertices on the edge by their number, where on it, and how far above the terrain there (+ = above).
    private static List<(int Vertex, EdgeSpot Spot, double Off)> Boundary(IReadOnlyList<PointMm3> vertices, EdgeLine edge, double near)
    {
        var boundary = new List<(int, EdgeSpot, double)>();
        for (var n = 0; n < vertices.Count; n++)
        {
            if (edge.On(vertices[n].X, vertices[n].Y, near) is { } spot)
            {
                boundary.Add((n, spot, vertices[n].Z - spot.Z));
            }
        }
        return boundary;
    }

    // The height at $along on a ring $length round, straight between the two of $sorted (along, height) it lies between,
    // past the last back to the first.
    private static double Between(List<(double Along, double Z)> sorted, double along, double length)
    {
        // The first beyond $along, by halves: a large lot has thousands on a ring.
        int first = 0, past = sorted.Count;
        while (first < past)
        {
            var mid = (first + past) / 2;
            (first, past) = sorted[mid].Along > along ? (first, mid) : (mid + 1, past);
        }
        var (loAlong, loZ) = first == 0 ? (sorted[^1].Along - length, sorted[^1].Z) : sorted[first - 1];
        var (hiAlong, hiZ) = first == sorted.Count ? (sorted[0].Along + length, sorted[0].Z) : sorted[first];
        var span = hiAlong - loAlong;
        return span <= 0 ? loZ : loZ + (along - loAlong) / span * (hiZ - loZ);
    }

    /// <summary>The Toposolid's top ($triangles, as Revit made it) against the terrain at the $points left out of it
    /// (LotTerrainResult.LeftOut), top less terrain in mm.</summary>
    /// <returns>The median and the worst, how many lie under a triangle, and how many of those are off by more than
    /// Tolerances.ToposolidInsideMm and ToposolidReadBackMm.</returns>
    public static (double Median, double Worst, int Measured, int Over) Between(IReadOnlyList<(PointMm3 A, PointMm3 B, PointMm3 C)> triangles,
        IReadOnlyList<PointMm3> points, double cellMm = 2000)
    {
        var cells = new Dictionary<(long, long), List<int>>();
        (long, long) Key(double x, double y) => ((long)Math.Floor(x / cellMm), (long)Math.Floor(y / cellMm));
        for (var t = 0; t < triangles.Count; t++)
        {
            var (a, b, c) = triangles[t];
            var (lo, hi) = (Key(Math.Min(a.X, Math.Min(b.X, c.X)), Math.Min(a.Y, Math.Min(b.Y, c.Y))),
                Key(Math.Max(a.X, Math.Max(b.X, c.X)), Math.Max(a.Y, Math.Max(b.Y, c.Y))));
            for (var i = lo.Item1; i <= hi.Item1; i++)
            {
                for (var j = lo.Item2; j <= hi.Item2; j++)
                {
                    if (!cells.TryGetValue((i, j), out var inCell))
                    {
                        cells[(i, j)] = inCell = [];
                    }
                    inCell.Add(t);
                }
            }
        }
        var off = new List<double>();
        foreach (var p in points)
        {
            if (!cells.TryGetValue(Key(p.X, p.Y), out var inCell))
            {
                continue;
            }
            foreach (var t in inCell)
            {
                if (SurfaceAt(triangles[t], p.X, p.Y) is { } z)
                {
                    off.Add(z - p.Z);
                    break;
                }
            }
        }
        if (off.Count == 0)
        {
            return (0, 0, 0, 0);
        }
        var worst = off.MaxBy(Math.Abs);
        var over = off.Count(d => Math.Abs(d) > Tolerances.ToposolidInsideMm + Tolerances.ToposolidReadBackMm);
        off.Sort();
        return (off[off.Count / 2], worst, off.Count, over);
    }

    // The triangle's height at (x, y), or null outside it; on its edge counts as in.
    private static double? SurfaceAt((PointMm3 A, PointMm3 B, PointMm3 C) t, double x, double y)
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
        const double on = -1e-9;
        return u >= on && v >= on && w >= on ? u * a.Z + v * b.Z + w * c.Z : null;
    }

    /// <summary>$numbers (ascending) as ranges, "12-19,40": a lot that loses its whole edge stays one short field.</summary>
    public static string Ranges(IReadOnlyList<int> numbers)
    {
        var parts = new List<string>();
        for (var i = 0; i < numbers.Count; i++)
        {
            var start = numbers[i];
            while (i + 1 < numbers.Count && numbers[i + 1] == numbers[i] + 1)
            {
                i++;
            }
            parts.Add(numbers[i] == start ? $"{start}" : $"{start}-{numbers[i]}");
        }
        return string.Join(",", parts);
    }

    /// <summary>A Toposolid or its level left as it is: Revit 0's DVR90 or the level's place moved under 0.5 mm.</summary>
    public static bool Unmoved(double mm) => Math.Abs(mm) < Tolerances.ToposolidUnmovedMm;

    /// <summary>Moved up or down, still the terrain: its edge measured ($check), and no vertex on it off the terrain by more
    /// than 20 mm.</summary>
    // The vertices, not the edge points between them: where Revit thinned the edge out it sags between them on any
    // Toposolid, moved or not, and that is no reason to make it again.
    public static bool StillTheTerrain(EdgeCheck check) => check.Measured > 0 && Math.Abs(check.VertexWorst) <= Tolerances.ToposolidOffMm;

    /// <summary>Still the terrain at its vertices on the edge, but the edge between them more than 20 mm off: said
    /// beside the edge's largest deviation, so the two don't read as one.</summary>
    public static bool SagsBetween(EdgeCheck check) => StillTheTerrain(check) && Math.Abs(check.Worst) > Tolerances.ToposolidOffMm;

    /// <summary>Off its terrain as a whole, so moved back by it: the median (Shift) more than 1 mm off.</summary>
    public static bool Shifted(double medianMm) => Math.Abs(medianMm) > Tolerances.ToposolidShiftedMm;

    /// <summary>The receipt of a Toposolid made is a warning: its edge not measured ($measured 0), things hung on the one
    /// before lost ($lost), or the points after Create refused ($addRefused).</summary>
    public static bool MadeWarns(int measured, int lost, bool addRefused) => measured == 0 || lost > 0 || addRefused;

    /// <summary>The receipt says the nodes left out lie within Tolerances.ToposolidInsideMm: not with the budget hit
    /// ($budgetHit), nor with the points after Create refused ($addRefused), as those were needed for it.</summary>
    public static bool MadeWithin(bool budgetHit, bool addRefused) => !budgetHit && !addRefused;
}
