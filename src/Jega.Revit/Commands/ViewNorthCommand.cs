using Autodesk.Revit.Attributes;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using Jega.Revit.Resources;
using static Jega.Revit.Ui;

namespace Jega.Revit;

// Silent: the view turning on the screen says enough; only a view template holding the orientation is said, as nothing
// would be seen to happen. The only thing in Jega that touches a view's orientation; true north comes of the shared
// coordinates, so nothing else changes here.
[Transaction(TransactionMode.Manual)]
public class ViewNorthCommand : JegaCommand
{
    protected override string Button => Strings.Ribbon_ViewNorth;

    protected override Result Run(ExternalCommandData data, Document doc, Core.ModelState state)
    {
        if (doc.ActiveView is not ViewPlan plan || plan.get_Parameter(BuiltInParameter.PLAN_VIEW_NORTH) is not { } orientation)
        {
            return Result.Cancelled;
        }
        if (orientation.IsReadOnly)
        {
            Receipt(new ReceiptText(Strings.North_ViewLocked));
            return Result.Cancelled;
        }
        var locked = false;
        string? labelProblem = null;
        bool Switch()
        {
            try
            {
                orientation.Set(orientation.AsInteger() == TrueNorth ? ProjectNorth : TrueNorth);
            }
            catch (Autodesk.Revit.Exceptions.ApplicationException)
            {
                // Not logged: the view's orientation is locked (its template), which the receipt says.
                locked = true;
                return false;
            }
            // The site plan (if it stands in this view) and the terrain line labels, laid out by the view's up and right,
            // made again for its new north in the same Undo, so none stands upside down and no Refresh is needed. A
            // failure is logged and the switch stays.
            doc.Regenerate();
            SiteplanRedraw.Straighten(doc, state);
            labelProblem = TerrainLines.Update(doc, state, new HashSet<ElementId> { plan.Id });
            return true;
        }
        if (!Transactions.InTransaction(doc, Strings.Undo_ViewNorth, Switch))
        {
            if (locked)
            {
                Receipt(new ReceiptText(Strings.North_ViewLocked));
                return Result.Cancelled;
            }
            return Result.Failed;
        }
        // Silent, unless the labels couldn't be made again.
        if (labelProblem is { } shown)
        {
            Receipt(new ReceiptText(shown) { Warning = true });
        }
        return Result.Succeeded;
    }

    // PLAN_VIEW_NORTH, a plan view's Orientation: 0 Project North, 1 True North.
    internal const int ProjectNorth = 0, TrueNorth = 1;
}
