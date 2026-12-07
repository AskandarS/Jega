namespace Jega.Core;

// Delaunay triangulation built one point at a time (Lawson's flips), with exact predicates: points are rounded to
// 0.01 mm and orient/incircle are integer, so a grid's collinear and cocircular points never make holes or overlaps.
// Every point added must lie inside or on the convex hull it starts with.
internal sealed class Delaunay
{
    public const double UnitMm = 0.01;

    // Beyond this span the products in Orient and in InCircle's brackets overflow a long.
    private const long MaxSpanUnits = 1L << 30;

    private readonly List<long> _x = [], _y = [];
    private readonly List<double> _z = [];
    private readonly List<int> _v = [], _n = [];
    private readonly List<bool> _isChanged = [];
    private readonly List<int> _changed = [];
    private int _last;

    public int Triangles => _v.Count / 3;

    public int Vertices => _x.Count;

    // The triangles made or remade since ClearChanged: only there can a point's triangle or height have moved.
    public IReadOnlyList<int> Changed => _changed;

    // The hull's corners, counterclockwise and strictly convex (at least three), fanned and flipped to Delaunay.
    public Delaunay(IReadOnlyList<(long X, long Y, double Z)> hull)
    {
        if (hull.Count < 3)
        {
            throw new ArgumentException("A hull needs three corners.", nameof(hull));
        }
        foreach (var (x, y, z) in hull)
        {
            AddVertex(x, y, z);
        }
        var h = hull.Count;
        for (var i = 0; i < h - 2; i++)
        {
            // Opposite the hull corner 0 is the hull side; the other two sides face the fan's neighbours.
            Add(0, i + 1, i + 2, -1, i == h - 3 ? -1 : i + 1, i == 0 ? -1 : i - 1);
        }
        var stack = new Stack<(int, int)>();
        for (var t = 0; t < Triangles; t++)
        {
            stack.Push((t, 0));
            stack.Push((t, 1));
            stack.Push((t, 2));
        }
        Legalize(stack);
    }

    public static long Round(double mm) => (long)Math.Round(mm / UnitMm, MidpointRounding.AwayFromZero);

    public static void CheckSpan(long minX, long maxX, long minY, long maxY)
    {
        if (maxX - minX > MaxSpanUnits || maxY - minY > MaxSpanUnits)
        {
            throw new ArgumentException($"The points span more than {MaxSpanUnits * UnitMm / 1000:0} m.");
        }
    }

    public (long X, long Y, double Z) Vertex(int i) => (_x[i], _y[i], _z[i]);

    public (int A, int B, int C) Triangle(int t) => (_v[3 * t], _v[3 * t + 1], _v[3 * t + 2]);

    public int Neighbour(int t, int k) => _n[3 * t + k];

    // The side of $u that faces $t.
    public int Back(int u, int t) => _n[3 * u] == t ? 0 : _n[3 * u + 1] == t ? 1 : 2;

    public void ClearChanged()
    {
        foreach (var t in _changed)
        {
            _isChanged[t] = false;
        }
        _changed.Clear();
    }

    public bool IsChanged(int t) => _isChanged[t];

    // Adds the point and returns its vertex, or -1 when a vertex is already there. $hint is any triangle; one near
    // the point makes the walk short.
    public int Insert(long x, long y, double z, int hint = -1)
    {
        var (t, on) = Locate(x, y, hint < 0 ? _last : hint);
        if (on == Where.Vertex)
        {
            return -1;
        }
        var p = AddVertex(x, y, z);
        var stack = new Stack<(int, int)>();
        if (on == Where.Inside)
        {
            SplitInside(t, p, stack);
        }
        else
        {
            SplitEdge(t, (int)on, p, stack);
        }
        Legalize(stack);
        _last = t;
        return p;
    }

    public enum Where { Edge0 = 0, Edge1 = 1, Edge2 = 2, Inside, Vertex }

    // The triangle the point lies in or on, walking from $from; on an edge says which (opposite which corner).
    public (int Triangle, Where On) Locate(long x, long y, int from)
    {
        var t = from >= 0 && from < Triangles ? from : 0;
        // A walk in a Delaunay triangulation never circles; the cap only guards against a bug turning into a hang.
        for (var steps = 0; steps <= Triangles + 3; steps++)
        {
            var moved = false;
            var zeros = 0;
            var edge = -1;
            for (var k = 0; k < 3; k++)
            {
                var (a, b) = (_v[3 * t + (k + 1) % 3], _v[3 * t + (k + 2) % 3]);
                var o = Orient(_x[a], _y[a], _x[b], _y[b], x, y);
                if (o < 0)
                {
                    var next = _n[3 * t + k];
                    if (next < 0)
                    {
                        throw new InvalidOperationException("The point lies outside the hull.");
                    }
                    t = next;
                    moved = true;
                    break;
                }
                if (o == 0)
                {
                    zeros++;
                    edge = k;
                }
            }
            if (!moved)
            {
                return (t, zeros switch { 0 => Where.Inside, 1 => (Where)edge, _ => Where.Vertex });
            }
        }
        throw new InvalidOperationException("The walk did not end.");
    }

    public double HeightAt(int t, long x, long y)
    {
        var (a, b, c) = Triangle(t);
        return PlaneAt(a, b, c, x, y);
    }

    // Height at (x, y) of the plane through three vertices; null when they are collinear or the point lies outside.
    public double? HeightIn(int a, int b, int c, long x, long y)
    {
        var d = Orient(_x[a], _y[a], _x[b], _y[b], _x[c], _y[c]);
        if (d == 0)
        {
            return null;
        }
        var s = Math.Sign(d);
        if (s * Orient(_x[a], _y[a], _x[b], _y[b], x, y) < 0 || s * Orient(_x[b], _y[b], _x[c], _y[c], x, y) < 0
            || s * Orient(_x[c], _y[c], _x[a], _y[a], x, y) < 0)
        {
            return null;
        }
        return PlaneAt(a, b, c, x, y);
    }

    // Whether the four corners of $t and its neighbour across side $k lie within $units of one circle, so either
    // diagonal may be Delaunay to someone rounding otherwise. Asked from all four corners: from a thin triangle the
    // same four can look far apart.
    public bool OnOneCircle(int t, int k, double units)
    {
        var u = _n[3 * t + k];
        if (u < 0)
        {
            return false;
        }
        var s = _v[3 * u + Back(u, t)];
        var (r, a, b) = (_v[3 * t + k], _v[3 * t + (k + 1) % 3], _v[3 * t + (k + 2) % 3]);
        if (InCircle(r, a, b, s) == 0)
        {
            return true;
        }
        return FromCircle(r, a, b, s) <= units || FromCircle(s, b, a, r) <= units || FromCircle(r, s, a, b) <= units
            || FromCircle(r, s, b, a) <= units;
    }

    // How far $q lies from the circle through $a, $b and $c, in units; infinity when they are collinear.
    private double FromCircle(int a, int b, int c, int q)
    {
        if (Orient(_x[a], _y[a], _x[b], _y[b], _x[c], _y[c]) == 0)
        {
            return double.PositiveInfinity;
        }
        double ax = _x[a] - _x[c], ay = _y[a] - _y[c], bx = _x[b] - _x[c], by = _y[b] - _y[c];
        double qx = _x[q] - _x[c], qy = _y[q] - _y[c];
        var (a2, b2, den) = (ax * ax + ay * ay, bx * bx + by * by, 2 * (ax * by - ay * bx));
        var (ux, uy) = ((by * a2 - ay * b2) / den, (ax * b2 - bx * a2) / den);
        return Math.Abs(Math.Sqrt((qx - ux) * (qx - ux) + (qy - uy) * (qy - uy)) - Math.Sqrt(ux * ux + uy * uy));
    }

    private int AddVertex(long x, long y, double z)
    {
        _x.Add(x);
        _y.Add(y);
        _z.Add(z);
        return _x.Count - 1;
    }

    private int Add(int a, int b, int c, int n0, int n1, int n2)
    {
        _v.AddRange([a, b, c]);
        _n.AddRange([n0, n1, n2]);
        _isChanged.Add(false);
        Mark(Triangles - 1);
        return Triangles - 1;
    }

    private void Set(int t, int a, int b, int c, int n0, int n1, int n2)
    {
        (_v[3 * t], _v[3 * t + 1], _v[3 * t + 2]) = (a, b, c);
        (_n[3 * t], _n[3 * t + 1], _n[3 * t + 2]) = (n0, n1, n2);
        Mark(t);
    }

    private void Mark(int t)
    {
        if (!_isChanged[t])
        {
            _isChanged[t] = true;
            _changed.Add(t);
        }
    }

    private void Relink(int u, int from, int to)
    {
        if (u >= 0)
        {
            _n[3 * u + Back(u, from)] = to;
        }
    }

    private void SplitInside(int t, int p, Stack<(int, int)> stack)
    {
        var (a, b, c) = Triangle(t);
        var (na, nb, nc) = (_n[3 * t], _n[3 * t + 1], _n[3 * t + 2]);
        var t1 = Add(p, c, a, nb, -1, t);
        var t2 = Add(p, a, b, nc, t, t1);
        _n[3 * t1 + 1] = t2;
        Set(t, p, b, c, na, t1, t2);
        Relink(nb, t, t1);
        Relink(nc, t, t2);
        stack.Push((t, 0));
        stack.Push((t1, 0));
        stack.Push((t2, 0));
    }

    // $p on the side of $t opposite corner $k.
    private void SplitEdge(int t, int k, int p, Stack<(int, int)> stack)
    {
        Rotate(t, k);
        var (a, b, c) = Triangle(t);
        var (u, nb, nc) = (_n[3 * t], _n[3 * t + 1], _n[3 * t + 2]);
        if (u < 0)
        {
            var s = Add(p, c, a, nb, t, -1);
            Set(t, p, a, b, nc, -1, s);
            Relink(nb, t, s);
            stack.Push((t, 0));
            stack.Push((s, 0));
            return;
        }
        Rotate(u, Back(u, t));
        var d = _v[3 * u];
        var (ub, uc) = (_n[3 * u + 1], _n[3 * u + 2]);
        var t1 = Add(p, c, a, nb, t, -1);
        var u1 = Add(p, d, c, uc, t1, u);
        _n[3 * t1 + 2] = u1;
        Set(t, p, a, b, nc, u, t1);
        Set(u, p, b, d, ub, u1, t);
        Relink(nb, t, t1);
        Relink(uc, u, u1);
        stack.Push((t, 0));
        stack.Push((t1, 0));
        stack.Push((u, 0));
        stack.Push((u1, 0));
    }

    // Puts corner $k of $t first, keeping the order and each side's neighbour.
    private void Rotate(int t, int k)
    {
        if (k == 0)
        {
            return;
        }
        var (v0, v1, v2) = Triangle(t);
        var (n0, n1, n2) = (_n[3 * t], _n[3 * t + 1], _n[3 * t + 2]);
        if (k == 1)
        {
            Set(t, v1, v2, v0, n1, n2, n0);
        }
        else
        {
            Set(t, v2, v0, v1, n2, n0, n1);
        }
    }

    // Flips each side whose far corner lies strictly inside the circle; on the circle stays, either way is Delaunay.
    private void Legalize(Stack<(int T, int K)> stack)
    {
        while (stack.Count > 0)
        {
            var (t, k) = stack.Pop();
            var o = _n[3 * t + k];
            if (o < 0)
            {
                continue;
            }
            var j = Back(o, t);
            var d = _v[3 * o + j];
            var (v0, v1, v2) = Triangle(t);
            if (InCircle(v0, v1, v2, d) <= 0)
            {
                continue;
            }
            Rotate(t, k);
            Rotate(o, j);
            var (p, a, b) = Triangle(t);
            var (tb, ta) = (_n[3 * t + 1], _n[3 * t + 2]);
            var (oa, ob) = (_n[3 * o + 1], _n[3 * o + 2]);
            Set(t, p, a, d, oa, o, ta);
            Set(o, p, d, b, ob, tb, t);
            Relink(oa, o, t);
            Relink(tb, t, o);
            stack.Push((t, 0));
            stack.Push((t, 2));
            stack.Push((o, 0));
            stack.Push((o, 1));
        }
    }

    private double PlaneAt(int a, int b, int c, long x, long y)
    {
        double ax = _x[a], ay = _y[a], bx = _x[b], by = _y[b], cx = _x[c], cy = _y[c];
        var d = (by - cy) * (ax - cx) + (cx - bx) * (ay - cy);
        var u = ((by - cy) * (x - cx) + (cx - bx) * (y - cy)) / d;
        var v = ((cy - ay) * (x - cx) + (ax - cx) * (y - cy)) / d;
        return u * _z[a] + v * _z[b] + (1 - u - v) * _z[c];
    }

    // Positive counterclockwise.
    public static long Orient(long ax, long ay, long bx, long by, long cx, long cy) =>
        (bx - ax) * (cy - ay) - (by - ay) * (cx - ax);

    // Positive when $d lies strictly inside the circle of the counterclockwise a, b, c.
    private Int128 InCircle(int a, int b, int c, int d)
    {
        long adx = _x[a] - _x[d], ady = _y[a] - _y[d];
        long bdx = _x[b] - _x[d], bdy = _y[b] - _y[d];
        long cdx = _x[c] - _x[d], cdy = _y[c] - _y[d];
        Int128 al = (Int128)adx * adx + (Int128)ady * ady;
        Int128 bl = (Int128)bdx * bdx + (Int128)bdy * bdy;
        Int128 cl = (Int128)cdx * cdx + (Int128)cdy * cdy;
        return al * (bdx * cdy - cdx * bdy) + bl * (cdx * ady - adx * cdy) + cl * (adx * bdy - bdx * ady);
    }
}
