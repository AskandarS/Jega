namespace Jega.Core;

/// <summary>The edge points a Toposolid is made with: of each ring, only those the edge needs to follow the terrain
/// within a tolerance, so Revit has no straight stretches to merge. All mm.</summary>
public static class ToposolidEdge
{
    /// <summary>Of one closed $ring (no closing point), its $corners (numbers in it) and between them the points the
    /// terrain bends at by more than $tolerance (Tolerances.ToposolidEdgeMm), by their number, ascending.</summary>
    // The boundary runs straight on the plan between two corners and straight in height between two vertices, so a
    // point left out is measured in height against the line between the two kept round it (Douglas-Peucker).
    public static List<int> Kept(IReadOnlyList<PointMm3> ring, IReadOnlyList<int> corners, double tolerance = Tolerances.ToposolidEdgeMm)
    {
        var n = ring.Count;
        if (n == 0)
        {
            return [];
        }
        var kept = new bool[n];
        List<int> fixedAt = corners.Count > 0 ? [.. corners.Distinct().Order()] : [0];
        foreach (var c in fixedAt)
        {
            kept[c] = true;
        }
        // How far along the ring each point is; a span over the first point goes on with numbers from n.
        var along = new double[n + 1];
        for (var k = 0; k < n; k++)
        {
            var (a, b) = (ring[k], ring[(k + 1) % n]);
            along[k + 1] = along[k] + Math.Sqrt((b.X - a.X) * (b.X - a.X) + (b.Y - a.Y) * (b.Y - a.Y));
        }
        double Along(int i) => i < n ? along[i] : along[n] + along[i - n];
        var spans = new Stack<(int From, int To)>();
        for (var s = 0; s < fixedAt.Count; s++)
        {
            var (from, to) = (fixedAt[s], fixedAt[(s + 1) % fixedAt.Count]);
            spans.Push((from, to > from ? to : to + n));
        }
        // A stack, not recursion: a side of a large lot has thousands of points.
        while (spans.TryPop(out var span))
        {
            var (from, to) = span;
            var (z0, z1, a0, length) = (ring[from % n].Z, ring[to % n].Z, Along(from), Along(to) - Along(from));
            var (farthest, off) = (-1, 0.0);
            for (var i = from + 1; i < to; i++)
            {
                var line = length > 0 ? z0 + (Along(i) - a0) / length * (z1 - z0) : z0;
                if (Math.Abs(ring[i % n].Z - line) is var d && d > off)
                {
                    (farthest, off) = (i, d);
                }
            }
            if (off > tolerance)
            {
                kept[farthest % n] = true;
                spans.Push((from, farthest));
                spans.Push((farthest, to));
            }
        }
        return [.. Enumerable.Range(0, n).Where(i => kept[i])];
    }
}
