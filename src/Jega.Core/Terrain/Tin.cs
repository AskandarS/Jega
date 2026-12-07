namespace Jega.Core;

/// <summary>What <see cref="Tin"/> sends and reached, mm; every point given is in <see cref="Points"/> or
/// <see cref="LeftOut"/>.</summary>
public sealed record TinResult(IReadOnlyList<PointMm3> Points, IReadOnlyList<PointMm3> Added,
    IReadOnlyList<PointMm3> LeftOut, double WorstMm, int OverTolerance, int SamePlace, int Rounds, bool BudgetHit);

/// <summary>Thins terrain points so Delaunay triangles over those kept, across their convex hull, lie within a
/// tolerance of every point left out, whichever way points on one circle are split.</summary>
public static class Tin
{
    // Revit rounds differently from us; four points this near one circle may be split either way.
    private const double CircleMm = 1;

    // Beyond this many corners on one circle the splits are too many to measure; their corners' heights bound it.
    private const int MaxCircle = 64;

    /// <summary>All points are candidates; the hull's corners are always kept.</summary>
    public static TinResult Thin(IReadOnlyList<PointMm3> points, double toleranceMm, int maxPoints = int.MaxValue) =>
        Thin([], points, toleranceMm, maxPoints);

    /// <summary><paramref name="fixedPoints"/> and the hull's corners are always sent, then candidates, the worst
    /// first, until all are within <paramref name="toleranceMm"/> or <paramref name="maxPoints"/> are sent.</summary>
    /// <param name="ct">Checked every round.</param>
    public static TinResult Thin(IReadOnlyList<PointMm3> fixedPoints, IReadOnlyList<PointMm3> candidates,
        double toleranceMm, int maxPoints = int.MaxValue, CancellationToken ct = default)
    {
        if (!(toleranceMm >= 0) || double.IsInfinity(toleranceMm))
        {
            throw new ArgumentOutOfRangeException(nameof(toleranceMm));
        }
        var all = fixedPoints.Concat(candidates).ToList();
        if (all.Any(p => !double.IsFinite(p.X) || !double.IsFinite(p.Y) || !double.IsFinite(p.Z)))
        {
            throw new ArgumentException("A point is not a number.");
        }
        if (all.Count == 0)
        {
            return new([], [], [], 0, 0, 0, 0, false);
        }
        var (ox, oy) = (Delaunay.Round(all.Min(p => p.X)), Delaunay.Round(all.Min(p => p.Y)));
        // Revit can't take two points at one place: the first there is sent, the others are measured against it.
        var at = new Dictionary<(long, long), int>();
        var nodes = new List<Node>();
        var same = new List<Node>();
        for (var k = 0; k < all.Count; k++)
        {
            var (x, y) = (Delaunay.Round(all[k].X) - ox, Delaunay.Round(all[k].Y) - oy);
            var node = new Node(x, y, all[k], k < fixedPoints.Count);
            if (at.TryAdd((x, y), nodes.Count))
            {
                nodes.Add(node);
            }
            else
            {
                same.Add(node);
            }
        }
        Delaunay.CheckSpan(0, nodes.Max(p => p.X), 0, nodes.Max(p => p.Y));

        var hull = Hull(nodes);
        if (hull.Count < 3)
        {
            // On one line there is no surface to thin against.
            var line = nodes.Where(n => !n.Fixed).Select(n => n.Point).ToList();
            var worstSame = same.Count == 0 ? 0 : same.Max(n => Math.Abs(nodes[at[(n.X, n.Y)]].Point.Z - n.Point.Z));
            return new([.. nodes.Select(n => n.Point)], line, [.. same.Select(n => n.Point)], worstSame,
                same.Count(n => Math.Abs(nodes[at[(n.X, n.Y)]].Point.Z - n.Point.Z) > toleranceMm), same.Count, 0,
                nodes.Count > maxPoints);
        }
        var onHull = hull.Select(n => (n.X, n.Y)).ToHashSet();
        var candidateNodes = nodes.Where(n => !n.Fixed && !onHull.Contains((n.X, n.Y))).ToList();
        Delaunay Start()
        {
            var d = new Delaunay([.. hull.Select(n => (n.X, n.Y, n.Point.Z))]);
            foreach (var n in nodes.Where(n => n.Fixed && !onHull.Contains((n.X, n.Y))))
            {
                d.Insert(n.X, n.Y, n.Point.Z);
            }
            return d;
        }
        var dt = Start();
        var sent = new List<Node>();
        var left = new Candidates(candidateNodes);
        var circles = new Circles();
        var budgetHit = dt.Vertices > maxPoints;
        var rounds = 0;
        var (bestWorst, bestSent, bestRounds) = (double.PositiveInfinity, 0, 0);
        var worst = 0.0;
        while (true)
        {
            ct.ThrowIfCancellationRequested();
            worst = left.Measure(dt, circles);
            if (worst < bestWorst)
            {
                (bestWorst, bestSent, bestRounds) = (worst, sent.Count, rounds);
            }
            if (worst <= toleranceMm)
            {
                break;
            }
            var room = maxPoints - dt.Vertices;
            if (room <= 0)
            {
                budgetHit = true;
                break;
            }
            rounds++;
            // Coarse first: only what is near the worst, so a budget is spent where the terrain is furthest off.
            var over = left.WorstPerTriangle(Math.Max(toleranceMm, worst / 2));
            // A point added can put its neighbours further off; near the budget in halves, so the next batch mends it.
            var take = 2 * over.Count <= room ? over : over.Take(Math.Max(1, room / 2)).ToList();
            foreach (var k in take)
            {
                dt.Insert(left.Nodes[k].X, left.Nodes[k].Y, left.Nodes[k].Point.Z, left.Hints[k]);
                sent.Add(left.Nodes[k]);
            }
            left.Remove(take);
        }
        if (worst > bestWorst)
        {
            // The last batch had no batch after it to mend what it put further off: send as at the best round.
            sent = sent.GetRange(0, bestSent);
            var kept = sent.Select(n => (n.X, n.Y)).ToHashSet();
            dt = Start();
            foreach (var n in sent)
            {
                dt.Insert(n.X, n.Y, n.Point.Z);
            }
            left = new Candidates(candidateNodes.Where(n => !kept.Contains((n.X, n.Y))).ToList());
            circles = new Circles();
            left.Measure(dt, circles);
            rounds = bestRounds;
        }
        var added = hull.Where(n => !n.Fixed).Select(n => n.Point).Concat(sent.Select(n => n.Point)).ToList();

        var sameOff = same.Select(n => Off(dt, circles, dt.Locate(n.X, n.Y, 0).Triangle, n)).ToList();
        var leftOut = left.Nodes.Select(n => n.Point).Concat(same.Select(n => n.Point)).ToList();
        var worstAll = left.Offs.Concat(sameOff).DefaultIfEmpty(0).Max();
        var overTolerance = left.Offs.Concat(sameOff).Count(o => o > toleranceMm);
        return new([.. nodes.Where(n => n.Fixed).Select(n => n.Point), .. added], added, leftOut, worstAll,
            overTolerance, same.Count, rounds, budgetHit);
    }

    private readonly record struct Node(long X, long Y, PointMm3 Point, bool Fixed);

    // The candidates not yet sent, each with the triangle it was last found in and how far it lies from there.
    private sealed class Candidates(List<Node> nodes)
    {
        public List<Node> Nodes { get; private set; } = nodes;

        public List<int> Hints { get; private set; } = [.. Enumerable.Repeat(0, nodes.Count)];

        public List<double> Offs { get; private set; } = [.. Enumerable.Repeat(double.NaN, nodes.Count)];

        // Measured again only where the triangulation changed; returns the worst.
        public double Measure(Delaunay dt, Circles circles)
        {
            circles.Update(dt);
            var worst = 0.0;
            for (var k = 0; k < Nodes.Count; k++)
            {
                if (double.IsNaN(Offs[k]) || circles.Touched(Hints[k]))
                {
                    var n = Nodes[k];
                    Hints[k] = dt.Locate(n.X, n.Y, Hints[k]).Triangle;
                    Offs[k] = Off(dt, circles, Hints[k], n);
                }
                worst = Math.Max(worst, Offs[k]);
            }
            dt.ClearChanged();
            return worst;
        }

        // In each triangle the candidate furthest over $threshold, the worst first; a tie by place, so the same
        // points give the same answer.
        public List<int> WorstPerTriangle(double threshold)
        {
            var worstIn = new Dictionary<int, int>();
            for (var k = 0; k < Nodes.Count; k++)
            {
                if (Offs[k] > threshold && (!worstIn.TryGetValue(Hints[k], out var w) || Offs[k] > Offs[w]))
                {
                    worstIn[Hints[k]] = k;
                }
            }
            return [.. worstIn.Values.OrderByDescending(k => Offs[k]).ThenBy(k => Nodes[k].X).ThenBy(k => Nodes[k].Y)];
        }

        public void Remove(List<int> gone)
        {
            if (gone.Count == 0)
            {
                return;
            }
            var drop = gone.ToHashSet();
            var keep = Enumerable.Range(0, Nodes.Count).Where(k => !drop.Contains(k)).ToList();
            Nodes = [.. keep.Select(k => Nodes[k])];
            Hints = [.. keep.Select(k => Hints[k])];
            Offs = [.. keep.Select(k => Offs[k])];
        }
    }

    // Against every triangle Revit could make there: with corners on one circle, any three of them around the point.
    private static double Off(Delaunay dt, Circles circles, int t, Node n)
    {
        var off = Math.Abs(dt.HeightAt(t, n.X, n.Y) - n.Point.Z);
        if (circles.Corners(t) is not { } c)
        {
            return off;
        }
        if (c.Length > MaxCircle)
        {
            // Any plane through three corners lies, inside them, between their lowest and highest.
            var zs = c.Select(v => dt.Vertex(v).Z).ToList();
            return Math.Max(off, Math.Max(Math.Abs(zs.Max() - n.Point.Z), Math.Abs(zs.Min() - n.Point.Z)));
        }
        for (var i = 0; i < c.Length; i++)
        {
            for (var j = i + 1; j < c.Length; j++)
            {
                for (var l = j + 1; l < c.Length; l++)
                {
                    if (dt.HeightIn(c[i], c[j], c[l], n.X, n.Y) is { } z)
                    {
                        off = Math.Max(off, Math.Abs(z - n.Point.Z));
                    }
                }
            }
        }
        return off;
    }

    // Triangles joined across sides whose four corners lie on one circle. Kept from round to round: only the sides
    // of changed triangles are asked again.
    private sealed class Circles
    {
        private readonly List<bool> _side = [];
        private int[] _group = [];
        private int[][] _corners = [];
        private bool[] _touched = [];

        public int[]? Corners(int t) => _group[t] < 0 ? null : _corners[_group[t]];

        // The triangle changed, or lies in a group, before or now, that has a changed triangle.
        public bool Touched(int t) => _touched[t];

        public void Update(Delaunay d)
        {
            var before = _group;
            var beforeChanged = new HashSet<int>();
            while (_side.Count < 3 * d.Triangles)
            {
                _side.Add(false);
            }
            foreach (var t in d.Changed)
            {
                for (var k = 0; k < 3; k++)
                {
                    var on = d.OnOneCircle(t, k, CircleMm / Delaunay.UnitMm);
                    _side[3 * t + k] = on;
                    if (d.Neighbour(t, k) is var u && u >= 0)
                    {
                        _side[3 * u + d.Back(u, t)] = on;
                    }
                }
                if (t < before.Length && before[t] >= 0)
                {
                    beforeChanged.Add(before[t]);
                }
            }
            Group(d);
            var nowChanged = d.Changed.Where(t => _group[t] >= 0).Select(t => _group[t]).ToHashSet();
            _touched = new bool[d.Triangles];
            for (var t = 0; t < d.Triangles; t++)
            {
                _touched[t] = d.IsChanged(t) || (_group[t] >= 0 && nowChanged.Contains(_group[t]))
                    || (t < before.Length && before[t] >= 0 && beforeChanged.Contains(before[t]));
            }
        }

        private void Group(Delaunay d)
        {
            var parent = Enumerable.Range(0, d.Triangles).ToArray();
            int Root(int t)
            {
                while (parent[t] != t)
                {
                    (parent[t], t) = (parent[parent[t]], parent[parent[t]]);
                }
                return t;
            }
            var joined = new bool[d.Triangles];
            for (var t = 0; t < d.Triangles; t++)
            {
                for (var k = 0; k < 3; k++)
                {
                    if (_side[3 * t + k] && d.Neighbour(t, k) is var u && u > t)
                    {
                        parent[Root(u)] = Root(t);
                        joined[t] = joined[u] = true;
                    }
                }
            }
            _group = new int[d.Triangles];
            var ids = new Dictionary<int, int>();
            var corners = new List<HashSet<int>>();
            for (var t = 0; t < d.Triangles; t++)
            {
                if (!joined[t])
                {
                    _group[t] = -1;
                    continue;
                }
                var r = Root(t);
                if (!ids.TryGetValue(r, out var g))
                {
                    ids[r] = g = corners.Count;
                    corners.Add([]);
                }
                _group[t] = g;
                var (a, b, c) = d.Triangle(t);
                corners[g].UnionWith([a, b, c]);
            }
            _corners = [.. corners.Select(s => s.Order().ToArray())];
        }
    }

    // Counterclockwise, without corners on a straight side (monotone chain).
    private static List<Node> Hull(List<Node> points)
    {
        var sorted = points.OrderBy(p => p.X).ThenBy(p => p.Y).ToList();
        if (sorted.Count < 3)
        {
            return sorted;
        }
        var hull = new List<Node>();
        foreach (var pass in new[] { sorted, Enumerable.Reverse(sorted).ToList() })
        {
            var start = hull.Count;
            foreach (var p in pass)
            {
                while (hull.Count >= start + 2 && Delaunay.Orient(hull[^2].X, hull[^2].Y, hull[^1].X, hull[^1].Y, p.X, p.Y) <= 0)
                {
                    hull.RemoveAt(hull.Count - 1);
                }
                hull.Add(p);
            }
            hull.RemoveAt(hull.Count - 1);
        }
        return hull;
    }
}
