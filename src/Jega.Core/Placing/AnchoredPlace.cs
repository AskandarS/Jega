namespace Jega.Core;

/// <summary>The site kept from its anchor (Settings > Georeference: a point, true north its direction), so moving or
/// turning the anchor takes it along. Mm from the internal origin, radians counter-clockwise from project north.</summary>
public static class AnchoredPlace
{
    /// <summary>The site at ($atMm, $angle) as an offset from $anchor along its east and north (mm) and a turn from its
    /// north, −π to π.</summary>
    public static (PointMm OffsetMm, double Turn) From(SiteFrame anchor, PointMm atMm, double angle) =>
        (anchor.ToSite(atMm), Math.IEEERemainder(angle - North(anchor), 2 * Math.PI));

    /// <summary>Where that offset and turn put the site from $anchor as it is now.</summary>
    public static (PointMm AtMm, double Angle) Place(SiteFrame anchor, PointMm offsetMm, double turn) =>
        (anchor.ToModel(offsetMm.X, offsetMm.Y), North(anchor) + turn);

    /// <summary>The site carried with the model Revit turned (Rotate Project North keeps every point's shared
    /// coordinates); $before, $after as SharedOf's.</summary>
    public static (PointMm AtMm, double Angle) Carried(PointMm atMm, double angle, SharedFrame before, SharedFrame after) =>
        FromShared(SharedOf(atMm, before), angle - Angles.North(before.Y.X, before.Y.Y), after);

    /// <summary>A model point's shared E/N (mm) by $shared (the internal origin's E/N in mm, true north's axes).</summary>
    public static PointMm SharedOf(PointMm atMm, SharedFrame shared)
    {
        // The axes are a rotation, so a point's shared E/N off the internal origin's is the dot product with each.
        var (z, x, y) = shared;
        return new(z.X + x.X * atMm.X + x.Y * atMm.Y, z.Y + y.X * atMm.X + y.Y * atMm.Y);
    }

    /// <summary>Where $shared puts a site whose 0,0 is at shared $siteMm, turned $turn from true north.</summary>
    public static (PointMm AtMm, double Angle) FromShared(PointMm siteMm, double turn, SharedFrame shared) =>
        (RealCoordinates.At(siteMm.X / 1000, siteMm.Y / 1000, shared.ZeroMm, shared.X, shared.Y), Angles.North(shared.Y.X, shared.Y.Y) + turn);

    /// <summary>Revit turned the whole model (Rotate Project North, with or without Work Direction): true north turned
    /// 0.01° or more since ($northThen → $northNow, radians) and the import lies where the shared coordinates carry the site.</summary>
    public static bool ModelTurned(double northThen, double northNow, bool importAtCarried) =>
        importAtCarried && Math.Abs(Angles.TurnDegrees(northNow, northThen)) >= Tolerances.NorthTurnedDeg;

    /// <summary>The site laid at $laidMm stays rather than follow to $targetMm over 10 km out, or over 10 km away.</summary>
    public static bool TooFarToFollow(PointMm laidMm, PointMm targetMm) =>
        RealCoordinates.TooFar(targetMm) || laidMm.DistanceTo(targetMm) > Tolerances.MaxFollowMm;

    /// <summary>Why the site laid at $laidMm stays rather than go to $targetMm, null when it goes; one laid out of reach
    /// itself goes back to a target within reach, and is held as out there, not as moved, otherwise.</summary>
    public static SiteHeld? Held(PointMm laidMm, PointMm targetMm) =>
        !TooFarToFollow(laidMm, targetMm) ? null
        : !RealCoordinates.TooFar(laidMm) ? (laidMm.DistanceTo(targetMm) > Tolerances.MaxFollowMm ? SiteHeld.MovedAway : SiteHeld.TargetOutOfReach)
        : RealCoordinates.TooFar(targetMm) ? SiteHeld.OutOfReach
        : null;

    /// <summary>How far (km, SiteMove.Km) the site at $laidMm, held for $held, is said to be: from $targetMm, or the
    /// target or the site itself out from the internal origin; always over 10.</summary>
    public static double HeldKm(SiteHeld held, PointMm laidMm, PointMm targetMm) => SiteMove.Km(held switch
    {
        SiteHeld.MovedAway => laidMm.DistanceTo(targetMm),
        SiteHeld.TargetOutOfReach => targetMm.Length,
        _ => laidMm.Length,
    });

    /// <summary>The anchor to choose to bring a site held out of reach back in: the Project Base Point (at $baseMm),
    /// or the internal origin when that is the $anchor followed now or lies out of reach too.</summary>
    public static string BackTo(string anchor, PointMm baseMm) =>
        anchor == ProjectOptions.AnchorBase || RealCoordinates.TooFar(baseMm) ? ProjectOptions.AnchorOrigin : ProjectOptions.AnchorBase;

    /// <summary>Where the site kept $offsetMm from its point goes: $placedMm (Place's), or onto $pointMm when kept over
    /// 10 km from it (held while the point lay far off), held at $placedMm, and the point within reach of $laidMm.</summary>
    public static PointMm KeptAt(PointMm laidMm, PointMm offsetMm, PointMm placedMm, PointMm pointMm) =>
        offsetMm.Length > Tolerances.MaxFollowMm && Held(laidMm, placedMm) is not null && Held(laidMm, pointMm) is null ? pointMm : placedMm;

    /// <summary>Kept under real coordinates where they don't place the site: from the Project Base Point.</summary>
    public const string SharedOnBase = "shared-base";

    /// <summary>The anchor the site is kept from: the chosen one, but the Project Base Point under real coordinates that
    /// don't place it ($realPlace false), so it never jumps onto that point when they stop placing it.</summary>
    public static string KeptFrom(string siteAnchor, bool realPlace) =>
        siteAnchor == ProjectOptions.AnchorShared && !realPlace ? SharedOnBase : siteAnchor;

    /// <summary>Kept ($keptFrom) by real coordinates that no longer place it: the site stays at its frame, and it is said.</summary>
    public static bool CoordinatesLost(string siteAnchor, string keptFrom, bool realPlace) =>
        siteAnchor == ProjectOptions.AnchorShared && keptFrom == ProjectOptions.AnchorShared && !realPlace;

    /// <summary>Real coordinates that place it, else what is kept from the anchor (carried if the model turned); with
    /// nothing kept yet, an import moved off the frame once (it was the handle then), else the frame.</summary>
    public static SiteSource Source(bool realPlace, bool kept, bool modelTurned, bool importOffFrame) =>
        realPlace ? SiteSource.Coordinates
        : kept ? (modelTurned ? SiteSource.Carried : SiteSource.Anchor)
        : importOffFrame ? SiteSource.Import : SiteSource.Frame;

    /// <summary>A command may run on the frame when its Refresh first failed (a shared model's borrowed elements): only
    /// when nothing would have moved, the site taken from the frame and not held there for a reason.</summary>
    public static bool RunsOnFrame(SiteSource source, bool held) => source == SiteSource.Frame && !held;

    private static double North(SiteFrame frame) => Angles.North(frame.Y.X, frame.Y.Y);
}

/// <summary>Where the site's place is taken from (AnchoredPlace.Source).</summary>
public enum SiteSource { Coordinates, Anchor, Carried, Import, Frame }

/// <summary>Why the site stays (AnchoredPlace.Held): its target over 10 km away, the target over 10 km out (near the
/// site), or the site itself over 10 km out.</summary>
public enum SiteHeld { MovedAway, TargetOutOfReach, OutOfReach }
