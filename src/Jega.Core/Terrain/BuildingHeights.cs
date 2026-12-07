namespace Jega.Core;

/// <summary>A roof on the lot for the site plan: the building's middle (UTM32, m), its ridge and eaves (m DVR90; no eaves without cells along the outline).</summary>
public sealed record RoofLevels(double X, double Y, double Ridge, double? Eave);

/// <summary>The buildings' heights read from the height model: the roofs on the lot and the ground along the house.</summary>
public static class BuildingHeights
{
    /// <summary>
    /// The highest terrain (mm DVR90) along the house's outline, offered in Settings as a start for ±0.00: a floor there
    /// never stands below the ground. Null without a house on $lot.
    /// </summary>
    public static double? HouseGround(List<Feature> buildings, List<List<PointM>> lot, Dtm dtm)
    {
        if (House(buildings, lot) is not { } house)
        {
            return null;
        }
        var levels = new List<double>();
        for (var i = 0; i + 1 < house.Count; i++)
        {
            var (a, b) = (house[i], house[i + 1]);
            var steps = Math.Max(1, (int)Math.Ceiling(Math.Sqrt((b.X - a.X) * (b.X - a.X) + (b.Y - a.Y) * (b.Y - a.Y)) / HeightCells.Size));
            for (var k = 0; k <= steps; k++)
            {
                if (dtm.Elevation(a.X + (b.X - a.X) * k / steps, a.Y + (b.Y - a.Y) * k / steps) is { } z)
                {
                    levels.Add(z);
                }
            }
        }
        return levels.Count > 0 ? Math.Round(levels.Max() * 1000) : null;
    }

    /// <summary>The house: the largest building on the lot ($lot: its rings), its outline; null without one.</summary>
    public static List<PointM>? House(List<Feature> buildings, List<List<PointM>> lot) =>
        buildings.Select(b => b.Rings[0]).Where(r => Geometry.OnLot(r, lot)).MaxBy(r => Math.Abs(Geometry.Area(r)));

    /// <summary>A building's ground: the lowest terrain at the corners of $ring, where the walls meet it (m DVR90); null
    /// where the terrain has none.</summary>
    public static double? GroundAtCorners(List<PointM> ring, Dtm dtm) =>
        ring.Select(p => dtm.Elevation(p.X, p.Y)).OfType<double>().DefaultIfEmpty(double.NaN).Min() is var m && !double.IsNaN(m) ? m : null;

    /// <summary>The lowest and highest terrain on the lot (m DVR90): every cell whose centre lies on it ($lot: its rings,
    /// so not in a hole), under the buildings too, where the terrain model has ground. Null under $atLeast cells.</summary>
    public static (double Low, double High)? LotRange(Dtm dtm, List<List<PointM>> lot, int atLeast = 1)
    {
        var zs = new List<double>();
        for (var j = 0; j < dtm.H; j++)
        {
            for (var i = 0; i < dtm.W; i++)
            {
                double z = dtm.Z[j * dtm.W + i];
                if (HeightCells.Valid(z) && Geometry.Inside(lot, HeightCells.Centre(dtm, i, j)))
                {
                    zs.Add(z);
                }
            }
        }
        return zs.Count >= Math.Max(1, atLeast) ? (zs.Min(), zs.Max()) : null;
    }

    // The surface's cells whose centres lie inside $ring (UTM32, m): each centre and height (m DVR90), the model's
    // no-data left out.
    private static IEnumerable<(double X, double Y, double Z)> SurfaceCells(List<PointM> ring, Dtm dsm)
    {
        var i0 = Math.Max(0, (int)Math.Floor((ring.Min(p => p.X) - dsm.X0) / dsm.Dx));
        var i1 = Math.Min(dsm.W - 1, (int)Math.Floor((ring.Max(p => p.X) - dsm.X0) / dsm.Dx));
        var j0 = Math.Max(0, (int)Math.Floor((dsm.Y0 - ring.Max(p => p.Y)) / dsm.Dy));
        var j1 = Math.Min(dsm.H - 1, (int)Math.Floor((dsm.Y0 - ring.Min(p => p.Y)) / dsm.Dy));
        for (var j = j0; j <= j1; j++)
        {
            for (var i = i0; i <= i1; i++)
            {
                double s = dsm.Z[j * dsm.W + i];
                if (HeightCells.Valid(s) && HeightCells.Centre(dsm, i, j) is var c && Geometry.Inside(ring, c))
                {
                    yield return (c.X, c.Y, s);
                }
            }
        }
    }

    // m DVR90. Percentiles of the cells inside, so a chimney or a single wrong cell doesn't count: top the 90th, ridge
    // (OK tag) the 98th, eaves (tagfod) the 20th within EaveBandM of the outline. Indicative: 0.4 m cells read a narrow
    // ridge a little low, and trees over the roof read high.
    internal static (double Base, double Top, double Ridge, double? Eave)? Roof(List<PointM> ring, Dtm dtm, Dtm dsm)
    {
        var roof = new List<double>();
        var rim = new List<double>();
        foreach (var c in SurfaceCells(ring, dsm))
        {
            roof.Add(c.Z);
            if (Geometry.DistanceToEdges(ring, new PointM(c.X, c.Y)) <= Config.Current.Fetch.EaveBandM)
            {
                rim.Add(c.Z);
            }
        }
        if (roof.Count < 4 || GroundAtCorners(ring, dtm) is not { } ground)
        {
            return null;
        }
        roof.Sort();
        rim.Sort();
        static double Q(List<double> v, double f) => v[(int)Math.Floor(f * (v.Count - 1))];
        return (ground, Q(roof, 0.9), Q(roof, 0.98), rim.Count > 0 ? Q(rim, 0.2) : null);
    }

    /// <summary>
    /// The roofs of the buildings on the lot for the site plan, from the terrain $dtm and the surface $dsm (same cells).
    /// Left out as in the context: under 4 cells, or lower than Config's ContextMinHeightM.
    /// </summary>
    public static List<RoofLevels> Roofs(List<Feature> buildings, List<List<PointM>> lot, Dtm dtm, Dtm dsm)
    {
        var roofs = new List<RoofLevels>();
        foreach (var ring in buildings.Select(b => b.Rings[0]))
        {
            var (cx, cy) = Geometry.Centre(ring);
            if (Geometry.OnLot(ring, lot) && Roof(ring, dtm, dsm) is var (bottom, top, ridge, eave)
                && top - bottom >= Config.Current.Fetch.ContextMinHeightM)
            {
                // As they are kept (SurroundingsJson: mm), so a redraw from the model reads the same.
                roofs.Add(new RoofLevels(Math.Round(cx, 3), Math.Round(cy, 3), Math.Round(ridge, 3), eave is { } e ? Math.Round(e, 3) : null));
            }
        }
        return roofs;
    }

    /// <summary>The building $roof was found on (Roofs keeps it by its outline's middle), or null; the nearest within 5 cm,
    /// which leaves room for the mm the middle is kept to and for a plan turned to Project North.</summary>
    public static Feature? BuildingOf(RoofLevels roof, IEnumerable<Feature> buildings) =>
        buildings.Select(b => (Building: b, C: Geometry.Centre(b.Rings[0])))
            .Select(b => (b.Building, Off: Math.Abs(b.C.X - roof.X) + Math.Abs(b.C.Y - roof.Y)))
            .Where(b => b.Off < Tolerances.RoofOnBuildingMm / 1000).OrderBy(b => b.Off).Select(b => b.Building).FirstOrDefault();
}
