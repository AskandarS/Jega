using Jega.Core;

namespace Jega.Core.Tests;

public class SettingsChangeTests
{
    private static readonly ProjectOptions Start = new ProjectOptions { HiddenLayers = "KOTER", LevelCrossMm = 3, LabelTextMm = 2.5 }
        .WithLayersAsSettingsWrites();

    private const double StartDvr90 = 10130;

    private static SettingsChange Of(ProjectOptions chosen, double dvr90Mm = StartDvr90, int? offset = 150, int? startOffset = 150) =>
        SettingsChange.Of(Start, chosen, StartDvr90, dvr90Mm, startOffset, offset);

    [Fact]
    public void AnUntouchedOkChangesNothing()
    {
        Assert.Equal(new SettingsChange(false, false, false, false, false, false, false, false, false, false), Of(Start));
        // No terrain yet: no offset in the window, none stored.
        Assert.False(Of(Start, offset: null, startOffset: null).ProjectChanged);
    }

    [Fact]
    public void AnUntouchedOkWithLayersHiddenInTheWindowsOrderChangesNothing()
    {
        // The window lists the trees before the levels, Config the other way round.
        var start = new ProjectOptions { HiddenLayers = "KOTER,TRAEER" }.WithLayersAsSettingsWrites();
        var chosen = start.WithHiddenLayers(["TRAEER", "KOTER"]);
        Assert.Equal("KOTER,TRAEER", chosen.HiddenLayers);
        Assert.False(SettingsChange.Of(start, chosen, StartDvr90, StartDvr90, 150, 150).ProjectChanged);
    }

    [Fact]
    public void ALayerAloneIsOnlyTheDrawing()
    {
        var change = Of(Start with { HiddenLayers = "KOTER,SKELMAAL" });
        Assert.True(change.ProjectChanged);
        Assert.True(change.Layers);
        Assert.True(change.DrawingOnly);
    }

    [Fact]
    public void AnotherLevelForTheSitePlanRedrawsItAlone()
    {
        var change = Of(Start with { SiteplanLevel = "a-level" });
        Assert.True(change.Layers);
        Assert.True(change.DrawingOnly);
    }

    // A redraw keeps the import's own view without a level, so back to "the active view" applies from the next Load
    // from Address: nothing is drawn again, and no Refresh.
    [Fact]
    public void BackToTheActiveViewDrawsNothingAgain()
    {
        var change = SettingsChange.Of(Start with { SiteplanLevel = "a-level" }, Start, StartDvr90, StartDvr90, 150, 150);
        Assert.True(change.ProjectChanged);
        Assert.False(change.Layers);
        Assert.True(change.DrawingOnly);
        Assert.True(change.LevelLater);
        Assert.False(Of(Start with { SiteplanLevel = "a-level" }).LevelLater);
        // With a layer as well, it is drawn again for the layer, in its own view.
        var withLayer = SettingsChange.Of(Start with { SiteplanLevel = "a-level" }, Start with { HiddenLayers = "" }, StartDvr90, StartDvr90, 150, 150);
        Assert.True(withLayer.Layers);
        Assert.True(withLayer.LevelLater);
    }

    // "Only in this view" draws the site plan again at OK, as a layer does: otherwise OK would change nothing to be seen
    // until the next Load from Address.
    [Fact]
    public void OnlyInThisViewDrawsAgainAndOnlyThat()
    {
        var change = Of(Start with { ImportViewOnly = false });
        Assert.True(change.Layers);
        Assert.True(change.DrawingOnly);
    }

    [Fact]
    public void ALayerAndTheFloorAreMoreThanTheDrawing()
    {
        var change = Of(Start with { HiddenLayers = "" }, dvr90Mm: StartDvr90 + 150);
        Assert.True(change.Layers);
        Assert.True(change.NewDvr90);
        Assert.False(change.DrawingOnly);
        // Another setting than the drawing's along with a layer: Refresh too.
        Assert.False(Of(Start with { HiddenLayers = "", ToposolidThicknessMm = 300 }).DrawingOnly);
    }

    [Fact]
    public void TheLanguageAloneIsTheLanguage()
    {
        var change = Of(Start with { Language = "en-GB" });
        Assert.True(change.Language);
        Assert.True(change.ProjectChanged);
        Assert.False(change.Layers);
        // The same language however it is spelled.
        Assert.False(Of(Start with { Language = "DA-dk" }).Language);
    }

    [Fact]
    public void TheOffsetAloneChangesTheProject()
    {
        var change = Of(Start, offset: 200);
        Assert.True(change.ProjectChanged);
        Assert.False(change.Layers);
        Assert.False(change.NewDvr90);
        // The first offset, where none was stored, is a change too.
        Assert.True(Of(Start, offset: 150, startOffset: null).ProjectChanged);
    }

    // OK writes the offset only when it is new: an OK for another setting leaves it, and the terrain lines, alone.
    [Fact]
    public void TheOffsetIsWrittenOnlyWhenNew()
    {
        Assert.True(Of(Start, offset: 200).NewOffset);
        Assert.True(Of(Start, offset: 150, startOffset: null).NewOffset);
        Assert.False(Of(Start, offset: 150).NewOffset);
        Assert.False(Of(Start with { SetbackM = 3 }, offset: 150).NewOffset);
        // No terrain: the window offers none.
        Assert.False(Of(Start, offset: null, startOffset: 150).NewOffset);
    }

    [Fact]
    public void TheFloorWithinAMillimetreIsTheSame()
    {
        Assert.False(Of(Start, dvr90Mm: StartDvr90 + 0.6).NewDvr90);
        Assert.True(Of(Start, dvr90Mm: StartDvr90 + 1).NewDvr90);
    }

    [Fact]
    public void TheCrossAndTextAreNewOnlyWhenTheirSizeIs()
    {
        // The window reads them back at 2 decimals, as SettingsCommand rounds the model's: the same number is no change.
        Assert.False(Of(Start with { LevelCrossMm = 3.00 }).NewCross);
        Assert.True(Of(Start with { LevelCrossMm = 3.01 }).NewCross);
        Assert.True(Of(Start with { LabelTextMm = 3 }).NewText);
        Assert.False(Of(Start with { LabelTextMm = 3 }).NewCross);
    }

    [Fact]
    public void AnotherAnchorIsAnAnchorChange()
    {
        Assert.True(Of(Start with { SiteAnchor = ProjectOptions.AnchorBase }).AnchorChanged);
        Assert.False(Of(Start with { SiteAnchor = ProjectOptions.AnchorBase }).DrawingOnly);
    }

    // The logic as SettingsCommand.Run had it before SettingsChange, word for word: the record must give the same.
    private static (bool ProjectChanged, bool Layers, bool DrawingOnly, bool Language, bool NewDvr90, bool NewCross, bool NewText, bool AnchorChanged)
        Before(ProjectOptions start, ProjectOptions chosen, double dvr90, double chosenDvr90, int? stored, int? chosenOffset)
    {
        var (options, crossMm, textMm) = (start, start.LevelCrossMm, start.LabelTextMm);
        var projectChanged = chosen != start || Math.Abs(chosenDvr90 - dvr90) >= 1 || (chosenOffset is { } o && o != stored);
        var layers = chosen.HiddenLayers != start.HiddenLayers || chosen.RoofLabels != start.RoofLabels
            || chosen.SetbackM != start.SetbackM || chosen.SiteplanMarginM != start.SiteplanMarginM
            || chosen.SiteplanPaperStraight != start.SiteplanPaperStraight || chosen.ImportViewOnly != start.ImportViewOnly;
        var drawingOnly = layers && Math.Abs(chosenDvr90 - dvr90) < 1 && (chosenOffset is not { } changed || changed == stored)
            && chosen with
            {
                HiddenLayers = start.HiddenLayers, RoofMinAreaM2 = start.RoofMinAreaM2, RoofRidgeOnly = start.RoofRidgeOnly,
                RoofSkipCrowded = start.RoofSkipCrowded, SetbackM = start.SetbackM, SiteplanMarginM = start.SiteplanMarginM,
                SiteplanPaperStraight = start.SiteplanPaperStraight, ImportViewOnly = start.ImportViewOnly,
            } == start;
        var language = Core.Language.Of(chosen.Language) != Core.Language.Of(options.Language);
        var newDvr90 = Math.Abs(chosenDvr90 - dvr90) >= 1;
        var newCross = Math.Abs(chosen.LevelCrossMm - crossMm) > 1e-6;
        var newText = Math.Abs(chosen.LabelTextMm - textMm) > 1e-6;
        return (projectChanged, layers, drawingOnly, language, newDvr90, newCross, newText, chosen.SiteAnchor != options.SiteAnchor);
    }

    public static TheoryData<int> Cases => [.. Enumerable.Range(0, Chosen.Length)];

    private static readonly (ProjectOptions Options, double Dvr90, int? Offset, int? Stored)[] Chosen =
    [
        (Start, StartDvr90, 150, 150),
        (Start, StartDvr90, null, null),
        (Start, StartDvr90, null, 150),
        (Start, StartDvr90, 150, null),
        (Start, StartDvr90, 200, 150),
        (Start, StartDvr90 + 0.4, 150, 150),
        (Start, StartDvr90 - 1, 150, 150),
        (Start, 0, 150, 150),
        (Start with { HiddenLayers = "" }, StartDvr90, 150, 150),
        (Start with { HiddenLayers = "" }, StartDvr90 + 5, 150, 150),
        (Start with { HiddenLayers = "" }, StartDvr90, 160, 150),
        (Start with { RoofMinAreaM2 = 40 }, StartDvr90, 150, 150),
        (Start with { RoofRidgeOnly = false }, StartDvr90, 150, 150),
        (Start with { RoofSkipCrowded = false }, StartDvr90, 150, 150),
        (Start with { SetbackM = 0 }, StartDvr90, 150, 150),
        (Start with { SiteplanMarginM = 25 }, StartDvr90, 150, 150),
        (Start with { SiteplanPaperStraight = false }, StartDvr90, 150, 150),
        (Start with { SiteplanMarginM = 25, ImportViewOnly = false }, StartDvr90, 150, 150),
        (Start with { SiteplanMarginM = 25, Language = "en-GB" }, StartDvr90, 150, 150),
        (Start with { Language = "en-GB" }, StartDvr90, 150, 150),
        (Start with { Language = "da-dk" }, StartDvr90, 150, 150),
        (Start with { Language = "fr-FR" }, StartDvr90, 150, 150),
        (Start with { LevelCrossMm = 3.0000001 }, StartDvr90, 150, 150),
        (Start with { LevelCrossMm = 2.5 }, StartDvr90, 150, 150),
        (Start with { LabelTextMm = 2.51 }, StartDvr90, 150, 150),
        (Start with { SiteAnchor = ProjectOptions.AnchorSurvey }, StartDvr90, 150, 150),
        (Start with { SiteAnchor = ProjectOptions.AnchorSurvey, HiddenLayers = "" }, StartDvr90, 150, 150),
        (Start with { ZeroLevel = "a-level", ZeroTerrainAt = ProjectOptions.LevelHighest }, StartDvr90 + 300, 150, 150),
        (Start with { ToposolidThicknessMm = 300 }, StartDvr90, 150, 150),
        (Start with { ContextIncludesLot = true }, StartDvr90, 150, 150),
        (Start with { FloorDvr90Mm = 10130 }, StartDvr90, 150, 150),
    ];

    [Theory]
    [MemberData(nameof(Cases))]
    public void TheRecordGivesWhatRunWorkedOutBefore(int i)
    {
        var (chosen, dvr90, offset, stored) = Chosen[i];
        var before = Before(Start, chosen, StartDvr90, dvr90, stored, offset);
        var now = SettingsChange.Of(Start, chosen, StartDvr90, dvr90, stored, offset);
        Assert.Equal(before, (now.ProjectChanged, now.Layers, now.DrawingOnly, now.Language, now.NewDvr90, now.NewCross, now.NewText, now.AnchorChanged));
    }
}
