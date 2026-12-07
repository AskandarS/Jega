namespace Jega.Core;

/// <summary>What an OK in Settings changed, from the settings it opened with and those chosen; Revit applies it.
/// $LevelLater: back to "the active view", which the site plan goes in from the next Load from Address.</summary>
public sealed record SettingsChange(bool ProjectChanged, bool Layers, bool DrawingOnly, bool Language, bool NewDvr90, bool NewCross, bool NewText,
    bool AnchorChanged, bool NewOffset, bool LevelLater)
{
    /// <summary>$start: as the window opened (layers as it writes them, the model's cross and text sizes); $startOffset:
    /// the stored offset; $chosenOffset: null when the window had none to offer.</summary>
    public static SettingsChange Of(ProjectOptions start, ProjectOptions chosen, double startDvr90Mm, double chosenDvr90Mm, int? startOffset, int? chosenOffset)
    {
        var newDvr90 = !ProjectOptions.SameLevel(chosenDvr90Mm, startDvr90Mm);
        var newOffset = chosenOffset is { } o && o != startOffset;
        var projectChanged = chosen != start || newDvr90 || newOffset;
        var newLevel = chosen.SiteplanLevel != start.SiteplanLevel;
        // Without a level a redraw keeps the import's own view, so only a level chosen draws it again.
        var levelLater = newLevel && chosen.SiteplanLevel.Length == 0;
        var layers = chosen.HiddenLayers != start.HiddenLayers || chosen.RoofLabels != start.RoofLabels
            || chosen.SetbackM != start.SetbackM || chosen.SiteplanMarginM != start.SiteplanMarginM
            || chosen.SiteplanPaperStraight != start.SiteplanPaperStraight || chosen.ImportViewOnly != start.ImportViewOnly
            || (newLevel && !levelLater);
        // Only the drawing changed: no Refresh after the redraw, so a layer can't make the Toposolid again or move the site.
        var drawingOnly = (layers || levelLater) && !newDvr90 && !newOffset
            && chosen with
            {
                HiddenLayers = start.HiddenLayers, RoofMinAreaM2 = start.RoofMinAreaM2, RoofRidgeOnly = start.RoofRidgeOnly,
                RoofSkipCrowded = start.RoofSkipCrowded, SetbackM = start.SetbackM, SiteplanMarginM = start.SiteplanMarginM,
                SiteplanPaperStraight = start.SiteplanPaperStraight, SiteplanLevel = start.SiteplanLevel, ImportViewOnly = start.ImportViewOnly,
            } == start;
        return new SettingsChange(
            ProjectChanged: projectChanged,
            Layers: layers,
            DrawingOnly: drawingOnly,
            Language: Core.Language.Of(chosen.Language) != Core.Language.Of(start.Language),
            NewDvr90: newDvr90,
            NewCross: Math.Abs(chosen.LevelCrossMm - start.LevelCrossMm) > 1e-6,
            NewText: Math.Abs(chosen.LabelTextMm - start.LabelTextMm) > 1e-6,
            AnchorChanged: chosen.SiteAnchor != start.SiteAnchor,
            NewOffset: newOffset,
            LevelLater: levelLater);
    }
}
