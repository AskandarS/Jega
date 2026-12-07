using Autodesk.Revit.DB;
using Jega.Core;

namespace Jega.Revit;

// What an import's transform says about the plan: its axes read here, the angle and the mirroring are Angles'.
internal static class Transforms
{
    // Radians counter-clockwise from the model's +Y (project north).
    public static double NorthAngle(Transform t) => Angles.North(t.BasisY.X, t.BasisY.Y);

    // Nothing can follow a mirrored import by moving and turning.
    public static bool IsMirrored(Transform t) => Angles.IsMirrored(t.BasisX.X, t.BasisX.Y, t.BasisY.X, t.BasisY.Y);
}
