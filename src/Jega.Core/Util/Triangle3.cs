namespace Jega.Core;

/// <summary>A triangle, mm (X/Y from the site's 0,0, Z in DVR90): a context building's shell is made of them.</summary>
public readonly record struct Triangle3(PointMm3 A, PointMm3 B, PointMm3 C);
