namespace Jega.Core;

/// <summary>A point on the plan, mm: from the site's 0,0, Revit's internal origin or the shared 0,0 (the names say
/// which).</summary>
public readonly record struct PointMm(double X, double Y) : IPlanPoint<PointMm>
{
    public static PointMm Of(double x, double y) => new(x, y);

    /// <summary>The distance from 0,0.</summary>
    public double Length => Math.Sqrt(X * X + Y * Y);

    /// <summary>The distance to $other.</summary>
    public double DistanceTo(PointMm other) => Math.Sqrt((other.X - X) * (other.X - X) + (other.Y - Y) * (other.Y - Y));
}
