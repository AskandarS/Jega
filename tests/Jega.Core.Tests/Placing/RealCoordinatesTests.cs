using Jega.Core;

namespace Jega.Core.Tests;

// The shared coordinates read as UTM32, as Revit uses them (SharedCoordinates.At, Place, Fits, Moves, HasCoordinates,
// OnOwn; Georeferencer's Local; ModelState.AddressMm). Lengths in mm from the internal origin, E/N in m.
public class RealCoordinatesTests
{
    private const double Tol = 1e-6;
    private static readonly Direction X = new(1, 0), Y = new(0, 1);

    // A georeferenced project: the internal origin's shared position near the address.
    private static readonly PointMm Zero = new(719_990_000, 6_169_995_000);

    [Fact]
    public void AtIsTheOffsetFromTheInternalOriginsSharedPositionTurnedByTrueNorth()
    {
        Assert.Equal(new PointMm(10_000, 5_000), RealCoordinates.At(720_000, 6_170_000, Zero, X, Y));
        // True north 90° counter-clockwise in the model: east goes to model +Y, north to model −X.
        Assert.Equal(new PointMm(-5_000, 10_000), RealCoordinates.At(720_000, 6_170_000, Zero, new(0, 1), new(-1, 0)));
        // −90°: east to −Y, north to +X.
        Assert.Equal(new PointMm(5_000, -10_000), RealCoordinates.At(720_000, 6_170_000, Zero, new(0, -1), new(1, 0)));
        // 180°.
        Assert.Equal(new PointMm(-10_000, -5_000), RealCoordinates.At(720_000, 6_170_000, Zero, new(-1, 0), new(0, -1)));
    }

    [Fact]
    public void TenKilometresIsTenMillionMillimetresNotTenThousandFeet()
    {
        // On 10 km fits; a millimetre over doesn't.
        Assert.False(RealCoordinates.TooFar(new(10_000_000, 0)));
        Assert.True(RealCoordinates.TooFar(new(10_000_001, 0)));
        Assert.False(RealCoordinates.TooFar(new(6_000_000, 8_000_000)));
        Assert.True(RealCoordinates.TooFar(new(6_000_000, 8_000_001)));
        // 3,048.1 m is over 10,000 ft and well within 10 km.
        Assert.False(RealCoordinates.TooFar(new(3_048_100, 0)));
        Assert.True(RealCoordinates.Fits(3_048.1, 0, new(0, 0), X, Y));
    }

    [Fact]
    public void AnEmptyProjectsCoordinatesArentUtm32()
    {
        // Revit's default (internal origin at E/N 0/0): the address lands some 6,212 km out.
        var at = RealCoordinates.At(720_000, 6_170_000, new(0, 0), X, Y);
        Assert.Equal(new PointMm(720_000_000, 6_170_000_000), at);
        Assert.Equal(6_212, at.Length / 1_000_000, 0);
        Assert.True(RealCoordinates.TooFar(at));
        Assert.False(RealCoordinates.Fits(720_000, 6_170_000, new(0, 0), X, Y));
        Assert.False(RealCoordinates.HasCoordinates(0, 0));
    }

    [Fact]
    public void FitsRoundsTheAddressPointToTheOriginFirst()
    {
        Assert.True(RealCoordinates.Fits(10_000.4, 0, new(0, 0), X, Y));
        Assert.False(RealCoordinates.Fits(10_000.5, 0, new(0, 0), X, Y));
        Assert.True(RealCoordinates.Fits(-10_000.4, 0, new(0, 0), X, Y));
        Assert.False(RealCoordinates.Fits(-10_000.5, 0, new(0, 0), X, Y));
        // A georeferenced project: an address 9 km off fits, 11 km off doesn't.
        Assert.True(RealCoordinates.Fits(728_990, 6_169_995, Zero, X, Y));
        Assert.False(RealCoordinates.Fits(730_990, 6_169_995, Zero, X, Y));
        // Turned: only the length counts.
        Assert.True(RealCoordinates.Fits(728_990, 6_169_995, Zero, new(0, 1), new(-1, 0)));
    }

    [Fact]
    public void LocalIsWithinTenKilometresOfTheSharedZero()
    {
        Assert.True(RealCoordinates.Local(0, 0));
        Assert.True(RealCoordinates.Local(6_000_000, -8_000_000));
        Assert.False(RealCoordinates.Local(6_000_000, -8_000_001));
        // System 34 or UTM32 itself: far out.
        Assert.False(RealCoordinates.Local(720_000_000, 6_170_000_000));
    }

    [Fact]
    public void MovesSayHowFarAndHowMuch()
    {
        PointMm theirs = new(30_000, 40_000), onBase = new(0, 0);
        // No site yet: only how far apart.
        var (apart, toTheirs, toBase) = RealCoordinates.Moves(theirs, onBase, null, Angles.ToRadians(10));
        Assert.Equal(50, apart!.Value, Tol);
        Assert.Null(toTheirs);
        Assert.Null(toBase);
        // A site at the base point turned 0, the project's north 10° counter-clockwise: turned +10 either way.
        (apart, toTheirs, toBase) = RealCoordinates.Moves(theirs, onBase, (new(0, 0), 0), Angles.ToRadians(10));
        Assert.Equal(50, apart!.Value, Tol);
        Assert.Equal(50, toTheirs!.Value.M, Tol);
        Assert.Equal(10, toTheirs.Value.Deg, Tol);
        Assert.Equal(0, toBase!.Value.M);
        Assert.Equal(10, toBase.Value.Deg, Tol);
        // The frame's turn 348° and the project's −12°: no turn. From the frame at (3 m, 4 m) to the base: 5 m.
        (apart, toTheirs, toBase) = RealCoordinates.Moves(theirs, onBase, (new(3_000, 4_000), Angles.ToRadians(348)), Angles.ToRadians(-12));
        Assert.Equal(5, toBase!.Value.M, Tol);
        Assert.Equal(0, toBase.Value.Deg, 1e-9);
        Assert.Equal(45, toTheirs!.Value.M, Tol);
        // From −12° to +12°: +24.
        Assert.Equal(24, RealCoordinates.Moves(theirs, onBase, (new(0, 0), Angles.ToRadians(-12)), Angles.ToRadians(12)).ToBase!.Value.Deg, 1e-9);
    }

    [Fact]
    public void MovesOverTenKilometresSayOnlyWhereTheBaseIs()
    {
        var (apart, toTheirs, toBase) = RealCoordinates.Moves(new(720_000_000, 6_170_000_000), new(1_000, 0), (new(0, 0), 0), 0);
        Assert.Null(apart);
        Assert.Null(toTheirs);
        Assert.Equal((1.0, 0.0), toBase!.Value);
        // Just on 10 km still fits.
        Assert.Equal(10_000.0, RealCoordinates.Moves(new(10_000_000, 0), new(0, 0), null, 0).Apart!.Value);
        Assert.Null(RealCoordinates.Moves(new(10_000_001, 0), new(0, 0), null, 0).Apart);
    }

    [Fact]
    public void CoordinatesOfItsOwnAreTheOriginOffZeroByOverAMillimetre()
    {
        Assert.False(RealCoordinates.HasCoordinates(1, -1));
        Assert.True(RealCoordinates.HasCoordinates(1.001, 0));
        Assert.True(RealCoordinates.HasCoordinates(0, -1.001));
        Assert.True(RealCoordinates.HasCoordinates(719_990_000, 6_169_995_000));
    }

    [Fact]
    public void OnOwnCoordinatesWithinAMetre()
    {
        Assert.True(RealCoordinates.OnOwn(new(720_000, 6_170_000), new(720_000.9, 6_169_999.1)));
        Assert.False(RealCoordinates.OnOwn(new(720_000, 6_170_000), new(720_001, 6_170_000)));
        Assert.False(RealCoordinates.OnOwn(new(720_000, 6_170_000), new(720_000, 6_169_999)));
        Assert.Equal(50, RealCoordinates.Apart(new(720_000, 6_170_000), new(720_030, 6_170_040)), Tol);
    }

    [Fact]
    public void TheAddressPointFromItsOriginIsUnderHalfAMetreEachWay()
    {
        var mm = ProjectOrigin.AddressMm(720_000.4, 6_170_000.6);
        Assert.Equal(400, mm.X, 1e-3);
        Assert.Equal(-400, mm.Y, 1e-3);
        // A half rounds up (away from zero): −500 mm, not +500.
        Assert.Equal(-500, ProjectOrigin.AddressMm(720_000.5, 6_170_000).X, 1e-3);
        Assert.Equal(new PointMm(0, 0), ProjectOrigin.AddressMm(720_000, 6_170_000));
    }
}
