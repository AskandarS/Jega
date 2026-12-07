using Autodesk.Revit.DB;
using Jega.Core;
using Jega.Revit.Resources;
using static Jega.Revit.Ui;

namespace Jega.Revit;

// What Generate Terrain says: the receipt of a Toposolid made, and the question before one is made again.
internal static class ToposolidReceipt
{
    // The receipt of a Toposolid made (again) from $plan: $made by Rebuild, $lost what deleting the old one took along,
    // $edited its shape changed by hand, $replaced an old one deleted, $earlier that one made by an earlier Jega, $coarse
    // without the points Revit refused after Create.
    public static ReceiptText Made(Document doc, ModelState state, LotTerrainResult terrain, ToposolidPlan plan, ToposolidMaker.Made made, int lost, bool edited,
        bool replaced, bool earlier, bool coarse)
    {
        var (settings, edgeCount, holes, levelFellBack, levelDvr90, dvr90, fromSurvey) =
            (plan.Settings, plan.Edge.Count, plan.Holes.Count, plan.LevelFellBack, plan.LevelDvr90, plan.Dvr90, plan.FromSurvey);
        var (level, type, shift, check, warnings, _, _, sent) = made;
        var (worst, measured) = (check.Worst, check.Measured);
        var z = terrain.AllPoints.Select(p => p.Z).ToList();
        var (sags, why) = (SagsBetween(check), !replaced || coarse ? null : earlier ? Strings.Generate_WhyAgainEarlier : Strings.Generate_WhyAgain);
        // A line, not a detail: the receipt that made it coarse warned of it.
        var whyCoarse = replaced && coarse ? Strings.Generate_WhyAgainCoarse : null;
        var within = ToposolidCheck.MadeWithin(terrain.BudgetHit, sent.AddRefused) ? Fill(Strings.Generate_Within, Tolerances.ToposolidInsideMm) : null;
        // The headline: the level and which point of the terrain it's on. A failed check, or tags lost, comes before it.
        var generated = Fill(TerrainPointTexts.Of(levelFellBack ? ProjectOptions.LevelLowest : settings.TerrainLevelAt).Made, level.Name, Shown.Level(levelDvr90));
        var lostLine = lost > 0 ? Fill(Strings.Generate_MadeAgainLost, lost) : null;
        var shown = new List<string?>
        {
            measured == 0 ? lostLine : null,
            measured == 0 || lost > 0 ? generated : null,
            lost > 0 ? Strings.Generate_AddAgain : null,
            edited ? Strings.Generate_ShapeLost : null,
            whyCoarse,
            sent.AddRefused ? Fill(Strings.Generate_AddRefused, sent.Added) : null,
            terrain.BudgetHit ? Fill(Strings.Generate_BudgetHit, settings.MaxToposolidPoints, Shown.MmUp(terrain.WorstMm)) : null,
            !levelFellBack ? null
                : settings.TerrainLevelAt == ProjectOptions.LevelHouse ? Strings.Generate_LevelFellBackHouse : Strings.Generate_LevelFellBackAddress,
        };
        return new ReceiptText(measured == 0 ? Strings.Generate_NotChecked : lostLine ?? generated)
        {
            Lines = shown,
            // Absolute levels: the way to relative ones, as a line, not a step (as Load from Address). Not "the Toposolid
            // sits x m above a floor drawn at 0": nobody said the floor is drawn there.
            Next = [ProjectOptions.IsAbsolute(dvr90) ? Receipts.FloorLine(state) : null],
            Details =
            [
                Fill(Strings.Generate_TerrainRange, Shown.Level(z.Min()), Shown.Level(z.Max())),
                Fill(Strings.Generate_Points, terrain.SentEdge.Count, terrain.Edge.Count, terrain.Inside.Count, terrain.NodeCount, Shown.Metres(terrain.InteriorStepMm)),
                within,
                holes switch { 0 => null, 1 => Strings.Generate_HolesLeftOutOne, _ => Fill(Strings.Generate_HolesLeftOut, holes) },
                Fill(Strings.Generate_Type, type.Name),
                Dvr90.Describe(doc, state, dvr90, fromSurvey),
                measured == 0 ? null : Fill(Strings.Generate_Checked, measured, edgeCount, Math.Abs(worst)),
                sags,
                shift != 0 ? Fill(Strings.Generate_Shifted, Shown.Metres(-shift)) : null,
                why,
                warnings.Messages.Count > 0 ? Fill(Strings.Generate_RevitWarnings, string.Join(" ", warnings.Messages)) : null,
            ],
            // Within as well: a cap raised again in Settings says so, as a cap lowered says the deviation.
            KeyDetails = [why, whyCoarse, within, sags],
            Warning = ToposolidCheck.MadeWarns(measured, lost, sent.AddRefused),
        };
    }

    // Beside the largest deviation, when that is between the vertices on the edge and not at them (Made and Keep alike).
    // The vertices' rounded up, so "at most 0 mm" is never said of a vertex off by less than one.
    public static string? SagsBetween(EdgeCheck check) => ToposolidCheck.SagsBetween(check)
        ? Fill(Strings.Generate_SagsBetween, check.Boundary, Math.Ceiling(Math.Abs(check.VertexWorst)), Math.Abs(check.Worst))
        : null;

    // Remaking it would lose hand edits or what is placed on it, so the user is asked first. Keeping it or closing the
    // dialog gives the receipt for the old one staying; null means remake it, also when there was nothing to ask about.
    // $ask: ToposolidDecision.Ask; one an earlier Jega made is kept from now on when kept here (the caller records it).
    public static ReceiptText? AskBeforeRemaking(RemakeQuestion ask, bool edited, int lost)
    {
        var earlier = ask == RemakeQuestion.Earlier;
        if (ask == RemakeQuestion.None)
        {
            return null;
        }
        var what = string.Join(" ", new[] { edited ? Strings.Generate_AskShapeEdited : null, lost > 0 ? Fill(Strings.Generate_AskLost, lost) : null }
            .OfType<string>());
        var (question, content) = ask switch
        {
            RemakeQuestion.Edited => (Strings.Generate_AskEdited, Strings.Generate_AskEditedContent),
            RemakeQuestion.Earlier => (Strings.Generate_AskRemake, Strings.Generate_AskRemakeEarlierContent),
            _ => (Strings.Generate_AskRemake, Strings.Generate_AskRemakeContent),
        };
        if (AskYesNo(question, Fill(content, what), (Strings.Generate_Remake, Strings.Generate_RemakeNote),
                (Strings.Generate_KeepOld, earlier ? Strings.Generate_KeepOldEarlierNote : Strings.Generate_KeepOldNote)) == true)
        {
            return null;
        }
        return new ReceiptText(Strings.Generate_KeptOld)
        {
            Lines = [Fill(earlier ? Strings.Generate_KeptOldEarlierNext : Strings.Generate_KeptOldNext, OneLine(Strings.Ribbon_GenerateTerrain))],
        };
    }
}
