using Autodesk.Revit.DB;
using Jega.Core;
using Jega.Revit.Resources;
using static Jega.Revit.Ui;

namespace Jega.Revit;

// The DVR90 height of Revit's 0: the Survey Point's elevation, unless the project keeps it in Jega (FloorDvr90Mm:
// links, or coordinates Jega didn't give). Terrain at DVR90 z sits at Revit Z = z - this; 0 = absolute elevations.
// Only the user sets it (Settings), no command.
internal static class Dvr90
{
    public static (double Mm, bool FromSurveyPoint) AtRevitZero(Document doc, Core.ModelState state) =>
        state.Options.FloorDvr90Mm is { } mm ? (mm, false) : (SurveyPointMm(doc), true);

    // Mm. With the floor kept in Jega it may still hold one set before (Settings says so).
    public static double SurveyPointMm(Document doc) => Units.MmFromFeet(doc.ActiveProjectLocation.GetProjectPosition(XYZ.Zero).Elevation);

    // For the summaries: relative (and from where), absolute, or which terrain point is on which level.
    public static string Describe(Document doc, Core.ModelState state, double mm, bool fromSurvey)
    {
        var options = state.Options;
        if (OnLevel(doc, options) is { } level)
        {
            return Fill(Strings.Dvr90_OnLevel, Shown.Level(mm), TerrainPointTexts.Of(options.ZeroTerrainAt).Point, level.Name);
        }
        return Core.ProjectOptions.IsAbsolute(mm)
            ? Strings.Dvr90_Absolute
            : Fill(Strings.Dvr90_Relative, Shown.Level(mm), fromSurvey ? Strings.Dvr90_FromSurvey : Strings.Dvr90_Entered);
    }

    // Null: not used, or the level is gone.
    public static Level? OnLevel(Document doc, Core.ProjectOptions options) =>
        options.ZeroLevel.Length > 0 ? doc.GetElement(options.ZeroLevel) as Level : null;
}
