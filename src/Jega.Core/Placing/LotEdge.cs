namespace Jega.Core;

/// <summary>The lot boundary region Jega drew (Lot Boundary) against the lot as it is laid now: all in mm from Revit's
/// internal origin.</summary>
public static class LotEdge
{
    /// <summary>Still on the lot: some side of the region starts within LotCornerMm (per axis) of some lot corner. One
    /// is enough, so a region with holes, or edited by hand on other sides, still follows the site.</summary>
    public static bool OnLot(IEnumerable<PointMm> sideStarts, IReadOnlyList<PointMm> corners) =>
        sideStarts.Any(p => corners.Any(c => Math.Abs(c.X - p.X) < Tolerances.LotCornerMm && Math.Abs(c.Y - p.Y) < Tolerances.LotCornerMm));
}
