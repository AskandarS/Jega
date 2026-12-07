using Autodesk.Revit.Attributes;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using Autodesk.Revit.UI.Events;
using Jega.Core;
using Jega.Revit.Resources;
using static Jega.Revit.Ui;

namespace Jega.Revit;

// Revit's own Rotate Project North: there is no API for it, and Revit runs it after this command has ended, so Jega
// waits for it (AfterRotate) and Refreshes once the project has turned. In a True North view it does nothing at all,
// so that is said instead.
[Transaction(TransactionMode.Manual)]
public class WorkDirectionCommand : JegaCommand
{
    protected override string Button => Strings.Ribbon_WorkDirection;

    // Refreshed first, so what is kept from the anchor (with the shared coordinates then) is where the site is when
    // Revit turns it, and CarryWithModel carries that.
    protected override bool UsesFrame => true;

    protected override Result Run(ExternalCommandData data, Document doc, ModelState state)
    {
        if (doc.ActiveView.get_Parameter(BuiltInParameter.PLAN_VIEW_NORTH)?.AsInteger() == ViewNorthCommand.TrueNorth)
        {
            Receipt(new ReceiptText(Strings.WorkDirection_TrueNorth));
            return Result.Cancelled;
        }
        data.Application.PostCommand(RevitCommandId.LookupPostableCommandId(PostableCommand.RotateProjectNorth));
        Arm(data.Application, doc);
        return Result.Succeeded;
    }

    // Armed by Run: the document, at most one, and its project's angle to true north (degrees) when Rotate Project
    // North was posted. $_waiting is whether Idling is hooked: the document may be gone from $_armed by then (closed).
    private static readonly Core.WhileOpen<Document, double> _armed = PerDocument.Map<double>();
    private static bool _waiting;

    // Waits for Revit to be idle with the project turned (AfterRotate).
    private static void Arm(UIApplication app, Document doc)
    {
        if (!_waiting)
        {
            app.Idling += AfterRotate;
            _waiting = true;
        }
        _armed.Clear();
        _armed.Set(doc, Placement.FromProject(doc).Frame.AngleToTrueNorth);
    }

    // A rotation that was cancelled is not awaited for ever: any Jega command, another document or the Refresh stops it.
    internal static void Disarm(UIApplication app)
    {
        if (_waiting)
        {
            app.Idling -= AfterRotate;
            _waiting = false;
        }
        _armed.Clear();
    }

    // Revit idle after the posted Rotate Project North: once turned (0.01° or more), Refresh with its own Undo; not
    // turned yet (Revit still in its picks) or not at all (Esc): wait on, until the next Jega command.
    private static void AfterRotate(object? sender, IdlingEventArgs e)
    {
        if (sender is not UIApplication app || !_waiting)
        {
            return;
        }
        // Another document active, or the armed one closed (never compared then): stopped.
        if (app.ActiveUIDocument?.Document is not { } doc || !_armed.TryGet(doc, out var north))
        {
            Disarm(app);
            return;
        }
        if (SiteMove.NotTurned(Placement.FromProject(doc).Frame.AngleToTrueNorth, north))
        {
            return;
        }
        Disarm(app);
        // Runs after the command's own op has ended (Revit runs Rotate Project North after it): an op of its own, so
        // the Refresh's lines can be told from the next command's.
        using var op = Core.Log.Op("WorkDirectionCommand.AfterRotate");
        var title = Ui.Title;
        try
        {
            var state = ProjectStore.ReadState(doc);
            ProjectLanguage.Apply(doc, state);
            Ui.Title = Ui.OneLine(Strings.Ribbon_Refresh);
            // Its own Undo, before Refresh: a Refresh cancelled, stopped or undone leaves the site carried all the same.
            if (!Transactions.InTransaction(doc, Ui.OneLine(Strings.Ribbon_WorkDirection), () => state = Laying.CarryWithModel(doc, state)))
            {
                Ui.Receipt(Receipts.RevitStopped(Ui.OneLine(Strings.Ribbon_WorkDirection)));
                return;
            }
            // Cancelled by the user (no receipt): nothing to say; Refresh, or a command that Refreshes first, asks again.
            // Quiet unless it has a problem: unlike JegaCommand's Refresh first, a site plan put back is no news here,
            // as Revit's own rotation moved it, not the user's hand.
            var (result, receipt, _, _) = RefreshCommand.Run(doc, state);
            if (receipt is not null && (result == Result.Failed || (result == Result.Succeeded && receipt.Warning)))
            {
                Ui.Receipt(receipt);
            }
        }
        catch (Exception ex)
        {
            Core.Log.Escaped("Work Direction: refresh", ex);
            Ui.Failed(ex);
        }
        finally
        {
            Ui.Title = title;
        }
    }
}
