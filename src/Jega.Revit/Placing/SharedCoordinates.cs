using Autodesk.Revit.DB;
using Jega.Core;

namespace Jega.Revit;

internal static class SharedCoordinates
{
    // Null without a site, or when its real place is too far out (RealCoordinates.TooFar).
    public static Placement? Place(Document doc, ModelState state)
    {
        if (state.Origin is not var (e, n))
        {
            return null;
        }
        var origin = At(doc, e, n);
        return RealCoordinates.TooFar(origin) ? null : new Placement(Units.FeetOf(origin), Placement.FromProject(doc).Rotation);
    }

    // The shared coordinates as RealCoordinates reads them: the internal origin's E/N (mm), and true north's axes in
    // the model.
    internal static SharedFrame Frame(Document doc)
    {
        var zero = doc.ActiveProjectLocation.GetProjectPosition(XYZ.Zero);
        var north = Placement.FromProject(doc).Rotation;
        return new(new(Units.MmFromFeet(zero.EastWest), Units.MmFromFeet(zero.NorthSouth)),
            new(north.BasisX.X, north.BasisX.Y), new(north.BasisY.X, north.BasisY.Y));
    }

    // $e, $n in UTM32, m; mm from the internal origin.
    internal static Core.PointMm At(Document doc, double e, double n)
    {
        var (zero, x, y) = Frame(doc);
        return RealCoordinates.At(e, n, zero, x, y);
    }

    // Shared coordinates of its own (a template's, a surveyor's). True north alone doesn't count: Georeferencer.Apply keeps it.
    public static bool HasCoordinates(Document doc) =>
        doc.ActiveProjectLocation.GetProjectPosition(XYZ.Zero) is var p
        && RealCoordinates.HasCoordinates(Units.MmFromFeet(p.EastWest), Units.MmFromFeet(p.NorthSouth));

    // The coordinates are this site's, as Load from Address or Georeference set them. False after a neighbour was
    // placed beside.
    public static bool OnOwn(Document doc, ModelState state) =>
        state.Origin is { } origin && RealCoordinates.OnOwn(origin, BaseCoordinates(doc));

    // $e, $n in UTM32, m: Place would place this address.
    public static bool Fits(Document doc, double e, double n)
    {
        var (zero, x, y) = Frame(doc);
        return RealCoordinates.Fits(e, n, zero, x, y);
    }

    // $origin in UTM32, m. Apart: how far links move if Jega's coordinates are set over them. ToTheirs/ToBase: how the
    // standing site moves to their place or onto the base point.
    public static (double? Apart, (double M, double Deg)? ToTheirs, (double M, double Deg)? ToBase) Moves(Document doc, ModelState state,
        PointM origin) =>
        RealCoordinates.Moves(At(doc, origin.X, origin.Y), Units.MmOf(Placement.OnBase(doc).Origin),
            state.Frame is { } frame ? (Units.MmOf(new XYZ(frame.X, frame.Y, 0)), frame.Angle) : null,
            Transforms.NorthAngle(Placement.FromProject(doc).Rotation));

    // In the shared coordinates, m; the origin's under real coordinates.
    public static PointM BaseCoordinates(Document doc) =>
        doc.ActiveProjectLocation.GetProjectPosition(BasePoint.GetProjectBasePoint(doc).Position) is var p
            ? new(Units.MmFromFeet(p.EastWest) / 1000, Units.MmFromFeet(p.NorthSouth) / 1000) : default;

    // Jega's own site plan is imported, not linked. A CAD link in a drafting view isn't placed by the shared
    // coordinates; one linked into a plan only (a surveyor's DWG, "Current view only") still counts.
    public static bool HasLinks(Document doc) =>
        new FilteredElementCollector(doc).OfClass(typeof(RevitLinkInstance)).GetElementCount() > 0
        || new FilteredElementCollector(doc).OfClass(typeof(ImportInstance)).Cast<ImportInstance>()
            .Any(i => i.IsLinked && !(i.ViewSpecific && doc.GetElement(i.OwnerViewId) is ViewDrafting));
}
