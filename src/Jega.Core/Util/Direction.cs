namespace Jega.Core;

/// <summary>A direction on the plan as a unit vector, no unit: a frame's axis (SiteFrame, the shared coordinates).</summary>
public readonly record struct Direction(double X, double Y);
