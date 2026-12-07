using System.Windows.Interop;
using Autodesk.Revit.Attributes;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using Jega.Core;
using Jega.Revit.Resources;
using static Jega.Revit.Ui;

namespace Jega.Revit;

// The region's corners are the site plan DXF's lot corners (layer GRUND), so its elevations match the DXF's spot
// elevations (KOTER) there. A parcel inside the lot that isn't part of it is a hole; the elevations window measures
// the outer outline only.
[Transaction(TransactionMode.Manual)]
public class LotEdgeCommand : JegaCommand
{
    internal const string Role = "LotEdge";

    protected override string Button => Strings.Ribbon_LotBoundary;

    // The lot's outline is placed by the frame (LotOutline.Find).
    protected override bool UsesFrame => true;

    // Every side starts on a lot corner when drawn: none on one now (LotEdge.OnLot), the site moved or turned since and
    // the region didn't follow (edited by hand, or moved before the frame was laid).
    public static bool Stale(Document doc, ModelState state)
    {
        if (ProjectStore.Marked(doc, Role, typeof(FilledRegion)).FirstOrDefault() is not FilledRegion region || LotOutline.Find(doc, state) is not { } corners)
        {
            return false;
        }
        return !LotEdge.OnLot(region.GetBoundaries().SelectMany(loop => loop).Select(side => Units.MmOf(side.GetEndPoint(0))),
            [.. corners.Select(Units.MmOf)]);
    }

    // Inside a transaction, before the site is laid at $now: a region still on the lot as laid at $was is turned and
    // moved with the site, as the Toposolid is. One redrawn or edited off the lot is left, and Refresh says to draw it.
    internal static void FollowSite(Document doc, ModelState state, Placement was, Placement now)
    {
        if (ProjectStore.Marked(doc, Role, typeof(FilledRegion)).FirstOrDefault() is not FilledRegion region || Stale(doc, state))
        {
            return;
        }
        var (turn, move) = SiteMove.Follow(was.Frame.Origin, was.Frame.AngleToTrueNorth, now.Frame.Origin, now.Frame.AngleToTrueNorth);
        var pivot = was.Point(0, 0, 0);
        ElementMove.TurnAndMove(doc, region, pivot, turn, () => new XYZ(Units.FeetFromMm(move.X), Units.FeetFromMm(move.Y), 0));
    }

    protected override Result Run(ExternalCommandData data, Document doc, ModelState state)
    {
        if (doc.ActiveView is not ViewPlan view || view.GenLevel is null)
        {
            Receipt(new ReceiptText(Strings.LotEdge_OpenPlan) { Warning = true });
            return Result.Cancelled;
        }
        if (!StoredTerrain.TryGet(doc, out var stored, out var grid, out var problem))
        {
            Receipt(new ReceiptText(problem) { Warning = true });
            return Result.Cancelled;
        }
        if (LotOutline.Find(doc, state) is not { } corners)
        {
            Receipt(new ReceiptText(Strings.LotEdge_NoLot)
            {
                Steps = [Fill(Strings.LotEdge_NoLotStep, LotOutline.Layer), Strings.LotEdge_AgainStep],
                Warning = true,
            });
            return Result.Cancelled;
        }

        FilledRegionType? type = null;
        var holesLeftOut = 0;
        void Draw()
        {
            type = EdgeRegions.FindType(doc, EdgeRegions.LotTypeName) ?? EdgeRegions.CreateType(doc, EdgeRegions.LotTypeName);
            doc.Delete(ProjectStore.Marked(doc, Role, typeof(FilledRegion)).Select(e => e.Id).ToList());
            // The region lies in the view's plane; heights come from the terrain, never from it.
            var z = view.GenLevel.ProjectElevation;
            var loop = LotOutline.Loop(doc, corners, z);
            // The parcels inside the lot that aren't part of it as loops of the same region, so Revit leaves them out as
            // holes, moved off the outline as the Toposolid's are. One Revit still refuses, as a loop or in the region:
            // the outline alone, and said so.
            var placement = Placement.Get(doc, state);
            var holes = LotOutline.HolesOffLot(doc, state, corners, placement);
            FilledRegion region;
            try
            {
                region = FilledRegion.Create(doc, type.Id, view.Id,
                    [loop, .. holes.Select(h => LotOutline.Loop(doc, h.Select(p => placement.Point(p.X, p.Y, 0)).ToList(), z))]);
            }
            catch (Exception e) when (holes.Count > 0
                                      && e is Autodesk.Revit.Exceptions.ArgumentException or Autodesk.Revit.Exceptions.InvalidOperationException
                                      && e is not Autodesk.Revit.Exceptions.InvalidObjectException)
            {
                JegaLog.Caught("Lot Boundary: holes", e);
                region = FilledRegion.Create(doc, type.Id, view.Id, [loop]);
                holesLeftOut = holes.Count;
            }
            region.SetLineStyleId(LineStyles.Edge(doc).Id);
            ProjectStore.Mark(region, Role, own: true);
        }
        try
        {
            if (!Transactions.InTransaction(doc, Strings.Undo_LotBoundary, Draw))
            {
                Receipt(Receipts.RevitStopped(Strings.Ribbon_LotBoundary));
                return Result.Failed;
            }
        }
        catch (Autodesk.Revit.Exceptions.ApplicationException e)
        {
            // E.g. a lot outline that touches itself: Revit refuses the region.
            JegaLog.Caught("Lot Boundary", e);
            Receipt(new ReceiptText(Strings.LotEdge_Failed)
            {
                Lines = [Strings.LotEdge_FailedWhy],
                Details = [Fill(Strings.Receipt_Revit, e.Message)],
                Warning = true,
            });
            return Result.Failed;
        }
        if (holesLeftOut > 0)
        {
            var said = holesLeftOut == 1 ? Strings.LotEdge_WithoutHolesOne : Fill(Strings.LotEdge_WithoutHoles, holesLeftOut);
            Receipt(new ReceiptText(said) { Steps = [Strings.LotEdge_CutByHand], Warning = true });
        }
        return ShowLevels(data, doc, state, stored, grid, type!);
    }

    // The offset the window closes with is kept for the project.
    private static Result ShowLevels(ExternalCommandData data, Document doc, ModelState state, ProjectSettings stored, TerrainGrid grid, FilledRegionType type)
    {
        var edges = EdgeRegions.Find(doc, type, Placement.Get(doc, state));
        if (edges.Count == 0)
        {
            Receipt(new ReceiptText(Strings.LotEdge_NothingToMeasure) { Steps = [Strings.LotEdge_AgainStep], Warning = true });
            return Result.Cancelled;
        }


        var window = new ResultWindow(grid, edges, stored.LastOffsetMm, stored.FileName);
        new WindowInteropHelper(window) { Owner = data.Application.MainWindowHandle };
        window.ShowDialog();

        // The offset is kept as the project's last used value.
        if (window.Offset != stored.LastOffsetMm)
        {
            string? labelProblem = null;
            if (!Transactions.InTransaction(doc, Strings.Undo_Offset, () => labelProblem = ProjectStore.WriteOffset(doc, state, window.Offset)))
            {
                Receipt(new ReceiptText(Strings.LotEdge_OffsetNotKept) { Warning = true });
            }
            else if (labelProblem is not null)
            {
                Receipt(new ReceiptText(labelProblem) { Warning = true });
            }
        }
        return Result.Succeeded;
    }
}
