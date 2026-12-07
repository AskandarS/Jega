using Autodesk.Revit.DB;
using Jega.Core;

namespace Jega.Revit;

internal static class ElementMove
{
    // Inside a transaction: $e turned by $turnRad about the vertical through $pivot, then moved by what $move gives once
    // turned (read after a regenerate). A pinned element can't be moved: unpinned for it and for $unpinned (what else
    // moves it), then pinned again. True when it was turned or moved.
    public static bool TurnAndMove(Document doc, Element e, XYZ pivot, double turnRad, Func<XYZ> move, Action? unpinned = null)
    {
        var pinned = e.Pinned;
        if (pinned)
        {
            e.Pinned = false;
        }
        var changed = false;
        if (SiteMove.TurnsAtAll(turnRad))
        {
            ElementTransformUtils.RotateElement(doc, e.Id, Line.CreateBound(pivot, pivot + XYZ.BasisZ), turnRad);
            changed = true;
            doc.Regenerate();
        }
        var by = move();
        if (SiteMove.MovesAtAll(Units.MmFromFeet(by.GetLength())))
        {
            ElementTransformUtils.MoveElement(doc, e.Id, by);
            changed = true;
        }
        unpinned?.Invoke();
        if (pinned)
        {
            e.Pinned = true;
        }
        return changed;
    }
}
