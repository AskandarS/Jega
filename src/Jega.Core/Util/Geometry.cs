namespace Jega.Core;

/// <summary>Plane geometry in the points' unit (PointM for the drawing, PointMm for the terrain and the masses): inside,
/// clipping rings and lines, centres, offset rings. Setback alone takes metres: its tolerances are.</summary>
public static class Geometry
{
    /// <summary>True if the point is inside the ring (ray casting).</summary>
    public static bool Inside<P>(List<P> ring, double x, double y) where P : struct, IPlanPoint<P>
    {
        var inside = false;
        for (int i = 0, j = ring.Count - 1; i < ring.Count; j = i++)
        {
            var (a, b) = (ring[i], ring[j]);
            if (a.Y > y != b.Y > y && x < (b.X - a.X) * (y - a.Y) / (b.Y - a.Y) + a.X)
            {
                inside = !inside;
            }
        }
        return inside;
    }

    /// <summary>True if $p is inside the ring, in the ring's own unit.</summary>
    public static bool Inside<P>(List<P> ring, P p) where P : struct, IPlanPoint<P> => Inside(ring, p.X, p.Y);

    /// <summary>True if the point is on the parcel: inside its outline and not in a hole, another parcel inside it.
    /// Even-odd over all the parcel's rings.</summary>
    public static bool Inside<P>(List<List<P>> rings, double x, double y) where P : struct, IPlanPoint<P> =>
        rings.Count(r => Inside(r, x, y)) % 2 == 1;

    /// <summary>True if $p is on the parcel (its rings), in the rings' own unit.</summary>
    public static bool Inside<P>(List<List<P>> rings, P p) where P : struct, IPlanPoint<P> => Inside(rings, p.X, p.Y);

    /// <summary>The parcel's area: its outline less its holes (a ring inside an odd number of the others is a hole).</summary>
    public static double Area<P>(List<List<P>> rings) where P : struct, IPlanPoint<P> =>
        rings.Sum(r => (rings.Count(o => o != r && Inside(o, r[0])) % 2 == 0 ? 1 : -1) * Math.Abs(Area(r)));

    /// <summary>The middle of a ring (vertex average; the last point repeats the first).</summary>
    public static P Centre<P>(List<P> ring) where P : struct, IPlanPoint<P>
    {
        var pts = ring.Take(Math.Max(1, ring.Count - 1)).ToList();
        return P.Of(pts.Average(p => p.X), pts.Average(p => p.Y));
    }

    /// <summary>True if the building's middle (Centre of $ring) is on the parcel ($lot: its rings): the one rule for
    /// "its own". The numbers, roofs and house's ground give the lot's holes; the stored context its outline alone.</summary>
    public static bool OnLot<P>(List<P> ring, List<List<P>> lot) where P : struct, IPlanPoint<P> =>
        Inside(lot, Centre(ring));

    /// <summary>The smallest box round the points (a lot's, for the boxes fetched round it).</summary>
    public static (double X1, double Y1, double X2, double Y2) Bounds<P>(IReadOnlyCollection<P> points) where P : struct, IPlanPoint<P> =>
        (points.Min(p => p.X), points.Min(p => p.Y), points.Max(p => p.X), points.Max(p => p.Y));

    /// <summary>The ring without its last point when that repeats the first (GML closes its rings), as a new list.</summary>
    public static List<P> Open<P>(List<P> ring) where P : struct, IPlanPoint<P> =>
        ring.Count > 1 && ring[0].Equals(ring[^1]) ? ring.GetRange(0, ring.Count - 1) : [.. ring];

    /// <summary>
    /// A point inside the ring for its label: its middle (Centre) when inside, else the point of a 40 × 40 grid over it
    /// farthest from its edges (a bent strip such as a road parcel, whose middle falls outside it).
    /// </summary>
    public static P LabelPoint<P>(List<P> ring) where P : struct, IPlanPoint<P>
    {
        var centre = Centre(ring);
        if (Inside(ring, centre))
        {
            return centre;
        }
        var (minX, minY, maxX, maxY) = (ring.Min(p => p.X), ring.Min(p => p.Y), ring.Max(p => p.X), ring.Max(p => p.Y));
        var (best, bestDistance) = (centre, -1.0);
        for (var i = 0; i <= 40; i++)
        {
            for (var j = 0; j <= 40; j++)
            {
                var p = P.Of(minX + (maxX - minX) * i / 40, minY + (maxY - minY) * j / 40);
                if (Inside(ring, p) && DistanceToEdges(ring, p) is var d && d > bestDistance)
                {
                    (best, bestDistance) = (p, d);
                }
            }
        }
        return best;
    }

    /// <summary>The shortest distance from a point to the ring's edges.</summary>
    public static double DistanceToEdges<P>(List<P> ring, P p) where P : struct, IPlanPoint<P>
    {
        var best = double.MaxValue;
        for (int i = 0, j = ring.Count - 1; i < ring.Count; j = i++)
        {
            var (a, b) = (ring[j], ring[i]);
            var (dx, dy) = (b.X - a.X, b.Y - a.Y);
            var t = dx == 0 && dy == 0 ? 0 : Math.Clamp(((p.X - a.X) * dx + (p.Y - a.Y) * dy) / (dx * dx + dy * dy), 0, 1);
            var (qx, qy) = (a.X + t * dx - p.X, a.Y + t * dy - p.Y);
            best = Math.Min(best, Math.Sqrt(qx * qx + qy * qy));
        }
        return best;
    }

    /// <summary>
    /// The lot's centre (where SiteplanDxf asks if a lot lies inside another): its centre of area, or, when that falls outside (an L or a bent
    /// strip), the point inside farthest from its edges (LabelPoint). Any unit; the ring closed or open.
    /// </summary>
    public static P LotCentre<P>(List<P> ring) where P : struct, IPlanPoint<P>
    {
        var closed = ring.Count > 0 && !ring[0].Equals(ring[^1]) ? [.. ring, ring[0]] : ring;
        var a = Area(closed);
        if (Math.Abs(a) < 1e-9)
        {
            return Centre(closed);
        }
        var (cx, cy) = (0.0, 0.0);
        for (var i = 0; i + 1 < closed.Count; i++)
        {
            var (p, q) = (closed[i], closed[i + 1]);
            var cross = p.X * q.Y - q.X * p.Y;
            (cx, cy) = (cx + (p.X + q.X) * cross, cy + (p.Y + q.Y) * cross);
        }
        (cx, cy) = (cx / (6 * a), cy / (6 * a));
        return Inside(closed, cx, cy) ? P.Of(cx, cy) : LabelPoint(closed);
    }

    /// <summary>The signed area (shoelace): positive when counter-clockwise. The ring open or closed.</summary>
    public static double Area<P>(IReadOnlyList<P> ring) where P : struct, IPlanPoint<P>
    {
        var area = 0.0;
        for (int i = 0, j = ring.Count - 1; i < ring.Count; j = i++)
        {
            area += ring[j].X * ring[i].Y - ring[i].X * ring[j].Y;
        }
        return area / 2;
    }

    /// <summary>
    /// The ring moved $d inwards (the setback line): each edge shifted along its inward normal, neighbours joined where
    /// they meet; a very sharp corner is cut off. A closed ring; a guide only.
    /// </summary>
    public static List<P> OffsetRing<P>(List<P> ring, double d) where P : struct, IPlanPoint<P>
    {
        var pts = ring.Count > 1 && ring[0].Equals(ring[^1]) ? ring.SkipLast(1).ToList() : ring;
        var n = pts.Count;
        if (n < 3)
        {
            return [];
        }
        var side = Area(pts) > 0 ? 1 : -1;
        var edges = new List<(P Start, Direction Dir, P End, P Corner)>();
        for (var i = 0; i < n; i++)
        {
            var (a, b) = (pts[i], pts[(i + 1) % n]);
            var len = Math.Sqrt((b.X - a.X) * (b.X - a.X) + (b.Y - a.Y) * (b.Y - a.Y));
            if (len < 1e-6)
            {
                continue;
            }
            var (ux, uy) = ((b.X - a.X) / len, (b.Y - a.Y) / len);
            var (nx, ny) = (-uy * side, ux * side);
            edges.Add((P.Of(a.X + nx * d, a.Y + ny * d), new Direction(ux, uy), P.Of(b.X + nx * d, b.Y + ny * d), b));
        }
        var output = new List<P>();
        var m = edges.Count;
        for (var i = 0; i < m; i++)
        {
            var (p1, u1, end1, corner) = edges[(i + m - 1) % m];
            var (p2, u2, _, _) = edges[i];
            var cross = u1.X * u2.Y - u1.Y * u2.X;
            if (Math.Abs(cross) < 1e-9)
            {
                output.Add(p2);  // straight on: the shifted edges meet end to start
                continue;
            }
            var t = ((p2.X - p1.X) * u2.Y - (p2.Y - p1.Y) * u2.X) / cross;
            var q = P.Of(p1.X + u1.X * t, p1.Y + u1.Y * t);
            if (Math.Sqrt((q.X - corner.X) * (q.X - corner.X) + (q.Y - corner.Y) * (q.Y - corner.Y)) > 4 * d)
            {
                output.Add(end1);  // too sharp: cut the corner off
                output.Add(p2);
            }
            else
            {
                output.Add(q);
            }
        }
        output.Add(output[0]);
        return output;
    }

    /// <summary>
    /// The setback line $d inside the ring (OffsetRing), kept only where it lies on the lot at least $d from its
    /// boundary, as open lines in order: at a notch or a short edge the shifted edges overshoot or loop back.
    /// </summary>
    public static List<List<PointM>> Setback(List<PointM> ring, double d)
    {
        var raw = OffsetRing(ring, d);
        var pieces = new List<List<PointM>>();
        foreach (var (a, b) in raw.Zip(raw.Skip(1)))
        {
            Cut(ring, d, a, b, pieces);
        }
        JoinCorners(pieces, d);
        return pieces;
    }

    private static bool OnSetback(List<PointM> ring, double d, PointM p) => Inside(ring, p) && DistanceToEdges(ring, p) >= d * 0.995;

    private static double Distance(PointM p, PointM q) => Math.Sqrt((p.X - q.X) * (p.X - q.X) + (p.Y - q.Y) * (p.Y - q.Y));

    // The stretches of a-b on the setback, each kept on $pieces. Cut where the segment passes the limit, not where
    // segments cross: at the corners that go wrong they only come near each other.
    private static void Cut(List<PointM> ring, double d, PointM a, PointM b, List<List<PointM>> pieces)
    {
        var len = Distance(a, b);
        if (len < 1e-6)
        {
            return;
        }
        PointM At(double t) => new(a.X + (b.X - a.X) * t, a.Y + (b.Y - a.Y) * t);
        bool Ok(double t) => OnSetback(ring, d, At(t));
        // Where Ok changes between $t0 (as it is there) and $t1, to within a millimetre.
        double Limit(double t0, double t1)
        {
            var at0 = Ok(t0);
            while ((t1 - t0) * len > 0.001)
            {
                var m = (t0 + t1) / 2;
                (t0, t1) = Ok(m) == at0 ? (m, t1) : (t0, m);
            }
            return (t0 + t1) / 2;
        }
        // One shorter than $d / 20 is a sliver at a corner (the stub of a short edge), left out so the corner is
        // filleted clean.
        void Stretch(double t0, double t1)
        {
            if ((t1 - t0) * len < Math.Max(0.01, d / 20))
            {
                return;
            }
            Keep(pieces, At(t0), At(t1));
        }
        var n = Math.Max(1, (int)Math.Ceiling(len / (d / 20)));
        var (was, wasOk) = (0.0, OnSetback(ring, d, a));
        double? from = wasOk ? 0 : null;
        for (var i = 1; i <= n; i++)
        {
            var t = (double)i / n;
            var ok = Ok(t);
            if (ok != wasOk)
            {
                var limit = Limit(was, t);
                if (ok)
                {
                    from = limit;
                }
                else if (from is { } f)
                {
                    Stretch(f, limit);
                    from = null;
                }
            }
            (was, wasOk) = (t, ok);
        }
        if (from is { } start)
        {
            Stretch(start, 1);
        }
    }

    // A kept stretch p-q, joined to the piece before when it goes on from its end.
    private static void Keep(List<List<PointM>> pieces, PointM p, PointM q)
    {
        if (pieces.Count == 0 || Distance(pieces[^1][^1], p) > 0.001)
        {
            pieces.Add([p]);
        }
        pieces[^1].Add(q);
    }

    // As AutoCAD's Fillet with radius 0: where one piece ends near where the next begins (a corner, cut on both sides
    // at the limit), both are carried on to where their lines meet and made one, so the corner is sharp and closed.
    // Round from the last to the first too: the ring began mid-piece.
    private static void JoinCorners(List<List<PointM>> pieces, double d)
    {
        for (var joined = true; joined && pieces.Count > 1;)
        {
            joined = false;
            for (var i = 0; i < pieces.Count; i++)
            {
                var j = (i + 1) % pieces.Count;
                var (p, q) = (pieces[i], pieces[j]);
                if (Distance(p[^1], q[0]) <= d / 5)
                {
                    p[^1] = Corner(p[^2], p[^1], q[0], q[1], d);
                    p.AddRange(q.Skip(1));
                    pieces.RemoveAt(j);
                    joined = true;
                    break;
                }
            }
        }
        // One piece all round whose ends nearly meet: closed at their corner.
        if (pieces is [var all] && all.Count > 3 && Distance(all[^1], all[0]) is var gap && gap > 1e-9 && gap <= d / 5)
        {
            all[0] = all[^1] = Corner(all[^2], all[^1], all[0], all[1], d);
        }
    }

    private static PointM Corner(PointM a, PointM b, PointM c, PointM e, double d) =>
        Meet(a, b, c, e) is { } m && Distance(m, b) <= d / 2 && Distance(m, c) <= d / 2 ? m : b;

    // Where the lines through a-b and c-e meet; null when they're parallel.
    private static PointM? Meet(PointM a, PointM b, PointM c, PointM e)
    {
        var (rx, ry, sx, sy) = (b.X - a.X, b.Y - a.Y, e.X - c.X, e.Y - c.Y);
        var den = rx * sy - ry * sx;
        if (Math.Abs(den) < 1e-12)
        {
            return null;
        }
        var t = ((c.X - a.X) * sy - (c.Y - a.Y) * sx) / den;
        return new PointM(a.X + t * rx, a.Y + t * ry);
    }

    /// <summary>
    /// The ring's least box turned along one of its edges (a house's own box): its middle, its long side's direction
    /// in degrees, turned to read from below or the right (Label.Upright), and its long and short side. Any unit.
    /// </summary>
    public static (P Middle, double AngleDeg, double Long, double Short) LongBox<P>(List<P> ring) where P : struct, IPlanPoint<P>
    {
        var (area, mx, my, ux, uy, a, b) = (double.MaxValue, 0.0, 0.0, 1.0, 0.0, 0.0, 0.0);
        for (int i = 0, j = ring.Count - 1; i < ring.Count; j = i++)
        {
            var (dx, dy) = (ring[i].X - ring[j].X, ring[i].Y - ring[j].Y);
            var len = Math.Sqrt(dx * dx + dy * dy);
            if (len < 1e-6)
            {
                continue;
            }
            var (ex, ey) = (dx / len, dy / len);
            var us = ring.Select(p => p.X * ex + p.Y * ey).ToList();   // along the edge
            var vs = ring.Select(p => -p.X * ey + p.Y * ex).ToList();  // across it
            var (w, h) = (us.Max() - us.Min(), vs.Max() - vs.Min());
            if (w * h < area)
            {
                var (mu, mv) = ((us.Max() + us.Min()) / 2, (vs.Max() + vs.Min()) / 2);
                (area, mx, my, ux, uy, a, b) = (w * h, mu * ex - mv * ey, mu * ey + mv * ex, ex, ey, w, h);
            }
        }
        // The long side: along the edge, or across it.
        var (lx, ly, longSide, shortSide) = a >= b ? (ux, uy, a, b) : (-uy, ux, b, a);
        return (P.Of(mx, my), Label.Upright(Angles.ToDegrees(Math.Atan2(ly, lx))), longSide, shortSide);
    }

    /// <summary>
    /// The ring less its edges whose middle lies within $tol of one of $others' (Matriklen's parcels share corners, so a
    /// shared stretch is whole edges): the runs left, as open lines. Null when nothing is shared, so it stays closed.
    /// </summary>
    public static List<List<P>>? Unshared<P>(List<P> ring, List<List<P>> others, double tol) where P : struct, IPlanPoint<P>
    {
        var pts = ring.Count > 1 && ring[0].Equals(ring[^1]) ? ring.SkipLast(1).ToList() : ring;
        bool Shared(int i) => (pts[i], pts[(i + 1) % pts.Count]) is var (a, b)
            && others.Any(o => DistanceToEdges(o, P.Of((a.X + b.X) / 2, (a.Y + b.Y) / 2)) <= tol);
        var start = Enumerable.Range(0, pts.Count).FirstOrDefault(Shared, -1);
        if (start < 0)
        {
            return null;
        }
        // Round from the shared edge, so no run wraps past the ring's first point.
        var pieces = new List<List<P>>();
        List<P>? cur = null;
        for (var k = 1; k <= pts.Count; k++)
        {
            var i = (start + k) % pts.Count;
            if (Shared(i))
            {
                cur = null;
                continue;
            }
            if (cur is null)
            {
                cur = [pts[i]];
                pieces.Add(cur);
            }
            cur.Add(pts[(i + 1) % pts.Count]);
        }
        return pieces;
    }

    /// <summary>A closed ring cut to the box (Sutherland–Hodgman). Empty if it lies outside.</summary>
    public static List<P> ClipRing<P>(List<P> ring, (double X1, double Y1, double X2, double Y2) box) where P : struct, IPlanPoint<P>
    {
        var (x1, y1, x2, y2) = box;
        var edges = new (Func<P, bool> Inside, Func<P, P, P> Cut)[]
        {
            (p => p.X >= x1, (a, b) => P.Of(x1, a.Y + (b.Y - a.Y) * (x1 - a.X) / (b.X - a.X))),
            (p => p.X <= x2, (a, b) => P.Of(x2, a.Y + (b.Y - a.Y) * (x2 - a.X) / (b.X - a.X))),
            (p => p.Y >= y1, (a, b) => P.Of(a.X + (b.X - a.X) * (y1 - a.Y) / (b.Y - a.Y), y1)),
            (p => p.Y <= y2, (a, b) => P.Of(a.X + (b.X - a.X) * (y2 - a.Y) / (b.Y - a.Y), y2)),
        };
        var pts = ring;
        foreach (var (inside, cut) in edges)
        {
            var input = pts;
            pts = [];
            for (var i = 0; i < input.Count; i++)
            {
                var (cur, prev) = (input[i], input[(i + input.Count - 1) % input.Count]);
                if (inside(cur))
                {
                    if (!inside(prev))
                    {
                        pts.Add(cut(prev, cur));
                    }
                    pts.Add(cur);
                }
                else if (inside(prev))
                {
                    pts.Add(cut(prev, cur));
                }
            }
            if (pts.Count == 0)
            {
                return [];
            }
        }
        return pts;
    }

    /// <summary>An open line cut to the box: the pieces inside (Liang–Barsky per segment).</summary>
    public static List<List<P>> ClipLine<P>(List<P> line, (double X1, double Y1, double X2, double Y2) box) where P : struct, IPlanPoint<P>
    {
        var (x1, y1, x2, y2) = box;
        var pieces = new List<List<P>>();
        var cur = new List<P>();
        for (var i = 0; i + 1 < line.Count; i++)
        {
            var (a, b) = (line[i], line[i + 1]);
            var (dx, dy) = (b.X - a.X, b.Y - a.Y);
            var (t0, t1, ok) = (0.0, 1.0, true);
            foreach (var (p, q) in new[] { (-dx, a.X - x1), (dx, x2 - a.X), (-dy, a.Y - y1), (dy, y2 - a.Y) })
            {
                if (p == 0)
                {
                    ok &= q >= 0;
                    continue;
                }
                var t = q / p;
                if (p < 0)
                {
                    t0 = Math.Max(t0, t);
                }
                else
                {
                    t1 = Math.Min(t1, t);
                }
            }
            if (!ok || t0 > t1)
            {
                if (cur.Count > 0)
                {
                    pieces.Add(cur);
                    cur = [];
                }
                continue;
            }
            if (cur.Count == 0)
            {
                cur.Add(P.Of(a.X + t0 * dx, a.Y + t0 * dy));
            }
            cur.Add(P.Of(a.X + t1 * dx, a.Y + t1 * dy));
            if (t1 < 1.0)  // left the box: this piece ends here
            {
                pieces.Add(cur);
                cur = [];
            }
        }
        if (cur.Count > 1)
        {
            pieces.Add(cur);
        }
        return pieces;
    }
}
