using Autodesk.Revit.DB;
using Jega.Core;
using Jega.Revit.Resources;
using static Jega.Revit.Ui;

namespace Jega.Revit;

internal static class Georeferencer
{
    // Inside a transaction: local shared coordinates get the site's real E/N and true north, the elevation (DVR90) kept;
    // nothing in the model moves. Others (System 34, a surveyor's) are left alone unless $force. Revit's sign for the
    // angle isn't taken on trust: the one where the project's north then agrees is kept, else nothing changes.
    public static (Georeferencing? Result, ModelState State) Apply(Document doc, ModelState state, bool fresh = false, bool force = false)
    {
        if ((!force && SharedCoordinates.Place(doc, state) is not null) || state.Site is not { AddressE: { } e, AddressN: { } n } || state.Origin is not var (oe, on))
        {
            return (null, state);
        }
        var site = fresh ? Placement.OnBase(doc) : Placement.Get(doc, state);
        var location = doc.ActiveProjectLocation;
        var kept = location.GetProjectPosition(XYZ.Zero);
        var now = location.GetProjectPosition(site.Origin);
        if (!force && !RealCoordinates.Local(Units.MmFromFeet(now.EastWest), Units.MmFromFeet(now.NorthSouth)))
        {
            return (new(GeoreferenceOutcome.OtherSystem, Strings.Placement_OtherSystem), state);
        }
        // A fresh site has its 0,0 on the Project Base Point, so the shared coordinates read as round numbers there.
        var north = site.Rotation.OfVector(XYZ.BasisY);
        var phi = Transforms.NorthAngle(site.Rotation);
        foreach (var angle in new[] { now.Angle, phi, -phi })
        {
            location.SetProjectPosition(site.Origin, new ProjectPosition(Units.FeetFromMm(oe * 1000), Units.FeetFromMm(on * 1000), now.Elevation, angle));
            doc.Regenerate();
            if (Placement.FromProject(doc).Rotation.OfVector(XYZ.BasisY).DotProduct(north) > Math.Cos(Angles.ToRadians(Tolerances.SameTurnDeg))
                && SharedCoordinates.Place(doc, state) is { } real && Units.Flat(real.Origin, site.Origin) < Units.FeetFromMm(Tolerances.SamePlaceMm))
            {
                // Kept only when Jega's were set over the project's own ($force), so leaving real coordinates can put
                // them back. A new project's are Revit's default: nothing to put back, and Manual would offer to undo.
                if (force && state.CoordinatesBefore is null)
                {
                    state = ProjectStore.WriteCoordinatesBefore(doc, state, (kept.EastWest, kept.NorthSouth, kept.Angle));
                }
                return (new(GeoreferenceOutcome.Georeferenced, Fill(Strings.Placement_Georeferenced, e, n)), state);
            }
        }
        location.SetProjectPosition(XYZ.Zero, kept);
        doc.Regenerate();
        return (new(GeoreferenceOutcome.Failed, Strings.Placement_GeoreferenceFailed), state);
    }

    // Inside a transaction, a new address: the Project Base Point gets the new origin's E/N (true north and elevation
    // kept), so the new site lands on it as the first did, not on the old one's place. Links placed by the shared
    // coordinates move with it. Only when the old origin is in this model's coordinates (within 10 km).
    public static string? MoveOrigin(Document doc, ModelState state, SiteData? old)
    {
        if (state.Origin is not var (e, n))
        {
            return null;
        }
        if (old is not { AddressE: { } oldE, AddressN: { } oldN })
        {
            return Strings.Placement_OriginNotOurs;
        }
        var (e0, n0) = ProjectOrigin.Of(oldE, oldN);
        if (RealCoordinates.TooFar(SharedCoordinates.At(doc, e0, n0)))
        {
            return Strings.Placement_OriginNotOurs;
        }
        var at = Placement.OnBase(doc).Origin;
        var location = doc.ActiveProjectLocation;
        var now = location.GetProjectPosition(at);
        location.SetProjectPosition(at, new ProjectPosition(Units.FeetFromMm(e * 1000), Units.FeetFromMm(n * 1000), now.Elevation, now.Angle));
        doc.Regenerate();
        // The E/N are already in the receipt's line on the origin.
        return Strings.Placement_OriginMoved;
    }

    // Null when the project has coordinates already: the site plan just moves there, and ones not the site's own are
    // asked about at OK (SettingsCommand).
    public static string? Preview(Document doc, ModelState state)
    {
        if (SharedCoordinates.Place(doc, state) is not null || state.Frame is null || state.Origin is not var (e, n) || SharedCoordinates.HasCoordinates(doc))
        {
            return null;
        }
        // The origin's E/N, on the Project Base Point (SettingsCommand georeferences there).
        return Fill(Strings.Location_WillGeoreference, e, n);
    }
}
