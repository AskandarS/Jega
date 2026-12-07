namespace Jega.Core;

/// <summary>The shared coordinates in the model: the internal origin's shared E/N ($ZeroMm, mm) and true north's axes.</summary>
public readonly record struct SharedFrame(PointMm ZeroMm, Direction X, Direction Y);
