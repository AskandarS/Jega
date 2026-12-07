using Autodesk.Revit.DB;
using Jega.Core;
using Jega.Revit.Resources;

namespace Jega.Revit;

internal static class AnchorPoint
{
    // The point the site's 0,0 goes on (Settings > Georeference), plus the offset a neighbour address kept (HoldHere);
    // $raw: without it.
    internal static Placement Of(Document doc, ModelState state, bool raw = false)
    {
        var project = Placement.FromProject(doc);
        var options = state.Options;
        var anchor = options.SiteAnchor switch
        {
            Core.ProjectOptions.AnchorShared => SharedCoordinates.Place(doc, state) ?? Placement.OnBase(doc),
            Core.ProjectOptions.AnchorBase => Placement.OnBase(doc),
            Core.ProjectOptions.AnchorOrigin => new Placement(XYZ.Zero, project.Rotation),
            _ => project,
        };
        // Real coordinates place every address at its real place already.
        return !raw && options.SiteAnchor != Core.ProjectOptions.AnchorShared && state.AnchorOffset is var (x, y)
            ? new Placement(anchor.Origin + new XYZ(x, y, 0), anchor.Rotation)
            : anchor;
    }

    // Inside a transaction. Keeps $site's 0,0 as an offset from the anchor, which Landing counts from, so a neighbour
    // address that lies its true offset from the first one isn't said to be moved by hand (Status).
    public static ModelState HoldHere(Document doc, ModelState state, Placement site)
    {
        var held = site.Origin - Of(doc, state, raw: true).Origin;
        return ProjectStore.WriteAnchorOffset(doc, state,
            SiteMove.HoldsNothing(state.Options.SiteAnchor == Core.ProjectOptions.AnchorShared, Units.MmFromFeet(Units.InPlan(held).GetLength()))
                ? null : (held.X, held.Y));
    }

    // Inside a transaction.
    public static ModelState ForgetHold(Document doc, ModelState state) => ProjectStore.WriteAnchorOffset(doc, state, null);

    public static string Describe(Core.ProjectOptions options) => options.SiteAnchor switch
    {
        Core.ProjectOptions.AnchorShared => Strings.Place_Real,
        Core.ProjectOptions.AnchorBase => Strings.Place_AddressOnBase,
        Core.ProjectOptions.AnchorOrigin => Strings.Place_AddressOnOrigin,
        _ => Strings.Place_AddressOnSurvey,
    };

    // The point to choose for a site held out of reach (AnchoredPlace.BackTo), as receipts name it.
    public static string BackTo(Document doc, Core.ProjectOptions options) =>
        PointName(options with { SiteAnchor = AnchoredPlace.BackTo(options.SiteAnchor, Placement.OnBase(doc).Frame.Origin) });

    // What the site follows, as receipts name it: the anchor's point, or the shared coordinates.
    public static string PointName(Core.ProjectOptions options) => options.SiteAnchor switch
    {
        Core.ProjectOptions.AnchorShared => Strings.Placement_PointShared,
        Core.ProjectOptions.AnchorBase => Strings.Location_AnchorBase,
        Core.ProjectOptions.AnchorOrigin => Strings.Location_AnchorOrigin,
        _ => Strings.Location_AnchorSurvey,
    };
}
