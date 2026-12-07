using Autodesk.Revit.DB;

namespace Jega.Revit;

// Core works in mm, Revit internally in feet: the only place they meet.
internal static class Units
{
    // FeetFromMm(1) is 1 mm, not a foot.
    public static double FeetFromMm(double mm) => UnitUtils.ConvertToInternalUnits(mm, UnitTypeId.Millimeters);

    public static double MmFromFeet(double feet) => UnitUtils.ConvertFromInternalUnits(feet, UnitTypeId.Millimeters);

    // In plan (feet), heights ignored.
    public static double Flat(XYZ a, XYZ b) => Math.Sqrt((a.X - b.X) * (a.X - b.X) + (a.Y - b.Y) * (a.Y - b.Y));

    public static XYZ InPlan(XYZ p) => new(p.X, p.Y, 0);

    // Feet ↔ mm in plan, for Core's frame and RealCoordinates.
    public static Core.PointMm MmOf(XYZ p) => new(MmFromFeet(p.X), MmFromFeet(p.Y));

    public static XYZ FeetOf(Core.PointMm p) => new(FeetFromMm(p.X), FeetFromMm(p.Y), 0);

    // With its height, all three from Revit's internal origin and 0.
    public static Core.PointMm3 Mm3Of(XYZ p) => new(MmFromFeet(p.X), MmFromFeet(p.Y), MmFromFeet(p.Z));
}
