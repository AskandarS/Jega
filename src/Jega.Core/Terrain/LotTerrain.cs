namespace Jega.Core;

/// <summary>The points for the lot's Toposolid: along its outline, and of the grid nodes inside it $InteriorStepMm
/// apart those it is made with ($Inside, the most needed first) and those left out.</summary>
/// <param name="EdgeRings">How many of Edge each ring has, the lot's then its holes' (null: one ring).</param>
/// <param name="EdgeSent">The numbers in Edge it is made with (ToposolidEdge.Kept; null: all).</param>
/// <param name="EdgeCorners">The numbers in Edge at the corners of the lot and its holes (null: as EdgeSent).</param>
/// <param name="LeftOut">The nodes inside not sent (Tin; null: none).</param>
/// <param name="WorstMm">How far the furthest node left out lies from the surface sent, mm (Tin's WorstMm).</param>
/// <param name="BudgetHit">The budget (Compute's $budget) was sent before every node was within Tolerances.ToposolidInsideMm,
/// or the edge alone is over it (and is sent whole).</param>
public sealed record LotTerrainResult(IReadOnlyList<PointMm3> Edge, IReadOnlyList<PointMm3> Inside, double InteriorStepMm = 0,
    IReadOnlyList<int>? EdgeRings = null, IReadOnlyList<int>? EdgeSent = null, IReadOnlyList<int>? EdgeCorners = null,
    IReadOnlyList<PointMm3>? LeftOut = null, double WorstMm = 0, bool BudgetHit = false)
{
    /// <summary>The edge points at the corners, which tell whether a Toposolid is in place (ToposolidCheck.InPlace).</summary>
    // Every Toposolid Jega made has them, with all edge points or only those sent, and Revit can't leave a corner out
    // as it does points on a straight stretch; a move or a turn takes them off.
    public IReadOnlyList<PointMm3> Corners => EdgeCorners is null ? SentEdge : [.. EdgeCorners.Select(i => Edge[i])];

    /// <summary>Every point, sent or not: the whole edge and every node, for the lot's highest and lowest.</summary>
    public IEnumerable<PointMm3> AllPoints => Edge.Concat(Inside).Concat(LeftOut ?? []);

    /// <summary>The nodes inside, sent and left out.</summary>
    public int NodeCount => Inside.Count + (LeftOut?.Count ?? 0);

    /// <summary>EdgeRings, or the whole edge as one ring.</summary>
    public IReadOnlyList<int> Rings => EdgeRings ?? [Edge.Count];

    /// <summary>The edge points the Toposolid is made with; the others lie within Tolerances.ToposolidEdgeMm of the edge
    /// they make.</summary>
    public IReadOnlyList<PointMm3> SentEdge => EdgeSent is null ? Edge : [.. EdgeSent.Select(i => Edge[i])];

    /// <summary>The points the Toposolid is made with, in the order Revit gets them: SentEdge, then Inside.</summary>
    public IReadOnlyList<PointMm3> Sent => [.. SentEdge, .. Inside];
}

/// <summary>
/// The terrain over the lot for its Toposolid: the edge interpolated from the grid, so edge and surface meet, and the
/// grid's own nodes inside as they are. Throws when the outline leaves the grid.
/// </summary>
public static class LotTerrain
{
    /// <param name="interiorStep">The points inside the lot, mm apart; null = Config's (every node of the 0.4 m grid).</param>
    /// <param name="edgeStep">The points along the outline, at most mm apart; null = Config's.</param>
    /// <param name="holes">Parcels inside the lot that aren't part of it:
    /// their outlines get edge points as the lot's, and no node inside them (nor too near them) is used.</param>
    /// <param name="progress">How far, 0 to 1, row by row; $ct is checked as often.</param>
    /// <param name="thin">The nodes inside thinned (Tin, within Tolerances.ToposolidInsideMm); false: all sent, for the levels.</param>
    /// <param name="budget">The most points sent, edge and inside; null = Config's MaxToposolidPoints.</param>
    public static LotTerrainResult Compute(TerrainGrid grid, IReadOnlyList<PointMm> ring,
        double? interiorStep = null, double? edgeStep = null, IReadOnlyList<IReadOnlyList<PointMm>>? holes = null,
        IProgress<double>? progress = null, CancellationToken ct = default, bool thin = true, int? budget = null) =>
        Log.Step("compute", step =>
        {
            var inner = interiorStep ?? Config.Current.Terrain.InteriorStepMm;
            var along = edgeStep ?? Config.Current.Terrain.EdgeStepMm;
            if (!(inner > 0))
            {
                throw new ArgumentOutOfRangeException(nameof(interiorStep), "The spacing inside the lot must be above 0.");
            }
            var holeRings = Holes(holes);
            var levels = new[] { ring }.Concat(holeRings).Select(r => EdgeLevels.Compute(grid, r, 0, along).Points).ToList();
            var rings = levels.Select(r => r.Select(p => new PointMm3(p.X, p.Y, p.Terrain)).ToList()).ToList();
            var edge = rings.SelectMany(r => r).ToList();
            var (sent, cornerAt) = (new List<int>(), new List<int>());
            var first = 0;
            for (var r = 0; r < rings.Count; r++)
            {
                var ringCorners = levels[r].Select((p, i) => (p.Corner, i)).Where(c => c.Corner is not null).Select(c => c.i).ToList();
                sent.AddRange(ToposolidEdge.Kept(rings[r], ringCorners).Select(i => first + i));
                cornerAt.AddRange(ringCorners.Select(i => first + i));
                first += rings[r].Count;
            }
            var corners = Open(ring);

            // A node closer to the edge than half a grid step is left out: the edge points already cover it, and
            // points almost on the boundary are what makes a Toposolid fail.
            var clearance = grid.Step / 2;
            var every = Math.Max(1, (int)Math.Round(inner / grid.Step));
            var nodes = new List<PointMm3>();
            for (var j = 0; j < grid.Ny; j += every)
            {
                ct.ThrowIfCancellationRequested();
                for (var i = 0; i < grid.Nx; i += every)
                {
                    PointMm p = new(grid.X0 + i * grid.Step, grid.Y0 + j * grid.Step);
                    if (Geometry.Inside(corners, p) && Geometry.DistanceToEdges(corners, p) >= clearance
                        && holeRings.All(h => !Geometry.Inside(h, p) && Geometry.DistanceToEdges(h, p) >= clearance))
                    {
                        nodes.Add(new PointMm3(p.X, p.Y, grid[i, j]));
                    }
                }
                progress?.Report(Math.Min(1, (j + every) / (double)grid.Ny));
            }
            var stepMm = every * grid.Step;
            step.Add("edge", edge.Count);
            step.Add("edge_sent", sent.Count);
            step.Add("step_mm", stepMm);
            var result = new LotTerrainResult(edge, nodes, stepMm, [.. rings.Select(r => r.Count)], sent, cornerAt);
            if (thin)
            {
                // The edge points sent fixed, never candidates: Tin measures candidates in a straight line with other
                // points (the hull's sides) wrongly, fixed points rightly.
                var clock = System.Diagnostics.Stopwatch.StartNew();
                var most = budget ?? Config.Current.Terrain.MaxToposolidPoints;
                // A point in two rings (holes not moved off the lot, HolesOffLot): Tin gets it once, Revit twice, so the
                // budget counts it twice; and an edge point is never a node left out.
                var edgeSent = result.SentEdge;
                List<PointMm3> fixedEdge = [.. edgeSent.Distinct()];
                var tin = Tin.Thin(fixedEdge, nodes, Tolerances.ToposolidInsideMm, most - (edgeSent.Count - fixedEdge.Count), ct);
                var onEdge = edgeSent.ToHashSet();
                result = result with
                {
                    Inside = tin.Added,
                    LeftOut = [.. tin.LeftOut.Where(p => !onEdge.Contains(p))],
                    WorstMm = tin.WorstMm,
                    BudgetHit = tin.BudgetHit,
                };
                step.Add("tin_mm", Tolerances.ToposolidInsideMm);
                step.Add("tin_nodes_all", nodes.Count);
                step.Add("tin_kept", tin.Added.Count);
                step.Add("tin_worst_mm", Log.Number(tin.WorstMm, "0.#"));
                step.Add("tin_over", tin.OverTolerance);
                step.Add("tin_rounds", tin.Rounds);
                step.Add("tin_ms", clock.ElapsedMilliseconds);
                step.Add("budget", most);
                step.Add("budget_hit", tin.BudgetHit ? true : null);
            }
            step.Add("sent", result.Sent.Count);
            return result;
        }, ("what", "toposolid"));

    // A ring without its closing point.
    private static List<PointMm> Open(IReadOnlyList<PointMm> ring) => ring.Count > 1 && ring[0] == ring[^1] ? ring.Take(ring.Count - 1).ToList() : ring.ToList();

    // The holes as Compute and LevelAt leave them out: open, and only those of three corners or more.
    private static List<List<PointMm>> Holes(IReadOnlyList<IReadOnlyList<PointMm>>? holes) => [.. (holes ?? []).Select(Open).Where(h => h.Count >= 3)];

    /// <summary>An open $ring on GRUND is a hole in $lot: smaller by over Tolerances.LotItselfMm2 (not the lot itself),
    /// its middle inside it (a hole's corners may lie on the lot's boundary).</summary>
    public static bool IsHole(IReadOnlyList<PointMm> lot, IReadOnlyList<PointMm> ring) =>
        ring.Count >= 3
        && Math.Abs(Geometry.Area(ring)) < Math.Abs(Geometry.Area(lot)) - Tolerances.LotItselfMm2
        && Geometry.Inside(lot.ToList(), ring.Average(p => p.X), ring.Average(p => p.Y));

    /// <summary>The holes with each corner nearer the lot's boundary than Tolerances.HoleOffLotMm moved into the hole that
    /// far (at most HoleOffLotMaxMm), then one put and moved off where a lot's corner is that near a side.</summary>
    public static List<IReadOnlyList<PointMm>> HolesOffLot(IReadOnlyList<PointMm> ring, IReadOnlyList<IReadOnlyList<PointMm>> holes)
    {
        if (holes.Count == 0)
        {
            return [];
        }
        return Log.Step("holes_off_lot", step =>
        {
            var outline = Open(ring);
            var (moved, notClear, onSides) = (0, 0, 0);
            var off = new List<IReadOnlyList<PointMm>>(holes.Count);
            foreach (var h in holes)
            {
                off.Add(OffLot(outline, Open(h), ref moved, ref notClear, ref onSides));
            }
            step.Add("holes", holes.Count);
            step.Add("moved", moved);
            step.Add("corners_not_clear", notClear > 0 ? notClear : null);
            step.Add("lot_corners_on_sides", onSides > 0 ? onSides : null);
            return off;
        });
    }

    private static List<PointMm> OffLot(List<PointMm> outline, List<PointMm> hole, ref int movedCount, ref int notClear, ref int onSides)
    {
        if (hole.Count < 3)
        {
            return hole;
        }
        var moved = new List<PointMm>(hole.Count);
        for (var k = 0; k < hole.Count; k++)
        {
            var v = hole[k];
            if (Geometry.DistanceToEdges(outline, v) >= Tolerances.HoleOffLotMm)
            {
                moved.Add(v);
                continue;
            }
            var (a, b) = (hole[(k + hole.Count - 1) % hole.Count], hole[(k + 1) % hole.Count]);
            var (u1, u2) = (Unit(a.X - v.X, a.Y - v.Y), Unit(b.X - v.X, b.Y - v.Y));
            var (bx, by) = (u1.X + u2.X, u1.Y + u2.Y);
            // Straight on: across the side instead.
            var (dx, dy) = Math.Sqrt(bx * bx + by * by) < 1e-9 ? (-u1.Y, u1.X) : Unit(bx, by);
            if (!Geometry.Inside(hole, new PointMm(v.X + dx * Tolerances.HoleOffLotMm / 10, v.Y + dy * Tolerances.HoleOffLotMm / 10)))
            {
                (dx, dy) = (-dx, -dy);
            }
            var p = Clear(outline, hole, v, dx, dy);
            moved.Add(p);
            movedCount += p == v ? 0 : 1;
        }
        var off = WithLotCorners(outline, moved);
        onSides += outline.Count(c => Geometry.DistanceToEdges(moved, c) < Tolerances.HoleOffLotMm);
        // Measured on the hole as sent, corners to sides both ways: a side from a corner moved clear can still pass a
        // lot's corner nearer than the corner is.
        notClear += off.Count(p => Geometry.DistanceToEdges(outline, p) < Tolerances.HoleOffLotMm)
            + outline.Count(c => Geometry.DistanceToEdges(off, c) < Tolerances.HoleOffLotMm);
        return off;
    }

    // A lot's corner can lie near a side of the moved hole: a corner is put on the side across from it, at least
    // HoleOffLotMm from the side's ends and twice that from one put before so no side is short, and moved off across it.
    private static List<PointMm> WithLotCorners(List<PointMm> outline, List<PointMm> hole)
    {
        var ring = new List<PointMm>(hole.Count);
        for (var k = 0; k < hole.Count; k++)
        {
            var (a, b) = (hole[k], hole[(k + 1) % hole.Count]);
            ring.Add(a);
            var length = Math.Sqrt((b.X - a.X) * (b.X - a.X) + (b.Y - a.Y) * (b.Y - a.Y));
            if (length < 2 * Tolerances.HoleOffLotMm)
            {
                continue;
            }
            var (ux, uy) = Unit(b.X - a.X, b.Y - a.Y);
            var last = double.NegativeInfinity;
            foreach (var foot in outline.Where(c => Geometry.DistanceToEdges([a, b], c) < Tolerances.HoleOffLotMm)
                .Select(c => (c.X - a.X) * ux + (c.Y - a.Y) * uy).Order())
            {
                var along = Math.Clamp(foot, Tolerances.HoleOffLotMm, length - Tolerances.HoleOffLotMm);
                if (along - last < 2 * Tolerances.HoleOffLotMm)
                {
                    continue;
                }
                PointMm at = new(a.X + ux * along, a.Y + uy * along);
                var (dx, dy) = Geometry.Inside(hole, new PointMm(at.X - uy * Tolerances.HoleOffLotMm / 10, at.Y + ux * Tolerances.HoleOffLotMm / 10))
                    ? (-uy, ux) : (uy, -ux);
                ring.Add(Clear(outline, hole, at, dx, dy));
                last = along;
            }
        }
        // A guard: corners moved each on its own could make sides cross; then the hole without them. A side from a
        // corner put is never short (HoleOffLotMm along to the ends, twice that to the one before).
        return ring.Count > hole.Count && !Sound(ring) ? hole : ring;
    }

    // Revit refuses a loop whose sides cross.
    private static bool Sound(List<PointMm> ring)
    {
        static double Turn(PointMm a, PointMm b, PointMm c) => (b.X - a.X) * (c.Y - a.Y) - (b.Y - a.Y) * (c.X - a.X);
        var n = ring.Count;
        for (var i = 0; i < n; i++)
        {
            var (a, b) = (ring[i], ring[(i + 1) % n]);
            for (var j = i + 2; j < n - (i == 0 ? 1 : 0); j++)
            {
                var (c, d) = (ring[j], ring[(j + 1) % n]);
                if (Turn(a, b, c) * Turn(a, b, d) < 0 && Turn(c, d, a) * Turn(c, d, b) < 0)
                {
                    return false;
                }
            }
        }
        return true;
    }

    // Along the bisector until HoleOffLotMm inside the lot's boundary: at an angle to it, 1 mm along is less across. Each
    // step must stay in the hole and, from a corner on the lot, get further from the boundary, or the step before is
    // kept, short of it. A corner just outside (two sources rounding apart) crosses the boundary first.
    private static PointMm Clear(List<PointMm> outline, List<PointMm> hole, PointMm v, double dx, double dy)
    {
        var step = Tolerances.HoleOffLotMm / 4;
        var (last, near) = (v, Geometry.DistanceToEdges(outline, v));
        var inLot = Geometry.Inside(outline, v);
        for (var k = 1; k * step <= Tolerances.HoleOffLotMaxMm; k++)
        {
            PointMm p = new(v.X + dx * k * step, v.Y + dy * k * step);
            var d = Geometry.DistanceToEdges(outline, p);
            if (!Geometry.Inside(hole, p) || inLot && d <= near)
            {
                break;
            }
            (last, near) = (p, d);
            if (d >= Tolerances.HoleOffLotMm && Geometry.Inside(outline, p))
            {
                return p;
            }
        }
        return last;
    }

    private static (double X, double Y) Unit(double x, double y) =>
        Math.Sqrt(x * x + y * y) is var len && len > 1e-12 ? (x / len, y / len) : (0, 0);

    /// <summary>
    /// The "Terrain" level's height (mm DVR90) at the point ProjectOptions.TerrainLevelAt names. Null when that point
    /// isn't there (no house, the address point off the grid); the caller then takes the lowest.
    /// </summary>
    public static double? LevelAt(string at, LotTerrainResult terrain, TerrainGrid grid, IReadOnlyList<PointMm> ring, double? houseGroundMm,
        IReadOnlyList<IReadOnlyList<PointMm>>? holes = null, PointMm? addressMm = null)
    {
        switch (at)
        {
            case ProjectOptions.LevelHighest:
                return terrain.AllPoints.Max(p => p.Z);
            case ProjectOptions.LevelAverage:
                // Every grid node on the lot without its holes, not the Toposolid's points: each cell counts once, so it
                // is the lot's mean, not weighted to the edge.
                var corners = Open(ring);
                var holeAreas = Holes(holes);
                var nodes = new List<double>();
                for (var j = 0; j < grid.Ny; j++)
                {
                    for (var i = 0; i < grid.Nx; i++)
                    {
                        var (x, y) = (grid.X0 + i * grid.Step, grid.Y0 + j * grid.Step);
                        if (Geometry.Inside(corners, x, y) && !holeAreas.Any(h => Geometry.Inside(h, x, y)))
                        {
                            nodes.Add(grid[i, j]);
                        }
                    }
                }
                // A lot smaller than a cell has no node inside: its outline's points instead.
                return nodes.Count > 0 ? nodes.Average() : terrain.AllPoints.Average(p => p.Z);
            case ProjectOptions.LevelAddress:
                // $addressMm is up to 0.7 m off the site's 0,0, which is the address point rounded.
                var (ax, ay) = addressMm is { } a ? (a.X, a.Y) : (0d, 0d);
                return grid.Contains(ax, ay) ? grid.ElevationAt(ax, ay) : null;
            case ProjectOptions.LevelHouse:
                return houseGroundMm;
            default:
                return terrain.AllPoints.Min(p => p.Z);
        }
    }
}
