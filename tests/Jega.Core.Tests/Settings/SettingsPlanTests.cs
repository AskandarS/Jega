using Jega.Core;

namespace Jega.Core.Tests;

// What Settings' OK does with its change, as SettingsCommand decides it in Revit.
public class SettingsPlanTests
{
    private static readonly SettingsChange Nothing = new(false, false, false, false, false, false, false, false, false, false);

    private static readonly ProjectOptions Shared = new() { SiteAnchor = ProjectOptions.AnchorShared };

    private static readonly ProjectOptions Manual = new() { SiteAnchor = ProjectOptions.AnchorBase };

    [Fact]
    public void TheFloorIsInTheSurveyPointOnlyUnderRealCoordinatesWithNoneStored()
    {
        Assert.False(SettingsPlan.FloorInJega(Shared));
        Assert.True(SettingsPlan.FloorInJega(Shared with { FloorDvr90Mm = 10_130 }));
        Assert.True(SettingsPlan.FloorInJega(Manual));
        Assert.True(SettingsPlan.FloorInJega(Manual with { FloorDvr90Mm = 10_130 }));
        Assert.True(SettingsPlan.FloorInJega(Shared with { SiteAnchor = ProjectOptions.AnchorSurvey }));
        Assert.True(SettingsPlan.FloorInJega(Shared with { SiteAnchor = ProjectOptions.AnchorOrigin }));
    }

    [Fact]
    public void TheFloorIsWrittenOnlyWithANewDvr90()
    {
        var chosen = Manual with { FloorDvr90Mm = 9_000 };
        // Unchanged: the chosen options as they are, their FloorDvr90Mm too, wherever the floor is.
        Assert.Same(chosen, SettingsPlan.ToWrite(chosen, Nothing, inJega: true, 10_130));
        Assert.Same(chosen, SettingsPlan.ToWrite(chosen, Nothing, inJega: false, 10_130));
        // New: stored in Jega, none in the Survey Point.
        var newDvr90 = Nothing with { NewDvr90 = true };
        Assert.Equal(chosen with { FloorDvr90Mm = 10_130 }, SettingsPlan.ToWrite(chosen, newDvr90, inJega: true, 10_130));
        Assert.Equal(chosen with { FloorDvr90Mm = null }, SettingsPlan.ToWrite(chosen, newDvr90, inJega: false, 10_130));
    }

    [Fact]
    public void ManualWithoutANewDvr90LeavesNoFloorStored()
    {
        // Real coordinates to Manual keeps the floor in the Survey Point (none stored) until the DVR90 changes,
        // though FloorInJega says Manual keeps it in Jega.
        var chosen = Manual with { FloorDvr90Mm = null };
        Assert.Null(SettingsPlan.ToWrite(chosen, Nothing with { AnchorChanged = true }, inJega: true, 10_130).FloorDvr90Mm);
        Assert.True(SettingsPlan.FloorInJega(chosen));
    }

    // A site laid, with an address point and coordinates Jega set over the project's own.
    private static readonly ModelState Laid = new(Manual, false, new SiteData("Vej 1", [], null, 720_000, 6_170_000),
        (0, 0, 0.1), null, null, (100, 200, 0.2));

    private static SettingsQuestions Questions(ProjectOptions before, ProjectOptions chosen, SettingsChange? change = null,
        ModelState? state = null, bool redrawPossible = true, bool hasCoordinates = true, bool onOwn = false, bool hasLinks = true) =>
        SettingsPlan.Questions(before, chosen, change ?? Nothing, state ?? Laid, redrawPossible, hasCoordinates, onOwn, hasLinks);

    [Fact]
    public void OtherLayersAreDrawnAgainAndANewLanguageAloneIsAsked()
    {
        Assert.Equal(RedrawPlan.Yes, Questions(Manual, Manual, Nothing with { Layers = true }).Redraw);
        Assert.Equal(RedrawPlan.Ask, Questions(Manual, Manual, Nothing with { Language = true }).Redraw);
        // Both: the layers draw it again, so the language isn't asked.
        Assert.Equal(RedrawPlan.Yes, Questions(Manual, Manual, Nothing with { Layers = true, Language = true }).Redraw);
        // No site plan to draw again (none, or nothing kept to draw it from).
        Assert.Equal(RedrawPlan.No, Questions(Manual, Manual, Nothing with { Layers = true, Language = true }, redrawPossible: false).Redraw);
        Assert.Equal(RedrawPlan.No, Questions(Manual, Manual).Redraw);
    }

    [Fact]
    public void CoordinatesNotThisSitesAreAskedAboutOnlyOnTheWayToRealCoordinates()
    {
        Assert.True(Questions(Manual, Shared).AskCoordinates);
        // Each of the five missing.
        Assert.False(Questions(Shared, Shared).AskCoordinates);
        Assert.False(Questions(Manual, Shared, state: Laid with { Frame = null }).AskCoordinates);
        Assert.False(Questions(Manual, Shared, state: Laid with { Site = Laid.Site! with { AddressE = null } }).AskCoordinates);
        Assert.False(Questions(Manual, Shared, hasCoordinates: false).AskCoordinates);
        Assert.False(Questions(Manual, Shared, onOwn: true).AskCoordinates);
        // Manual to another manual anchor, or away from real coordinates.
        Assert.False(Questions(Manual, Manual with { SiteAnchor = ProjectOptions.AnchorSurvey }).AskCoordinates);
        Assert.False(Questions(Shared, Manual).AskCoordinates);
    }

    [Fact]
    public void PuttingTheProjectsOwnBackIsAskedOnlyWhenJegaSetCoordinatesOverThem()
    {
        Assert.True(Questions(Shared, Manual).AskPutBack);
        Assert.False(Questions(Shared, Manual, state: Laid with { CoordinatesBefore = null }).AskPutBack);
        Assert.False(Questions(Manual, Manual).AskPutBack);
        Assert.False(Questions(Shared, Shared).AskPutBack);
        Assert.False(Questions(Manual, Shared).AskPutBack);
    }

    [Fact]
    public void ANewDvr90UnderRealCoordinatesWithLinksIsAskedAbout()
    {
        var newDvr90 = Nothing with { NewDvr90 = true };
        Assert.Equal(FloorPlan.Ask, Questions(Shared, Shared, newDvr90).Floor);
        Assert.Equal(FloorPlan.InSurvey, Questions(Shared, Shared, newDvr90, hasLinks: false).Floor);
        // By the chosen anchor, not the one before.
        Assert.Equal(FloorPlan.InJega, Questions(Shared, Manual, newDvr90).Floor);
        Assert.Equal(FloorPlan.Ask, Questions(Manual, Shared, newDvr90).Floor);
        // The DVR90 unchanged: never asked.
        Assert.Equal(FloorPlan.InSurvey, Questions(Shared, Shared).Floor);
        Assert.Equal(FloorPlan.InJega, Questions(Manual, Manual).Floor);
    }

    [Fact]
    public void ANewCrossSetsTheSizeOfAParametricFamilyAndMakesAFixedOneAgain()
    {
        Assert.Equal(CrossPlan.None, SettingsPlan.Cross(Nothing, parametric: true));
        Assert.Equal(CrossPlan.None, SettingsPlan.Cross(Nothing with { NewText = true }, parametric: false));
        Assert.Equal(CrossPlan.SetSize, SettingsPlan.Cross(Nothing with { NewCross = true }, parametric: true));
        Assert.Equal(CrossPlan.Remake, SettingsPlan.Cross(Nothing with { NewCross = true }, parametric: false));
    }
}
