namespace Jega.Core;

/// <summary>Where a point on the plan lies on the edge (EdgeLine.On): its ring, how far along it, the terrain's height
/// there and how far off the edge it is, all mm; $After: the edge point it follows.</summary>
public readonly record struct EdgeSpot(int Ring, double Along, double Z, double Off, int After);

/// <summary>The lot's edge as its Toposolid points lie on it: closed rings of points with the terrain's height, the
/// lot's then its holes', each in order (LotTerrainResult.Edge and Rings), all mm. Straight between two points.</summary>
public sealed class EdgeLine
{
    private readonly List<PointMm3> _points;
    private readonly int[] _ringOf;
    private readonly int[] _next;
    private readonly double[] _along;
    private readonly double[] _length;
    private readonly double _cell;
    // Each segment by its first point's number, in every cell its box touches.
    private readonly Dictionary<(long, long), List<int>> _cells = [];

    /// <param name="rings">How many of $points each ring has, in order; their sum is $points' count.</param>
    /// <param name="cell">The index's cell, mm: any size finds the same.</param>
    public EdgeLine(IReadOnlyList<PointMm3> points, IReadOnlyList<int> rings, double cell = 1000)
    {
        if (rings.Any(r => r < 0) || rings.Sum() != points.Count)
        {
            throw new ArgumentException($"The rings ({rings.Sum()} points) aren't the edge's {points.Count}.", nameof(rings));
        }
        _points = [.. points];
        _cell = cell;
        _ringOf = new int[points.Count];
        _next = new int[points.Count];
        _along = new double[points.Count];
        _length = new double[rings.Count];
        var start = 0;
        for (var r = 0; r < rings.Count; r++)
        {
            var end = start + rings[r];
            double along = 0;
            for (var k = start; k < end; k++)
            {
                _ringOf[k] = r;
                _next[k] = k + 1 < end ? k + 1 : start;
                _along[k] = along;
                along += Plan(_points[k], _points[_next[k]]);
                Add(k);
            }
            _length[r] = along;
            start = end;
        }
    }

    public int Count => _points.Count;

    public int Rings => _length.Length;

    public PointMm3 this[int point] => _points[point];

    /// <summary>The ring $point is on.</summary>
    public int RingOf(int point) => _ringOf[point];

    /// <summary>How far along its ring $point is, from the ring's first point.</summary>
    public double Along(int point) => _along[point];

    /// <summary>The length of $ring, round and back to its first point.</summary>
    public double Length(int ring) => _length[ring];

    /// <summary>The spot on the edge nearest ($x, $y), within $near on the plan; null if the edge is farther.</summary>
    public EdgeSpot? On(double x, double y, double near)
    {
        EdgeSpot? best = null;
        var (i0, j0) = Key(x - near, y - near);
        var (i1, j1) = Key(x + near, y + near);
        for (var i = i0; i <= i1; i++)
        {
            for (var j = j0; j <= j1; j++)
            {
                if (!_cells.TryGetValue((i, j), out var segments))
                {
                    continue;
                }
                foreach (var k in segments)
                {
                    var (a, b) = (_points[k], _points[_next[k]]);
                    var (dx, dy) = (b.X - a.X, b.Y - a.Y);
                    var length2 = dx * dx + dy * dy;
                    var t = length2 == 0 ? 0 : Math.Clamp(((x - a.X) * dx + (y - a.Y) * dy) / length2, 0, 1);
                    var off = Math.Sqrt(Math.Pow(a.X + t * dx - x, 2) + Math.Pow(a.Y + t * dy - y, 2));
                    if (off <= near && (best is null || off < best.Value.Off))
                    {
                        best = new EdgeSpot(_ringOf[k], _along[k] + t * Math.Sqrt(length2), a.Z + t * (b.Z - a.Z), off, k);
                    }
                }
            }
        }
        return best;
    }

    private void Add(int k)
    {
        var (a, b) = (_points[k], _points[_next[k]]);
        var (i0, j0) = Key(Math.Min(a.X, b.X), Math.Min(a.Y, b.Y));
        var (i1, j1) = Key(Math.Max(a.X, b.X), Math.Max(a.Y, b.Y));
        for (var i = i0; i <= i1; i++)
        {
            for (var j = j0; j <= j1; j++)
            {
                if (!_cells.TryGetValue((i, j), out var inCell))
                {
                    _cells[(i, j)] = inCell = [];
                }
                inCell.Add(k);
            }
        }
    }

    private static double Plan(PointMm3 a, PointMm3 b) => Math.Sqrt((b.X - a.X) * (b.X - a.X) + (b.Y - a.Y) * (b.Y - a.Y));

    private (long, long) Key(double x, double y) => ((long)Math.Floor(x / _cell), (long)Math.Floor(y / _cell));
}
