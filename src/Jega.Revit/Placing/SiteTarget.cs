using Autodesk.Revit.DB;
using Jega.Core;
using Jega.Revit.Resources;
using static Jega.Revit.Ui;

namespace Jega.Revit;

// Where the site belongs: kept from its anchor, never from the import, a drawing that can be exploded or deleted.
internal static class SiteTarget
{
    // Where the site belongs now, which Refresh lays it on (AnchoredPlace.Source). With nothing kept from the anchor
    // yet, an import moved since the last Refresh is followed once; else the site stays where it was laid.
    public static Placement Of(Document doc, ModelState state) => TargetOf(doc, state).Target ?? Placement.Get(doc, state);

    // A command whose Refresh first failed may still run on the frame (AnchoredPlace.RunsOnFrame).
    public static bool RunsOnFrame(Document doc, ModelState state) =>
        TargetOf(doc, state) is var (_, source, held) && AnchoredPlace.RunsOnFrame(source, held is not null);

    // Null where Of falls back on the frame; $Held says why (FollowAnchor says it).
    internal static (Placement? Target, SiteSource Source, string? Held) TargetOf(Document doc, ModelState state)
    {
        var options = state.Options;
        var real = options.SiteAnchor == Core.ProjectOptions.AnchorShared ? SharedCoordinates.Place(doc, state) : null;
        var stored = state.Anchored;
        if (stored is not null && AnchoredPlace.CoordinatesLost(options.SiteAnchor, stored.Anchor, real is not null))
        {
            return (null, SiteSource.Frame, Strings.Placement_CoordinatesLost);
        }
        if (state.Frame is not var (x, y, a))
        {
            return (real, real is null ? SiteSource.Frame : SiteSource.Coordinates, null);
        }
        var laid = Units.MmOf(new XYZ(x, y, 0));
        var kept = real is null ? KeptTarget(doc, state, stored, laid) : null;
        var one = SiteplanMark.Find(doc) is { } i && !Transforms.IsMirrored(i.GetTotalTransform()) ? i : null;
        var carried = kept is not null ? Carried(doc, stored!) : null;
        var turned = carried is not null && AnchoredPlace.ModelTurned(stored!.North, Transforms.NorthAngle(Placement.FromProject(doc).Rotation),
            one is not null && !ImportStale(one, carried.Frame.Origin, Transforms.NorthAngle(carried.Rotation)));
        var import = real is null && kept is null && one is not null && ImportStale(one, laid, a) ? one : null;
        var source = AnchoredPlace.Source(real is not null, kept is not null, turned, import is not null);
        var target = source switch
        {
            SiteSource.Coordinates => real,
            SiteSource.Anchor => kept,
            SiteSource.Carried => carried,
            SiteSource.Import => Placement.At(SiteplanMark.AddressPoint(import!), SiteplanMark.North(import!)),
            _ => null,
        };
        if (target is null || AnchoredPlace.Held(laid, target.Frame.Origin) is not { } held)
        {
            return (target, source, null);
        }
        // Followed from a site plan moved by hand, the km are the site plan's, not the point's.
        var said = (held, source) switch
        {
            (SiteHeld.MovedAway, SiteSource.Import) => Strings.Placement_HeldImportTooFar,
            (SiteHeld.TargetOutOfReach, SiteSource.Import) => Strings.Placement_HeldImportOutOfReach,
            (SiteHeld.MovedAway, _) => Strings.Placement_HeldTooFar,
            (SiteHeld.TargetOutOfReach, _) => Strings.Placement_HeldPointOutOfReach,
            _ => Strings.Placement_HeldOutOfReach,
        };
        return (null, SiteSource.Frame,
            Fill(said, AnchorPoint.PointName(options), AnchoredPlace.HeldKm(held, laid, target.Frame.Origin), AnchorPoint.BackTo(doc, options)));
    }

    // The import not where a site at $frameMm, turned $frameAngle, would have it (SiteMove.Stale).
    private static bool ImportStale(ImportInstance import, PointMm frameMm, double frameAngle) =>
        SiteMove.Stale(Units.MmOf(SiteplanMark.AddressPoint(import)), SiteplanMark.North(import), frameMm, frameAngle);

    // Kept from another anchor than the one that places it now: null.
    private static Placement? KeptTarget(Document doc, ModelState state, Anchored? stored, PointMm laid)
    {
        if (stored is null || stored.Anchor != AnchoredPlace.KeptFrom(state.Options.SiteAnchor, realPlace: false))
        {
            return null;
        }
        var offset = new PointMm(stored.X, stored.Y);
        var (at, angle) = AnchoredPlace.Place(AnchorPoint.Of(doc, state, raw: true).Frame, offset, stored.Turn);
        return Placement.At(Units.FeetOf(AnchoredPlace.KeptAt(laid, offset, at, AnchorPoint.Of(doc, state).Frame.Origin)), angle);
    }

    // Where the shared coordinates now put the site kept: where Revit carried it, if it turned the whole model.
    internal static Placement Carried(Document doc, Anchored stored)
    {
        var (at, angle) = AnchoredPlace.FromShared(new(stored.SiteE, stored.SiteN), stored.Turn, SharedCoordinates.Frame(doc));
        return Placement.At(Units.FeetOf(at), angle);
    }

    // Who kept the site from the anchor last, for the receipt's wording.
    public static bool CarriedLast(ModelState state) => state.Anchored?.By == nameof(Laying.CarryWithModel);

    // Cheap, no geometry, FollowAnchor's tolerances: JegaCommand Refreshes first when Of is off the frame, nothing is
    // kept from the anchor yet, the import is off Of or its drawing's turn no longer fits its view (Unfitting).
    public static bool Stale(Document doc, ModelState state)
    {
        if (state.Frame is not var (x, y, angle))
        {
            return false;
        }
        var options = state.Options;
        if (TargetOf(doc, state).Target is not { } target)
        {
            return true;
        }
        var targetAngle = Transforms.NorthAngle(target.Rotation);
        if (SiteMove.Stale(target.Frame.Origin, targetAngle, Units.MmOf(new XYZ(x, y, 0)), angle))
        {
            return true;
        }
        if (SiteplanMark.Find(doc) is not { } import || Transforms.IsMirrored(import.GetTotalTransform()))
        {
            return false;
        }
        return ImportStale(import, target.Frame.Origin, targetAngle)
            || SiteplanRedraw.Unfitting(doc, options, import) is not null;
    }

    // For Settings: how far the site is from its landing point (a model from before, moved by hand; a site kept where it
    // was); null when on it (the choices say where it is) or nothing is loaded.
    public static string? Status(Document doc, ModelState state)
    {
        if (state.Frame is null)
        {
            return null;
        }
        var (target, landing) = (Of(doc, state), Placement.Landing(doc, state).Frame);
        var options = state.Options;
        return SiteMove.ByHand(target.Frame.Origin, Transforms.NorthAngle(target.Rotation), landing.Origin, landing.AngleToTrueNorth)
                is not var (metres, turned)
            ? null
            : options.SiteAnchor == Core.ProjectOptions.AnchorShared
                ? Fill(Strings.Placement_MovedByHandShared, metres, turned)
                : SiteMove.FarKm(metres) is { } km
                    ? Fill(Strings.Placement_MovedByHandKm, km, turned, AnchorPoint.PointName(options))
                    : Fill(Strings.Placement_MovedByHand, metres, turned, AnchorPoint.PointName(options));
    }
}
