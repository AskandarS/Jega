using Jega.Core;

namespace Jega.Core.Tests;

// The north of a frame and its mirroring, as Transforms worked them out in Revit (by hand from atan2(−Y.X, Y.Y) and
// X × Y). The sign is what all placing stands on: counter-clockwise from project north is positive.
public class AnglesTests
{
    private const double Tol = 1e-12;

    // Revit's rotation about +Z by $deg: its Y axis is (−sin, cos).
    private static double NorthOfTurn(double deg) => Angles.North(-Math.Sin(Angles.ToRadians(deg)), Math.Cos(Angles.ToRadians(deg)));

    [Fact]
    public void NorthIsCounterClockwiseFromProjectNorth()
    {
        Assert.Equal(0, Angles.North(0, 1), Tol);
        // Y pointing to model −X (west): turned a quarter counter-clockwise; to +X: clockwise.
        Assert.Equal(Math.PI / 2, Angles.North(-1, 0), Tol);
        Assert.Equal(-Math.PI / 2, Angles.North(1, 0), Tol);
        // Straight south: −π, as −0.0 goes into atan2; just off it, either side.
        Assert.Equal(-Math.PI, Angles.North(0, -1));
        Assert.Equal(Math.PI, NorthOfTurn(180), Tol);
        Assert.Equal(Angles.ToRadians(-179.9), NorthOfTurn(-179.9), Tol);
        Assert.Equal(Angles.ToRadians(12), NorthOfTurn(12), Tol);
        Assert.Equal(Angles.ToRadians(-12), NorthOfTurn(-12), Tol);
        Assert.Equal(Angles.ToRadians(90), NorthOfTurn(90), Tol);
        // Not a unit vector: only the direction counts.
        Assert.Equal(Math.PI / 4, Angles.North(-3, 3), Tol);
    }

    [Fact]
    public void ATurnedProjectReadsTheSameEitherWayRound()
    {
        // Placement.AngleToTrueNorth: −12° reads 348°, and the turn between them is 0.
        Assert.Equal(348, Angles.Normalize360(Angles.ToDegrees(NorthOfTurn(-12))), 1e-9);
        Assert.Equal(180, Angles.Normalize360(Angles.ToDegrees(Angles.North(0, -1))), 1e-9);
        Assert.Equal(180.1, Angles.Normalize360(Angles.ToDegrees(NorthOfTurn(-179.9))), 1e-9);
        Assert.Equal(0, Angles.TurnDegrees(Angles.ToRadians(348), Angles.ToRadians(-12)), 1e-9);
        // a − b: from −12° to +12° is a turn of +24° (counter-clockwise), and across ±180 the short way.
        Assert.Equal(24, Angles.TurnDegrees(Angles.ToRadians(12), Angles.ToRadians(-12)), 1e-9);
        Assert.Equal(0.2, Angles.TurnDegrees(Angles.ToRadians(-179.9), Angles.ToRadians(179.9)), 1e-9);
    }

    // jega.log writes every angle in one range, so the same turn reads the same in every line (not 347.315° beside
    // -12.685°); 180, never -180.
    [Theory]
    [InlineData(347.315, -12.685)]
    [InlineData(-12.685, -12.685)]
    [InlineData(180, 180)]
    [InlineData(-180, 180)]
    [InlineData(540, 180)]
    [InlineData(-190, 170)]
    [InlineData(720.5, 0.5)]
    public void Signed_is_minus_180_to_180(double degrees, double signed) =>
        Assert.Equal(signed, Angles.Signed(degrees), 1e-9);

    [Fact]
    public void MirroredWhenXAndYNoLongerTurnCounterClockwise()
    {
        Assert.False(Angles.IsMirrored(1, 0, 0, 1));
        var a = Angles.ToRadians(33);
        Assert.False(Angles.IsMirrored(Math.Cos(a), Math.Sin(a), -Math.Sin(a), Math.Cos(a)));
        Assert.True(Angles.IsMirrored(-1, 0, 0, 1));
        Assert.True(Angles.IsMirrored(1, 0, 0, -1));
        // Flat (X along Y) counts as mirrored: nothing to follow.
        Assert.True(Angles.IsMirrored(1, 0, 1, 0));
    }
}
