namespace Jega.Core;

/// <summary>What Load from Address decides on values beside where the site goes (AddressMove); Revit asks, writes and
/// says it.</summary>
public static class AddressLoad
{
    /// <summary>The window's "georeference" ticked to start with: for the first site unless the project has
    /// coordinates of its own (a template's, a surveyor's), so they are only set over when asked for.</summary>
    public static bool GeoreferenceTicked(string anchor, bool hasSite, bool hasCoordinates) =>
        anchor == ProjectOptions.AnchorShared && (hasSite || !hasCoordinates);

    /// <summary>The anchor after the window: only the first site's tick changes it. Unticked keeps a manual anchor
    /// Settings chose, else the Project Base Point; ManualOn when that turned Manual georeference on.</summary>
    public static (string Anchor, bool ManualOn) Anchor(string anchor, bool hasSite, bool georeference)
    {
        var shared = anchor == ProjectOptions.AnchorShared;
        var manualOn = !hasSite && !georeference && shared;
        return (!hasSite && georeference != shared ? (georeference ? ProjectOptions.AnchorShared : ProjectOptions.AnchorBase) : anchor, manualOn);
    }

    /// <summary>Where a new address may go over real coordinates: beside the old one only where Revit can place it
    /// ($fits), Manual georeference only where it can't; the origin moved here always.</summary>
    public static NewPlace[] NewPlaces(bool fits) =>
        fits ? [NewPlace.Beside, NewPlace.MoveOrigin] : [NewPlace.MoveOrigin, NewPlace.Manual];

    /// <summary>Placed afresh, not where the old site was.</summary>
    public static bool Restarts(NewPlace place) => place != NewPlace.Beside;

    /// <summary>Grunden's facts for the address: written when fetched ($fetched). None: a new address's old ones go
    /// (another lot's) and are missing; the same address's kept ones ($factsKept) are still its, said as a line.</summary>
    public static (FactsStep Step, FactsNote Note) Facts(bool fetched, bool newAddress, bool factsKept) =>
        fetched ? (FactsStep.Write, FactsNote.None)
        : newAddress ? (FactsStep.Clear, FactsNote.Missing)
        : factsKept ? (FactsStep.Keep, FactsNote.Kept)
        : (FactsStep.Keep, FactsNote.Missing);

    /// <summary>The options written with the site: unreadable ones ($unreadable, written over as the user said) by the
    /// $chosen as a whole; else the $stored ones with the chosen anchor, when it changed. Null: nothing to write.</summary>
    public static ProjectOptions? OptionsToWrite(ProjectOptions stored, bool unreadable, ProjectOptions chosen) =>
        unreadable ? chosen
        : stored.SiteAnchor != chosen.SiteAnchor ? stored with { SiteAnchor = chosen.SiteAnchor }
        : null;

    /// <summary>The steps of storing the site, in this order, for a load that starts afresh ($restart) or not, of a
    /// $newAddress, by $realCoordinates or not.</summary>
    public static AddressSteps Steps(bool restart, bool newAddress, bool realCoordinates) => new(
        // As Refresh would lay it; not for a new address by real coordinates: the site written is the new one, so its
        // coordinates aren't the old site's.
        FollowAnchor: !restart && !(newAddress && realCoordinates),
        MoveOrigin: restart && realCoordinates,
        Georeference: realCoordinates,
        ForgetHold: restart,
        // Kept where it was: the new address held where it lands, not on the anchor.
        HoldHere: newAddress && !restart);

    /// <summary>Georeferenced afresh (on the Project Base Point): a restart, or no frame after FollowAnchor
    /// ($hasFrameNow, the model's then).</summary>
    public static bool Fresh(bool restart, bool hasFrameNow) => restart || !hasFrameNow;
}

/// <summary>What storing the site does, in order: lay it as Refresh would, move the project's origin here,
/// georeference, forget the hold from the old anchor, hold the new address where it lands.</summary>
public sealed record AddressSteps(bool FollowAnchor, bool MoveOrigin, bool Georeference, bool ForgetHold, bool HoldHere);

/// <summary>What becomes of the facts kept in the model at a load.</summary>
public enum FactsStep
{
    Write,
    Clear,
    Keep,
}

/// <summary>What the load's receipt says of the facts: missing is a problem, kept a line.</summary>
public enum FactsNote
{
    None,
    Missing,
    Kept,
}

/// <summary>Where a new address goes over real coordinates.</summary>
public enum NewPlace
{
    /// <summary>Beside the old one at its real place.</summary>
    Beside,

    /// <summary>The project's origin moved here.</summary>
    MoveOrigin,

    /// <summary>Manual georeference: on the Project Base Point, the coordinates left to the old address.</summary>
    Manual,
}
