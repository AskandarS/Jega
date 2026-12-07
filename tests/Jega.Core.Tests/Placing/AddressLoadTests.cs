using Jega.Core;

namespace Jega.Core.Tests;

// What Load from Address decides beside where the site goes, as AddressCommand and CoordinateChoice decide it in Revit.
public class AddressLoadTests
{
    private const string Shared = ProjectOptions.AnchorShared, Base = ProjectOptions.AnchorBase, Survey = ProjectOptions.AnchorSurvey;

    [Fact]
    public void TheFirstSiteIsTickedUnlessTheProjectHasCoordinatesOfItsOwn()
    {
        Assert.True(AddressLoad.GeoreferenceTicked(Shared, hasSite: true, hasCoordinates: true));
        Assert.True(AddressLoad.GeoreferenceTicked(Shared, hasSite: true, hasCoordinates: false));
        Assert.True(AddressLoad.GeoreferenceTicked(Shared, hasSite: false, hasCoordinates: false));
        Assert.False(AddressLoad.GeoreferenceTicked(Shared, hasSite: false, hasCoordinates: true));
        Assert.False(AddressLoad.GeoreferenceTicked(Base, hasSite: true, hasCoordinates: false));
        Assert.False(AddressLoad.GeoreferenceTicked(Survey, hasSite: false, hasCoordinates: false));
    }

    [Fact]
    public void OnlyTheFirstSitesTickChangesTheAnchor()
    {
        // Unticked under real coordinates: Manual georeference on the Project Base Point.
        Assert.Equal((Base, true), AddressLoad.Anchor(Shared, hasSite: false, georeference: false));
        Assert.Equal((Shared, false), AddressLoad.Anchor(Shared, hasSite: false, georeference: true));
        // Ticked under a manual anchor: real coordinates; unticked keeps the one Settings chose.
        Assert.Equal((Shared, false), AddressLoad.Anchor(Survey, hasSite: false, georeference: true));
        Assert.Equal((Survey, false), AddressLoad.Anchor(Survey, hasSite: false, georeference: false));
        // A site already: unchanged whatever the tick.
        Assert.Equal((Shared, false), AddressLoad.Anchor(Shared, hasSite: true, georeference: false));
        Assert.Equal((Survey, false), AddressLoad.Anchor(Survey, hasSite: true, georeference: true));
    }

    [Fact]
    public void BesideOnlyWhereItFitsManualOnlyWhereItDoesnt()
    {
        Assert.Equal([NewPlace.Beside, NewPlace.MoveOrigin], AddressLoad.NewPlaces(fits: true));
        Assert.Equal([NewPlace.MoveOrigin, NewPlace.Manual], AddressLoad.NewPlaces(fits: false));
        Assert.False(AddressLoad.Restarts(NewPlace.Beside));
        Assert.True(AddressLoad.Restarts(NewPlace.MoveOrigin));
        Assert.True(AddressLoad.Restarts(NewPlace.Manual));
    }

    [Fact]
    public void FactsFetchedAreWrittenAndNoneAreMissingUnlessTheSameAddressKeptThem()
    {
        Assert.Equal((FactsStep.Write, FactsNote.None), AddressLoad.Facts(fetched: true, newAddress: true, factsKept: true));
        Assert.Equal((FactsStep.Write, FactsNote.None), AddressLoad.Facts(fetched: true, newAddress: false, factsKept: false));
        // Another lot's go, whether any were kept.
        Assert.Equal((FactsStep.Clear, FactsNote.Missing), AddressLoad.Facts(fetched: false, newAddress: true, factsKept: true));
        Assert.Equal((FactsStep.Clear, FactsNote.Missing), AddressLoad.Facts(fetched: false, newAddress: true, factsKept: false));
        Assert.Equal((FactsStep.Keep, FactsNote.Kept), AddressLoad.Facts(fetched: false, newAddress: false, factsKept: true));
        Assert.Equal((FactsStep.Keep, FactsNote.Missing), AddressLoad.Facts(fetched: false, newAddress: false, factsKept: false));
    }

    [Fact]
    public void UnreadableOptionsAreWrittenOverAndReadableOnesOnlyGetANewAnchor()
    {
        var stored = new ProjectOptions { SiteAnchor = Shared, ImportSiteplan = false };
        var chosen = new ProjectOptions { SiteAnchor = Base };
        Assert.Same(chosen, AddressLoad.OptionsToWrite(stored, unreadable: true, chosen));
        // Even with the same anchor.
        Assert.Same(stored, AddressLoad.OptionsToWrite(new ProjectOptions(), unreadable: true, stored));
        // The other settings the stored ones'.
        Assert.Equal(stored with { SiteAnchor = Base }, AddressLoad.OptionsToWrite(stored, unreadable: false, chosen));
        Assert.Null(AddressLoad.OptionsToWrite(stored, unreadable: false, chosen with { SiteAnchor = Shared }));
    }

    // (restart, newAddress, real coordinates) → FollowAnchor, MoveOrigin, Georeference, ForgetHold, HoldHere.
    public static TheoryData<bool, bool, bool, AddressSteps> AllSteps => new()
    {
        { false, false, false, new(true, false, false, false, false) },
        { false, false, true, new(true, false, true, false, false) },
        { false, true, false, new(true, false, false, false, true) },
        // A new address beside the old one by real coordinates: not laid on the old site's place.
        { false, true, true, new(false, false, true, false, true) },
        { true, false, false, new(false, false, false, true, false) },
        { true, false, true, new(false, true, true, true, false) },
        { true, true, false, new(false, false, false, true, false) },
        { true, true, true, new(false, true, true, true, false) },
    };

    [Theory]
    [MemberData(nameof(AllSteps))]
    public void TheStepsOfStoringTheSite(bool restart, bool newAddress, bool realCoordinates, AddressSteps steps) =>
        Assert.Equal(steps, AddressLoad.Steps(restart, newAddress, realCoordinates));

    [Fact]
    public void FreshOnARestartOrWithNoFrameAfterFollowAnchor()
    {
        Assert.True(AddressLoad.Fresh(restart: true, hasFrameNow: true));
        Assert.True(AddressLoad.Fresh(restart: false, hasFrameNow: false));
        Assert.False(AddressLoad.Fresh(restart: false, hasFrameNow: true));
    }
}
