namespace Jega.Core;

/// <summary>What counts as the same place, a move or a turn, all in one place: lengths in mm, angles in degrees. Revit
/// takes the lengths through Units.FeetFromMm; code that measures in metres divides by 1000.</summary>
// Float guards (1e-9, 1e-6 against rounding) are not here: they say nothing about the site and stay where they are.
public static class Tolerances
{
    /// <summary>The site, its import or its frame in the same place (SiteMove.Followed, Stale, ByHand; real
    /// coordinates that already place the site).</summary>
    public const double SamePlaceMm = 1;

    /// <summary>The same, turned: under this the turn is none.</summary>
    public const double SameTurnDeg = 0.01;

    /// <summary>A move onto the target counts from this (SiteMove.MovesTo).</summary>
    public const double MoveFromMm = 1;

    /// <summary>A turn to the target counts from this (SiteMove.TurnTo).</summary>
    public const double TurnFromDeg = 0.01;

    /// <summary>Revit is asked to move an element over this (SiteMove.MovesAtAll).</summary>
    public const double AnyMoveMm = 0.01;

    /// <summary>Revit is asked to turn an element over this (SiteMove.TurnsAtAll).</summary>
    public const double AnyTurnDeg = 1e-7;

    /// <summary>No offset from the anchor is kept under this (SiteMove.HoldsNothing).</summary>
    public const double HoldFromMm = 1;

    /// <summary>Farther than this a target is a coordinate system moved, however it was moved, not the site
    /// (AnchoredPlace.TooFarToFollow).</summary>
    public const double MaxFollowMm = 10_000_000;

    /// <summary>A Toposolid that follows the site is turned from this (SiteMove.Follow).</summary>
    public const double FollowTurnDeg = 0.001;

    /// <summary>A new import landed off the origin from this (SiteMove.LandedOff), measured as |x| + |y|.</summary>
    public const double LandedOffMm = 0.01;

    /// <summary>A new import landed turned from this (SiteMove.LandedOff).</summary>
    public const double LandedTurnDeg = 0.001;

    /// <summary>The project's or the model's true north turned (SiteMove.NotTurned, KeptTurn; AnchoredPlace.ModelTurned).</summary>
    public const double NorthTurnedDeg = 0.01;

    /// <summary>A site plan drawn at the turn wanted (SiteplanTurn.Fits).</summary>
    public const double DrawnTurnDeg = 0.01;

    /// <summary>A move said in a dialog from this: less shows as 0 (SiteMove.Shows, AddressMove.LinksMove).</summary>
    public const double ShownMoveMm = 5;

    /// <summary>A turn said in a dialog from this: less shows as 0 (SiteMove.Shows).</summary>
    public const double ShownTurnDeg = 0.05;

    /// <summary>A Toposolid or its level left as it is under this (ToposolidCheck.Unmoved).</summary>
    public const double ToposolidUnmovedMm = 0.5;

    /// <summary>A Toposolid moved up or down is still the terrain while no vertex on its edge is off by more than this
    /// (ToposolidCheck.StillTheTerrain).</summary>
    public const double ToposolidOffMm = 20;

    /// <summary>A Toposolid off its terrain as a whole is moved back over this (ToposolidCheck.Shifted).</summary>
    public const double ToposolidShiftedMm = 1;

    /// <summary>An edge point on a vertex of its Toposolid, and a vertex on the edge, on the plan (ToposolidCheck.OnVertex,
    /// Check).</summary>
    public const double OnVertexMm = 10;

    /// <summary>An edge point's own vertex, on the plan, which the Toposolid's shift as a whole is measured at
    /// (ToposolidCheck.Shift).</summary>
    public const double OwnVertexMm = 1;

    /// <summary>An edge point left out of the Toposolid is off the edge it is made with by at most this, in height
    /// (ToposolidEdge.Kept).</summary>
    // Under this the terrain model is uneven noise: a finer tolerance spends points on it.
    public const double ToposolidEdgeMm = 10;

    /// <summary>A node inside the lot left out of the Toposolid is off its surface by at most this, in height, while the
    /// budget lasts (Tin; ToposolidCheck.Between).</summary>
    // Coarser than the edge: inside, a finer one costs far more points, and the height model is good to about ±0.1 m.
    public const double ToposolidInsideMm = 25;

    /// <summary>A node left out counts as off the Toposolid only beyond its tolerance and this (ToposolidCheck.Between).</summary>
    // Revit keeps its points in feet: a point Tin had at 25.0 mm reads back a few hundredths of a mm farther off.
    public const double ToposolidReadBackMm = 0.1;

    /// <summary>Two ends of terrain lines are the same point (LineLevels, LineChains in TerrainLines): Revit's own joins
    /// are exact, this only absorbs float noise.</summary>
    public const double LineEndsMm = 1;

    /// <summary>A terrain line's label already there for another chain meeting at the same point (TerrainLines).</summary>
    public const double SameLabelMm = 10;

    /// <summary>The CSV's nodes and spacings are the grid's (TerrainGrid): its coordinates are rounded to 0.1 mm.</summary>
    public const double GridNodeMm = 1;

    /// <summary>A neighbour's boundary shares a stretch with the own lot (SiteplanDxf, Geometry.Unshared).</summary>
    public const double SharedEdgeMm = 10;

    /// <summary>A roof found on a building, middle to middle as |x| + |y| (BuildingHeights.BuildingOf): room for the mm
    /// the middle is kept to and a plan turned to Project North.</summary>
    public const double RoofOnBuildingMm = 50;

    /// <summary>A side of the lot boundary region starts on a lot corner, per axis (LotEdge.OnLot).</summary>
    public const double LotCornerMm = 5;

    /// <summary>A cross symbol's strokes follow its Size (CrossSymbol).</summary>
    public const double SymbolStrokeMm = 0.01;

    /// <summary>The internal origin's shared E/W or N/S off 0 by more than this: coordinates of its own
    /// (RealCoordinates.HasCoordinates).</summary>
    public const double OwnCoordinatesMm = 1;

    /// <summary>The origin on the Project Base Point's E/N within this, per axis: the coordinates are this site's
    /// (RealCoordinates.OnOwn).</summary>
    public const double OwnSiteMm = 1000;

    /// <summary>An address point this near the site's own, per axis, is the drawing's own address (SiteplanDxf's house
    /// numbers).</summary>
    public const double OwnAddressMm = 500;

    /// <summary>A ring on GRUND smaller than the lot by more than this (mm²) is not the lot itself (LotTerrain.IsHole).</summary>
    public const double LotItselfMm2 = 0.1;

    /// <summary>A hole's corner nearer the lot's boundary than this is moved into the hole towards this far, at most
    /// HoleOffLotMaxMm (LotTerrain.HolesOffLot).</summary>
    // Revit refuses a Toposolid whose hole touches its outline, even in one point.
    public const double HoleOffLotMm = 1;

    /// <summary>The furthest a hole's corner is moved along its bisector (LotTerrain.HolesOffLot); short of
    /// HoleOffLotMm then, it is logged.</summary>
    // Further would move the parcel's line visibly. A corner whose bisector lies under about 6° to the boundary
    // (sin 6° × 10 mm ≈ 1 mm) stays short; with one side on the boundary, a wedge under about 11.5°.
    public const double HoleOffLotMaxMm = 10;

    /// <summary>Points this close are one point in a building's shell (BuildingMesh).</summary>
    public const double WeldMm = 2;

    /// <summary>The terrain type's layer is as thick as Settings say within this (ToposolidMaker).</summary>
    public const double LayerThicknessMm = 0.5;
}
