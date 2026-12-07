namespace Jega.Core;

/// <summary>The site's frame in the model: its 0,0 ($Origin, mm from the internal origin) and true north's axes there
/// ($X, $Y in the model's directions). Site mm are true north up.</summary>
public sealed record SiteFrame(PointMm Origin, Direction X, Direction Y)
{
    /// <summary>Degrees counter-clockwise from project north to the site's north, 0 to 360.</summary>
    public double AngleToTrueNorth => Angles.Normalize360(Angles.ToDegrees(Angles.North(Y.X, Y.Y)));

    /// <summary>Site mm into the model, mm from the internal origin.</summary>
    public PointMm ToModel(double xMm, double yMm) => new(Origin.X + xMm * X.X + yMm * Y.X, Origin.Y + xMm * X.Y + yMm * Y.Y);

    /// <summary>A model point (mm from the internal origin) in site mm.</summary>
    public PointMm ToSite(PointMm modelMm)
    {
        // The axes are a rotation, so turning back is the transpose.
        var (dx, dy) = (modelMm.X - Origin.X, modelMm.Y - Origin.Y);
        return new(dx * X.X + dy * X.Y, dx * Y.X + dy * Y.Y);
    }
}
