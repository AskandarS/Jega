using Jega.Core;

namespace Jega.Core.Tests;

// Where Load from Address puts another address, as CoordinateChoice and AddressCommand.StoreSite decide it in Revit.
// UTM32 in m, offsets in mm.
public class AddressMoveTests
{
    private static readonly PointM Old = new(720_000, 6_170_000);

    [Fact]
    public void ANewAddressIsOverAMetreOff()
    {
        Assert.False(AddressMove.IsNew(null, 720_000, 6_170_000));
        Assert.False(AddressMove.IsNew(Old, 720_000.5, 6_170_000.5));
        Assert.False(AddressMove.IsNew(Old, 720_001, 6_170_000));
        Assert.True(AddressMove.IsNew(Old, 720_001.5, 6_170_000));
        Assert.True(AddressMove.IsNew(Old, 720_000, 6_169_998));
        Assert.Equal(5_000, AddressMove.Away(Old, 723_000, 6_174_000));
    }

    // Manual georeference with the Survey Point Revit put at the shared 0,0 (6,224 km off): a first site, or one
    // started afresh, lands on the Project Base Point, as Settings would hold it there; with that far out too, on the
    // Internal Origin. A point within reach takes it, and real coordinates always do.
    [Fact]
    public void ASiteWithNothingKeptLandsWithinReach()
    {
        var survey = new ProjectOptions { SiteAnchor = ProjectOptions.AnchorSurvey };
        var onBase = new ProjectOptions { SiteAnchor = ProjectOptions.AnchorBase };
        var utmZero = new PointMm(-724_813_000, -6_181_978_000);
        var basePoint = new PointMm(-22_400, 200);

        Assert.Equal((basePoint, LandsOn.BaseAway), AddressMove.Landing(survey, utmZero, basePoint));
        Assert.Equal((new PointMm(0, 0), LandsOn.OriginBothOut), AddressMove.Landing(survey, utmZero, new(utmZero.X + 5_000, utmZero.Y)));
        Assert.Equal((new PointMm(0, 0), LandsOn.Origin), AddressMove.Landing(onBase, utmZero, utmZero));
        Assert.Equal((new PointMm(15_000, 3_000), LandsOn.Point), AddressMove.Landing(survey, new(15_000, 3_000), basePoint));
        // A Project Base Point out there, the Survey Point within reach: on the point.
        Assert.Equal((new PointMm(15_000, 3_000), LandsOn.Point), AddressMove.Landing(survey, new(15_000, 3_000), utmZero));
        Assert.Equal((basePoint, LandsOn.Point), AddressMove.Landing(onBase, basePoint, basePoint));
        Assert.Equal((utmZero, LandsOn.Point), AddressMove.Landing(new ProjectOptions { SiteAnchor = ProjectOptions.AnchorShared }, utmZero, basePoint));
    }

    // The receipt says why not on the point: away from the Project Base Point, or out from the Internal Origin; and on
    // the Internal Origin, whether the Project Base Point lies out there too or is the point itself.
    [Fact]
    public void ASiteLandedOffItsPointIsSaidWhy()
    {
        var survey = new ProjectOptions { SiteAnchor = ProjectOptions.AnchorSurvey };
        var onBase = new ProjectOptions { SiteAnchor = ProjectOptions.AnchorBase };
        var utmZero = new PointMm(-724_813_000, -6_181_978_000);
        var basePoint = new PointMm(6_000_000, 0);

        Assert.Equal((basePoint, LandsOn.BaseAway), AddressMove.Landing(survey, new(-6_000_000, 0), basePoint));
        Assert.Equal((basePoint, LandsOn.BaseOut), AddressMove.Landing(survey, new(12_000_000, 0), basePoint));
        Assert.Equal((new PointMm(0, 0), LandsOn.OriginBothOut), AddressMove.Landing(survey, utmZero, new(utmZero.X + 5_000, utmZero.Y)));
        Assert.Equal((new PointMm(0, 0), LandsOn.Origin), AddressMove.Landing(onBase, utmZero, utmZero));
    }

    [Fact]
    public void SaidInMetresUpTo2KmAndLinksFrom5Mm()
    {
        Assert.True(AddressMove.InMetres(2_000));
        Assert.False(AddressMove.InMetres(2_000.1));
        Assert.False(AddressMove.LinksMove(0.0049));
        Assert.True(AddressMove.LinksMove(0.005));
        Assert.True(AddressMove.LinksMove(-0.005));
    }

    [Fact]
    public void CoordinatesOfItsOwnAreSetOverOnlyWhenTheyDontPlaceTheAddress()
    {
        // The first site, real coordinates, a project with its own: kept if they fit, else Jega's set over them.
        Assert.False(AddressMove.SetCoordinates(true, false, true, fits: true));
        Assert.True(AddressMove.SetCoordinates(true, false, true, fits: false));
        // Not asked: Manual georeference, a site already, or no coordinates of its own (an empty project).
        Assert.Null(AddressMove.SetCoordinates(false, false, true, fits: false));
        Assert.Null(AddressMove.SetCoordinates(true, true, true, fits: false));
        Assert.Null(AddressMove.SetCoordinates(true, false, false, fits: false));
    }

    [Fact]
    public void TheTargetByCoordinatesThenLandingThenOffsetThenKept()
    {
        Assert.Equal(AddressTarget.ByCoordinates, AddressMove.Target(true, true, true, true, Old, 721_200, 6_171_600).Where);
        Assert.Equal(AddressTarget.Landing, AddressMove.Target(false, true, true, false, Old, 721_200, 6_171_600).Where);
        // A neighbour kept where it was, under Manual georeference: its true offset, also just on 2 km.
        Assert.Equal((AddressTarget.Offset, new PointMm(1_200_000, 1_600_000)), AddressMove.Target(false, false, true, false, Old, 721_200, 6_171_600));
        Assert.Equal((AddressTarget.Offset, new PointMm(-1_000_000, -1_000_000)), AddressMove.Target(false, false, true, false, Old, 719_000, 6_169_000));
        // Farther: on the old place.
        Assert.Equal(AddressTarget.Kept, AddressMove.Target(false, false, true, false, Old, 721_200.1, 6_171_600).Where);
        // Real coordinates that don't place it, the same address again, or no old address: on the old place.
        Assert.Equal(AddressTarget.Kept, AddressMove.Target(false, false, true, true, Old, 720_100, 6_170_000).Where);
        Assert.Equal(AddressTarget.Kept, AddressMove.Target(false, false, false, false, Old, 720_000, 6_170_000).Where);
        Assert.Equal(AddressTarget.Kept, AddressMove.Target(false, false, true, false, null, 720_100, 6_170_000).Where);
    }

    // The offset m → mm to the bit, float noise and all.
    [Fact]
    public void TheOffsetInMmToTheBit() =>
        Assert.Equal(new PointMm(123457.00000005309, -123457.00000040233), AddressMove.Target(false, false, true, false, Old, 720_123.457, 6_169_876.543).OffsetMm);
}
