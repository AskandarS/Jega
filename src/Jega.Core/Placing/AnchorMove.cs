namespace Jega.Core;

/// <summary>What Settings' OK does when the anchor changes, decided on values; Revit georeferences, sets the
/// coordinates and moves the site.</summary>
public static class AnchorMove
{
    /// <summary>Real coordinates chosen: the project georeferenced first, on the Project Base Point as at Load from
    /// Address, forced where Jega's are set over the project's own (asked).</summary>
    public static bool Georeferences(ProjectOptions chosen) => chosen.SiteAnchor == ProjectOptions.AnchorShared;

    /// <summary>Jega's coordinates over the project's own, decided after georeferencing (which may record them): put back
    /// if $putBack, forgotten when leaving real coordinates, so a surveyor's later ones aren't taken for Jega's.</summary>
    public static CoordinatesBeforeStep Coordinates(ProjectOptions before, ProjectOptions chosen, bool putBack, bool hasCoordinatesBefore) =>
        !hasCoordinatesBefore ? CoordinatesBeforeStep.Keep
        : putBack ? CoordinatesBeforeStep.PutBack
        : before.SiteAnchor == ProjectOptions.AnchorShared && chosen.SiteAnchor != ProjectOptions.AnchorShared ? CoordinatesBeforeStep.Forget
        : CoordinatesBeforeStep.Keep;

    /// <summary>The site's turn on the new anchor: kept ($frameAngle, the frame's now), except under real coordinates,
    /// where it turns to their north (null).</summary>
    public static double? Turn(ProjectOptions chosen, double? frameAngle) =>
        chosen.SiteAnchor == ProjectOptions.AnchorShared ? null : frameAngle;

    /// <summary>The site onto $landingMm (mm, radians), or held at $laid as Refresh would hold it (AnchoredPlace.Held;
    /// HeldKm: AnchoredPlace.HeldKm). Real coordinates always land.</summary>
    public static (PointMm AtMm, double Angle, double? HeldKm) Lands(ProjectOptions chosen, (PointMm AtMm, double Angle) laid,
        PointMm landingMm, double landingAngle)
    {
        var (at, angle) = laid;
        if (chosen.SiteAnchor == ProjectOptions.AnchorShared || AnchoredPlace.Held(at, landingMm) is not { } held)
        {
            return (landingMm, landingAngle, null);
        }
        return (at, angle, AnchoredPlace.HeldKm(held, at, landingMm));
    }

    /// <summary>What is said of the site on the new anchor (Lands), before OK and after, with the km the sentence
    /// names; $laid null: no site loaded yet, so where Load from Address will lay it ($baseMm the Project Base Point).</summary>
    public static (AnchorNote Note, double Km) Said(ProjectOptions chosen, (PointMm AtMm, double Angle)? laid, PointMm landingMm, PointMm baseMm) =>
        laid is not { } site ? (AddressMove.Landing(chosen, landingMm, baseMm).On switch
        {
            LandsOn.BaseAway => AnchorNote.LandsOnBaseAway,
            LandsOn.BaseOut => AnchorNote.LandsOnBaseOut,
            LandsOn.Origin => AnchorNote.LandsOnOrigin,
            LandsOn.OriginBothOut => AnchorNote.LandsOnOriginBothOut,
            _ => AnchorNote.LandsOnPoint,
        }, 0)
        : Lands(chosen, site, landingMm, 0).HeldKm is not { } km ? (AnchorNote.Moves, 0)
        : (AnchoredPlace.Held(site.AtMm, landingMm) switch
        {
            SiteHeld.MovedAway => AnchorNote.PointAway,
            SiteHeld.TargetOutOfReach => AnchorNote.PointOutOfReach,
            _ => AnchorNote.SiteOutOfReach,
        }, km);
}

/// <summary>What Settings says of the site on a new anchor, before OK and after (AnchorMove.Said).</summary>
public enum AnchorNote
{
    /// <summary>It goes onto the point.</summary>
    Moves,

    /// <summary>There is none yet: Load from Address lays it on the point (AddressMove.Landing, LandsOn).</summary>
    LandsOnPoint,

    /// <summary>None yet: laid on the Project Base Point, the point over 10 km from it.</summary>
    LandsOnBaseAway,

    /// <summary>None yet: laid on the Project Base Point, the point over 10 km out.</summary>
    LandsOnBaseOut,

    /// <summary>None yet: laid on the internal origin, the Project Base Point chosen and over 10 km out.</summary>
    LandsOnOrigin,

    /// <summary>None yet: laid on the internal origin, the point and the Project Base Point over 10 km out.</summary>
    LandsOnOriginBothOut,

    /// <summary>It stays, the point over 10 km away.</summary>
    PointAway,

    /// <summary>It stays, the point beside it but over 10 km out.</summary>
    PointOutOfReach,

    /// <summary>It stays, out over 10 km itself and the point too.</summary>
    SiteOutOfReach,
}

/// <summary>What becomes of the coordinates recorded before Jega set its own (ModelState.CoordinatesBefore).</summary>
public enum CoordinatesBeforeStep
{
    /// <summary>Left recorded, or none recorded.</summary>
    Keep,

    /// <summary>The project's own put back, true north with them; the record cleared.</summary>
    PutBack,

    /// <summary>The record cleared, the coordinates left as they are.</summary>
    Forget,
}
