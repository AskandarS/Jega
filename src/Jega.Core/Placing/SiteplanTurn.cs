namespace Jega.Core;

/// <summary>The turn the site plan's drawing is given for the view it stands in (degrees counter-clockwise), so its
/// frame and texts lie straight there.</summary>
public static class SiteplanTurn
{
    /// <summary>With the paper straight, in Project North the drawing is turned as the site ($targetDeg) and imported
    /// unturned; in True North drawn north up and imported turned. Without it the whole plan turns as one.</summary>
    public static double For(bool paperStraight, bool trueNorthView, double targetDeg) => !paperStraight || trueNorthView ? 0 : targetDeg;

    /// <summary>The drawing's turn ($drawnDeg) is the one wanted, within 0.01°.</summary>
    public static bool Fits(double wantedDeg, double drawnDeg) =>
        Math.Abs(Angles.TurnDegrees(Angles.ToRadians(wantedDeg), Angles.ToRadians(drawnDeg))) < Tolerances.DrawnTurnDeg;

    /// <summary>Load from Address draws the DXF north up; with the paper straight in a turned project (as Fits sees
    /// it) it is drawn again.</summary>
    public static bool DrawnAgain(bool paperStraight, double targetDeg) => paperStraight && !Fits(0, targetDeg);
}
