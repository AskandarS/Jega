namespace Jega.Core;

/// <summary>Where Load from Address puts another address than the one before (UTM32, m), decided on numbers; the
/// questions themselves are Revit's dialogs.</summary>
public static class AddressMove
{
    /// <summary>A new address this near the old one (m), kept where it was, lands at its true offset from it; farther,
    /// on its place. Over real coordinates the dialog says how far apart they lie beyond it.</summary>
    public const double NearbyM = 2000;

    /// <summary>Another address than the one loaded before ($old): its point more than 1 m off.</summary>
    public static bool IsNew(PointM? old, double x, double y) =>
        old is { } o && Away(o, x, y) > 1;

    /// <summary>How far (m) the new address lies from the old one.</summary>
    public static double Away(PointM old, double x, double y) =>
        Math.Sqrt((old.X - x) * (old.X - x) + (old.Y - y) * (old.Y - y));

    /// <summary>A distance said in m up to NearbyM, beyond in km.</summary>
    public static bool InMetres(double away) => away <= NearbyM;

    /// <summary>Real coordinates, the first site in a project with coordinates of its own: Jega's are set over them
    /// unless they place this address already ($fits). Null when not asked.</summary>
    public static bool? SetCoordinates(bool realCoordinates, bool hasFrame, bool hasCoordinates, bool fits) =>
        realCoordinates && !hasFrame && hasCoordinates ? !fits : null;

    /// <summary>Links placed by the coordinates move when set over them $shift m from their place: said from 5 mm.</summary>
    public static bool LinksMove(double shift) => Math.Abs(shift) >= Tolerances.ShownMoveMm / 1000;

    /// <summary>Where the site plan goes for the site at ($x, $y); OffsetMm for <see cref="AddressTarget.Offset"/>.
    /// $byCoordinates: real coordinates place it (SharedCoordinates.Place).</summary>
    public static (AddressTarget Where, PointMm OffsetMm) Target(bool byCoordinates, bool restart, bool newAddress, bool realCoordinates,
        PointM? old, double x, double y) =>
        byCoordinates ? (AddressTarget.ByCoordinates, default)
        : restart ? (AddressTarget.Landing, default)
        : newAddress && !realCoordinates && old is { } o && Away(o, x, y) <= NearbyM
            ? (AddressTarget.Offset, ProjectOrigin.OffsetMm(o, new PointM(x, y)))
            : (AddressTarget.Kept, default);

    /// <summary>Where a site with nothing kept to go by lands (mm from the internal origin): on the $chosen anchor's point
    /// ($pointMm), else on the Project Base Point ($baseMm) or internal origin, as Settings holds it (AnchoredPlace.Held).</summary>
    public static (PointMm AtMm, LandsOn On) Landing(ProjectOptions chosen, PointMm pointMm, PointMm baseMm) =>
        chosen.SiteAnchor == ProjectOptions.AnchorShared ? (pointMm, LandsOn.Point)
        : AnchoredPlace.Held(baseMm, pointMm) switch
        {
            null => (pointMm, LandsOn.Point),
            SiteHeld.MovedAway => (baseMm, LandsOn.BaseAway),
            SiteHeld.TargetOutOfReach => (baseMm, LandsOn.BaseOut),
            _ => (new PointMm(0, 0), chosen.SiteAnchor == ProjectOptions.AnchorBase ? LandsOn.Origin : LandsOn.OriginBothOut),
        };
}

/// <summary>What a site with nothing kept to go by lands on (AddressMove.Landing), and why not on the point.</summary>
public enum LandsOn
{
    /// <summary>The chosen anchor's point.</summary>
    Point,

    /// <summary>The Project Base Point, the point over 10 km from it.</summary>
    BaseAway,

    /// <summary>The Project Base Point, the point over 10 km out from the internal origin.</summary>
    BaseOut,

    /// <summary>The internal origin, the Project Base Point chosen and over 10 km out.</summary>
    Origin,

    /// <summary>The internal origin, the point and the Project Base Point both over 10 km out.</summary>
    OriginBothOut,
}

/// <summary>Where a loaded site's plan goes: by real coordinates, on the landing point, at its offset from the old
/// site (site mm, true north up, turned as the old site plan), or where the old one was.</summary>
public enum AddressTarget { ByCoordinates, Landing, Offset, Kept }
