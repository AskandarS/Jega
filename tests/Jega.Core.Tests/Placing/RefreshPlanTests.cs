using Jega.Core;

namespace Jega.Core.Tests;

// What Refresh decides, as RefreshCommand decides it in Revit.
public class RefreshPlanTests
{
    private const string Address = "Vej 1, 8000 Aarhus C";

    private static readonly SiteData Site = new(Address, [], null, 720_000, 6_170_000);

    private static readonly ModelState Laid = new(new ProjectOptions { ImportSiteplan = true }, false, Site, (0, 0, 0), null, null, null);

    [Fact]
    public void TheSameAddressIsTheTerrainFetchedForTheSite()
    {
        Assert.True(RefreshPlan.SameAddress(Site, Address));
        // A terrain of the user's own: kept under its file's name.
        Assert.False(RefreshPlan.SameAddress(Site, "terrain.csv"));
        Assert.False(RefreshPlan.SameAddress(Site with { AddressE = null }, Address));
        Assert.False(RefreshPlan.SameAddress(null, Address));
    }

    // Each condition off on its own: the offer goes.
    public static TheoryData<string> Conditions => ["import", "siteplan", "exploded", "declined", "address", "file", "surroundings", "frame"];

    [Theory]
    [MemberData(nameof(Conditions))]
    public void ADeletedSitePlanIsOfferedBackOnlyWhenAllHold(string off)
    {
        Assert.True(RefreshPlan.OfferRedraw(Laid, Address, false, false, false, true));
        var state = off switch
        {
            "import" => Laid with { Options = Laid.Options with { ImportSiteplan = false } },
            "address" => Laid with { Site = Site with { AddressE = null } },
            "frame" => Laid with { Frame = null },
            _ => Laid,
        };
        Assert.False(RefreshPlan.OfferRedraw(state, off == "file" ? "terrain.csv" : Address, hasSiteplan: off == "siteplan",
            exploded: off == "exploded", declined: off == "declined", hasSurroundings: off != "surroundings"));
    }

    [Fact]
    public void TheSameAddressIsSaidToBringItBackWithoutTheSurroundingsOrAFrame()
    {
        var options = Laid.Options;
        Assert.True(RefreshPlan.Reload(options, Site, Address, hasSiteplan: false, exploded: false));
        Assert.False(RefreshPlan.Reload(options, Site, Address, hasSiteplan: true, exploded: false));
        Assert.False(RefreshPlan.Reload(options, Site, Address, hasSiteplan: false, exploded: true));
        Assert.False(RefreshPlan.Reload(options with { ImportSiteplan = false }, Site, Address, false, false));
        Assert.False(RefreshPlan.Reload(options, Site, "terrain.csv", false, false));
        // Where the offer asks for the surroundings and a frame, this line doesn't.
        Assert.False(RefreshPlan.OfferRedraw(Laid with { Frame = null }, Address, false, false, false, hasSurroundings: false));
        Assert.True(RefreshPlan.Reload(options, Site, Address, false, false));
    }

    [Fact]
    public void TheMassesAreBuiltOrSaidWhyNot()
    {
        Assert.Equal(MassesProblem.None, RefreshPlan.Masses(stored: true, computed: true, WorkEnd.Done, unreadable: false));
        Assert.Equal(MassesProblem.Failed, RefreshPlan.Masses(stored: true, computed: false, WorkEnd.Failed, unreadable: false));
        Assert.Equal(MassesProblem.Stopped, RefreshPlan.Masses(stored: true, computed: false, WorkEnd.Cancelled, unreadable: false));
        Assert.Equal(MassesProblem.Unreadable, RefreshPlan.Masses(stored: false, computed: false, WorkEnd.Done, unreadable: true));
        // None kept: nothing said.
        Assert.Equal(MassesProblem.None, RefreshPlan.Masses(stored: false, computed: false, WorkEnd.Done, unreadable: false));
    }

    [Fact]
    public void TheToposolidIsMadeAgainMovedOrKept()
    {
        Assert.Equal(ToposolidOutcome.NotDone, RefreshPlan.Toposolid(succeeded: false, sameElement: false, builtChanged: true));
        Assert.Equal(ToposolidOutcome.MadeAgain, RefreshPlan.Toposolid(true, sameElement: false, builtChanged: false));
        Assert.Equal(ToposolidOutcome.MadeAgain, RefreshPlan.Toposolid(true, sameElement: false, builtChanged: true));
        Assert.Equal(ToposolidOutcome.Moved, RefreshPlan.Toposolid(true, sameElement: true, builtChanged: true));
        Assert.Equal(ToposolidOutcome.Kept, RefreshPlan.Toposolid(true, sameElement: true, builtChanged: false));
        Assert.True(RefreshPlan.ToposolidProblem(ToposolidOutcome.NotDone, warning: false));
        Assert.True(RefreshPlan.ToposolidProblem(ToposolidOutcome.Kept, warning: true));
        Assert.False(RefreshPlan.ToposolidProblem(ToposolidOutcome.Moved, warning: false));
    }

    [Fact]
    public void TheHeadlineIsAProblemThenNoSitePlanThenDone()
    {
        const string shared = ProjectOptions.AnchorShared, manual = ProjectOptions.AnchorBase;
        Assert.Equal(RefreshHeadline.Problem, RefreshPlan.Headline(problems: true, noImport: true, exploded: true, shared));
        Assert.Equal(RefreshHeadline.Exploded, RefreshPlan.Headline(false, noImport: true, exploded: true, shared));
        Assert.Equal(RefreshHeadline.NoImport, RefreshPlan.Headline(false, noImport: true, exploded: false, shared));
        // Exploded alone says nothing: the site plan is there.
        Assert.Equal(RefreshHeadline.DoneShared, RefreshPlan.Headline(false, noImport: false, exploded: true, shared));
        Assert.Equal(RefreshHeadline.Done, RefreshPlan.Headline(false, false, false, manual));
    }
}
