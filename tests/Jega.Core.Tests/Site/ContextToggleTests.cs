using Jega.Core;

namespace Jega.Core.Tests;

// What a click on Context Buildings does, as ContextCommand decides it in Revit.
public class ContextToggleTests
{
    [Fact]
    public void ShownGoesShiftFetchesAgainElseFromTheContextKept()
    {
        Assert.Equal(ContextStep.Off, ContextToggle.Of(shown: true, fetchAgain: false));
        Assert.Equal(ContextStep.Fetch, ContextToggle.Of(shown: true, fetchAgain: true));
        Assert.Equal(ContextStep.Fetch, ContextToggle.Of(shown: false, fetchAgain: true));
        Assert.Equal(ContextStep.Stored, ContextToggle.Of(shown: false, fetchAgain: false));
    }

    [Fact]
    public void AReceiptOnlyForAFetchOrRefusedOutlines()
    {
        Assert.False(ContextToggle.Says(fetched: false, refused: 0));
        Assert.True(ContextToggle.Says(fetched: true, refused: 0));
        Assert.True(ContextToggle.Says(fetched: false, refused: 1));
    }

    [Fact]
    public void TheLotsOwnBuildingsAreNoneIncludedOrLeftOut()
    {
        Assert.Equal(OwnBuildings.None, ContextToggle.Own(0, includesLot: true));
        Assert.Equal(OwnBuildings.None, ContextToggle.Own(0, includesLot: false));
        Assert.Equal(OwnBuildings.Included, ContextToggle.Own(2, includesLot: true));
        Assert.Equal(OwnBuildings.LeftOut, ContextToggle.Own(2, includesLot: false));
    }
}
