using Autodesk.Revit.DB;
using Jega.Core;
using Jega.Revit.Resources;
using static Jega.Revit.Ui;

namespace Jega.Revit;

internal static class SiteplanMark
{
    public const string Role = "Siteplan";

    public static ImportInstance? Find(Document doc) =>
        ProjectStore.Marked(doc, Role, typeof(ImportInstance)) is [ImportInstance one] ? one : null;

    // Every reading of the import's place goes through here.
    public static XYZ AddressPoint(ImportInstance import) => Units.InPlan(import.GetTotalTransform().OfPoint(XYZ.Zero));

    // Radians counter-clockwise from project north: the import's turn plus its drawing's (a plan drawn in the working
    // direction lies unturned with its north that far round). Every reading of the import's turn goes through here.
    public static double North(ImportInstance import) =>
        Transforms.NorthAngle(import.GetTotalTransform()) + Angles.ToRadians(ProjectStore.ReadDrawnTurn(import));

    // The import Refresh puts back: the marked one, else the only one with the lot (then marked). Null, and said, when
    // there are several.
    internal static ImportInstance? ToFollow(Document doc, string point, List<string> problems)
    {
        var marked = ProjectStore.Marked(doc, Role, typeof(ImportInstance)).Cast<ImportInstance>().ToList();
        if (marked.Count > 1)
        {
            problems.Add(Fill(Strings.Placement_SeveralMarked, marked.Count, point));
            return null;
        }
        if (marked is [var one])
        {
            return one;
        }
        var found = LotOutline.SiteplanImports(doc);
        if (found is [var only])
        {
            ProjectStore.Mark(only, Role, own: true);
            return only;
        }
        if (found.Count > 1)
        {
            problems.Add(Fill(Strings.Placement_SeveralWithLot, found.Count, LotOutline.Layer, point));
        }
        return null;
    }

    // Inside a transaction: $import's address cross on $site, turned by what its north (drawing's turn included) is off
    // the site's. True when it was moved or turned.
    internal static bool PutOn(Document doc, ImportInstance import, Placement site) =>
        ElementMove.TurnAndMove(doc, import, import.GetTotalTransform().Origin, SiteMove.TurnTo(Transforms.NorthAngle(site.Rotation), North(import)),
            () => site.Origin - AddressPoint(import) is var move && SiteMove.MovesTo(Units.MmFromFeet(move.GetLength())) ? move : XYZ.Zero);
}
