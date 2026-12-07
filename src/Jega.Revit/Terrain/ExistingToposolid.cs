using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using Jega.Core;
using Jega.Revit.Resources;
using static Jega.Revit.Ui;

namespace Jega.Revit;

// The Toposolid Generate Terrain made before: kept, moved along with the site, or moved up or down, rather than made
// again, as deleting it takes the spot elevations, dimensions and tags on it along.
internal static class ExistingToposolid
{
    // The result to give when the Toposolid made before is kept (as it is, along with the site, or up or down), null
    // when it is made again. $edited: its shape changed by hand (Modify Sub Elements); $corners tell it is in place;
    // $made: the points it is made with; $read: the decision as read from it (null: none), for its Earlier.
    public static (Result Result, ReceiptText Receipt)? Kept(Document doc, bool fromButton, (string Now, string Earlier) siteInputs, string place,
        string inputs, Placement placement, List<XYZ> corners, EdgeLine line, List<XYZ> made, double dvr90, double levelZ, out bool edited,
        out ToposolidDecision? read)
    {
        (edited, read) = (false, null);
        if (ProjectStore.Marked(doc, LotTerrainCommand.Role, typeof(Toposolid)).FirstOrDefault() is Toposolid existing)
        {
            var decision = ToposolidDecision.Read(ProjectStore.ReadBuilt(existing), siteInputs.Now, place, siteInputs.Earlier);
            edited = decision.Edited(() => ToposolidRecord.Shape(existing));
            read = decision;
            if (decision.FollowFrom is { } wasPlace)
            {
                decision = Follow(doc, existing, wasPlace, placement, corners, inputs, decision.Dvr90Mm, decision.Shape, out var followProblem)
                    ? decision.Followed(inputs)
                    : decision.Refused(followProblem);
            }
            decision = decision.After(fromButton, edited);
            if (decision.KeepAt(inputs) is { } at && Keep(doc, existing, at, dvr90, levelZ, line, made, inputs, ref decision) is { } kept)
            {
                // Kept with changes made by hand (Refresh): said in its result line, the one Refresh shows, with where it
                // is made again from the terrain, so Refresh keeping it and Generate Terrain asking don't look like two minds.
                return (Result.Succeeded, edited
                    ? kept with { Result = $"{kept.Result} {Fill(Strings.Generate_EditedKept, OneLine(Strings.Ribbon_GenerateTerrain))}" }
                    : kept);
            }
            // So a Toposolid that loses what was done to it can be traced.
            Core.Log.Info($"Toposolid made again: {decision.MadeAgain(inputs)}");
        }
        return null;
    }

    // One an earlier Jega made, kept when asked: recorded as made from $inputs (ToposolidDecision.KeptEarlier), so no
    // run asks about it again.
    public static void KeptFromNow(Document doc, string inputs, ToposolidDecision read)
    {
        if (ProjectStore.Marked(doc, LotTerrainCommand.Role, typeof(Toposolid)).FirstOrDefault() is Toposolid existing)
        {
            Transactions.InTransaction(doc, Strings.Undo_GenerateTerrain, () => ToposolidRecord.Record(existing, inputs, read.Dvr90Mm, read.Shape));
        }
    }

    // The same inputs: left as it is, or moved up or down by the change in Revit 0's DVR90, with its level. Null if it
    // couldn't be moved (then it is made again; $decision says why, when it moved but wasn't the terrain after).
    private static ReceiptText? Keep(Document doc, Toposolid solid, double builtDvr90, double dvr90,
        double levelZ, EdgeLine edge, List<XYZ> made, string inputs, ref ToposolidDecision decision)
    {
        var shape = decision.Shape;
        var moveMm = builtDvr90 - dvr90;
        var kept = new ReceiptText(Strings.Generate_Kept) { Lines = [Strings.Generate_Stay] };
        // Only the level's place changed (Settings, "Terrain level at"): moved below, the Toposolid left where it is.
        double? levelMoveMm = ProjectStore.Marked(doc, TerrainLevel.Role, typeof(Level)).FirstOrDefault() is Level current
            ? Units.MmFromFeet(levelZ - current.ProjectElevation) : null;
        if (ToposolidCheck.Unmoved(moveMm) && (levelMoveMm is not { } levelMm || ToposolidCheck.Unmoved(levelMm)))
        {
            return kept;
        }
        double movedBack = 0, median = 0, worst = 0;
        var measured = 0;
        var notTheTerrain = false;
        EdgeCheck? check = null;
        bool Move()
        {
            try
            {
                movedBack = LevelTo(doc, solid, levelZ, made);
                check = ToposolidVertices.Check(solid, edge);
                (median, worst, measured) = (check.Median, check.Worst, check.Measured);
                if (!ToposolidCheck.StillTheTerrain(check))
                {
                    notTheTerrain = true;
                    return false;
                }
                ToposolidRecord.Record(solid, inputs, dvr90, shape);
                return true;
            }
            catch (Exception e) when (e is Autodesk.Revit.Exceptions.ArgumentException or Autodesk.Revit.Exceptions.InvalidOperationException)
            {
                // Made again instead; why Revit wouldn't move it, to the log.
                JegaLog.Caught(nameof(ExistingToposolid), e);
                return false;
            }
        }
        var moved = Transactions.InTransaction(doc, Strings.Undo_MoveTerrain, Move);
        if (check is not null)
        {
            ToposolidVertices.Log(moved ? "moved" : "not moved", edge.Count, check);
        }
        if (!moved)
        {
            if (notTheTerrain)
            {
                decision = decision.NotTheTerrain(moveMm, levelMoveMm, movedBack, median, measured, edge.Count, check!.VertexWorst);
            }
            return null;
        }
        var sags = ToposolidReceipt.SagsBetween(check!);
        return new ReceiptText(ToposolidCheck.Unmoved(moveMm) ? Strings.Generate_KeptLevelMoved
            : Fill(moveMm > 0 ? Strings.Generate_MovedUp : Strings.Generate_MovedDown, Shown.Metres(Math.Abs(moveMm))))
        {
            Lines = [Strings.Generate_Stay],
            Details =
            [
                Fill(Strings.Generate_ZeroWas, Shown.Level(builtDvr90), Shown.Level(dvr90)),
                Fill(Strings.Generate_Checked, measured, edge.Count, Math.Abs(worst)),
                sags,
            ],
            KeyDetails = [sags],
        };
    }

    // The same terrain at another place: moved and turned with the site, rigidly, so the spot elevations and tags on it
    // go along. Already there (Rotate Project North took it along): only recorded. False: made again.
    private static bool Follow(Document doc, Toposolid solid, string wasPlace, Placement placement, List<XYZ> corners, string inputs, double builtDvr90,
        string? shape, out string problem)
    {
        problem = "";
        if (ToposolidInputs.ParsePlace(wasPlace) is not var (wx, wy, wa))
        {
            problem = "the recorded place can't be read";
            return false;
        }
        string? refused = null;
        bool Move()
        {
            try
            {
                var before = ToposolidVertices.OnVertex(solid, corners);
                if (!ToposolidVertices.InPlace(solid, corners))
                {
                    var (turn, move) = SiteMove.Follow(new(wx, wy), wa, placement.Frame.Origin, placement.Frame.AngleToTrueNorth);
                    ElementMove.TurnAndMove(doc, solid, new XYZ(Units.FeetFromMm(wx), Units.FeetFromMm(wy), 0), turn,
                        () => new XYZ(Units.FeetFromMm(move.X), Units.FeetFromMm(move.Y), 0));
                    doc.Regenerate();
                }
                if (!ToposolidVertices.Followed(solid, corners))
                {
                    refused = $"corners on a vertex: {before} of {corners.Count} before, {ToposolidVertices.OnVertex(solid, corners)} after the turn and move";
                    return false;
                }
                ToposolidRecord.Record(solid, inputs, builtDvr90, shape);
                return true;
            }
            catch (Exception e) when (e is Autodesk.Revit.Exceptions.ArgumentException or Autodesk.Revit.Exceptions.InvalidOperationException)
            {
                // Not logged: Kept's "made again" note carries it, once.
                refused = $"{e.GetType().Name}: {e.Message}";
                return false;
            }
        }
        if (!Transactions.InTransaction(doc, Strings.Undo_MoveTerrain, Move))
        {
            problem = refused ?? "Revit didn't accept the move";
            return false;
        }
        return true;
    }

    // Inside a transaction: the Terrain level to Z (feet) with the Toposolid left where the terrain says. A Toposolid on
    // the level goes along with it, so it is moved back by what it's off at the points it was made with ($made): that
    // move (mm, 0 if none).
    public static double LevelTo(Document doc, Toposolid solid, double z, List<XYZ> made)
    {
        TerrainLevel.At(doc, z);
        doc.Regenerate();
        var (median, _) = ToposolidVertices.Shift(solid, made);
        if (!ToposolidCheck.Shifted(median))
        {
            return 0;
        }
        ElementTransformUtils.MoveElement(doc, solid.Id, new XYZ(0, 0, Units.FeetFromMm(-median)));
        doc.Regenerate();
        return -median;
    }
}
