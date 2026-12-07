using System.Runtime.ExceptionServices;
using Face = ((Jega.Core.PointMm P, bool Up) A, (Jega.Core.PointMm P, bool Up) B, (Jega.Core.PointMm P, bool Up) C);

namespace Jega.Core;

/// <summary>
/// A context building's roof as the surface measured it: mm DVR90 on $Nx × $Ny points $Step mm apart from ($X0, $Y0),
/// the south-west point, row 0 southernmost. Points outside the outline take the nearest height read inside it.
/// </summary>
public sealed record RoofGrid(double X0, double Y0, double Step, int Nx, int Ny, IReadOnlyList<double> Z)
{
    /// <summary>The roof's height at a point, between the four nearest points; beyond the grid, its nearest edge's.</summary>
    public double At(double x, double y)
    {
        var (fx, fy) = (Math.Clamp((x - X0) / Step, 0, Nx - 1), Math.Clamp((y - Y0) / Step, 0, Ny - 1));
        var (i, j) = (Math.Min((int)fx, Math.Max(0, Nx - 2)), Math.Min((int)fy, Math.Max(0, Ny - 2)));
        var (tx, ty) = (fx - i, fy - j);
        double V(int a, int b) => Z[Math.Min(b, Ny - 1) * Nx + Math.Min(a, Nx - 1)];
        return (V(i, j) * (1 - tx) + V(i + 1, j) * tx) * (1 - ty) + (V(i, j + 1) * (1 - tx) + V(i + 1, j + 1) * tx) * ty;
    }
}

/// <summary>How a context building's mass was made: in full (its roof as measured, or the box at its top without one),
/// its roof read on a coarser grid, or a flat box (Config's ContextLimits).</summary>
public enum BuildingShape { Full, Coarser, Flat }

/// <summary>A context building and its triangles (BuildingMesh.All), ready to be drawn.</summary>
public sealed record BuildingTriangles(ContextBuilding Building, IReadOnlyList<Triangle3> Triangles, BuildingShape Shape);

/// <summary>
/// A context building as one closed shell of triangles: the roof as measured (no roof shapes guessed, so a tree or a
/// chimney over it comes too), the walls and the floor. Without a roof it is flat at its top: the box.
/// </summary>
public static class BuildingMesh
{
    /// <summary>
    /// Every building's triangles, in parallel, in their order; the lot's own only $withLot. Over Config's
    /// ContextLimits a roof is read on a coarser grid, else it is a flat box, the largest first when all are over.
    /// </summary>
    public static IReadOnlyList<BuildingTriangles> All(IReadOnlyList<ContextBuilding> buildings, bool withLot,
        IProgress<double>? progress = null, CancellationToken ct = default) =>
        All(buildings, withLot, Config.Current.Context.MaxTrianglesPerBuilding, Config.Current.Context.MaxTriangles, progress, ct);

    internal static IReadOnlyList<BuildingTriangles> All(IReadOnlyList<ContextBuilding> buildings, bool withLot, int perBuilding, int total,
        IProgress<double>? progress = null, CancellationToken ct = default) =>
        Log.Step("compute", step =>
        {
            var chosen = buildings.Where(b => withLot || !b.Own).ToList();
            var meshes = new BuildingTriangles[chosen.Count];
            var done = 0;
            var gate = new object();
            try
            {
                Parallel.For(0, chosen.Count, new ParallelOptions { CancellationToken = ct }, k =>
                {
                    meshes[k] = Capped(chosen[k], perBuilding);
                    // Said under the lock: two buildings done at once could otherwise be said out of order.
                    lock (gate)
                    {
                        progress?.Report(++done / (double)chosen.Count);
                    }
                });
            }
            catch (AggregateException e)
            {
                // The fault itself, as on one thread, for the log's step and the window.
                ExceptionDispatchInfo.Throw(e.InnerExceptions[0]);
            }
            var sum = meshes.Sum(m => (long)m.Triangles.Count);
            foreach (var k in Enumerable.Range(0, meshes.Length).OrderByDescending(k => meshes[k].Triangles.Count).ToList())
            {
                if (sum <= total)
                {
                    break;
                }
                if (meshes[k].Shape != BuildingShape.Flat)
                {
                    var flat = Flat(meshes[k].Building);
                    sum += flat.Triangles.Count - meshes[k].Triangles.Count;
                    meshes[k] = flat;
                }
            }
            var (coarser, flats) = (meshes.Count(m => m.Shape == BuildingShape.Coarser), meshes.Count(m => m.Shape == BuildingShape.Flat));
            step.Add("buildings", meshes.Length);
            step.Add("triangles", sum);
            if (coarser + flats > 0)
            {
                step.Add("coarser", coarser);
                step.Add("flat", flats);
                step.Add("capped", true);
            }
            return (IReadOnlyList<BuildingTriangles>)meshes;
        }, ("what", "buildings"));

    // The building in full when that is under $cap; else its roof every 2nd, 4th … point, guessed from its area (about
    // two triangles a cell) so a hall isn't meshed in full first; else a flat box.
    private static BuildingTriangles Capped(ContextBuilding building, int cap)
    {
        if (building.Roof is not { } roof)
        {
            return new(building, Triangles(building), BuildingShape.Full);
        }
        var cells = Math.Abs(Geometry.Area(building.Ring)) / (roof.Step * roof.Step);
        if (2 * cells <= cap && Triangles(building) is var full && full.Count <= cap)
        {
            return new(building, full, BuildingShape.Full);
        }
        var every = 2;
        while (2 * cells / (every * every) > cap)
        {
            every *= 2;
        }
        while ((roof.Nx - 1) / every >= 1 && (roof.Ny - 1) / every >= 1)
        {
            var triangles = Triangles(building with { Roof = Coarser(roof, every) });
            if (triangles.Count <= cap)
            {
                return new(building, triangles, BuildingShape.Coarser);
            }
            every *= 2;
        }
        return Flat(building);
    }

    // The roof's points every $every-th each way: whole steps of the measured grid, its heights as measured there.
    private static RoofGrid Coarser(RoofGrid roof, int every)
    {
        var (nx, ny) = ((roof.Nx - 1) / every + 1, (roof.Ny - 1) / every + 1);
        var z = new double[nx * ny];
        for (var j = 0; j < ny; j++)
        {
            for (var i = 0; i < nx; i++)
            {
                z[j * nx + i] = roof.Z[j * every * roof.Nx + i * every];
            }
        }
        return new RoofGrid(roof.X0, roof.Y0, roof.Step * every, nx, ny, z);
    }

    // A flat box at the height nine tenths of its roof are under: a chimney or a tree over it doesn't make it a tower.
    private static BuildingTriangles Flat(ContextBuilding building)
    {
        var top = building.Roof is { Z.Count: > 0 } roof ? roof.Z.Order().ElementAt((int)Math.Ceiling(0.9 * roof.Z.Count) - 1) : building.Top;
        return new(building, Triangles(building with { Top = top, Roof = null }), BuildingShape.Flat);
    }

    /// <summary>
    /// The roof over $ring (mm) from the $site's cells at least RoofEdgeM inside it, each at least ContextMinHeightM
    /// over $ground (mm). Null under four such cells.
    /// </summary>
    public static RoofGrid? Read(IReadOnlyList<PointMm> ring, SiteSurface site, double ground)
    {
        var fetch = Config.Current.Fetch;
        List<PointMm> outline = [.. ring];
        // A cell nearer the outline is half roof, half ground; one through to the ground mustn't pull the roof down.
        var edge = Math.Max(fetch.RoofEdgeM * 1000, 0.75 * site.Step);
        var (i0, i1, j0, j1) = site.Span(ring);
        if (i1 < i0 || j1 < j0)
        {
            return null;
        }
        var (nx, ny) = (i1 - i0 + 1, j1 - j0 + 1);
        var z = new double[nx * ny];
        Array.Fill(z, double.NaN);
        var next = new Queue<(int I, int J)>();
        for (var j = j0; j <= j1; j++)
        {
            for (var i = i0; i <= i1; i++)
            {
                var m = site.Middle(i, j);
                if (float.IsFinite(site.Measured(i, j)) && Geometry.Inside(outline, m) && Geometry.DistanceToEdges(outline, m) >= edge)
                {
                    z[(j - j0) * nx + i - i0] = Math.Max(site.Measured(i, j), ground + fetch.ContextMinHeightM * 1000);
                    next.Enqueue((i - i0, j - j0));
                }
            }
        }
        if (next.Count < 4)
        {
            return null;
        }
        // The rest take the height of the nearest one read, spreading straight out from them: a point on the outline
        // takes the height straight in from it, so a ridge stays where it is.
        while (next.TryDequeue(out var at))
        {
            foreach (var (a, b) in new[] { (at.I - 1, at.J), (at.I + 1, at.J), (at.I, at.J - 1), (at.I, at.J + 1) })
            {
                if (a >= 0 && b >= 0 && a < nx && b < ny && double.IsNaN(z[b * nx + a]))
                {
                    z[b * nx + a] = z[at.J * nx + at.I];
                    next.Enqueue((a, b));
                }
            }
        }
        var start = site.Middle(i0, j0);
        return new RoofGrid(start.X, start.Y, site.Step, nx, ny, [.. z.Select(v => Math.Round(v))]);
    }

    // Points this close (mm) are one point, everywhere in the shell: what two triangles share is the same, and no edge is
    // shorter than Revit can draw. A triangle that loses a corner to it goes; its neighbours then meet.
    private const double Weld = Tolerances.WeldMm;

    /// <summary>
    /// The building as a closed shell of triangles (the site's mm, Z in DVR90), each counter-clockwise seen from
    /// outside. Empty for a ring of under three corners, of no area or that crosses itself.
    /// </summary>
    public static List<Triangle3> Triangles(ContextBuilding building)
    {
        var outline = Outline(building.Ring);
        var ears = outline.Count < 3 ? [] : Ears(outline);
        if (ears.Count == 0 || Math.Abs(ears.Sum(e => Turn(e[0], e[1], e[2]) / 2) - Area(outline)) > 1e-6 * Area(outline))
        {
            return [];
        }
        var (minX, minY) = (outline.Min(p => p.X), outline.Min(p => p.Y));
        var (maxX, maxY) = (outline.Max(p => p.X), outline.Max(p => p.Y));
        var roof = building.Roof ?? new RoofGrid(minX, minY, Math.Max(1, Math.Max(maxX - minX, maxY - minY)), 1, 1, [building.Top]);
        var xs = Lines(roof.X0, roof.Step, roof.Nx, minX, maxX);
        var ys = Lines(roof.Y0, roof.Step, roof.Ny, minY, maxY);
        // First on the plan, each corner up on the roof or down on the floor; heights when the points are welded.
        var faces = new List<Face>();
        RoofFaces(ears, xs, ys, faces);
        var edges = WallFaces(outline, xs, ys, faces);
        FloorFaces(ears, edges, faces);
        return Welded(outline, faces, roof, building.Base);
    }

    private static (PointMm P, bool Up) Top(PointMm p) => (p, true);

    private static (PointMm P, bool Up) Bottom(PointMm p) => (p, false);

    // The roof: the outline in triangles, each cut by the grid's lines, each piece a fan.
    private static void RoofFaces(List<PointMm[]> ears, List<double> xs, List<double> ys, List<Face> faces)
    {
        foreach (var ear in ears)
        {
            for (var i = 0; i + 1 < xs.Count; i++)
            {
                if (xs[i + 1] <= ear.Min(p => p.X) || xs[i] >= ear.Max(p => p.X))
                {
                    continue;
                }
                for (var j = 0; j + 1 < ys.Count; j++)
                {
                    if (ys[j + 1] <= ear.Min(p => p.Y) || ys[j] >= ear.Max(p => p.Y))
                    {
                        continue;
                    }
                    var piece = Geometry.ClipRing([.. ear], (xs[i], ys[j], xs[i + 1], ys[j + 1]));
                    for (var k = 1; k + 1 < piece.Count; k++)
                    {
                        faces.Add((Top(piece[0]), Top(piece[k]), Top(piece[k + 1])));
                    }
                }
            }
        }
    }

    // The walls: each edge from the floor to the roof, in a piece per grid line it crosses, so a gable's peak is there;
    // returns each edge's points, which the floor takes.
    private static Dictionary<(PointMm, PointMm), List<PointMm>> WallFaces(List<PointMm> outline, List<double> xs, List<double> ys, List<Face> faces)
    {
        var edges = new Dictionary<(PointMm, PointMm), List<PointMm>>();
        for (var i = 0; i < outline.Count; i++)
        {
            var (a, b) = (outline[i], outline[(i + 1) % outline.Count]);
            var points = Cuts(a, b, xs, ys);
            edges[(a, b)] = points;
            for (var k = 0; k + 1 < points.Count; k++)
            {
                var (p, q) = (points[k], points[k + 1]);
                faces.Add((Bottom(p), Bottom(q), Top(q)));
                faces.Add((Bottom(p), Top(q), Top(p)));
            }
        }
        return edges;
    }

    // The floor: each triangle of the outline, with the walls' points on its edges, as a fan from its middle.
    private static void FloorFaces(List<PointMm[]> ears, Dictionary<(PointMm, PointMm), List<PointMm>> edges, List<Face> faces)
    {
        foreach (var ear in ears)
        {
            var rim = new List<PointMm>();
            for (var k = 0; k < 3; k++)
            {
                var (a, b) = (ear[k], ear[(k + 1) % 3]);
                rim.AddRange(edges.TryGetValue((a, b), out var points) ? points.Take(points.Count - 1) : [a]);
            }
            PointMm middle = new((ear[0].X + ear[1].X + ear[2].X) / 3, (ear[0].Y + ear[1].Y + ear[2].Y) / 3);
            for (var k = 0; k < rim.Count; k++)
            {
                faces.Add((Bottom(middle), Bottom(rim[(k + 1) % rim.Count]), Bottom(rim[k])));
            }
        }
    }

    // Welded twice: first the same point reached by different sums, then those near each other, each always to the
    // same one. A point's height comes from where it ended up.
    private static List<Triangle3> Welded(List<PointMm> outline, List<Face> faces, RoofGrid roof, double ground)
    {
        var (same, near) = (new Welder(0.01), new Welder(Weld));
        PointMm One(PointMm p) => near.One(same.One(p));
        foreach (var p in outline)
        {
            One(p);  // the outline's own corners stay where they are
        }
        PointMm3 Corner((PointMm P, bool Up) c) => new(c.P.X, c.P.Y, c.Up ? Math.Round(Math.Max(roof.At(c.P.X, c.P.Y), ground + 1)) : ground);
        var triangles = new List<Triangle3>(faces.Count);
        foreach (var (a, b, c) in faces)
        {
            var (pa, pb, pc) = ((One(a.P), a.Up), (One(b.P), b.Up), (One(c.P), c.Up));
            if (pa != pb && pb != pc && pc != pa)
            {
                triangles.Add(new(Corner(pa), Corner(pb), Corner(pc)));
            }
        }
        return triangles;
    }

    // Points within $radius as one, the first of them, and a point once answered always the same.
    private sealed class Welder(double radius)
    {
        private readonly Dictionary<(long, long), List<PointMm>> _kept = [];
        private readonly Dictionary<PointMm, PointMm> _answers = [];

        public PointMm One(PointMm p)
        {
            if (_answers.TryGetValue(p, out var known))
            {
                return known;
            }
            var (cx, cy) = ((long)Math.Floor(p.X / radius), (long)Math.Floor(p.Y / radius));
            for (var a = cx - 1; a <= cx + 1; a++)
            {
                for (var b = cy - 1; b <= cy + 1; b++)
                {
                    if (_kept.TryGetValue((a, b), out var near) && near.FindIndex(q => (q.X - p.X) * (q.X - p.X) + (q.Y - p.Y) * (q.Y - p.Y) <= radius * radius) is >= 0 and var at)
                    {
                        return _answers[p] = near[at];
                    }
                }
            }
            if (!_kept.TryGetValue((cx, cy), out var here))
            {
                _kept[(cx, cy)] = here = [];
            }
            here.Add(p);
            return _answers[p] = p;
        }
    }

    // The ring in whole mm: open, counter-clockwise, no corner twice in a row or on a straight line between its neighbours.
    private static List<PointMm> Outline(IReadOnlyList<PointMm> ring)
    {
        var pts = Rounded(ring);
        for (var i = 0; i < pts.Count && pts.Count >= 3;)
        {
            if (Turn(pts[(i + pts.Count - 1) % pts.Count], pts[i], pts[(i + 1) % pts.Count]) == 0)
            {
                pts.RemoveAt(i);
                i = 0;
            }
            else
            {
                i++;
            }
        }
        if (pts.Count >= 3 && Geometry.Area(pts) < 0)
        {
            pts.Reverse();
        }
        return pts;
    }

    private static List<PointMm> Rounded(IEnumerable<PointMm> points)
    {
        var pts = new List<PointMm>();
        foreach (var p in points)
        {
            PointMm r = new(Math.Round(p.X), Math.Round(p.Y));
            if (pts.Count == 0 || pts[^1] != r)
            {
                pts.Add(r);
            }
        }
        if (pts.Count > 1 && pts[0] == pts[^1])
        {
            pts.RemoveAt(pts.Count - 1);
        }
        return pts;
    }

    private static double Area(List<PointMm> ring) => Math.Abs(Geometry.Area(ring));

    // Twice the area of the triangle a, b, c: positive when it turns left.
    private static double Turn(PointMm a, PointMm b, PointMm c) => (b.X - a.X) * (c.Y - b.Y) - (b.Y - a.Y) * (c.X - b.X);

    // A counter-clockwise outline as triangles, ear by ear: a corner turning left with no other corner in its triangle
    // (on its edge counts as in) is cut off. With none left the outline crosses itself, and the sum of the areas shows it.
    private static List<PointMm[]> Ears(List<PointMm> outline)
    {
        var pts = new List<PointMm>(outline);
        var ears = new List<PointMm[]>();
        while (pts.Count > 3)
        {
            var found = false;
            for (var i = 0; i < pts.Count && !found; i++)
            {
                var (a, b, c) = (pts[(i + pts.Count - 1) % pts.Count], pts[i], pts[(i + 1) % pts.Count]);
                if (Turn(a, b, c) > 0 && !pts.Any(p => p != a && p != b && p != c && Turn(a, b, p) >= 0 && Turn(b, c, p) >= 0 && Turn(c, a, p) >= 0))
                {
                    ears.Add([a, b, c]);
                    pts.RemoveAt(i);
                    found = true;
                }
            }
            if (!found)
            {
                return ears;
            }
        }
        if (Turn(pts[0], pts[1], pts[2]) > 0)
        {
            ears.Add([pts[0], pts[1], pts[2]]);
        }
        return ears;
    }

    // The lines that cut the plan: the grid's points, widened to the outline where it reaches beyond the grid.
    private static List<double> Lines(double start, double step, int count, double min, double max)
    {
        var lines = Enumerable.Range(0, count).Select(i => start + i * step).ToList();
        if (min < lines[0])
        {
            lines.Insert(0, min);
        }
        if (max > lines[^1])
        {
            lines.Add(max);
        }
        return lines;
    }

    // The edge a–b's points in order, from a to b: its ends and where it crosses the grid's lines.
    private static List<PointMm> Cuts(PointMm a, PointMm b, List<double> xs, List<double> ys)
    {
        var (dx, dy) = (b.X - a.X, b.Y - a.Y);
        var along = xs.Where(_ => dx != 0).Select(x => (x - a.X) / dx).Concat(ys.Where(_ => dy != 0).Select(y => (y - a.Y) / dy))
            .Where(t => t > 0 && t < 1).OrderBy(t => t).Select(t => new PointMm(a.X + dx * t, a.Y + dy * t));
        return [a, .. along, b];
    }
}
