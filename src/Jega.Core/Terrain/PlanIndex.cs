namespace Jega.Core;

/// <summary>Points in square cells on the plan, so the one nearest a point is looked for among its neighbours only.
/// All in mm, $cell too.</summary>
// Comparing every edge point of a large lot with every vertex of its Toposolid takes seconds, several times a run.
public sealed class PlanIndex
{
    private readonly double _cell;
    private readonly Dictionary<(long, long), List<PointMm3>> _cells = [];

    public PlanIndex(IEnumerable<PointMm3> points, double cell)
    {
        _cell = cell;
        foreach (var p in points)
        {
            var key = Key(p.X, p.Y);
            if (!_cells.TryGetValue(key, out var inCell))
            {
                _cells[key] = inCell = [];
            }
            inCell.Add(p);
        }
    }

    /// <summary>The point nearest ($x, $y) on the plan, within $radius (heights ignored); null if none is.</summary>
    public PointMm3? Nearest(double x, double y, double radius)
    {
        PointMm3? nearest = null;
        var best = double.MaxValue;
        var (i0, j0) = Key(x - radius, y - radius);
        var (i1, j1) = Key(x + radius, y + radius);
        for (var i = i0; i <= i1; i++)
        {
            for (var j = j0; j <= j1; j++)
            {
                if (!_cells.TryGetValue((i, j), out var inCell))
                {
                    continue;
                }
                foreach (var v in inCell)
                {
                    var d = Math.Sqrt((v.X - x) * (v.X - x) + (v.Y - y) * (v.Y - y));
                    if (d <= radius && d < best)
                    {
                        (nearest, best) = (v, d);
                    }
                }
            }
        }
        return nearest;
    }

    private (long, long) Key(double x, double y) => ((long)Math.Floor(x / _cell), (long)Math.Floor(y / _cell));
}
