namespace Jega.Core;

/// <summary>A point on the plan in its type's unit, for the geometry that works in any unit (Geometry, LineChains): the
/// unit stays in the type, so no point changes unit on the way through.</summary>
public interface IPlanPoint<TSelf> : IEquatable<TSelf> where TSelf : struct, IPlanPoint<TSelf>
{
    double X { get; }

    double Y { get; }

    /// <summary>A point in the same unit.</summary>
    static abstract TSelf Of(double x, double y);
}
