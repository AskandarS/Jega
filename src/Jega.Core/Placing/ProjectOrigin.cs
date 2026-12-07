namespace Jega.Core;

/// <summary>
/// The project's origin (nulpunkt), ETRS89/UTM32 (m): the address point rounded to whole metres, so the shared
/// coordinates read as round numbers. Set once; the address point itself stays information only.
/// </summary>
public static class ProjectOrigin
{
    /// <summary>The origin for the address point ($e, $n; UTM32, m): each rounded to whole metres, a half up.</summary>
    public static PointM Of(double e, double n) =>
        new(Math.Round(e, MidpointRounding.AwayFromZero), Math.Round(n, MidpointRounding.AwayFromZero));

    /// <summary>The address point ($e, $n; UTM32, m) from its origin, mm: up to 0.7 m off it.</summary>
    public static PointMm AddressMm(double e, double n) => OffsetMm(Of(e, n), new PointM(e, n));

    /// <summary>A point (UTM32, m) in mm from $zero (UTM32, m), not rounded: the site's and the lot's m → mm.</summary>
    public static PointMm OffsetMm(PointM zero, PointM p) => new((p.X - zero.X) * 1000, (p.Y - zero.Y) * 1000);

    /// <summary>A point (UTM32, m) in mm from the site's 0,0 $zero, to 0.1 mm as the lot is kept (Math.Round's own
    /// rounding, not the terrain CSV's).</summary>
    public static PointMm ToMm(PointM zero, PointM p)
    {
        var mm = OffsetMm(zero, p);
        return new(Math.Round(mm.X, 1), Math.Round(mm.Y, 1));
    }

    /// <summary>A point in mm from the site's 0,0 $zero back in UTM32, m.</summary>
    public static PointM FromMm(PointM zero, PointMm mm) => new(zero.X + mm.X / 1000, zero.Y + mm.Y / 1000);
}
