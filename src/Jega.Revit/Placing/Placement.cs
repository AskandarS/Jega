using Autodesk.Revit.DB;
using Jega.Core;

namespace Jega.Revit;

// Site coordinates (CSV, lot, site plan DXF): mm from the project's origin (the address point rounded), true north up.
// Get: the frame laid at the last Refresh (all moves together, one Undo); where it belongs: SiteTarget. Before a
// frame: Landing.
internal sealed class Placement
{
    // As Revit reads and moves them: the site's 0,0 in internal feet at Z 0, and true north → internal (rotation only).
    internal XYZ Origin { get; }
    internal Transform Rotation { get; }

    // The same frame in mm, as Core works it out.
    public SiteFrame Frame { get; }

    internal Placement(XYZ origin, Transform rotation)
    {
        (Origin, Rotation) = (origin, rotation);
        Frame = new SiteFrame(Units.MmOf(origin), new(rotation.BasisX.X, rotation.BasisX.Y), new(rotation.BasisY.X, rotation.BasisY.Y));
    }

    public static Placement Get(Document doc, ModelState state) =>
        state.Frame is { } frame
            ? new Placement(new XYZ(frame.X, frame.Y, 0), Transform.CreateRotation(XYZ.BasisZ, frame.Angle))
            : Landing(doc, state);

    // $turn (radians, as the frame's) keeps the site's own turn instead of the project's true north.
    public static Placement Landing(Document doc, ModelState state, double? turn = null)
    {
        var anchor = AnchorPoint.Of(doc, state);
        return new Placement(anchor.Origin, turn is { } a ? Transform.CreateRotation(XYZ.BasisZ, a) : anchor.Rotation);
    }

    // $angle in radians, as an import's NorthAngle.
    public static Placement At(XYZ origin, double angle) => new(Units.InPlan(origin), Transform.CreateRotation(XYZ.BasisZ, angle));

    // Where a new project's origin goes.
    internal static Placement OnBase(Document doc) => new(Units.InPlan(BasePoint.GetProjectBasePoint(doc).Position), FromProject(doc).Rotation);

    // The Survey Point as the site's 0,0, true north as the project's.
    public static Placement FromProject(Document doc)
    {
        var location = doc.ActiveProjectLocation;
        // GetTotalTransform() turns true-north directions into the model's; its inverse turns them the wrong way
        // (the frame comes out twice the angle to true north off).
        var toInternal = location.GetTotalTransform();
        var rotation = Transform.Identity;
        rotation.BasisX = toInternal.BasisX;
        rotation.BasisY = toInternal.BasisY;
        rotation.BasisZ = toInternal.BasisZ;
        var survey = BasePoint.GetSurveyPoint(doc).Position;
        return new Placement(new XYZ(survey.X, survey.Y, 0), rotation);
    }

    // Site mm (true north up) into the model; z in feet.
    public XYZ Point(double xMm, double yMm, double zFeet)
    {
        var at = Frame.ToModel(xMm, yMm);
        return new XYZ(Units.FeetFromMm(at.X), Units.FeetFromMm(at.Y), zFeet);
    }

    // Z is ignored: heights come from the terrain, never from the drawn geometry.
    public Core.PointMm ToCsv(XYZ p) => Frame.ToSite(Units.MmOf(p));
}
