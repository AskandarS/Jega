using Jega.Core;

namespace Jega.Core.Tests;

// How far the site moved and what counts as a move, as Placement (Remember, Stale, Status, MoveSiteTo, TurnAndMove,
// HoldHere), ExistingToposolid.Follow and SiteplanImport work them out in Revit.
public class SiteMoveTests
{
    private const double Tol = 1e-9;
    private static readonly PointMm O = new(0, 0);
    private static double Rad(double deg) => Angles.ToRadians(deg);

    [Fact]
    public void FollowedFromOneMillimetreOrAHundredthOfADegree()
    {
        Assert.Null(SiteMove.Followed(O, 0, new(0.9, 0), 0));
        Assert.Equal((0.001, 0.0), SiteMove.Followed(O, 0, new(1, 0), 0)!.Value);
        Assert.Null(SiteMove.Followed(O, Rad(0.0099), O, 0));
        Assert.Equal(0.0101, SiteMove.Followed(O, Rad(0.0101), O, 0)!.Value.Deg, Tol);
        // The import's north 10° counter-clockwise of where the terrain was: +10.
        Assert.Equal(10, SiteMove.Followed(new(3_000, 4_000), Rad(10), O, 0)!.Value.Deg, Tol);
        Assert.Equal(5, SiteMove.Followed(new(3_000, 4_000), Rad(10), O, 0)!.Value.M, Tol);
        // A project turned −12° reads 348°: not turned.
        Assert.Null(SiteMove.Followed(O, Rad(-12), O, 348));
    }

    [Fact]
    public void StaleFromOneMillimetreOrAHundredthOfADegree()
    {
        Assert.False(SiteMove.Stale(O, 0, new(0, 0.9), 0));
        Assert.True(SiteMove.Stale(O, 0, new(0, 1), 0));
        Assert.False(SiteMove.Stale(O, Rad(0.0099), O, 0));
        Assert.True(SiteMove.Stale(O, Rad(-0.0101), O, 0));
        Assert.False(SiteMove.Stale(O, Rad(-12), O, Rad(348)));
    }

    [Fact]
    public void ByHandIsTheFrameOffItsLandingPoint()
    {
        Assert.Equal((5.0, 0.0), SiteMove.ByHand(new(3_000, 4_000), 0, O, 0)!.Value);
        Assert.Null(SiteMove.ByHand(new(0.9, 0), Rad(0.0099), O, 0));
        Assert.Equal(-20, SiteMove.ByHand(O, Rad(-10), O, 10)!.Value.Deg, Tol);
    }

    [Fact]
    public void TurnToIsTheRawDifferenceFromAHundredthOfADegree()
    {
        Assert.Equal(Rad(10), SiteMove.TurnTo(Rad(10), 0));
        Assert.Equal(0, SiteMove.TurnTo(Rad(10.0099), Rad(10)));
        Assert.Equal(Rad(10.0101) - Rad(10), SiteMove.TurnTo(Rad(10.0101), Rad(10)));
        // Across ±180 the turn isn't shortened: −359.8°, which Revit turns as +0.2°.
        Assert.Equal(Rad(-179.9) - Rad(179.9), SiteMove.TurnTo(Rad(-179.9), Rad(179.9)));
    }

    [Fact]
    public void WhatCountsAsAMove()
    {
        Assert.False(SiteMove.MovesTo(0.999));
        Assert.True(SiteMove.MovesTo(1));
        Assert.False(SiteMove.TurnsAtAll(Rad(0.9e-7)));
        Assert.True(SiteMove.TurnsAtAll(Rad(1.1e-7)));
        Assert.True(SiteMove.TurnsAtAll(Rad(-1.1e-7)));
        Assert.False(SiteMove.MovesAtAll(0.01));
        Assert.True(SiteMove.MovesAtAll(0.0101));
    }

    [Fact]
    public void NoOffsetIsHeldUnderRealCoordinatesOrUnderAMillimetre()
    {
        Assert.True(SiteMove.HoldsNothing(true, 5_000));
        Assert.True(SiteMove.HoldsNothing(false, 0.999));
        Assert.False(SiteMove.HoldsNothing(false, 1));
    }

    // Settings' Status for a site held 6,224 km off its Survey Point: in km, not 6.224.000,0 m.
    [Fact]
    public void AStatusOver10KmIsSaidInKm()
    {
        Assert.Null(SiteMove.FarKm(9_999.9));
        Assert.Null(SiteMove.FarKm(10_000));
        Assert.Equal(10.1, SiteMove.FarKm(10_000.001));
        Assert.Equal(6224.4, SiteMove.FarKm(6_224_313.2));
    }

    // A neighbour address loaded while the site is held 6,224 km off its Survey Point: the point plus that hold lies
    // out there, so once the point is moved to the site, Refresh would hold the site again instead of laying it on it.
    [Fact]
    public void NoOffsetIsHeldOver10Km()
    {
        Assert.False(SiteMove.HoldsNothing(false, 10_000_000));
        Assert.True(SiteMove.HoldsNothing(false, 10_000_001));
        Assert.True(SiteMove.HoldsNothing(false, 6_224_000_000));
    }

    [Fact]
    public void ToposolidFollowsTurnedAboutItsOldPlaceThenMoved()
    {
        Assert.Equal((0.0, new PointMm(3_000, 4_000)), SiteMove.Follow(new(1_000, 2_000), 10, new(4_000, 6_000), 10));
        Assert.Equal(0, SiteMove.Follow(O, 10, O, 10.0009).Turn);
        Assert.Equal(Rad(0.0011), SiteMove.Follow(O, 10, O, 10.0011).Turn, Tol);
        Assert.Equal(Rad(-0.0011), SiteMove.Follow(O, 10.0011, O, 10).Turn, Tol);
        Assert.Equal(0, SiteMove.Follow(O, 348, O, -12).Turn, Tol);
        Assert.Equal(Math.PI / 2, SiteMove.Follow(O, 0, O, 90).Turn, Tol);
        // Across ±180 the short way: from 179.9° to −179.9° is +0.2°.
        Assert.Equal(Rad(0.2), SiteMove.Follow(O, 179.9, O, -179.9).Turn, Tol);
    }

    [Fact]
    public void WhatShowsAsZeroInADialogIsLeftOut()
    {
        Assert.Equal((false, false), SiteMove.Shows(0.0049, 0.049));
        Assert.Equal((true, true), SiteMove.Shows(0.005, 0.05));
        Assert.Equal((true, true), SiteMove.Shows(-0.005, -0.05));
        Assert.Equal((true, false), SiteMove.Shows(14.73, 0.04));
    }

    [Fact]
    public void PuttingTheCoordinatesBackSaysHowFarAndHowMuch()
    {
        var (m, deg, moves, turns) = SiteMove.PutBack(new(3_000, 4_000), Rad(10), O, 0);
        Assert.Equal(5, m, Tol);
        Assert.Equal(10, deg, Tol);
        Assert.True(moves);
        Assert.True(turns);
        // Under 5 mm and 0.05°: neither shows. The turn is before − now, the short way across ±180.
        Assert.Equal((false, false), SiteMove.PutBack(new(3, 3.9), Rad(0.049), O, 0) is var (_, _, mv, tn) ? (mv, tn) : default);
        Assert.Equal(-0.2, SiteMove.PutBack(O, Rad(179.9), O, Rad(-179.9)).Deg, Tol);
    }

    [Fact]
    public void AnImportLandedOffAndTurnedRight()
    {
        Assert.False(SiteMove.LandedOff(0.0009, new(0.004, -0.005)));
        Assert.True(SiteMove.LandedOff(-0.001, O));
        Assert.True(SiteMove.LandedOff(0, new(-0.02, 0)));
        Assert.Equal(0, SiteMove.ImportTurn(30, 30, 0));
        Assert.Equal(30, SiteMove.ImportTurn(30, 0, 0), Tol);
        Assert.Equal(20, SiteMove.ImportTurn(30, 0, Rad(10)), Tol);
        // From −175° to 10° is −175 the short way round, not +185.
        Assert.Equal(-175, SiteMove.ImportTurn(10, 0, Rad(-175)), Tol);
    }
}
