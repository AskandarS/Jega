using System.Globalization;
using System.Security.Cryptography;
using System.Text;

namespace Jega.Core;

/// <summary>What Generate Terrain records on its Toposolid, as text: whether a new run keeps it, moves it along, or
/// makes it again (and loses what was done to it by hand).</summary>
public static class ToposolidInputs
{
    /// <summary>A fingerprint of what the Toposolid is made from, wherever the site is: $ring (site mm), the points it is
    /// made with (Sent) at DVR90 and the thickness; not Revit 0's DVR90, a change of which only moves it.</summary>
    public static string SiteInputs(IReadOnlyList<PointMm> ring, LotTerrainResult terrain, int thicknessMm)
    {
        static string Mm(double mm) => Math.Round(mm).ToString(CultureInfo.InvariantCulture);
        var text = new StringBuilder();
        foreach (var c in ring)
        {
            text.Append(Mm(c.X)).Append(',').Append(Mm(c.Y)).Append(';');
        }
        text.Append('|');
        foreach (var p in terrain.Sent)
        {
            text.Append(Mm(p.X)).Append(',').Append(Mm(p.Y)).Append(',').Append(Mm(p.Z)).Append(';');
        }
        text.Append('|').Append(thicknessMm);
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(text.ToString())));
    }

    /// <summary>SiteInputs as an earlier Jega had it, the Toposolid made with all edge points and all nodes inside of
    /// $grid at its spacing, row by row: one made so is made again once, and said why (ToposolidDecision.Earlier).</summary>
    public static string EarlierSiteInputs(IReadOnlyList<PointMm> ring, LotTerrainResult terrain, int thicknessMm, TerrainGrid grid)
    {
        // A spacing of today's default is taken as never chosen: then it was the earlier default. Counted from the
        // grid's corner, as LotTerrain.Compute counts, or the nodes differ.
        var then = terrain.InteriorStepMm == Config.Current.Terrain.InteriorStepMm ? EarlierInteriorStepMm : terrain.InteriorStepMm;
        var every = Math.Max(1, (long)Math.Round(then / grid.Step));
        long Index(double mm) => (long)Math.Round(mm / grid.Step);
        bool OnThen(PointMm3 p) => Index(p.X - grid.X0) % every == 0 && Index(p.Y - grid.Y0) % every == 0;
        return SiteInputs(ring, terrain with
        {
            EdgeSent = null,
            Inside = [.. terrain.Inside.Concat(terrain.LeftOut ?? []).Where(OnThen).OrderBy(p => p.Y).ThenBy(p => p.X)],
        }, thicknessMm);
    }

    private const int EarlierInteriorStepMm = 800;

    /// <summary>Where the site was when the Toposolid was made: its 0,0 in model mm and the angle to true north
    /// (degrees), invariant text, recorded after the "@" of SiteInputs.</summary>
    public static string Place(double xMm, double yMm, double angle) =>
        string.Create(CultureInfo.InvariantCulture, $"{Math.Round(xMm)},{Math.Round(yMm)},{Math.Round(angle, 3)}");

    /// <summary>What Place wrote; null when it can't be read.</summary>
    public static (double X, double Y, double Angle)? ParsePlace(string text)
    {
        var parts = text.Split(',');
        var inv = CultureInfo.InvariantCulture;
        return parts.Length == 3 && double.TryParse(parts[0], NumberStyles.Float, inv, out var x)
            && double.TryParse(parts[1], NumberStyles.Float, inv, out var y)
            && double.TryParse(parts[2], NumberStyles.Float, inv, out var a) ? (x, y, a) : null;
    }

    /// <summary>Two places Place wrote that are one (SiteMove.Stays), also when written differently ("-0" and "0").</summary>
    public static bool SamePlace(string was, string now) =>
        was == now || (ParsePlace(was), ParsePlace(now)) is ({ } w, { } n) && SiteMove.Stays(new(w.X, w.Y), w.Angle, new(n.X, n.Y), n.Angle);

    /// <summary>SiteInputs and Place as recorded on the Toposolid: "site@place".</summary>
    public static string Inputs(string siteInputs, string place) => $"{siteInputs}@{place}";

    /// <summary>Inputs recorded on a Toposolid made without the points Revit refused after Create: never the inputs of
    /// now, so the next run makes it again (ToposolidDecision.Coarse).</summary>
    public static string Coarse(string inputs) => CoarseMark + inputs;

    /// <summary>Recorded by Coarse.</summary>
    public static bool IsCoarse(string inputs) => inputs.StartsWith(CoarseMark, StringComparison.Ordinal);

    private const string CoarseMark = "coarse:";

    /// <summary>The site inputs and the place of what Inputs wrote; null when it isn't two parts.</summary>
    public static (string Site, string Place)? SitePlace(string inputs) =>
        inputs.Split('@') is [var site, var place] ? (site, place) : null;

    /// <summary>What is recorded on the Toposolid: its inputs, and its shape (Shape) after a "#".</summary>
    public static string Record(string inputs, string shape) => $"{inputs}#{shape}";

    /// <summary>What Record wrote: the inputs, and the shape (null when none was recorded with them).</summary>
    public static (string Inputs, string? Shape) ParseRecord(string recorded) =>
        (recorded.Split('#')[0], recorded.Split('#') is [_, var shape] ? shape : null);

    /// <summary>A Toposolid's shape from its points' heights ($zMm): how many, and their heights above the lowest in cm,
    /// in order ("count:h1,h2,…"; "0" without points).</summary>
    // The same when Jega moves, turns or lifts it; another when a point is added or moved by hand. Heights, not a
    // hash: a turn leaves float noise, which ShapeChanged allows.
    public static string Shape(IReadOnlyCollection<double> zMm)
    {
        if (zMm.Count == 0)
        {
            return "0";
        }
        var low = zMm.Min();
        return $"{zMm.Count}:{string.Join(",", zMm.Select(z => (long)Math.Round((z - low) / 10)).Order())}";
    }

    /// <summary>
    /// Whether the shape $now differs from the one recorded, $was ("count:heights in cm"), by more than a turn's float
    /// noise: another number of points, or a height more than a centimetre off. One recorded as a hash is compared as one.
    /// </summary>
    public static bool ShapeChanged(string now, string was)
    {
        if (now.Split(':') is not [var countNow, var heightsNow] || was.Split(':') is not [var countWas, var heightsWas] || countNow != countWas)
        {
            return now != was;
        }
        if (!heightsWas.Contains(','))
        {
            var hash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(heightsNow)))[..16];
            return hash != heightsWas;
        }
        var a = heightsNow.Split(',').Select(long.Parse).ToList();
        var b = heightsWas.Split(',').Select(long.Parse).ToList();
        var worst = a.Zip(b, (x, y) => Math.Abs(x - y)).Max();
        // Said when it does, so a false "changed by hand" can be traced.
        if (worst > 1)
        {
            Log.Info($"Toposolid shape changed: {countNow} points, a height {worst} cm off what was recorded.");
        }
        return worst > 1;
    }
}
