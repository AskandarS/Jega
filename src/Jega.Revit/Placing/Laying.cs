using Autodesk.Revit.DB;
using Jega.Core;
using Jega.Revit.Resources;
using static Jega.Revit.Ui;

namespace Jega.Revit;

internal static class Laying
{
    // Inside a transaction: $site laid as the frame Placement.Get reads, and kept from the anchor as it is now, so
    // SiteTarget finds it again there. $by: who laid it, for jega.log.
    public static ModelState Lay(Document doc, ModelState state, Placement site, [System.Runtime.CompilerServices.CallerMemberName] string by = "")
    {
        var laid = ProjectStore.WriteFrame(doc, state, site.Origin.X, site.Origin.Y, Transforms.NorthAngle(site.Rotation), by);
        return KeepFromAnchor(doc, laid, site, by);
    }

    private static ModelState KeepFromAnchor(Document doc, ModelState state, Placement site, string by)
    {
        var (offset, turn) = AnchoredPlace.From(AnchorPoint.Of(doc, state, raw: true).Frame, site.Frame.Origin, Transforms.NorthAngle(site.Rotation));
        var anchor = state.Options.SiteAnchor;
        var keptFrom = AnchoredPlace.KeptFrom(anchor, realPlace: anchor == Core.ProjectOptions.AnchorShared && SharedCoordinates.Place(doc, state) is not null);
        var shared = AnchoredPlace.SharedOf(site.Frame.Origin, SharedCoordinates.Frame(doc));
        return ProjectStore.WriteAnchored(doc, state, new Anchored(keptFrom, offset.X, offset.Y, turn,
            shared.X, shared.Y, Transforms.NorthAngle(Placement.FromProject(doc).Rotation), by));
    }

    // Inside a transaction, after Work Direction's Rotate Project North: the site kept where Revit carried it with the
    // model (its shared coordinates kept), whatever point Revit turned about. Written on its own, so a Refresh after
    // that is cancelled or undone loses nothing. Under real coordinates SiteTarget follows them already.
    public static ModelState CarryWithModel(Document doc, ModelState state)
    {
        if ((state.Options.SiteAnchor == Core.ProjectOptions.AnchorShared && SharedCoordinates.Place(doc, state) is not null)
            || state.Anchored is not { } stored)
        {
            return state;
        }
        return KeepFromAnchor(doc, state, SiteTarget.Carried(doc, stored), nameof(CarryWithModel));
    }

    // Inside a transaction (Refresh, Load from Address): the site laid on SiteTarget, the import put on it, and one by
    // hand (unmarked) marked if it is the only one with the lot. $Followed: how far the site moved and turned, when it
    // did; $PutBack: what to say of an import moved by hand; $problems: for the user to act on.
    public static (string? Followed, string? PutBack, ModelState State) FollowAnchor(Document doc, ModelState state, List<string> problems)
    {
        var options = state.Options;
        var point = AnchorPoint.PointName(options);
        var import = SiteplanMark.ToFollow(doc, point, problems);
        var was = state.Frame is var (x, y, a) ? (At: Units.MmOf(new XYZ(x, y, 0)), Angle: a) : ((Core.PointMm At, double Angle)?)null;
        // A terrain of the user's own with no site plan: nothing laid yet, and nothing to lay.
        if (was is null && import is null)
        {
            return (null, null, state);
        }
        var (kept, source, held) = SiteTarget.TargetOf(doc, state);
        if (held is not null)
        {
            Core.Log.Info($"Site held at its frame: {held}");
            problems.Add(held);
        }
        var target = kept ?? Placement.Get(doc, state);
        var targetAngle = Transforms.NorthAngle(target.Rotation);
        string? followedLine = null;
        if (was is var (wasAt, wasAngle) && SiteMove.Followed(target.Frame.Origin, targetAngle, wasAt, Angles.ToDegrees(wasAngle)) is { } followed)
        {
            var followedBy = source == SiteSource.Import ? Strings.Placement_FollowsImport
                : source == SiteSource.Carried || SiteTarget.CarriedLast(state) ? Strings.Placement_Carried : Strings.Placement_Follows;
            followedLine = Fill(followedBy, followed.M, followed.Deg, point);
            LotEdgeCommand.FollowSite(doc, state, Placement.Get(doc, state), target);
        }
        state = Lay(doc, state, target);
        string? putBack = null;
        if (import is not null && Transforms.IsMirrored(import.GetTotalTransform()))
        {
            problems.Add(Fill(Strings.Placement_Mirrored, point));
        }
        // Moved by hand: off where it was laid. One that only followed the anchor says nothing more than the line above.
        else if (import is not null)
        {
            var byHand = was is var (at, angle) && SiteMove.Stale(Units.MmOf(SiteplanMark.AddressPoint(import)), SiteplanMark.North(import), at, angle);
            if (SiteplanMark.PutOn(doc, import, target) && byHand)
            {
                putBack = options.SiteAnchor == Core.ProjectOptions.AnchorShared ? Strings.Placement_BackOnCoordinates : Fill(Strings.Placement_ImportPutBack, point);
            }
        }
        return (followedLine, putBack, state);
    }

    // Inside a transaction: the site laid on $target and the import's address cross put there, so everything follows at
    // Refresh. $place says what lands where (AnchorPoint.Describe).
    public static (string Note, ModelState State) MoveSiteTo(Document doc, ModelState state, Placement target, string place)
    {
        var import = SiteplanMark.Find(doc);
        var changed = import is not null && SiteplanMark.PutOn(doc, import, target);
        state = Lay(doc, state, target);
        return (import is null
            ? Fill(Strings.Placement_NoImportToMove, place)
            : changed
                ? Fill(Strings.Placement_Moved, place)
                : Fill(Strings.Placement_Stays, place), state);
    }
}
