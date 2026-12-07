namespace Jega.Core;

/// <summary>The project's shared coordinates read as UTM32: where they put a site, and whether they are this model's
/// at all. Mm from the internal origin in the model's directions; E/N in m.</summary>
public static class RealCoordinates
{
    // 10 km from the internal origin: the farthest a UTM32 site lies (TooFar, Fits, Local, Moves).
    private const double ReachMm = 10_000_000;

    /// <summary>UTM32 ($e, $n, m) from the internal origin, mm: off its shared position $zeroMm (E/N in mm), turned
    /// by the project's true north ($axisX, $axisY: true north's X and Y axes in the model).</summary>
    public static PointMm At(double e, double n, PointMm zeroMm, Direction axisX, Direction axisY)
    {
        // Measured from the internal origin's shared position, never the Survey Point's: Revit moves the Survey Point
        // out to the shared 0,0 (6,000 km and more off with UTM32) when the coordinates are set.
        var (x, y) = (e * 1000 - zeroMm.X, n * 1000 - zeroMm.Y);
        return new PointMm(axisX.X * x + axisY.X * y, axisX.Y * x + axisY.Y * y);
    }

    /// <summary>Over 10 km from the internal origin: the shared coordinates aren't UTM32 (not georeferenced, or
    /// System 34), and Revit's geometry would be too far out anyway.</summary>
    public static bool TooFar(PointMm at) => at.Length > ReachMm;

    /// <summary>The address point ($e, $n, UTM32 m) rounded to the origin places within 10 km of the internal origin:
    /// the coordinates are UTM32 and would place this address.</summary>
    public static bool Fits(double e, double n, PointMm zeroMm, Direction axisX, Direction axisY)
    {
        var (oe, on) = ProjectOrigin.Of(e, n);
        return At(oe, on, zeroMm, axisX, axisY).Length <= ReachMm;
    }

    /// <summary>A point's shared E/W, N/S (mm) within 10 km of their 0,0: local coordinates (Revit's default, or the
    /// Survey Point the site plan put on the address point), not another system's.</summary>
    public static bool Local(double eastWestMm, double northSouthMm) =>
        new PointMm(eastWestMm, northSouthMm).Length <= ReachMm;

    /// <summary>Apart (m): $theirs from $onBase (mm), null over 10 km. ToTheirs/ToBase (m, degrees): the $frame's site
    /// moved there and turned to $projectNorth (radians); both null without a frame.</summary>
    public static (double? Apart, (double M, double Deg)? ToTheirs, (double M, double Deg)? ToBase) Moves(PointMm theirs, PointMm onBase,
        (PointMm At, double Angle)? frame, double projectNorth)
    {
        var fits = theirs.Length <= ReachMm;
        double? apart = fits ? theirs.DistanceTo(onBase) / 1000 : null;
        if (frame is not { } f)
        {
            return (apart, null, null);
        }
        // Either way the site ends with the project's true north, from the frame's turn.
        var turn = Angles.TurnDegrees(projectNorth, f.Angle);
        return (apart, fits ? (f.At.DistanceTo(theirs) / 1000, turn) : null, (f.At.DistanceTo(onBase) / 1000, turn));
    }

    /// <summary>The internal origin's shared E/W, N/S (mm) off 0/0, Revit's default: coordinates of its own (a
    /// template's, a surveyor's).</summary>
    public static bool HasCoordinates(double eastWestMm, double northSouthMm) =>
        Math.Abs(eastWestMm) > Tolerances.OwnCoordinatesMm || Math.Abs(northSouthMm) > Tolerances.OwnCoordinatesMm;

    /// <summary>The origin's E/N (m) on the Project Base Point's, within 1 m: the coordinates are this site's.</summary>
    public static bool OnOwn(PointM origin, PointM basePoint) =>
        Math.Abs(origin.X - basePoint.X) < Tolerances.OwnSiteMm / 1000 && Math.Abs(origin.Y - basePoint.Y) < Tolerances.OwnSiteMm / 1000;

    /// <summary>How far (m) the origin lies from the Project Base Point's E/N.</summary>
    public static double Apart(PointM origin, PointM basePoint) =>
        Math.Sqrt((origin.X - basePoint.X) * (origin.X - basePoint.X) + (origin.Y - basePoint.Y) * (origin.Y - basePoint.Y));
}
