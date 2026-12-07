namespace Jega.Core;

/// <summary>A point on the plan, m: ETRS89/UTM32, or the site plan's own system (UTM32 turned about 0,0 to project
/// north).</summary>
public readonly record struct PointM(double X, double Y) : IPlanPoint<PointM>
{
    public static PointM Of(double x, double y) => new(x, y);
}
