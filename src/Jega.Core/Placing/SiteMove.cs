namespace Jega.Core;

/// <summary>How far the site, its import or its Toposolid moved and turned, and what counts as a move: points in mm
/// from the internal origin, angles in radians counter-clockwise from project north unless named Deg.</summary>
public static class SiteMove
{
    // One rule for Followed, Stale and ByHand: they must agree, or Refresh runs again and again.
    private static bool Same(double metres, double degrees) =>
        metres < Tolerances.SamePlaceMm / 1000 && Math.Abs(degrees) < Tolerances.SameTurnDeg;

    /// <summary>The import's place ($atMm, $angle) from where the terrain was ($wasMm, $wasDeg): metres and degrees,
    /// null under 1 mm and 0.01°.</summary>
    public static (double M, double Deg)? Followed(PointMm atMm, double angle, PointMm wasMm, double wasDeg)
    {
        var moved = atMm.DistanceTo(wasMm) / 1000;
        var turned = Angles.TurnDegrees(angle, Angles.ToRadians(wasDeg));
        return Same(moved, turned) ? null : (moved, turned);
    }

    /// <summary>The import ($atMm, $north) off the frame ($frameMm, $frameAngle) by 1 mm or 0.01°.</summary>
    public static bool Stale(PointMm atMm, double north, PointMm frameMm, double frameAngle) =>
        !Same(atMm.DistanceTo(frameMm) / 1000, Angles.TurnDegrees(north, frameAngle));

    /// <summary>The frame ($frameMm, $frameAngle) off its landing point ($landingMm, $landingDeg): metres and degrees,
    /// null under 1 mm and 0.01°.</summary>
    public static (double M, double Deg)? ByHand(PointMm frameMm, double frameAngle, PointMm landingMm, double landingDeg)
    {
        var metres = frameMm.DistanceTo(landingMm) / 1000;
        var turned = Angles.TurnDegrees(frameAngle, Angles.ToRadians(landingDeg));
        return Same(metres, turned) ? null : (metres, turned);
    }

    /// <summary>$mm in km to one decimal, rounded up, so a distance over 10 km never reads 10.0.</summary>
    public static double Km(double mm) => Math.Ceiling(mm / 100_000) / 10;

    /// <summary>ByHand's $metres said in km instead, when over 10 km; null: in metres.</summary>
    public static double? FarKm(double metres) => metres * 1000 > Tolerances.MaxFollowMm ? Km(metres * 1000) : null;

    /// <summary>The turn from $north to $angle; 0 under 0.01°.</summary>
    public static double TurnTo(double angle, double north) =>
        Math.Abs(Angles.TurnDegrees(angle, north)) >= Tolerances.TurnFromDeg ? angle - north : 0;

    /// <summary>A move onto the target counts from 1 mm.</summary>
    public static bool MovesTo(double lengthMm) => lengthMm >= Tolerances.MoveFromMm;

    /// <summary>A turn is made over 1e-7°, a move over 0.01 mm.</summary>
    public static bool TurnsAtAll(double turn) => Math.Abs(Angles.ToDegrees(turn)) > Tolerances.AnyTurnDeg;

    /// <inheritdoc cref="TurnsAtAll"/>
    public static bool MovesAtAll(double lengthMm) => lengthMm > Tolerances.AnyMoveMm;

    /// <summary>No offset from the anchor is kept under real coordinates, under 1 mm, or over 10 km (a site held off a
    /// far point: kept from the point itself, so it goes onto the point when that comes near, AnchoredPlace.KeptAt).</summary>
    public static bool HoldsNothing(bool realCoordinates, double offsetMm) =>
        realCoordinates || offsetMm < Tolerances.HoldFromMm || offsetMm > Tolerances.MaxFollowMm;

    /// <summary>A Toposolid made at ($wasMm, $wasDeg) to the site now at ($nowMm, $nowDeg): turned about its old place
    /// (radians; 0 under 0.001°), then moved by MoveMm.</summary>
    public static (double Turn, PointMm MoveMm) Follow(PointMm wasMm, double wasDeg, PointMm nowMm, double nowDeg)
    {
        // Each point was at origin + R(old) s and goes to origin' + R(new) s: turned about the old origin by the
        // difference, then moved to the new one.
        var turn = Angles.TurnDegrees(Angles.ToRadians(nowDeg), Angles.ToRadians(wasDeg));
        return (Math.Abs(turn) >= Tolerances.FollowTurnDeg ? Angles.ToRadians(turn) : 0, new PointMm(nowMm.X - wasMm.X, nowMm.Y - wasMm.Y));
    }

    /// <summary>A Toposolid made at ($wasMm, $wasDeg) still where the site now is ($nowMm, $nowDeg): Follow would not
    /// turn it, nor move it 1 mm.</summary>
    public static bool Stays(PointMm wasMm, double wasDeg, PointMm nowMm, double nowDeg) =>
        Follow(wasMm, wasDeg, nowMm, nowDeg).Turn == 0 && nowMm.DistanceTo(wasMm) < Tolerances.SamePlaceMm;

    /// <summary>A new import that landed turned 0.001° or more, or 0.01 mm or more off the origin ($landedMm).</summary>
    public static bool LandedOff(double landedTurnDeg, PointMm landedMm) =>
        Math.Abs(landedTurnDeg) >= Tolerances.LandedTurnDeg || Math.Abs(landedMm.X) + Math.Abs(landedMm.Y) >= Tolerances.LandedOffMm;

    /// <summary>Degrees to turn an import that landed at $landedNorth so its north is $targetDeg, its drawing having
    /// been turned $drawnDeg already.</summary>
    public static double ImportTurn(double targetDeg, double drawnDeg, double landedNorth) =>
        Angles.TurnDegrees(Angles.ToRadians(targetDeg - drawnDeg), landedNorth);

    /// <summary>The project's angle to true north ($nowDeg) still within 0.01° of $wasDeg: not turned yet.</summary>
    public static bool NotTurned(double nowDeg, double wasDeg) =>
        Math.Abs(Angles.TurnDegrees(Angles.ToRadians(nowDeg), Angles.ToRadians(wasDeg))) < Tolerances.NorthTurnedDeg;

    /// <summary>The project's angle to true north ($deg) as −180 to 180; null under 0.01°: not turned.</summary>
    public static double? KeptTurn(double deg)
    {
        var kept = Math.IEEERemainder(deg, 360);
        return Math.Abs(kept) >= Tolerances.NorthTurnedDeg ? kept : null;
    }

    /// <summary>What shows as 0 in a dialog is left out: a move from 5 mm ($metres), a turn from 0.05° ($degrees).</summary>
    public static (bool Moves, bool Turns) Shows(double metres, double degrees) =>
        (Math.Abs(metres) >= Tolerances.ShownMoveMm / 1000, Math.Abs(degrees) >= Tolerances.ShownTurnDeg);

    /// <summary>The shared coordinates at the internal origin put back from now ($nowMm E/W, N/S; $nowAngle) to before:
    /// metres and degrees, and whether each shows (5 mm, 0.05°).</summary>
    public static (double M, double Deg, bool Moves, bool Turns) PutBack(PointMm beforeMm, double beforeAngle, PointMm nowMm, double nowAngle)
    {
        var metres = beforeMm.DistanceTo(nowMm) / 1000;
        var degrees = Angles.TurnDegrees(beforeAngle, nowAngle);
        var (moves, turns) = Shows(metres, degrees);
        return (metres, degrees, moves, turns);
    }
}
