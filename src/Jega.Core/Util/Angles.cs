namespace Jega.Core;

/// <summary>Degrees and radians, as the plan's angles need them.</summary>
public static class Angles
{
    public static double ToRadians(double degrees) => degrees * Math.PI / 180;

    public static double ToDegrees(double radians) => radians * 180 / Math.PI;

    /// <summary>An angle in degrees as 0 to 360.</summary>
    public static double Normalize360(double degrees) => (degrees % 360 + 360) % 360;

    /// <summary>An angle in degrees as −180 to 180 (180, never −180): how jega.log writes every angle, so one turn reads
    /// the same in every line.</summary>
    public static double Signed(double degrees)
    {
        var d = Math.IEEERemainder(degrees, 360);
        return d <= -180 ? d + 360 : d;
    }

    /// <summary>The difference a − b in degrees, from −180 to 180: how far b is turned to reach a.</summary>
    public static double TurnDegrees(double aRadians, double bRadians) => ToDegrees(Math.IEEERemainder(aRadians - bRadians, 2 * Math.PI));

    /// <summary>A frame's north (its +Y axis, ($yx, $yy) in plan): radians counter-clockwise from +Y, −π to π.</summary>
    public static double North(double yx, double yy) => Math.Atan2(-yx, yy);

    /// <summary>Its X axis ($xx, $xy) and Y axis ($yx, $yy) no longer turn counter-clockwise: mirrored in plan.</summary>
    public static bool IsMirrored(double xx, double xy, double yx, double yy) => xx * yy - xy * yx <= 0;
}
