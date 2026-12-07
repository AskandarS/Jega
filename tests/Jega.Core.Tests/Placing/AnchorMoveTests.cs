using Jega.Core;

namespace Jega.Core.Tests;

// What Settings' OK does when the anchor changes, as SettingsCommand.MoveToNewAnchor decides it in Revit.
// The coordinates' step is decided after georeferencing, which may record them.
public class AnchorMoveTests
{
    private static readonly ProjectOptions Shared = new() { SiteAnchor = ProjectOptions.AnchorShared };

    private static readonly ProjectOptions Manual = new() { SiteAnchor = ProjectOptions.AnchorBase };

    private static readonly ProjectOptions Survey = new() { SiteAnchor = ProjectOptions.AnchorSurvey };

    private static readonly PointMm BasePoint = new(-22_400, 200);

    [Fact]
    public void RealCoordinatesChosenAreGeoreferenced()
    {
        Assert.True(AnchorMove.Georeferences(Shared));
        Assert.False(AnchorMove.Georeferences(Manual));
        Assert.False(AnchorMove.Georeferences(Survey));
    }

    [Fact]
    public void TheProjectsOwnArePutBackWhenSaidAndForgottenWhenLeftFromRealCoordinates()
    {
        Assert.Equal(CoordinatesBeforeStep.PutBack, AnchorMove.Coordinates(Shared, Manual, putBack: true, hasCoordinatesBefore: true));
        Assert.Equal(CoordinatesBeforeStep.Forget, AnchorMove.Coordinates(Shared, Manual, putBack: false, hasCoordinatesBefore: true));
        // None recorded: nothing to do, whatever was said.
        Assert.Equal(CoordinatesBeforeStep.Keep, AnchorMove.Coordinates(Shared, Manual, putBack: true, hasCoordinatesBefore: false));
        Assert.Equal(CoordinatesBeforeStep.Keep, AnchorMove.Coordinates(Shared, Manual, putBack: false, hasCoordinatesBefore: false));
        // Manual to manual, or to real coordinates (recorded just now by georeferencing): kept.
        Assert.Equal(CoordinatesBeforeStep.Keep, AnchorMove.Coordinates(Manual, Survey, putBack: false, hasCoordinatesBefore: true));
        Assert.Equal(CoordinatesBeforeStep.Keep, AnchorMove.Coordinates(Manual, Shared, putBack: false, hasCoordinatesBefore: true));
    }

    [Fact]
    public void TheTurnIsKeptExceptUnderRealCoordinates()
    {
        Assert.Null(AnchorMove.Turn(Shared, 0.3));
        Assert.Equal(0.3, AnchorMove.Turn(Manual, 0.3));
        Assert.Null(AnchorMove.Turn(Manual, null));
    }

    // The Survey Point Revit put out at the shared 0,0 (UTM32's, 6,182 km off): the site stays, turn and all, and is
    // kept from the point from here. A point near it (the Project Base Point, a surveyor's Survey Point) takes it.
    [Fact]
    public void ANewAnchorOver10KmOffLeavesTheSiteWhereItIs()
    {
        var laid = (new PointMm(5_000, -3_000), 0.7);
        var utmZero = new PointMm(-724_813_000, -6_181_978_000);

        Assert.Equal((new PointMm(-22_400, 200), -0.3, (double?)null), AnchorMove.Lands(Survey, laid, new(-22_400, 200), -0.3));

        var (at, angle, km) = AnchorMove.Lands(Survey, laid, utmZero, -0.3);
        Assert.Equal(laid, (at, angle));
        Assert.InRange(km!.Value, 6224, 6225);
    }

    [Fact]
    public void ANewAnchorExactly10KmOffStillTakesTheSite()
    {
        var laid = (new PointMm(5_000_000, 0), 0.0);
        Assert.Null(AnchorMove.Lands(Manual, laid, new(-5_000_000, 0), 0).HeldKm);
        Assert.Equal(10.1, AnchorMove.Lands(Manual, laid, new(-5_000_001, 0), 0).HeldKm!.Value, 9);
        // Within 10 km of the site but over 10 km out: Refresh would hold it there, so it stays here.
        Assert.NotNull(AnchorMove.Lands(Manual, laid, new(10_000_001, 0), 0).HeldKm);
    }

    [Fact]
    public void RealCoordinatesAndOneOutOfReachLand()
    {
        var utmZero = new PointMm(-724_813_000, -6_181_978_000);
        Assert.Null(AnchorMove.Lands(Shared, (new(5_000, -3_000), 0), new(9_000_000, 3_000_000), 0).HeldKm);
        // A site laid at the UTM origin's Survey Point before: back onto the Project Base Point, not onto the point again.
        Assert.Null(AnchorMove.Lands(Manual, (utmZero, 0.2), new(-22_400, 200), 0.2).HeldKm);
        Assert.NotNull(AnchorMove.Lands(Survey, (utmZero, 0.2), new(-724_800_000, -6_181_900_000), 0.2).HeldKm);
    }

    // Held because the site itself, or the point beside it, lies over 10 km out: not "the point lies 0 km away".
    [Fact]
    public void ASiteHeldOutThereIsNotSaidToBeHeldByAPointNearby()
    {
        var utmZero = new PointMm(-724_813_000, -6_181_978_000);
        var siteOut = AnchorMove.Said(Survey, (utmZero, 0.2), new(utmZero.X + 1_000, utmZero.Y), BasePoint);
        var pointOut = AnchorMove.Said(Manual, (new(5_000_000, 0), 0), new(10_000_001, 0), BasePoint);
        Assert.NotEqual(AnchorNote.PointAway, siteOut.Note);
        Assert.NotEqual(AnchorNote.PointAway, pointOut.Note);
        Assert.InRange(siteOut.Km, 6224, 6225);
        Assert.Equal(10.1, pointOut.Km);
    }

    // Settings' page says beforehand what OK does with the site for the point chosen; with no site loaded yet, that
    // nothing is moved, not that the site plan moves.
    [Fact]
    public void WhatOkWillDoIsSaidForThePointChosen()
    {
        var laid = (new PointMm(5_000, -3_000), 0.7);
        var utmZero = new PointMm(-724_813_000, -6_181_978_000);
        Assert.NotEqual(AnchorNote.Moves, AnchorMove.Said(Survey, null, utmZero, BasePoint).Note);
        Assert.NotEqual(AnchorNote.Moves, AnchorMove.Said(Manual, null, BasePoint, BasePoint).Note);
        Assert.Equal((AnchorNote.Moves, 0.0), AnchorMove.Said(Manual, laid, BasePoint, BasePoint));
        Assert.Equal(AnchorNote.PointAway, AnchorMove.Said(Survey, laid, utmZero, BasePoint).Note);
        Assert.Equal(AnchorNote.SiteOutOfReach, AnchorMove.Said(Survey, (utmZero, 0.2), new(utmZero.X + 1_000, utmZero.Y), BasePoint).Note);
        Assert.Equal(AnchorNote.PointOutOfReach, AnchorMove.Said(Manual, (new(5_000_000, 0), 0), new(10_000_001, 0), BasePoint).Note);
        // A site out there back onto a point within reach: it moves.
        Assert.Equal(AnchorNote.Moves, AnchorMove.Said(Manual, (utmZero, 0.2), BasePoint, BasePoint).Note);
    }

    // No site yet: the page says where Load from Address will lay it, by its rule (AddressMove.Landing), for each point.
    [Fact]
    public void WithNoSiteYetWhereLoadWillLayItIsSaid()
    {
        var origin = new ProjectOptions { SiteAnchor = ProjectOptions.AnchorOrigin };
        var utmZero = new PointMm(-724_813_000, -6_181_978_000);
        Assert.Equal(AnchorNote.LandsOnPoint, AnchorMove.Said(origin, null, new(0, 0), BasePoint).Note);
        Assert.Equal(AnchorNote.LandsOnPoint, AnchorMove.Said(Manual, null, BasePoint, BasePoint).Note);
        Assert.Equal(AnchorNote.LandsOnPoint, AnchorMove.Said(Survey, null, new(15_000, 3_000), BasePoint).Note);
        Assert.Equal(AnchorNote.LandsOnOrigin, AnchorMove.Said(Manual, null, utmZero, utmZero).Note);
        Assert.Equal(AnchorNote.LandsOnBaseAway, AnchorMove.Said(Survey, null, utmZero, BasePoint).Note);
        Assert.Equal(AnchorNote.LandsOnBaseOut, AnchorMove.Said(Survey, null, new(12_000_000, 0), new(6_000_000, 0)).Note);
        Assert.Equal(AnchorNote.LandsOnOriginBothOut, AnchorMove.Said(Survey, null, utmZero, new(utmZero.X + 5_000, utmZero.Y)).Note);
    }

    [Fact]
    public void RevitsZeroIsSaidOnTheLevelAbsoluteOrRelative()
    {
        Assert.Equal(ZeroNote.OnLevel, SettingsPlan.Zero(onLevel: true, 0));
        Assert.Equal(ZeroNote.OnLevel, SettingsPlan.Zero(onLevel: true, 10_130));
        Assert.Equal(ZeroNote.Absolute, SettingsPlan.Zero(onLevel: false, 0));
        Assert.Equal(ZeroNote.Absolute, SettingsPlan.Zero(onLevel: false, 0.9));
        Assert.Equal(ZeroNote.Relative, SettingsPlan.Zero(onLevel: false, 1));
        Assert.Equal(ZeroNote.Relative, SettingsPlan.Zero(onLevel: false, -10_130));
    }
}
