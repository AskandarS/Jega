namespace Jega.Core;

/// <summary>A point with its height, mm: either X/Y from the site's 0,0 with Z in DVR90, or X/Y/Z from Revit's
/// internal origin. The variable's name says which.</summary>
public readonly record struct PointMm3(double X, double Y, double Z);
